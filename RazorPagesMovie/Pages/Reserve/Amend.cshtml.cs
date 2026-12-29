using Microsoft.EntityFrameworkCore;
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
    [BindProperty] public string Payer {get;set;}="Guest";
    [BindProperty] public string? Reason {get;set;}
    [BindProperty] public bool Reviewed {get;set;}
    [BindProperty] public string? Direction {get;set;}
    [BindProperty] public string? PriceMode {get;set;}
    [BindProperty] public decimal? AgreedTotal {get;set;}
    public string? Currency {get;private set;}
    public int AddedDays {get;private set;}
    public bool ChoosePrice=>Channel?.Partner==true && AddedDays>0 && Payer is "Partner" or "Guest";
    public DepartureSource? Channel {get;private set;}
    public bool AllowFree=>new SourcePricing(db).Allowed("price.free");
    public StayAmendment.Preview? Quote {get;set;}
    public async Task<IActionResult> OnGetAsync(){
        if(!db.RequiresPropertyScope || !db.CanManageProperty || !db.CanVisit("/Reserve/Amend"))return Forbid();
        Channel=(await DepartureSource.Load(db,[Id])).GetValueOrDefault(Id);
        return Channel==null?NotFound():Page();
    }
    public async Task<IActionResult> OnPostAsync(string? stamp,bool editPrice=false)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        Channel=(await DepartureSource.Load(db,[Id])).GetValueOrDefault(Id);
        if(Channel==null)return NotFound();
        if(Channel.Partner && Departure is DateTime date){
            var stay=await db.Reservations.Where(r=>r.Id==Id).Select(r=>new {r.SelectedCurrency,r.ExpectedCheckOutDate}).SingleAsync();
            Currency=stay.SelectedCurrency;
            AddedDays=(date-stay.ExpectedCheckOutDate).Days;
            if(ChoosePrice && stamp==null && editPrice) return Page();
            if(ChoosePrice && stamp==null && PriceMode==null){
                PriceMode=Payer=="Partner"?"Agreed":"Published";
                return Page();
            }
        }
        if(stamp!=null && !Reviewed) ModelState.AddModelError("", "Review and approve the charges first.");
        if(!ModelState.IsValid || Departure==null) return Page();
        try
        {
            Quote=await new StayAmendment(db).Review(Id,Revision,Departure.Value,stamp,Payer,Reason,Reviewed,Direction,PriceMode,AgreedTotal);
            if(stamp!=null) return RedirectToPage("Index");
        }
        catch(PricingUnavailable ex){ ModelState.AddModelError("",ex.Message); }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){ModelState.AddModelError("","Booking changed. Review again.");}
        return Page();
    }
}