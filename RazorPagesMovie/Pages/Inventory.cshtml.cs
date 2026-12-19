using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class InventoryModel(RazorPagesMovieContext db) : PageModel
{
    public List<InventoryProduct> Offers { get; private set; } = [];
    public List<InventoryBlock> Blocks { get; private set; } = [];
    public Dictionary<Guid,string> BedLabels { get; private set; } = [];
    public Dictionary<Guid,string> Beds { get; private set; } = [];
    public Dictionary<Guid,string> Units { get; private set; } = [];
    public Dictionary<int,string?> Rooms { get; private set; } = [];
    public List<ProductUnit> Members { get; private set; } = [];
    [TempData] public string? Notice { get; set; }

    public async Task OnGetAsync()
    {
        Rooms = await db.Room.OrderBy(r => r.RoomNo).ToDictionaryAsync(r => r.Id, r => r.RoomNo);
        Units = await db.AccommodationUnits.Where(u => !u.Retired).OrderBy(u => u.Number)
            .ToDictionaryAsync(u => u.Id, u => u.Number);
        Offers = await db.InventoryProducts.Where(p => !p.Retired).OrderBy(p => p.Name).ToListAsync();
        Members = await db.ProductUnits.ToListAsync();
        BedLabels = (await db.PhysicalBeds.OrderBy(b => b.Position).ToListAsync())
            .Where(b => Units.ContainsKey(b.UnitId))
            .ToDictionary(b => b.Id, b => $"{Units[b.UnitId]} · Bed {b.Position}");
        var published = Offers.Select(o => o.BedId).ToHashSet();
        Beds = BedLabels.Where(b => !published.Contains(b.Key)).ToDictionary();
        Blocks = await db.InventoryBlocks.Where(b => b.ReleasedUtc == null).OrderBy(b => b.Start).ToListAsync();
    }

    public async Task<IActionResult> OnPostAsync(string operation, string? name, Guid[]? units,
        Guid? bed, int roomId, DateTime start, DateTime end, Guid id)
    {
        if (operation == "block" && start < end && db.CanManageProperty && db.RequiresPropertyScope)
        {
            var affected = await ReservationBookingGuard.OverlappingRooms(db,start,end)
                .Where(r => r.RoomId == roomId).Select(r => r.ResevationId).Distinct().Take(25).ToListAsync();
            if (affected.Count > 0)
            {
                Notice = "Room already booked. Affected reservations: " + string.Join(", ",affected) + ". Reassign before blocking.";
                return RedirectToPage(new { maintenance = "true" });
            }
        }
        Notice = ModelState.IsValid ? await new LinkedInventory(db).Manage(operation, name, units, bed,
            roomId, start, end, id) : "Check the submitted values.";
        return operation is "block" or "release" ? RedirectToPage(new { maintenance = "true" }) : RedirectToPage();
    }
}
