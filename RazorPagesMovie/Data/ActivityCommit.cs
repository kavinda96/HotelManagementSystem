using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace RazorPagesMovie.Data;

// Keep entries tied to the actual transaction. Disposing or rolling back never publishes them.
public sealed class ActivityCommit(SecurityAudit audit) : DbTransactionInterceptor
{
    private static readonly ConditionalWeakTable<DbTransaction,List<(string Title,string Ref)>> Queue=new();

    public static void Add(RazorPagesMovieContext db,string title,string reference)
    {
        if(db.Database.CurrentTransaction is {} tx)
            Queue.GetOrCreateValue(tx.GetDbTransaction()).Add((title,reference));
    }

    public override void TransactionCommitted(DbTransaction transaction,TransactionEndEventData data)
    {
        if(data.Context is not RazorPagesMovieContext db || !Queue.TryGetValue(transaction,out var events))return;
        Queue.Remove(transaction);
        foreach(var entry in events.Distinct())audit.Publish(db,entry.Title,entry.Ref);
    }

    public override Task TransactionCommittedAsync(DbTransaction transaction,TransactionEndEventData data,
        CancellationToken cancellationToken=default)
    {
        TransactionCommitted(transaction,data);
        return Task.CompletedTask;
    }

    public static string Money(string kind,string? memo=null)=>
        RazorPagesMovie.Services.StayReceipt.Corrected(kind,memo) ? "Payment corrected" : kind switch {
        "Deposit"=>"Advance received","Pay"=>"Payment received","Refund"=>"Payment refunded",
        "RefundDeposit"=>"Advance refunded","MoveDeposit"=>"Advance transferred","ReceiveDeposit"=>"Transferred advance received",
        "Invoice"=>"Invoice posted","Apply"=>"Advance applied","Collect"=>"Balance collected",
        "Night"=>"Nightly charge posted","Expense"=>"Expense recorded","Float"=>"Cashier shift opened",
        "Count"=>"Cash counted","Close"=>"Business day closed","Pause"=>"Accounting paused",
        "Open"=>"Accounting opened","Resume"=>"Accounting resumed","Reconcile"=>"Accounts reconciled",
        "Rate"=>"Exchange rate updated","ApproveVariance"=>"Cash variance approved","InvoiceAR"=>"Receivable posted",
        "Reverse"=>"Entry reversed","Opening"=>"Opening balance recorded","Transfer"=>"Balance transferred",
        "ServiceCharge"=>"Service charge recorded","CarryForward"=>"Balance carried forward",
        "Complimentary"=>"Complimentary stay recorded",_=>"Financial entry posted"
    };

    public static (string Title,string Ref) Describe(EntityEntry entry,EntityState state,string? handler)
    {
        var type=entry.Metadata.ClrType.Name;
        long Number(string name)=>entry.Metadata.FindProperty(name)!=null ? entry.Property(name).CurrentValue switch {
            int i=>i,long l=>l,_=>0 } : 0;
        var id=Number("Id");
        var stay=type=="Reservations"?id:Number("ReservationId");
        if(stay<=0)stay=Number("StayId");
        if(type=="Bill")stay=Number("InvoiceNo");
        if(type=="RoomReservationcs")stay=Number("ResevationId");
        var noun=type switch {
            "Reservations"=>"Reservation","RoomReservationcs"=>"Room assignment","ReservationNotes"=>"Reservation note",
            "ThirdPartyHandlers"=>"Booking partner","Bill"=>"Charge","Food"=>"Food item","Beverage"=>"Beverage",
            "SysPara"=>"Hotel setting","ApplicationUser"=>"Staff account", "StayRevision"=>"Stay history",
            _=>ActivityLine.Words(type)
        };
        var reference=stay>0 ? $"Reservation #{stay}" : "";
        if(id>0 && type!="Reservations")reference+=(reference.Length>0?" · ":"")+ $"{noun} #{id}";
        if(id==0 && entry.Metadata.FindProperty("Id")!=null && entry.Property("Id").CurrentValue is Guid guid)
            reference+=(reference.Length>0?" · ":"")+$"{noun} {guid:D}";
        if(reference.Length==0 && Number("RoomId")>0)reference=$"Room ID #{Number("RoomId")}";
        var title=noun+(state==EntityState.Added?" created":state==EntityState.Deleted?" removed":" updated");
        if(type=="Reservations" && state==EntityState.Modified)
            title=handler switch {
                "OnPostCheckInAsync"=>"Guest checked in","OnPostEarlyCheckInAsync"=>"Guest checked in early",
                "OnPostCheckOutAsync"=>"Guest checked out","OnPostBillFinalizedAsync"=>"Invoice finalized",
                "OnPostDiscountAsync"=>"Discount updated","OnPostMoveAsync"=>"Room changed",
                "OnPostEditCheckoutDateAsync"=>"Checkout date changed",_=>title
            };
        if(type=="Bill" && handler=="OnPostDeletedddAsync")title="Charge voided";
        return (title,reference);
    }
}
