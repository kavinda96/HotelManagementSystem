using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public sealed record SplitSelection(int First,int Second,DateTime Move,string Description);

public static class SplitStay
{
    public static Task<bool> Exists(RazorPagesMovieContext db,int id) =>
        db.Revisions.AnyAsync(r=>r.ReservationId==id && r.Action=="SplitCreate");

    public static bool Valid(IEnumerable<Night> nights,DateTime start,DateTime end)
    {
        var list=nights.OrderBy(n=>n.Date).ToArray();
        return list.Length>1 && list.Length==(end-start).Days &&
            list.Select((n,i)=>n.Date==start.AddDays(i) && n.Split && n.Allocation==null).All(x=>x) &&
            list.Zip(list.Skip(1)).Count(p=>p.First.RoomId!=p.Second.RoomId)==1;
    }

    public static bool Matches(List<Night> nights,List<RoomReservationcs> rooms,DateTime start,DateTime end) =>
        Valid(nights,start,end) && rooms.Count==2 && rooms.Select(r=>r.RoomId).Distinct().Count()==2 &&
        rooms.All(r=>r.CheckInDate<r.CheckOutDate && nights.Count(n=>n.RoomId==r.RoomId)==(r.CheckOutDate-r.CheckInDate).Days &&
            nights.Where(n=>n.RoomId==r.RoomId).All(n=>n.Date>=r.CheckInDate && n.Date<r.CheckOutDate));

    public static async Task<SplitSelection> Review(RazorPagesMovieContext db,List<int> ids,DateTime start,
        DateTime move,DateTime end,int adults)
    {
        if(!SmartAllocation.Enabled(db) || ids.Count!=2 || ids[0]==ids[1] || start<ReservationBookingGuard.HotelToday(db)
            || move<=start || move>=end || adults is <1 or >20 || (end-start).Days>366)
            throw new PricingUnavailable("Check the split dates, rooms and property settings.");
        var units=await (from u in db.AccommodationUnits join t in db.AccommodationTypes on u.TypeId equals t.Id
            join r in db.Room on u.RoomId equals r.Id where ids.Contains(u.RoomId) && !u.Retired && !t.Retired &&
            t.LegacyKey==r.RoomType select new {u.RoomId,u.Number,u.TypeId,t.Code,Layout=u.Layout??t.Layout}).ToDictionaryAsync(x=>x.RoomId);
        if(units.Count!=2 || db.Rights?.Profile.Rooms is {} allowed && ids.Except(allowed).Any() ||
           db.Staff!.State.SmartRooms!="mixed" && units[ids[0]].TypeId!=units[ids[1]].TypeId)
            throw new PricingUnavailable("Review the room categories and property permissions.");
        var parts=new List<string>();
        for(int i=0;i<2;i++){
            var a=i==0?start:move;
            var b=i==0?move:end;
            if(await ReservationBookingGuard.HasConflictAsync(db,[ids[i]],a,b))
                throw new PricingUnavailable("One segment is no longer available. Search again.");
            await new DeskPolicy(db).Quick([ids[i]],adults,null,null);
            var u=units[ids[i]];
            parts.Add($"{u.Number} · {u.Code} · {u.Layout} ({a:yyyy-MM-dd} – {b:yyyy-MM-dd})");
        }
        return new(ids[0],ids[1],move,string.Join(" → ",parts));
    }

    public static async Task<List<Night>> Locked(RazorPagesMovieContext db, Reservations stay,List<RoomReservationcs> rooms)
    {
        var json=await db.Revisions.Where(x=>x.ReservationId==stay.Id).OrderByDescending(x=>x.Id).Select(x=>x.Snapshot).FirstAsync();
        var snapshot=JsonSerializer.Deserialize<StaySnapshot>(json)!;
        if(snapshot.Currency!=stay.SelectedCurrency || snapshot.Guests!=stay.GuestCount || !Matches(snapshot.Nights,rooms,stay.CheckInDate,stay.ExpectedCheckOutDate))
            throw new PricingUnavailable("Split room dates changed. Review the stay.");
        return snapshot.Nights;
    }

