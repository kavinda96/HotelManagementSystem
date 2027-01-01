using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public static partial class TestStayVoid
{
    public const string Removed = "Test reservation voided", Restored = "Test reservation restored";
    public sealed record Snapshot(int Validity,int Status,int[] Rooms,int? Charge,string Currency,
        decimal Before,decimal After,decimal Paid,string Stamp);

    public sealed class Entry
    {
        public long Id {get;set;}
        public DateTime AtUtc {get;set;}
        public string Actor {get;set;}="";
        public string EventName {get;set;}="";
        public string Subject {get;set;}="";
        public string Reason {get;set;}="";
        public int Stay() => Subject.StartsWith("Stay #",StringComparison.Ordinal) &&
            int.TryParse(Subject[6..].Split(' ')[0],out var id) ? id : 0;
        public Snapshot? Details()
        {
            var index=Subject.IndexOf('{');
            if(index<0) return null;
            try { return JsonSerializer.Deserialize<Snapshot>(Subject[index..]); }
            catch(JsonException) { return null; }
        }
    }

    internal static IQueryable<Entry> Events(RazorPagesMovieContext db)
    {
        if(!Owner(db)) throw new UnauthorizedAccessException();
        return db.Database.SqlQuery<Entry>($"""
            SELECT Id,AtUtc,Actor,EventName,Subject,Reason FROM dbo.StaffHistory
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND EventName IN ('Test reservation voided','Test reservation restored','Test removal refused','Test restore refused','Test recovery setting')
            """);
    }

    internal static Task<long> Latest(RazorPagesMovieContext db,int id) =>
        Events(db).Where(e=>e.Subject.StartsWith($"Stay #{id} ") && (e.EventName==Removed || e.EventName==Restored))
            .OrderByDescending(e=>e.Id).Select(e=>e.Id).FirstOrDefaultAsync();

    static string Stamp(Reservations stay,List<RoomReservationcs> rooms,List<Bill> lines,FinancialDesk desk) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            stay, rooms, lines, desk.Receipts, Journal=desk.Rows.Where(r=>r.StayId==stay.Id).OrderBy(r=>r.Id)
        })));

    public static Task<bool> Restore(RazorPagesMovieContext db,int id,long entry,string? reason,string? confirmation) =>
        Change(db,id,null,reason,confirmation,true,entry);

    static async Task<bool> Change(RazorPagesMovieContext db,int id,string? review,string? reason,
        string? confirmation,bool acknowledged,long? entry)
    {
        if(!Owner(db)) return false;
        var restore=entry.HasValue;
        var staff=db.Staff!;
        reason=reason?.Trim();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var desk=new FinancialDesk(db);
        await desk.LockForTestVoid(id);
        await staff.Load(true);
        if(!Owner(db) || !await staff.Member(db.Actor) || !await staff.Owner(db.Actor)) return false;

        async Task<bool> Reject(string why)
        {
            await staff.Audit(restore?"Test restore refused":"Test removal refused",$"Stay #{id} ",why);
            await tx.CommitAsync();
            return false;
        }
        if(!acknowledged || confirmation!=(restore?$"RESTORE #{id}":$"VOID TEST #{id}") ||
            reason is not {Length:>=5 and <=250}) return await Reject("Invalid confirmation or reason");
        var stay=await db.Reservations.SingleOrDefaultAsync(s=>s.Id==id);
        if(stay==null || (restore ? stay.validity!=Voided : !CanRemove(stay)))
            return await Reject("Reservation unavailable or ineligible");
        var rooms=await db.RoomReservationcs.Where(r=>r.ResevationId==id).OrderBy(r=>r.Id).ToListAsync();
        var lines=await db.BillingTransactions.Where(b=>b.InvoiceNo==id).OrderBy(b=>b.Id).ToListAsync();
        Snapshot snapshot;
        if(restore)
        {
            var log=await Events(db).SingleOrDefaultAsync(e=>e.Id==entry && e.EventName==Removed);
            if(log==null || log.Stay()!=id || await Latest(db,id)!=entry ||
                log.Details() is not {} saved || saved.Stamp!=Stamp(stay,rooms,lines,desk))
                return await Reject("Missing or stale recovery snapshot");
            var selected=rooms.Where(r=>saved.Rooms.Contains(r.Id)).ToList();
            if(selected.Count!=saved.Rooms.Length || selected.Any(r=>r.Status!=2) ||
                saved.Charge.HasValue && !lines.Any(b=>b.Id==saved.Charge && b.tranStatus==2))
                return await Reject("Original assignments or charge unavailable");
            if(saved.Validity==1 && saved.Status is 0 or 1)
            {
                if(selected.Count==0) return await Reject("Missing rooms");
                foreach(var room in selected)
                    if(await ReservationBookingGuard.HasConflictAsync(db,[room.RoomId],room.CheckInDate,room.CheckOutDate,id))
                        return await Reject("Room no longer available");
                var inventory=new LinkedInventory(db);
                var product=await inventory.ProductFor(id);
                if(product?.Retired==true) return await Reject("Room no longer available");
                var bed=product?.BedId;
                var ids=selected.Select(x=>x.RoomId).Distinct().ToList();
                if(saved.Status==1 && await inventory.ConflictingStays(ReservationBookingGuard.OccupiedRooms(db),bed)
                    .AnyAsync(r=>ids.Contains(r.RoomId))) return await Reject("Room no longer available");
                if(saved.Status==1 && !await new Housekeeping(db).Ready(ids,bed))
                    return await Reject("Check occupancy and housekeeping");
            }
            foreach(var r in selected) r.Status=1;
            if(saved.Charge.HasValue) lines.Single(b=>b.Id==saved.Charge).tranStatus=1;
            stay.validity=saved.Validity;
            snapshot=saved with {Before=saved.After,After=saved.Before};
        }
        else
        {
            if(review!=await Review(db,stay,lines,desk)) return await Reject("Stale review");
            var charge=Charge(stay,lines,desk);
            var active=rooms.Where(r=>r.Status==1).ToArray();
            var total=stay.status==3 ? stay.TotalFinalAmount : lines.Where(b=>b.tranStatus==1).Sum(b=>b.ItemQty*b.ItemPrice)??0m;
            var paid=new PaymentStatement(desk,stay,total).Received;
            var validity=stay.validity;
            foreach(var r in active) r.Status=2;
            if(charge!=null) charge.tranStatus=2;
            stay.validity=Voided;
            snapshot=new(validity,stay.status,active.Select(r=>r.Id).ToArray(),charge?.Id,stay.SelectedCurrency??"",
                total,total-(charge?.ItemPrice??0),paid,Stamp(stay,rooms,lines,desk));
        }
        var subject=$"Stay #{id} · "+JsonSerializer.Serialize(snapshot);
        if(subject.Length>450) return await Reject("Recovery snapshot exceeds audit capacity");
        await db.SaveChangesAsync();
        await staff.Audit(restore?Restored:Removed,subject,reason);
        await tx.CommitAsync();
        return true;
    }
}
