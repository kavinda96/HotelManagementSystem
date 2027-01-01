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

    [Fact]
    public void OnlyOwnerCanUseHandler()
    {
        bool Allowed(bool owner) => new HotelRights(new StaffDirectory(),
            new StaffProfile(owner?"Owner":"Manager",[],[]),owner,DateTime.UtcNow,12)
            .Handler("/Billing/Index","OnPostVoidTestAsync",false);
        Assert.False(Allowed(false));
        Assert.True(Allowed(true));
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
        var token=TestStayVoid.Review(db,stay,charge,desk);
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
        Assert.Single(await db.Staff!.History(),e=>e.EventName=="Test reservation voided");
    }
}
