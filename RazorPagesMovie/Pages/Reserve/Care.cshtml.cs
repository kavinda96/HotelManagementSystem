using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public sealed class CareModel(RazorPagesMovieContext db):PageModel
{
    public record Item(int Id,string? Number,string State,long Version,bool Occupied,Guid? Bed=null);
    public List<Item> Rooms {get;}=[];
    public bool Manager=>db.Rights?.Has("inspect")??db.CanManageProperty;
    public bool Restricted=>db.Rights?.Profile.Rooms!=null;
    public bool Reservations=>db.CanVisit("/Reserve/Index");
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync()
    {
        if(!db.RequiresPropertyScope || !db.CanVisit("/Reserve/Care")) return Forbid();
        var history=await new Housekeeping(db).Current(true);
        var care=history.ToLookup(c=>c.RoomId);
        var beds=await (from b in db.PhysicalBeds join u in db.AccommodationUnits on b.UnitId equals u.Id
            where !u.Retired orderby b.Position select new {u.RoomId,b.Id,b.Position}).ToListAsync();
        var occupants=await (from a in ReservationBookingGuard.OccupiedRooms(db)
            join claim in db.LinkedClaims on (int?)a.ResevationId equals claim.ReservationId
            join product in db.InventoryProducts on claim.ProductId equals product.Id
            where product.BedId!=null select new {a.RoomId,product.BedId}).ToListAsync();
        var used=await ReservationBookingGuard.OccupiedRooms(db).Select(x=>x.RoomId).ToListAsync();
        foreach(var room in await db.Room.Where(r=>r.IsAvailable==1).OrderBy(r=>r.RoomNo).ToListAsync())
        {
            if(db.Rights?.Profile.Rooms is { } assigned && !assigned.Contains(room.Id))continue;
            var row=Housekeeping.RoomStatus(care[room.Id],room.Id);
            Rooms.Add(new(room.Id,room.RoomNo,row.State,row.Version,used.Contains(room.Id)));
            var occupied=occupants.Where(x=>x.RoomId==room.Id).ToList();
            foreach(var bed in beds.Where(x=>x.RoomId==room.Id))
            {
                var entry=care[room.Id].Where(x=>x.BedId==null || x.BedId==bed.Id).MaxBy(x=>x.Version);
                Rooms.Add(new(room.Id,$"{room.RoomNo} · Bed {bed.Position}",entry?.State??"Unverified",
                    entry?.Version??0,used.Count(x=>x==room.Id)>occupied.Count || occupied.Any(x=>x.BedId==bed.Id),bed.Id));
            }
        }
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(int room,long version,string next,Guid? bed=null)
    {
        if(!db.RequiresPropertyScope || !db.CanVisit("/Reserve/Care")) return Forbid();
        if(db.Rights?.Profile.Rooms is {} allowed && !allowed.Contains(room))return Forbid();
        try
        {
            if(!ModelState.IsValid || !await new Housekeeping(db).Change(room,version,next,bed))
                Notice="Room occupied, changed or action unavailable. Review the queue.";
        }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex))
        { Notice="Room changed. Review again."; }
        return RedirectToPage();
    }
}