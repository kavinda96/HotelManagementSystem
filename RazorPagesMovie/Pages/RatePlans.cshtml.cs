using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RazorPagesMovie.Pages;

[Authorize]
public sealed class RatePlansModel(RazorPagesMovieContext db) : PageModel
{
    public Dictionary<Guid,OccupancyRules> Policies { get; private set; } = [];
    public List<AccommodationType> Types { get; set; } = [];
    public List<RatePlan> History { get; set; } = [];
    private async Task Load()
    {
        Policies = await new DeskPolicy(db).Read();
        Types = await db.AccommodationTypes.Where(t => !t.Retired).OrderBy(t => t.Code).ToListAsync();
        History = await db.RatePlans.OrderByDescending(p => p.PublishedUtc).ToListAsync();
    }
    public List<RatePlan> Plans { get; set; } = [];
    [BindProperty, Required, RegularExpression("[A-Za-z0-9_-]{1,24}")] public string Code { get; set; } = "";
    [BindProperty] public PlanTerms Terms { get; set; } = new();
    [BindProperty] public int Version { get; set; }
    [BindProperty] public bool Closed { get; set; }
    [TempData] public string? Notice { get; set; }

    public async Task<IActionResult> OnGetAsync(Guid? revise)
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        await Load();
        Plans = await new PlanPricing(db).Latest().OrderBy(p => p.Code).ToListAsync();
        if (revise.HasValue)
        {
            var p = Plans.SingleOrDefault(p => p.Id == revise);
            if (p == null) return NotFound();
            (Code, Version, Terms, Closed) = (p.Code, p.Version, p.Terms, p.Closed);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        await Load();
        Plans = await new PlanPricing(db).Latest().OrderBy(p => p.Code).ToListAsync();
        if (!ModelState.IsValid) return Page();
        Code = Code.ToUpperInvariant();
        var prior = Plans.SingleOrDefault(p => p.Code == Code);
        Terms.ChildThrough = prior?.Terms.ChildThrough ?? new PlanTerms().ChildThrough;
        if ((prior?.Version ?? 0) != Version)
            ModelState.AddModelError("", "Plan already exists or changed. Open the latest version to revise it.");
        if ((!Closed && Terms.Types.Length == 0) || Terms.Types.Distinct().Count() != Terms.Types.Length ||
            Terms.Types.Any(id => !Types.Any(t => t.Id == id)))
            ModelState.AddModelError("", "Select one or more active accommodation types from this property.");
        if (!Terms.Valid())
            ModelState.AddModelError("", "Check age and stay limits, prices (two decimals) and the date window for seasonal amounts or closures.");
        if (!ModelState.IsValid) return Page();
        db.RatePlans.Add(new RatePlan { Code = Code, Version = Version + 1, Closed = Closed,
            Rules = JsonSerializer.Serialize(Terms), Actor = db.Actor });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException ex) when (ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            ModelState.AddModelError("", "Another manager published this version. Reload before revising.");
            return Page();
        }
        Notice = $"Saved {Code} version {Version+1}. Existing stays keep their original terms.";
        return RedirectToPage();
    }
}
