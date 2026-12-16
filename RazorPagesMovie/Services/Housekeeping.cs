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
    internal async Task<bool> Ready(List<int> ids,Guid? bed=null)
    {
        var entries=await Current(true);
        return ids.All(room=>entries.Any(x=>x.RoomId==room && x.BedId==null && x.State=="Inspected" &&
            !entries.Any(b=>b.RoomId==room && b.BedId!=null && (bed==null || b.BedId==bed) &&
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
    }
    internal async Task Departure(int room,int stay)
    {
        if(!db.RequiresPropertyScope) return;
        var product=await new LinkedInventory(db).ProductFor(stay);
        await Record(room,"Dirty",stay,product?.BedId);
    }
    public async Task<bool> Change(int room,long version,string next,Guid? bed=null)
    {
        DeskPolicy.Scope(db);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if(!await db.Room.AnyAsync(x=>x.Id==room && x.IsAvailable==1) ||
            await new LinkedInventory(db).ConflictingStays(ReservationBookingGuard.OccupiedRooms(db),bed).AnyAsync(x=>x.RoomId==room)) return false;
        if(bed!=null && !await (from b in db.PhysicalBeds join u in db.AccommodationUnits on b.UnitId equals u.Id
            where b.Id==bed && u.RoomId==room && !u.Retired select b.Id).AnyAsync()) return false;
        var row=(await Current(true)).Where(x=>x.RoomId==room && (x.BedId==null || x.BedId==bed))
            .MaxBy(x=>x.Version);
        if((row?.Version??0)!=version || !(next switch {
            "Clean"=>row==null || row.State=="Dirty",
            "Inspected"=>db.CanManageProperty && row?.State=="Clean",
            "Dirty"=>row?.State!="Dirty",
            _=>false
        })) return false;
        await Record(room,next,null,bed);
        await tx.CommitAsync();
        return true;
    }
}
