using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Services;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Pages.Accommodation;

[Microsoft.AspNetCore.Authorization.Authorize]
public class OccupancyModel(RazorPagesMovieContext db):PageModel
{
    public Dictionary<Guid,string> Types {get;}=new();
    [BindProperty(SupportsGet=true)] public Guid TypeId {get;set;}
    [BindProperty] public OccupancyRules Rules {get;set;}=new();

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
        if(!Types.ContainsKey(TypeId)) return RedirectToPage(new {TypeId=Types.First().Key});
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
                await new DeskPolicy(db).Publish(TypeId,Rules);
                TempData["Published"]="New policy published. Review outstanding quotes.";
                return RedirectToPage(new {TypeId});
            }
            catch(PricingUnavailable e) {ModelState.AddModelError("",e.Message);}
            catch(Exception e) when(ReservationBookingGuard.IsConcurrencyConflict(e)) {ModelState.AddModelError("","Reload the current version.");}
        }
        await Load();
        return Page();
    }
}