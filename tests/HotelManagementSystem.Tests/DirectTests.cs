using System.Text.Json;
using System.Data;
using Keeper.Direct;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.DataProtection;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;
namespace HotelManagementSystem.Tests;

public class DirectTests
{
    [Theory]
    [InlineData("status")]
    [InlineData("total")]
    [InlineData("discount")]
    [InlineData("payment")]
    [InlineData("tenantId")]
    public void RejectUnknownFields(string field)
    {
        Assert.Throws<JsonException>(()=>JsonSerializer.Deserialize<Command>("{\""+field+"\":1}",Contract.Json));
        Assert.DoesNotContain("bookings/confirm",Contract.Routes);
    }

    [Fact]
    public void DefaultsAndLimits()
    {
        var p=new DirectPolicy();
        Assert.False(p.Enabled);
        Assert.Equal("Request",p.Mode);
        Assert.False(p.BlockPending);
        var day=DateOnly.FromDateTime(DateTime.Today);
        var stay=new Selection(day,day.AddDays(1),"LKR",[new("Twin",2,[])]);
        Assert.Throws<PricingUnavailable>(()=>p.Check(stay,day));
        p.Enabled=true;p.Contact="hotel@example.invalid";p.Check(stay,day);
        Assert.Throws<PricingUnavailable>(()=>p.Check(stay with{Departure=day.AddDays(31)},day));
        Assert.Throws<PricingUnavailable>(()=>p.Check(stay with{Rooms=[new("Twin",0,[4])]},day));
        p.Mode="Advance";
        Assert.Throws<PricingUnavailable>(()=>p.Validate());
        p.Manual=true;
        Assert.Equal(25.01m,p.Deposit(100.02m));
        p.Percent=0;p.Fixed=40;p.Validate();
        Assert.Equal(30,p.Deposit(30));
        p.Mode="Full";Assert.Equal(100,p.Deposit(100));
        Assert.Equal("Unpaid",new DirectRecord{State="Confirmed"}.Payment());
    }

    internal static async Task Exercise(RazorPagesMovieContext root,string connection,Hotel property,Hotel other,string actor,DateTime start)
    {
        var options=new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(connection).Options;
        var env=Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder().Environment;
        var queue=new MailQueue(env,new EphemeralDataProtectionProvider(),new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string,string?>{{"EmailSettings:Enabled","true"}}).Build(),NullLogger<MailQueue>.Instance);
        async Task Run(Func<DirectDesk,Task> f,bool foreign=false,bool authorized=true)
        {
            await using var db=new RazorPagesMovieContext(options);
            var hotel=foreign?other:property;
            await db.BindJobAsync(hotel.TenantId,hotel.Id,default);
            db.Actor=actor;db.Access=StaffAccess.Desk;
            db.Staff=new StaffStore(db);
            db.Staff.State.Mail.Enabled=true;
            db.Rights=new HotelRights(new StaffDirectory(),new StaffProfile("Receptionist",[],[]),authorized,DateTime.UtcNow,10);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var desk=new DirectDesk(db,queue);
            await desk.Lock();await f(desk);
            await tx.CommitAsync();
        }
        var policy=new DirectPolicy{Enabled=true,Manual=true,Contact="hotel@example.invalid",Currency="USD",Automatic=true,LeadDays=730};
        var day=DateOnly.FromDateTime(start);
        var stay=new Selection(day,day.AddDays(1),"USD",[new("WING",1,[]),new("WING",1,[])]);
        async Task<DirectRecord> Submit(string email)
        {
            var key=DirectRecord.Hash(email);
            var cmd=new Command("booking-requests",key,Guest:new Visitor("Synthetic",email,"123456789"));
            DirectRecord? record=null;
            await Run(async desk=>{
                await desk.Public(new Command("quotes",key,stay));
                var result=await desk.Public(cmd);
                Assert.Equal(200,result.Status);
                var reference=JsonSerializer.SerializeToElement(result.Data).GetProperty("reference").GetString()!;
                record=await desk.Find(reference);
                Assert.Equal("PendingApproval",record!.State);
                Assert.Null(record.Hold);Assert.Null(record.StayId);
                Assert.Equal(2,(await desk.Events(reference)).Count(e=>e.Delivery=="Queued"));
                Assert.Equal(200,(await desk.Public(cmd)).Status);
            });
            await Run(async desk=>Assert.Equal(404,(await desk.Public(new Command("booking-requests/retrieve",key))).Status),true);
            return record!;
        }
        await Run(d=>d.Configure(policy));
        var a=await Submit("first@example.invalid");
        var b=await Submit("second@example.invalid");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Run(d=>d.Act(a.Ref,a.Version,"confirm",null),authorized:false));
        async Task<bool> Confirm(DirectRecord r)
        {
            try { await Run(d=>d.Act(r.Ref,r.Version,"confirm",null)); return true; }
            catch(PricingUnavailable){return false;}
        }
        var outcomes=await Task.WhenAll(Confirm(a),Confirm(a),Confirm(b));
        Assert.Single(outcomes.Where(x=>x));
        var loser=outcomes[2]?a:b;
        var winner=outcomes[2]?b:a;
        await Run(async d=>{
            var saved=await d.Find(winner.Ref);
            Assert.NotNull(saved!.StayId);
            Assert.Equal("Unpaid",saved.Payment());
            await d.Act(loser.Ref,loser.Version,"decline","Sold out");
            Assert.Equal("Declined",(await d.Find(loser.Ref))!.State);
        });
    }
}
