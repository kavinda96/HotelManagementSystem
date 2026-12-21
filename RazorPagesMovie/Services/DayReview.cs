using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed class DayReview(RazorPagesMovieContext db)
{
    public record Row(int Id,long Revision,string Rooms,bool Arrival,bool Departure,bool Overdue,
        int Nights,string Currency,decimal? Gross,decimal? Tax,string? Warning);

    public sealed record Sold(int ReservationId,Guid? LineId,int? RoomId,decimal? Gross,decimal? IncludedTax,decimal? Supplement);
    internal static bool Matches(List<Night> nights,IEnumerable<Sold> rows)
    {
        var assigned=rows.Where(r=>r.RoomId.HasValue).ToArray();
        if(!assigned.Select(x=>x.RoomId!.Value).Order().SequenceEqual(nights.Select(x=>x.RoomId).Order())) return false;
        foreach(var line in assigned.GroupBy(r=>r.LineId))
        {
            var components=nights.Where(n=>line.Any(r=>r.RoomId==n.RoomId)).ToList();
            var sold=line.First();
            if(!sold.LineId.HasValue || components.Any(n=>n.Allocation!=null && n.Allocation.LineId!=sold.LineId) ||
                components.Sum(n=>n.Gross)!=sold.Gross || components.Sum(n=>n.IncludedTax)!=sold.IncludedTax ||
                components.Sum(n=>n.Supplement)!=sold.Supplement) return false;
        }
        return true;
    }

    void Authorize()
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty || string.IsNullOrWhiteSpace(db.Actor))
            throw new UnauthorizedAccessException();
    }

    public async Task<List<Row>> Read(DateTime day)
    {
        Authorize();
        day=day.Date;
        var end=day.AddDays(1);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var stays=await db.Reservations.AsNoTracking().Where(x=>x.validity==1 &&
            x.CheckInDate<end && x.ExpectedCheckOutDate>=day)
            .OrderBy(x=>x.Id).Select(x=>new {x.Id,x.CheckInDate,x.ExpectedCheckOutDate,x.SelectedCurrency,x.status,
                Last=db.Revisions.Where(v=>v.ReservationId==x.Id).Max(v=>(long?)v.Id)}).ToListAsync();
        var ids=stays.Select(x=>x.Id).ToArray();
        var revisions=stays.Where(x=>x.Last.HasValue).Select(x=>x.Last.GetValueOrDefault()).ToArray();
        var records=await db.Revisions.AsNoTracking().Where(x=>revisions.Contains(x.Id))
            .ToDictionaryAsync(x=>x.Id,x=>x.Snapshot);
        var units=(await db.RoomReservationcs.AsNoTracking().Where(a=>ids.Contains(a.ResevationId) && a.Status==1)
            .Select(a=>new {a.ResevationId,a.RoomId,a.CheckInDate,a.CheckOutDate,
                Number=db.Room.Where(r=>r.Id==a.RoomId).Select(r=>r.RoomNo).FirstOrDefault()}).ToListAsync())
            .ToLookup(x=>x.ResevationId);
        var (tenant,hotel)=DeskPolicy.Scope(db);
        var sales=(await db.Database.SqlQuery<Sold>($"""
            SELECT b.ReservationId,n.LineId,a.RoomId,n.Gross,n.IncludedTax,n.Supplement
            FROM dbo.CommercialBookings b
            JOIN dbo.Reservations r ON r.TenantId=b.TenantId AND r.HotelId=b.HotelId AND r.Id=b.ReservationId
            OUTER APPLY (SELECT MAX(v.Id) AS Id FROM dbo.Revisions v WHERE v.TenantId=b.TenantId
                AND v.HotelId=b.HotelId AND v.ReservationId=b.ReservationId) latest
            LEFT JOIN dbo.ReservationLineNights n ON n.TenantId=b.TenantId AND n.HotelId=b.HotelId
                AND n.ReservationId=b.ReservationId AND n.RevisionId=latest.Id AND n.ServiceDate={day}
            LEFT JOIN dbo.ReservationLineAssignments a ON a.TenantId=n.TenantId AND a.HotelId=n.HotelId
                AND a.ReservationId=n.ReservationId AND a.RevisionId=n.RevisionId AND a.LineId=n.LineId
            WHERE b.TenantId={tenant} AND b.HotelId={hotel} AND b.Origin='Desk' AND r.validity=1
                AND r.CheckInDate<{end} AND r.ExpectedCheckOutDate>={day}
            """).ToListAsync()).ToLookup(x=>x.ReservationId);
        await tx.CommitAsync();
        var today=ReservationBookingGuard.HotelToday(db);
        List<Row> result=[];
        foreach(var x in stays)
        {
            var rooms=units[x.Id].OrderBy(a=>a.RoomId).ToArray();
            StaySnapshot? snapshot=null;
            if(x.Last is long key && records.TryGetValue(key,out var json))
            {
                try { snapshot=JsonSerializer.Deserialize<StaySnapshot>(json); }
                catch(JsonException) { }
            }
            var nights=snapshot?.Nights?.Where(n=>n.Date.Date==day).ToArray() ?? [];
            var expected=rooms.Where(a=>a.CheckInDate.Date<=day && a.CheckOutDate.Date>day).Select(a=>a.RoomId).ToArray();
            string? issue=snapshot?.Nights==null ? "Missing or unreadable history" :
                snapshot.Currency!=x.SelectedCurrency || string.IsNullOrWhiteSpace(x.SelectedCurrency) ? "Check currency" :
                snapshot.Arrival.Date!=x.CheckInDate.Date || snapshot.Departure.Date!=x.ExpectedCheckOutDate.Date ? "Check dates" :
                rooms.Length==0 || rooms.Any(r=>r.Number==null) || expected.Distinct().Count()!=expected.Length ||
                (expected.Length==0 && day<x.ExpectedCheckOutDate.Date) ||
                !expected.SequenceEqual(nights.Select(n=>n.RoomId).Order()) ? "Check room assignments" : null;
            if(issue==null && sales.Contains(x.Id) && !Matches(nights.ToList(),sales[x.Id]))
                issue="Sold line and nightly history disagree";
            result.Add(new(x.Id,x.Last??0,string.Join(", ",rooms.Select(a=>a.Number)),x.CheckInDate.Date==day,
                x.ExpectedCheckOutDate.Date==day,x.status==ReservationLifecycle.Booked && x.CheckInDate.Date<today,
                expected.Length,x.SelectedCurrency??"Unknown",issue==null?nights.Sum(n=>n.Gross):null,
                issue==null?nights.Sum(n=>n.IncludedTax):null,issue));
        }
        return result;
    }

    public async Task<string?> NoShow(int id,long revision,Func<Task>? review=null)
    {
        Authorize();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var today=ReservationBookingGuard.HotelToday(db);
            var stay=await db.Reservations.SingleOrDefaultAsync(x=>x.Id==id && x.validity==1 &&
                x.status==ReservationLifecycle.Booked && x.CheckInDate<today);
            var last=await db.Revisions.Where(x=>x.ReservationId==id).OrderByDescending(x=>x.Id).FirstOrDefaultAsync();
            if(stay==null || last==null || last.Id!=revision ||
                await db.BillingTransactions.AnyAsync(x=>x.InvoiceNo==id && x.tranStatus==1))
                return "Review the booking, revision and active bill lines before releasing inventory.";
            var accepted=JsonSerializer.Deserialize<StaySnapshot>(last.Snapshot);
            var rooms=await db.RoomReservationcs.Where(x=>x.ResevationId==id && x.Status==1).ToListAsync();
            if(accepted?.Nights==null || rooms.Count==0 || accepted.Arrival!=stay.CheckInDate ||
                accepted.Departure!=stay.ExpectedCheckOutDate || accepted.Currency!=stay.SelectedCurrency ||
                accepted.Status!=ReservationLifecycle.Booked || accepted.Validity!=1 ||
                !rooms.Select(x=>x.RoomId).Order().SequenceEqual(accepted.Nights.Select(x=>x.RoomId).Distinct().Order()))
                return "Reconcile the accepted stay before release.";
            if(review!=null) await review();
            stay.validity=2;
            foreach(var room in rooms) room.Status=2;
            await new StayBook(db).SaveRecord(stay,"NoShow",accepted.Nights);
            await tx.CommitAsync();
            return null;
        }
        catch(JsonException) { return "Reconcile unreadable booking history."; }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex))
        { return "Booking changed. Review again."; }
    }
}
