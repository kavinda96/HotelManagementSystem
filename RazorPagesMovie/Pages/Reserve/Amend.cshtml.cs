using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public sealed class AmendModel(RazorPagesMovieContext db):PageModel
{
    [BindProperty(SupportsGet=true)] public int Id {get;set;}
    [BindProperty(SupportsGet=true)] public long Revision {get;set;}
    [BindProperty] public DateTime? Departure {get;set;}
    public StayAmendment.Preview? Quote {get;set;}
    public IActionResult OnGet()=>db.RequiresPropertyScope && db.CanManageProperty ? Page() : Forbid();
    public async Task<IActionResult> OnPostAsync(string? stamp)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        if(!ModelState.IsValid || Departure==null) return BadRequest();
        try
        {
            Quote=await new StayAmendment(db).Review(Id,Revision,Departure.Value,stamp);
            if(stamp!=null) return RedirectToPage("Index");
        }
        catch(PricingUnavailable ex){ ModelState.AddModelError("",ex.Message); }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){ModelState.AddModelError("","Booking changed. Review again.");}
        return Page();
    }
}