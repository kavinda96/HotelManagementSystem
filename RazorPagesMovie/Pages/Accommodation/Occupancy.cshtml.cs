using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Services;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Pages.Accommodation;

public record OccupancyEditor(OccupancyRules Rules, string Prefix);

[Microsoft.AspNetCore.Authorization.Authorize]
public class OccupancyModel(RazorPagesMovieContext db):PageModel
{
    public Dictionary<Guid,string> Types {get;}=new();
    [BindProperty(SupportsGet=true)] public Guid TypeId {get;set;}
    [BindProperty] public OccupancyRules Rules {get;set;}=new();

    [BindProperty(SupportsGet=true)] public bool Pricing {get;set;}

    public static OccupancyRules MergeSection(OccupancyRules submitted, OccupancyRules? current, bool pricing)
    {
        if (!pricing)
            return submitted with { Extra=current?.Extra ?? new(), Cot=current?.Cot ?? new() };
        if (current == null) throw new PricingUnavailable("Publish occupancy rules first.");
        return current with { Version=submitted.Version, Extra=submitted.Extra, Cot=submitted.Cot };
    }

    private async Task Load()
    {
        foreach(var type in await db.AccommodationTypes.Where(t=>!t.Retired).OrderBy(t=>t.Code).ToListAsync())
            Types.Add(type.Id,$"{type.Code} · {type.Adults} adults · {type.Children} children");
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if(!db.CanManageProperty) return Forbid();
        await Load();
        if(Types.Count==0) return Page();
        if(!Types.ContainsKey(TypeId)) return RedirectToPage(new {Pricing,TypeId=Types.First().Key});
        Rules=(await new DeskPolicy(db).Read()).GetValueOrDefault(TypeId)??
            OccupancyRules.Default(await db.AccommodationTypes.SingleAsync(t=>t.Id==TypeId));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if(!db.CanManageProperty) return Forbid();
        if(ModelState.IsValid)
        {
            try
            {
                var service = new DeskPolicy(db);
                var current = (await service.Read()).GetValueOrDefault(TypeId);
                if (Pricing && (current == null || new[] {"Extra.USD","Extra.LKR","Cot.USD","Cot.LKR"}
                    .Any(field => string.IsNullOrWhiteSpace(Request.Form["Rules." + field]))))
                    throw new PricingUnavailable("Publish occupancy rules first and enter all four prices.");
                // Publish checks the submitted version again inside its serializable transaction.
                await service.Publish(TypeId,MergeSection(Rules,current,Pricing));
                if (!Pricing && Request.Form["fromCatalogue"] == "true")
                {
                    TempData["Published"]="New policy published. Review outstanding quotes.";
                    return RedirectToPage("/Catalogue", null, new { Search=Request.Form["search"].ToString() }, $"limits-{TypeId}");
                }
                TempData["Published"]=Pricing ? "Equipment prices published. Review outstanding quotes."
                    : "New policy published. Review outstanding quotes.";
                return RedirectToPage(new {Pricing,TypeId});
            }
            catch(PricingUnavailable e) {ModelState.AddModelError("",e.Message);}
            catch(Exception e) when(ReservationBookingGuard.IsConcurrencyConflict(e)) {ModelState.AddModelError("","Reload the current version.");}
        }
        await Load();
        return Page();
    }
}