using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class PropertySettingsModel(RazorPagesMovieContext database) : PageModel
{
    private static readonly string[] Keys = ["HOTELNAME", "PHONE", "EMAIL", "ADDRESS1", "ADDRESS2"];
    public List<SysPara> Settings { get; private set; } = [];

    public List<Room> Rooms { get; private set; } = [];
    public List<Season> Seasons { get; private set; } = [];
    [TempData] public string? Notice { get; set; }

    public async Task<IActionResult> OnPostSeasonAsync(int roomId, DateTime start, DateTime end,
        decimal usd, decimal lkr, decimal tax)
    {
        if (!database.CanManageProperty) return Forbid();
        if (!ModelState.IsValid || start.Date < Services.ReservationBookingGuard.HotelToday() ||
            end.Date <= start.Date || usd is <= 0 or > 999999999 || lkr is <= 0 or > 999999999 ||
            tax is < 0 or > 100 || decimal.Round(usd, 2) != usd || decimal.Round(lkr, 2) != lkr ||
            decimal.Round(tax, 3) != tax)
        {
            Notice = "Check future dates, positive room prices and included tax (0–100%).";
            return RedirectToPage();
        }
        try
        {
            await using var tx = await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (!await database.Room.AnyAsync(r => r.Id == roomId)) return NotFound();
            if (await database.Seasons.AnyAsync(s => s.RoomId == roomId && !s.Retired && s.Start < end.Date && s.End > start.Date))
            {
                Notice = "These dates overlap another rate for this room.";
                return RedirectToPage();
            }
            database.Seasons.Add(new Season { RoomId = roomId, Start = start.Date, End = end.Date,
                USD = usd, LKR = lkr, IncludedTaxPercent = tax });
            await database.SaveChangesAsync();
            await tx.CommitAsync();
            Notice = "Seasonal rate saved. Existing quoted nights keep their prices.";
        }
        catch (Exception ex) when (Services.ReservationBookingGuard.IsConcurrencyConflict(ex))
        {
            Notice = "Rates changed. Review the calendar before retrying.";
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRetireAsync(int id)
    {
        if (!database.CanManageProperty) return Forbid();
        var rate = await database.Seasons.SingleOrDefaultAsync(r => r.Id == id && !r.Retired);
        if (rate == null) return NotFound();
        rate.Retired = true;
        await database.SaveChangesAsync();
        return RedirectToPage();
    }

    public Dictionary<string,string> Types { get; private set; } = [];

    public async Task<IActionResult> OnPostRoomTypeAsync(string? code, string? typeName, bool remove = false)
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
                Notice = "Room type saved.";
            }
            await database.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) when (Services.ReservationBookingGuard.IsConcurrencyConflict(ex))
        {
            Notice = "Room types changed. Review the list and try again.";
        }
        return RedirectToPage(null, null, null, "room-types");
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!database.CanManageProperty) return Forbid();
        Types = await RoomTypeNames.Load(database);
        Rooms = await database.Room.AsNoTracking().OrderBy(r => r.RoomNo).ToListAsync();
        Seasons = await database.Seasons.AsNoTracking().Where(s => !s.Retired).OrderBy(s => s.Start).ToListAsync();
        Settings = await database.SysPara.AsNoTracking().Where(row => Keys.Contains(row.Key))
            .OrderBy(row => row.Key).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, string value)
    {
        if (!database.CanManageProperty) return Forbid();
        var setting = await database.SysPara.SingleOrDefaultAsync(row => row.Id == id && Keys.Contains(row.Key));
        if (setting == null) return NotFound();
        if (string.IsNullOrWhiteSpace(value) || value.Length > 200 || value.Any(char.IsControl))
            return BadRequest("Enter a value of up to 200 characters.");
        setting.Value = value.Trim();
        await database.SaveChangesAsync();
        return RedirectToPage();
    }
}
