using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public sealed class Housekeeping(RazorPagesMovieContext db)
{
    public sealed class Entry
    {
        public int RoomId {get;set;}
        public long Version {get;set;}
        public string State {get;set;}="";
    }
    public async Task<List<Entry>> Current()
    {
        var t=db.ActiveTenantId;
        var h=db.ActiveHotelId;
        if(!db.RequiresPropertyScope || t==null || h==null || string.IsNullOrWhiteSpace(db.Actor))
            throw new UnauthorizedAccessException();
        return await db.Database.SqlQuery<Entry>($"""
            SELECT RoomId,Id AS Version,State FROM dbo.UnitCare c WHERE TenantId={t} AND HotelId={h}
            AND Id=(SELECT MAX(Id) FROM dbo.UnitCare WHERE TenantId=c.TenantId AND HotelId=c.HotelId AND RoomId=c.RoomId)
            """).ToListAsync();
    }
    async Task Record(int room,string state,int? stay)
    {
        if(db.Database.CurrentTransaction==null || db.ActiveTenantId==null || db.ActiveHotelId==null ||
            string.IsNullOrWhiteSpace(db.Actor)) throw new UnauthorizedAccessException();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.UnitCare(TenantId,HotelId,RoomId,State,ReservationId,Actor)
            VALUES({db.ActiveTenantId},{db.ActiveHotelId},{room},{state},{stay},{db.Actor})
            """);
    }
    internal async Task Departure(int room,int stay)
    {
        if(db.RequiresPropertyScope) await Record(room,"Dirty",stay);
    }
    public async Task<bool> Change(int room,long version,string next)
    {
        DeskPolicy.Scope(db);
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if(!await db.Room.AnyAsync(x=>x.Id==room && x.IsAvailable==1) ||
            await ReservationBookingGuard.OccupiedRooms(db).AnyAsync(x=>x.RoomId==room)) return false;
        var row=(await Current()).SingleOrDefault(x=>x.RoomId==room);
        if((row?.Version??0)!=version || !(next switch {
            "Clean"=>row==null || row.State=="Dirty",
            "Inspected"=>db.CanManageProperty && row?.State=="Clean",
            "Dirty"=>row?.State!="Dirty",
            _=>false
        })) return false;
        await Record(room,next,null);
        await tx.CommitAsync();
        return true;
    }
}
