using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class TestStayVoidTests
{
    static Reservations Sample() => new() {
        CustomerName="Test Example", NIN="fixture", Address="fixture", Country="LK", Mobile="123456789",
        CheckInDate=new(2026,1,1), ExpectedCheckOutDate=new(2026,1,2), RealCheckOutDate=new(2026,1,2),
        status=ReservationLifecycle.CheckedOut, SelectedCurrency="USD", GuestCount=2
    };

    static Bill Line(int id) => new() { InvoiceNo=id, Category="3", ItemPrice=50, ItemQty=1,
        Description="Checkout:Charges for 1 days stay" };

    [Theory]
    [InlineData(true,false)]
    [InlineData(true,true)]
    [InlineData(false,false)]
    [InlineData(false,true)]
    public async Task AuditSettingsTabRequiresOwnerEvenBeforeOptIn(bool owner,bool enabled)
    {
        await using var db=new RazorPagesMovieContext(new DbContextOptionsBuilder<RazorPagesMovieContext>().Options);
        db.Access=StaffAccess.Manager;
        db.Staff=new StaffStore(db);
        db.Staff.State.TestRecovery=enabled;
        db.Rights=new HotelRights(db.Staff.State,new StaffProfile(owner?"Owner":"Manager",[],[]),owner,DateTime.UtcNow,12);
        var http=new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Request.QueryString=new Microsoft.AspNetCore.Http.QueryString("?tab=audit");
        var model=new RazorPagesMovie.Pages.PropertySettingsModel(db){
            PageContext=new Microsoft.AspNetCore.Mvc.RazorPages.PageContext{HttpContext=http}};
        var result=await model.OnGetAsync();
        if(owner) Assert.IsType<Microsoft.AspNetCore.Mvc.RazorPages.PageResult>(result);
        else Assert.IsType<Microsoft.AspNetCore.Mvc.ForbidResult>(result);
        Assert.Equal(owner && enabled,db.CanVisit("/AuditRecovery"));
    }

    [Fact]
    public void OnlyOwnerCanUseHandler()
    {
        bool Allowed(bool owner,bool enabled=true) => new HotelRights(new StaffDirectory{TestRecovery=enabled},
            new StaffProfile(owner?"Owner":"Manager",[],[]),owner,DateTime.UtcNow,12)
            .Handler("/Billing/Index","OnPostVoidTestAsync",false);
        Assert.False(Allowed(false));
        Assert.False(Allowed(true,false));
        Assert.True(Allowed(true));
        foreach(var owner in new[]{true,false})
        foreach(var enable in new[]{true,false}){
            var rights=new HotelRights(new StaffDirectory{TestRecovery=enable},new StaffProfile("Manager",[],[]),owner,DateTime.UtcNow,12);
            Assert.Equal(owner && enable,rights.Handler("/AuditRecovery","OnGetAsync",true));
            Assert.Equal(owner && enable,rights.Handler("/AuditRecovery","OnPostAsync",false));
        }
        Assert.Null(new TestStayVoid.Entry{Subject="Stay #18 · Checked out · finance retained"}.Details());
    }

    [Fact]
    public void OnlyFullyReturnedAdvanceAndUnfinalizedTestChargeQualify()
    {
        var stay=Sample();
        var charge=Line(stay.Id);
        var desk=new FinancialDesk(null!);
        Bill? Check() => TestStayVoid.Charge(stay,[charge],desk);
        Assert.Same(charge,Check());
        desk.Receipts.Add(new(){Id=1,Kind="Deposit",Tender="Cash",Amount=10,Currency="USD"});
        Assert.Null(Check());
        desk.Receipts.Add(new(){Id=4,Original=1,Kind="RefundDeposit",Tender="Cash",Amount=-10,Currency="USD"});
        Assert.Same(charge,Check());
        desk.Receipts[1].Original=9;
        Assert.Null(Check());
        desk.Receipts.Clear();
        Assert.Null(TestStayVoid.Charge(stay,[charge,new Bill {ItemPrice=1,ItemQty=1}],desk));
        stay.status=ReservationLifecycle.Finalized;
        Assert.Null(Check());
        stay.status=ReservationLifecycle.CheckedOut;
        stay.IsThirdPartyBooking=true;
        Assert.Null(Check());
        stay.IsThirdPartyBooking=false;
        stay.CustomerName="Tester Example";
        Assert.Null(Check());
    }

    [Theory]
    [InlineData(1,0)]
    [InlineData(1,1)]
    [InlineData(1,2)]
    [InlineData(1,3)]
    [InlineData(2,0)]
    public void RemovalAcrossStatusesProtectsNormalGuestsAndJournal(int validity,int status)
    {
        var stay=Sample();
        stay.status=status;
        stay.validity=validity;
        var desk=new FinancialDesk(null!);
        desk.Rows.Add(new JournalRow { StayId=stay.Id,Kind="Deposit" });
        Assert.True(TestStayVoid.CanRemove(stay));
        Assert.Null(TestStayVoid.Charge(stay,[Line(stay.Id)],desk));
        stay.validity=TestStayVoid.Voided;
        Assert.False(TestStayVoid.CanRemove(stay));
        stay.validity=validity;
        stay.CustomerName="Example Guest";
        Assert.False(TestStayVoid.CanRemove(stay));
    }

    internal static async Task Exercise(RazorPagesMovieContext db, RazorPagesMovieContext other)
    {
        var stay=Sample();
        db.Add(stay);
        await db.SaveChangesAsync();
        var charge=Line(stay.Id);
        db.Add(charge);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        stay=await db.Reservations.AsNoTracking().SingleAsync(x=>x.Id==stay.Id);
        charge=await db.BillingTransactions.AsNoTracking().SingleAsync(x=>x.Id==charge.Id);
        var desk=new FinancialDesk(db);
        await desk.LoadPayments(stay.Id);
        Assert.False(TestStayVoid.Owner(db));
        var settings=new RazorPagesMovie.Pages.PropertySettingsModel(db);
        var store=db.Staff!;
        Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToPageResult>(await settings.OnPostAsync(-19,"on",property:db.ActiveHotelId,revision:store.Version));
        db.Rights=await store.Resolve(db.Actor);
        Assert.True(TestStayVoid.Owner(db));
        var token=await TestStayVoid.Review(db,stay,[charge],desk);
        Task<bool> Submit(RazorPagesMovieContext context,string review) =>
            TestStayVoid.Apply(context,stay.Id,review,"Synthetic training stay",$"VOID TEST #{stay.Id}",true);
        Assert.False(await other.Reservations.AnyAsync(x=>x.Id==stay.Id));
        Assert.False(await Submit(other,token));
        Assert.False(await Submit(db,"stale"));
        Assert.True(await Submit(db,token));
        db.ChangeTracker.Clear();
        Assert.False(await Submit(db,token));
        Assert.Equal(TestStayVoid.Voided,(await db.Reservations.SingleAsync(x=>x.Id==stay.Id)).validity);
        Assert.Equal(2,(await db.BillingTransactions.SingleAsync(x=>x.Id==charge.Id)).tranStatus);
        var events=await TestStayVoid.Events(db).ToListAsync();
        var removal=Assert.Single(events,e=>e.EventName==TestStayVoid.Removed);
        Assert.Equal(50m,removal.Details()!.Before);
        Assert.Equal(0m,removal.Details()!.After);
        Assert.Contains(events,e=>e.EventName=="Test removal refused");
        Task<bool> Restore(RazorPagesMovieContext ctx)=>TestStayVoid.Restore(ctx,stay.Id,removal.Id,"Training recovery",$"RESTORE #{stay.Id}");
        Assert.False(await Restore(other));
        Assert.Throws<UnauthorizedAccessException>(()=>TestStayVoid.Events(other));
        Assert.True(await Restore(db));
        db.ChangeTracker.Clear();
        Assert.False(await Restore(db));
        Assert.False(await Submit(db,token));
        Assert.Equal(1,(await db.Reservations.SingleAsync(x=>x.Id==stay.Id)).validity);
        Assert.Equal(1,(await db.BillingTransactions.SingleAsync(x=>x.Id==charge.Id)).tranStatus);

        var final=Sample();
        final.status=ReservationLifecycle.Finalized;
        final.TotalFinalAmount=50;
        db.Add(final);
        await db.SaveChangesAsync();
        var retained=Line(final.Id);
        db.Add(retained);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved=await db.Reservations.AsNoTracking().SingleAsync(x=>x.Id==final.Id);
        var line=await db.BillingTransactions.AsNoTracking().SingleAsync(x=>x.Id==retained.Id);
        await desk.LoadPayments(saved.Id);
        var reviewed=await TestStayVoid.Review(db,saved,[line],desk);
        Assert.True(await TestStayVoid.Apply(db,saved.Id,reviewed,"Training only",$"VOID TEST #{saved.Id}",true));
        Assert.Equal(1,(await db.BillingTransactions.AsNoTracking().SingleAsync(x=>x.Id==line.Id)).tranStatus);
        Assert.Contains(await desk.Outstanding(int.MaxValue),x=>x.Id==saved.Id && x.Amount==50);
        var last=await TestStayVoid.Latest(db,saved.Id);
        var room=new Room {RoomNo="T99", RoomType="Demo",IsAvailable=1,BedsCount=2,Price=50,PriceUSD=50};
        var future=Sample();
        future.status=ReservationLifecycle.Booked;
        future.CheckInDate=DateTime.UtcNow.Date.AddDays(5);
        future.ExpectedCheckOutDate=future.CheckInDate.AddDays(2);
        db.AddRange(room,future);
        await db.SaveChangesAsync();
        RoomReservationcs Assign(int id)=>new(){RoomId=room.Id,ResevationId=id,Status=1,roomPrice=50,
            CheckInDate=future.CheckInDate,CheckOutDate=future.ExpectedCheckOutDate};
        var original=Assign(future.Id);
        db.Add(original);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        await desk.LoadPayments(future.Id);
        var loaded=await db.Reservations.SingleAsync(x=>x.Id==future.Id);
        var originalReview=await TestStayVoid.Review(db,loaded,[],desk);
        Assert.True(await TestStayVoid.Apply(db,future.Id,originalReview,"Test training",$"VOID TEST #{future.Id}",true));
        var key=await TestStayVoid.Latest(db,future.Id);
        var competitor=Sample();
        competitor.CustomerName="Example Guest";
        competitor.status=ReservationLifecycle.Booked;
        competitor.CheckInDate=future.CheckInDate;
        competitor.ExpectedCheckOutDate=future.ExpectedCheckOutDate;
        db.Add(competitor);
        await db.SaveChangesAsync();
        var replacement=Assign(competitor.Id);
        db.Add(replacement);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Task<bool> Recover()=>TestStayVoid.Restore(db,future.Id,key,"Restore training",$"RESTORE #{future.Id}");
        Assert.False(await Recover());
        var taken=await db.RoomReservationcs.SingleAsync(x=>x.Id==replacement.Id);
        Assert.Equal(1,taken.Status);
        Assert.Equal(2,(await db.RoomReservationcs.SingleAsync(x=>x.Id==original.Id)).Status);
        taken.Status=2;
        await db.SaveChangesAsync();
        Assert.True(await Recover());
        Assert.Equal(1,(await db.RoomReservationcs.AsNoTracking().SingleAsync(x=>x.Id==original.Id)).Status);

        Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToPageResult>(await settings.OnPostAsync(-19,null,property:db.ActiveHotelId,revision:store.Version));
        Assert.False(await TestStayVoid.Restore(db,saved.Id,last,"Disabled recovery",$"RESTORE #{saved.Id}"));
    }
}
