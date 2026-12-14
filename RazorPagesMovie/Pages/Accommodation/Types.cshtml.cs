using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages.Accommodation;

[Authorize]
public sealed class TypesModel(RazorPagesMovieContext database) : PageModel
{
    public List<Room> Rooms { get; private set; } = [];
    [TempData] public string? Notice { get; set; }
    public Dictionary<string,string> Descriptions { get; private set; } = [];
    public Dictionary<string,string> Types { get; private set; } = [];

    public async Task<IActionResult> OnPostRoomTypeAsync(string? code, string? typeName, string? description, bool remove = false)
    {
        if (!database.CanManageProperty) return Forbid();
        try
        {
            await using var tx = await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var types = await RoomTypeNames.Load(database);
            if (code != null && !types.ContainsKey(code)) return NotFound();
            var key = RoomTypeNames.Prefix + (code ?? Guid.NewGuid().ToString("N"));
            var row = await database.SysPara.SingleOrDefaultAsync(s => s.Key == key);
            typeName = typeName?.Trim();
            if (remove)
            {
                if (code == null) return BadRequest();
                if (database.RequiresPropertyScope && await database.AccommodationTypes.AnyAsync(t => t.LegacyKey == code))
                    Notice = "Mapped types retain their history. Use Accommodation to retire them.";
                else if (await database.TypeRates.AnyAsync(r => r.Code == code))
                    Notice = "Priced types retain their identity. Retire through Accommodation.";
                else if (await database.Room.AnyAsync(r => r.RoomType == code))
                    Notice = "Reassign all rooms before removing this type.";
                else if (row != null)
                {
                    database.SysPara.Remove(row);
                    Notice = "Unused room type removed.";
                }
            }
            else if (string.IsNullOrWhiteSpace(typeName) || typeName.Length > 80 || typeName.Any(char.IsControl))
                Notice = "Enter a room type name of up to 80 characters.";
            else if (types.Any(t => t.Key != code && string.Equals(t.Value.Trim(), typeName, StringComparison.OrdinalIgnoreCase)))
                Notice = "That room type already exists at this property.";
            else
            {
                if (row == null)
                    database.SysPara.Add(new SysPara { Key = key, Value = typeName });
                else row.Value = typeName;
                if (description?.Length > 200) return BadRequest();
                var label = "DESCRIPTION:" + key[RoomTypeNames.Prefix.Length..];
                var detail = await database.SysPara.SingleOrDefaultAsync(x => x.Key == label);
                if (detail != null) detail.Value = description?.Trim() ?? "";
                else if (!string.IsNullOrWhiteSpace(description)) database.SysPara.Add(new SysPara { Key = label, Value = description.Trim() });
                Notice = "Room type saved.";
            }
            await database.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) when (RazorPagesMovie.Services.ReservationBookingGuard.IsConcurrencyConflict(ex))
        {
            Notice = "Room types changed. Review the list and try again.";
        }
        return RedirectToPage(null, null, null, "room-types");
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!database.CanManageProperty) return Forbid();
        Types = await RoomTypeNames.Load(database);
        Descriptions = await database.SysPara.Where(x => x.Key.StartsWith("DESCRIPTION:")).ToDictionaryAsync(x => x.Key,x => x.Value);
        Rooms = await database.Room.AsNoTracking().OrderBy(r => r.RoomNo).ToListAsync();
        return Page();
    }
}
