using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class TypeRatesModel(RazorPagesMovieContext db) : PageModel
{
    public Dictionary<string,string> Names { get; set; } = [];
    public Dictionary<string, TypeRate> Current { get; set; } = [];
    public List<RatePlan> Plans { get; set; } = [];
    public List<TypeRate> History { get; set; } = [];
    public List<Night> Preview { get; set; } = [];
    public List<Room> Legacy { get; set; } = [];
    public List<Season> Seasons { get; set; } = [];
    [TempData] public string? Notice { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        Names = await RoomTypeNames.Load(db);
        Current = await new TypePricing(db).Current();
        History = await db.TypeRates.AsNoTracking().OrderByDescending(x => x.PublishedUtc).ToListAsync();
        Plans = await new PlanPricing(db).Latest().Where(p => !p.Closed).ToListAsync();
        Legacy = await db.Room.AsNoTracking().ToListAsync();
        Seasons = await db.Seasons.AsNoTracking().Where(s => !s.Retired).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostPreviewAsync(string key, string? plan, DateTime start,
        DateTime end, int guests, string? ages, string currency)
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        try
        {
            Preview = await new TypePricing(db).QuoteType(key,start,end,currency,plan,guests,ages);
        }
        catch (PricingUnavailable ex) { ModelState.AddModelError("",ex.Message); }
        return await OnGetAsync();
    }

    public async Task<IActionResult> OnPostAsync(string key, int version, RateCalendar calendar,
        DayOfWeek[] days, DateTime? start, DateTime? end, decimal? usd, decimal? lkr, decimal? tax,
        string[]? also, string? remove)
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        if (!ModelState.IsValid) return BadRequest("Check the submitted amounts, days and dates.");
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var names = await RoomTypeNames.Load(db);
        var rates = await new TypePricing(db).Current();
        var keys = new Dictionary<string,int> { [key] = version };
        foreach (var entry in also ?? [])
        {
            var parts = entry.Split(':',2);
            if (parts.Length != 2 || !int.TryParse(parts[0],out var basis) || !keys.TryAdd(parts[1],basis))
                return BadRequest();
        }
        var selected = keys.Keys.ToArray();
        if (keys.Count > 100 || keys.Keys.Any(k => !names.ContainsKey(k)) ||
            await db.AccommodationTypes.AnyAsync(t => selected.Contains(t.LegacyKey) && t.Retired))
            return BadRequest("Choose active accommodation types in this property.");
        if (string.IsNullOrWhiteSpace(calendar.Decision) || calendar.Decision.Length > 240)
            return BadRequest("Record the reason for this price decision.");
        foreach (var (code, expected) in keys)
        {
            var previous = rates.GetValueOrDefault(code);
            if ((previous?.Version ?? 0) != expected) return StatusCode(409,"Price changed. Reload the calendar.");
            calendar.WeekendDays = days ?? [];
            calendar.Occasions = previous == null ? [] : RateCalendar.Read(previous).Occasions;
            calendar.Windows = previous == null ? [] : RateCalendar.Read(previous).Windows;
            if (remove != null)
            {
                if (keys.Count != 1 || calendar.Windows.RemoveAll(w => w.Start.ToString("yyyyMMdd") + "-" + w.End.ToString("yyyyMMdd") == remove) != 1)
                    return BadRequest();
            }
            else if (start != null || end != null || usd != null || lkr != null || tax != null)
            {
                if (start == null || end == null || usd == null || lkr == null)
                    return BadRequest("Enter both dates and currencies for an override.");
                calendar.Windows.RemoveAll(w => w.Start == start && w.End == end);
                calendar.Windows.Add(new(start.Value,end.Value,new() { USD = usd.Value, LKR = lkr.Value },tax ?? calendar.Tax));
            }
            if (!calendar.Valid()) return BadRequest("Check prices and dates. Seasons cannot overlap. One-night overrides may overlap seasons.");
            db.TypeRates.Add(RateCalendar.Publish(code,expected+1,calendar,db.Actor));
        }
        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex) ||
            ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return StatusCode(409,"Calendar changed. Reload before publishing.");
        }
        Notice = $"Published pricing for {keys.Count} type(s). Existing stays retain their terms.";
        return RedirectToPage();
    }
}