    public sealed record Due(int Stay,string? Source,string? Destination,DateTime Move);

    public static async Task<List<Due>> Pending(RazorPagesMovieContext db)
    {
        if(!db.RequiresPropertyScope || !db.CanVisit("/Reserve/Care")) return [];
        var today=ReservationBookingGuard.HotelToday(db);
        var rooms=db.Rights?.Profile.Rooms;
        var query=from stay in db.Reservations
                  join a in db.RoomReservationcs on stay.Id equals a.ResevationId
                  join b in db.RoomReservationcs on stay.Id equals b.ResevationId
                  join first in db.Room on a.RoomId equals first.Id
                  join second in db.Room on b.RoomId equals second.Id
                  where stay.status==ReservationLifecycle.CheckedIn && stay.validity==1 &&
                      a.Status==1 && b.Status==1 && a.CheckOutDate==b.CheckInDate && b.CheckInDate<=today &&
                      db.Revisions.Any(v=>v.ReservationId==stay.Id && v.Action=="SplitCreate") &&
                      !db.Revisions.Any(v=>v.ReservationId==stay.Id && v.Action=="SplitTransfer")
                  select new {stay.Id,Source=first.RoomNo,Destination=second.RoomNo,b.CheckInDate,A=a.RoomId,B=b.RoomId};
        if(rooms!=null) query=query.Where(x=>rooms.Contains(x.A)&&rooms.Contains(x.B));
        return await query.OrderBy(x=>x.CheckInDate).Select(x=>new Due(x.Id,x.Source,x.Destination,x.CheckInDate)).ToListAsync();
    }

    public static async Task<string?> Transfer(RazorPagesMovieContext db,int id,long revision)
    {
        if(!db.RequiresPropertyScope || !db.CanVisit("/Billing/Index") || db.Rights?.Has("move")!=true)
            return "Room move permission required.";
        const string changed="Review the current booking and scheduled move.";
        try {
            await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var stay=await db.Reservations.SingleOrDefaultAsync(r=>r.Id==id && r.validity==1 && r.status==ReservationLifecycle.CheckedIn);
            var revisions=db.Revisions.Where(v=>v.ReservationId==id);
            if(stay==null || !await Exists(db,id) || await revisions.AnyAsync(v=>v.Action=="SplitTransfer") ||
               await revisions.MaxAsync(v=>v.Id)!=revision) return changed;
            var rooms=await db.RoomReservationcs.Where(r=>r.ResevationId==id && r.Status==1).OrderBy(r=>r.CheckInDate).ToListAsync();
            var nights=await Locked(db,stay,rooms);
            var today=ReservationBookingGuard.HotelToday(db);
            var next=rooms[1];
            if(today<next.CheckInDate || today>=next.CheckOutDate ||
                db.Rights.Profile.Rooms is {} allowed && rooms.Any(r=>!allowed.Contains(r.RoomId))) return changed;
            if(await ReservationBookingGuard.HasConflictAsync(db,[next.RoomId],today,next.CheckOutDate,id) ||
                await ReservationBookingGuard.OccupiedRooms(db).AnyAsync(r=>r.RoomId==next.RoomId))
                return "Destination room is occupied or unavailable.";
            var care=new Housekeeping(db);
            if(!await care.Ready([next.RoomId])) return "Housekeeping inspection required before moving.";
            await care.Departure(rooms[0].RoomId,id);
            await new StayBook(db).SaveRecord(stay,"SplitTransfer",nights);
            ActivityCommit.Add(db,"Scheduled room change",$"Reservation #{id}");
            await tx.CommitAsync();
            return null;
        }
        catch(PricingUnavailable e){return e.Message;}
        catch(Exception e) when(ReservationBookingGuard.IsConcurrencyConflict(e)){return changed;}
    }
}
