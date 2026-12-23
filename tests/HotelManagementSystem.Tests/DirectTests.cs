using System.Text.Json;
using System.Data;
using Microsoft.Extensions.DependencyInjection;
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
    public void SimulatorRequiresPolicyRights()
    {
        var manager=new HotelRights(new StaffDirectory(),new StaffProfile("Manager",[],[]),false,DateTime.UtcNow,10);
        var owner=new HotelRights(new StaffDirectory(),new StaffProfile("Manager",[],[]),true,DateTime.UtcNow,10);
        Assert.False(manager.Handler("/BookingRequests","OnPostSimulateAsync",false));
        Assert.True(owner.Handler("/BookingRequests","OnPostSimulateAsync",false));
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
        async Task Run(Func<DirectDesk,Task> f,bool foreign=false,bool authorized=true,bool rollback=false)
        {
            await using var db=new RazorPagesMovieContext(options);
            var hotel=foreign?other:property;
            await db.BindJobAsync(hotel.TenantId,hotel.Id,default);
            db.Actor=actor;db.Access=StaffAccess.Desk|StaffAccess.Cashier;
            db.Staff=new StaffStore(db);
            db.Staff.State.Mail.Enabled=true;
            db.Rights=new HotelRights(new StaffDirectory(),new StaffProfile("Receptionist",[],[]),authorized,DateTime.UtcNow,10);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var desk=new DirectDesk(db,queue);
            await desk.Lock();await f(desk);
            if(rollback)await tx.RollbackAsync();else await tx.CommitAsync();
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
        await root.Database.ExecuteSqlRawAsync("CREATE USER DirectSynthetic WITHOUT LOGIN");
        await root.Database.ExecuteSqlRawAsync("ALTER ROLE KeeperBookingApi ADD MEMBER DirectSynthetic");
        await root.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.DirectSites(PrincipalName,DomainName,TenantId,HotelId,Enabled)
            VALUES(N'DirectSynthetic','site.invalid',{property.TenantId},{property.Id},1);
            """);
        var projection=JsonSerializer.Serialize(HotelSite.Starter("Synthetic hotel",false));
        await root.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.HotelWebsites(TenantId,HotelId,Published) VALUES({property.TenantId},{property.Id},{projection});
            DECLARE @view TABLE(Published nvarchar(max));
            EXECUTE AS USER='DirectSynthetic';
            BEGIN TRY
                IF HAS_PERMS_BY_NAME('dbo.HotelWebsites','OBJECT','SELECT')=1
                    THROW 51003,'Unexpected direct website table access',1;
                INSERT @view EXEC dbo.PublicWebsite 'another.invalid';
                IF EXISTS(SELECT 1 FROM @view) THROW 51004,'Wrong domain received website',1;
                INSERT @view EXEC dbo.PublicWebsite 'site.invalid';
                IF NOT EXISTS(SELECT 1 FROM @view WHERE Published={projection}) THROW 51005,'Missing hotel publication',1;
                REVERT;
            END TRY
            BEGIN CATCH
                REVERT;
                THROW;
            END CATCH
            DELETE dbo.HotelWebsites WHERE TenantId={property.TenantId} AND HotelId={property.Id};
            """);
        await Run(d=>d.Configure(policy));
        var ticket=Guid.NewGuid();
        var payload=JsonSerializer.Serialize(new Command("quotes",DirectRecord.Hash("transport"),stay),Contract.Json);
        await root.Database.ExecuteSqlInterpolatedAsync($"""
            EXECUTE AS USER='DirectSynthetic';
            BEGIN TRY
                IF HAS_PERMS_BY_NAME('dbo.Reservations','OBJECT','SELECT')=1 OR
                   HAS_PERMS_BY_NAME('dbo.BookingRequests','OBJECT','UPDATE')=1
                   THROW 51002,'Unexpected booking API grant',1;
                EXEC dbo.PublicBooking 'site.invalid',{ticket},{payload};
                REVERT;
            END TRY
            BEGIN CATCH
                REVERT;
                THROW;
            END CATCH
            """);
        Assert.True(await root.Database.SqlQuery<int>($"SELECT 1 AS [Value] FROM dbo.DirectCommands WHERE TenantId={property.TenantId} AND HotelId={property.Id} AND Ticket={ticket}").AnyAsync());
        await using var provider=new ServiceCollection()
            .AddDbContext<RazorPagesMovieContext>(o=>o.UseSqlServer(connection))
            .AddSingleton(queue).AddScoped<DirectDesk>().BuildServiceProvider();
        using var dispatcher=new DirectDispatcher(provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<DirectDispatcher>.Instance,new ConfigurationBuilder().Build());
        await dispatcher.Process(new(property.TenantId,property.Id,ticket,payload),default);
        var response=await root.Database.SqlQuery<string>($"SELECT Result AS [Value] FROM dbo.DirectCommands WHERE Ticket={ticket}").SingleAsync();
        var reply=JsonSerializer.Deserialize<Reply>(response,Contract.Json)!;
        Assert.Equal(200,reply.Status);
        Assert.DoesNotContain("physical",response,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tenantId",response,StringComparison.OrdinalIgnoreCase);
        await root.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.DirectCommands WHERE Ticket={ticket}");
        await Run(async d=>{
            var key=DirectRecord.Hash("preview-only");
            await d.Public(new("quotes",key,stay),simulation:true);
            var result=await d.Public(new("booking-requests",key,Guest:new("Test Guest","local@example.invalid","0000000000")),simulation:true);
            var reference=JsonSerializer.SerializeToElement(result.Data).GetProperty("reference").GetString()!;
            var events=await d.Events(reference);
            Assert.Equal(2,events.Count(e=>e.ActionName.StartsWith("Preview · ")));
            Assert.All(events,e=>Assert.Null(e.Delivery));
            Assert.Equal(404,(await d.Public(new("booking-requests/retrieve",key))).Status);
        },rollback:true);
        // Exercise delivery routing without starting any SMTP worker.
        env.EnvironmentName="Development";
        var local=new MailQueue(env,new EphemeralDataProtectionProvider(),new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string,string?>{{"Direct:Simulator","true"},{"Direct:CustomerMail","true"}}).Build(),NullLogger<MailQueue>.Instance);
        await using(var db=new RazorPagesMovieContext(options))
        {
            await db.BindJobAsync(property.TenantId,property.Id,default);
            db.Actor=actor;db.Access=StaffAccess.Desk;
            db.Staff=new StaffStore(db);
            db.Staff.State.Mail.Enabled=true;
            db.Rights=new HotelRights(new StaffDirectory(),new StaffProfile("Receptionist",[],[]),true,DateTime.UtcNow,10);
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var desk=new DirectDesk(db,local);
            await desk.Lock();
            Assert.False(local.CustomerEnabled(db.Staff.State.Mail));
            db.Staff.State.Mail.CustomerBookings=true;
            var key=DirectRecord.Hash("customer-page");
            await desk.Public(new("quotes",key,stay),simulation:true,customer:true);
            var cmd=new Command("booking-requests",key,Guest:new("Guest","sample@example.invalid","0000000000"));
            await desk.Public(cmd,simulation:true,customer:true);
            await desk.Public(cmd,simulation:true,customer:true);
            var letters=local.Pending(db).Select(row=>local.Read(db,row)).ToArray();
            Assert.Equal(2,letters.Length);
            Assert.Contains(letters,x=>x.Direct?.To=="sample@example.invalid");
            Assert.Contains(letters,x=>x.Direct?.To==policy.Contact);
            Assert.DoesNotContain(queue.Pending(db),row=>row.EventKey.StartsWith("guest:"));
            await tx.RollbackAsync();
        }
        var a=await Submit("first@example.invalid");
        var b=await Submit("second@example.invalid");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>Run(d=>d.Act(a.Ref,a.Version,"confirm",null),authorized:false));
        async Task<bool> Confirm(DirectRecord r)
        {
            try { await Run(d=>d.Act(r.Ref,r.Version,"confirm",null)); return true; }
            catch(PricingUnavailable){return false;}
        }
        var outcomes=await Task.WhenAll(Confirm(a),Confirm(a),Confirm(b));
        Assert.Single(outcomes,x=>x);
        var loser=outcomes[2]?a:b;
        var winner=outcomes[2]?b:a;
        await Run(async d=>{
            var saved=await d.Find(winner.Ref);
            Assert.NotNull(saved!.StayId);
            Assert.Equal("Unpaid",saved.Payment());
            await d.Act(loser.Ref,loser.Version,"decline","Sold out");
            Assert.Equal("Declined",(await d.Find(loser.Ref))!.State);
        });

        stay=stay with {Arrival=day.AddDays(1),Departure=day.AddDays(2)};
        var change=await Submit("change@example.invalid");
        policy.Cancellation="Revised terms";
        await Run(d=>d.Configure(policy));
        Assert.False(await Confirm(change));
        await Run(async d=>{
            await d.Act(change.Ref,change.Version,"revise",null,stay);
            var offer=(await d.Find(change.Ref))!;
            Assert.Equal("Offered",offer.State);
            Assert.Equal(2,offer.Offers.Count);
            Assert.NotEqual(offer.Current.Policy.Cancellation,offer.Offers[0].Policy.Cancellation);
            await Assert.ThrowsAsync<PricingUnavailable>(()=>d.Act(change.Ref,offer.Version,"confirm",null));
            await d.Public(new("booking-requests/accept",DirectRecord.Hash(change.Guest!.Email),Version:offer.Version));
            var review=(await d.Find(change.Ref))!;
            Assert.Equal("PendingApproval",review.State);
            await d.Act(review.Ref,review.Version,"deposit",null);
            var due=(await d.Find(change.Ref))!;
            Assert.Equal("AwaitingAdvancePayment",due.State);
            Assert.Null(due.StayId);
            await d.Act(due.Ref,due.Version,"verify",null,paid:new(due.Due,"Bank","SYNTHETIC",null));
            var paid=(await d.Find(change.Ref))!;
            Assert.Equal("PartiallyPaid",paid.Payment());
            Assert.Equal("Confirmed",paid.State);
        },rollback:true); // Keep the later finance-opening fixture free of outstanding advances.
        stay=stay with {Arrival=day.AddDays(2),Departure=day.AddDays(3)};
        var pending=await Submit("expiry@example.invalid");
        await Run(async d=>{
            pending.Deadline=DateTime.UtcNow.AddMinutes(-1);
            await d.Expire(pending);
            Assert.Equal("Expired",(await d.Find(pending.Ref))!.State);
        });
        // Reception and online approval contend for the same two units.
        stay=stay with {Arrival=day.AddDays(3),Departure=day.AddDays(4)};
        var competing=await Submit("competition@example.invalid");
        await using(var reception=new RazorPagesMovieContext(options))
        {
            await reception.BindJobAsync(property.TenantId,property.Id,default);
            reception.Access=StaffAccess.Desk;
            reception.Actor=actor;
            reception.Staff=new StaffStore(reception);
            var desk=new DeskBooking(reception);
            var ticketAtDesk=await desk.Quote(competing.Current.Quote.Request with {Sale=new SaleInput()});
            async Task<bool> Reception()
            {
                try { return (await desk.Execute(ticketAtDesk.Id,"hold")).State=="Held"; }
                catch(PricingUnavailable){return false;}
            }
            var results=await Task.WhenAll(Reception(),Confirm(competing));
            Assert.Single(results,x=>x);
            if(results[0])await desk.Execute(ticketAtDesk.Id,"release");
        }
        stay=stay with {Arrival=day.AddDays(4),Departure=day.AddDays(5)};
        policy.Mode="Instant";
        await Run(d=>d.Configure(policy));
        await Run(async d=>{
            var key=DirectRecord.Hash("instant");
            await d.Public(new("quotes",key,stay));
            await d.Public(new("holds",key));
            var result=await d.Public(new("booking-requests",key,Guest:new("Instant","instant@example.invalid","123456789")));
            var summary=JsonSerializer.SerializeToElement(result.Data);
            Assert.Equal("Confirmed",summary.GetProperty("status").GetString());
            Assert.Equal("Unpaid",summary.GetProperty("payment").GetString());
        });
    }
}
