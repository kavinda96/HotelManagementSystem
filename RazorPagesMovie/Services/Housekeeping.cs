using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed class Housekeeping(RazorPagesMovieContext db)
{
    public sealed class Entry
    {
        public int RoomId {get;set;}
        public Guid? BedId {get;set;}
        public long Version {get;set;}
        public string State {get;set;}="";
    }
    public async Task<List<Entry>> Current(bool includeBeds=false)
    {
        var t=db.ActiveTenantId;
        var h=db.ActiveHotelId;
        if(!db.RequiresPropertyScope || t==null || h==null || string.IsNullOrWhiteSpace(db.Actor))
            throw new UnauthorizedAccessException();
        return await db.Database.SqlQuery<Entry>($"""
            SELECT RoomId,BedId,Id AS Version,State FROM dbo.UnitCare c WHERE TenantId={t} AND HotelId={h}
            AND (BedId IS NULL OR {includeBeds}=1)
            AND Id=(SELECT MAX(Id) FROM dbo.UnitCare b WHERE (b.BedId=c.BedId OR b.BedId IS NULL AND c.BedId IS NULL) AND TenantId=c.TenantId AND HotelId=c.HotelId AND RoomId=c.RoomId)
            """).ToListAsync();
    }
    // The room token includes every bed change. A whole-room action supersedes
    // earlier bed entries, so it must never silently overwrite a newer inspection.
    public static Entry RoomStatus(IEnumerable<Entry> current,int room)
    {
        var rows=current.Where(x=>x.RoomId==room).ToList();
        var parent=rows.SingleOrDefault(x=>x.BedId==null);
        var state=parent?.State??"Unverified";
        var later=rows.Where(x=>x.BedId!=null && x.Version>(parent?.Version??0)).ToList();
        if(later.Any(x=>x.State=="Dirty")) state="Dirty";
        else if(state=="Inspected" && later.Any(x=>x.State!="Inspected")) state="Clean";
        return new Entry { RoomId=room,State=state,Version=rows.Max(x=>(long?)x.Version)??0 };
    }

    internal async Task<bool> Ready(List<int> ids,Guid? bed=null)
    {
        var entries=await Current(true);
        if(bed==null) return ids.All(room=>RoomStatus(entries,room).State=="Inspected");
        return ids.All(room=>entries.Any(x=>x.RoomId==room && x.BedId==null && x.State=="Inspected" &&
            !entries.Any(b=>b.RoomId==room && b.BedId!=null && b.BedId==bed &&
                b.Version>x.Version && b.State!="Inspected")));
    }
    internal Task Vacate(int room)=>Record(room,"Dirty",null);
    async Task Record(int room,string state,int? stay,Guid? bed=null)
    {
        if(db.Database.CurrentTransaction==null || db.ActiveTenantId==null || db.ActiveHotelId==null ||
            string.IsNullOrWhiteSpace(db.Actor)) throw new UnauthorizedAccessException();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.UnitCare(TenantId,HotelId,RoomId,State,ReservationId,Actor,BedId)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{room},{state},{stay},{db.Actor},{bed})
            """);
        ActivityCommit.Add(db,state switch {
            "Clean"=>"Marked clean","Inspected"=>"Inspection completed","Dirty"=>"Marked dirty",_=>"Housekeeping updated"
        },$"Room ID #{room}"+(bed.HasValue?$" · Bed {bed:D}":"")+(stay.HasValue?$" · Reservation #{stay}":""));
    }
    internal async Task Departure(int room,int stay)
    {
        if(!db.RequiresPropertyScope) return;
        var product=await new LinkedInventory(db).ProductFor(stay);
        await Record(room,"Dirty",stay,product?.BedId);
    }
    public async Task<bool> Change(int room,long version,string next,Guid? bed=null)
    {
        if(db.Rights?.Profile.Rooms is { } assigned && !assigned.Contains(room))return false;
        DeskPolicy.Scope(db);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if(!await db.Room.AnyAsync(x=>x.Id==room && x.IsAvailable==1) ||
            await new LinkedInventory(db).ConflictingStays(ReservationBookingGuard.OccupiedRooms(db),bed).AnyAsync(x=>x.RoomId==room)) return false;
        if(bed!=null && !await (from b in db.PhysicalBeds join u in db.AccommodationUnits on b.UnitId equals u.Id
            where b.Id==bed && u.RoomId==room && !u.Retired select b.Id).AnyAsync()) return false;
        var current=await Current(true);
        var row=bed==null ? RoomStatus(current,room) : current.Where(x=>x.RoomId==room && (x.BedId==null || x.BedId==bed))
            .MaxBy(x=>x.Version);
        if((row?.Version??0)!=version || !(next switch {
            "Clean"=>row==null || row.State is "Dirty" or "Unverified",
            "Inspected"=>db.CanManageProperty && row?.State=="Clean",
            "Dirty"=>row?.State!="Dirty",
            _=>false
        })) return false;
        await Record(room,next,null,bed);
        await tx.CommitAsync();
        return true;
    }
}
