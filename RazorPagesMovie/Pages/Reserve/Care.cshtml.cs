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
    public record Item(int Id,string? Number,string State,long Version,bool Occupied);
    public List<Item> Rooms {get;}=[];
    public bool Manager=>db.CanManageProperty;
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync()
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Reserve/Care")) return Forbid();
        var care=(await new Housekeeping(db).Current()).ToDictionary(c=>c.RoomId);
        var used=await ReservationBookingGuard.OccupiedRooms(db).Select(x=>x.RoomId).ToListAsync();
        foreach(var room in await db.Room.Where(r=>r.IsAvailable==1).OrderBy(r=>r.RoomNo).ToListAsync())
        {
            var row=care.GetValueOrDefault(room.Id);
            Rooms.Add(new(room.Id,room.RoomNo,row?.State??"Unverified",row?.Version??0,used.Contains(room.Id)));
        }
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(int room,long version,string next)
    {
        if(!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Reserve/Care")) return Forbid();
        try
        {
            if(!ModelState.IsValid || !await new Housekeeping(db).Change(room,version,next))
                Notice="Room occupied, changed or action unavailable. Review the queue.";
        }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex))
        { Notice="Room changed. Review again."; }
        return RedirectToPage();
    }
}