using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class HoldsModel(RazorPagesMovieContext db):PageModel
{
    public List<HoldCard> Cards {get;private set;}=[];
    public int Minutes {get;private set;}
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync(bool countOnly=false)
    {
        var desk=new HoldDesk(db);
        if(!desk.Enabled) return Forbid();
        if(countOnly) return new JsonResult(new {count=(await desk.Cards()).Count});
        Cards=await desk.Cards(true);
        Minutes=await desk.Minutes();
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(Guid id,string? reason,int? minutes,bool confirmed)
    {
        var desk=new HoldDesk(db);
        if(!desk.Enabled) return Forbid();
        try
        {
            if(minutes.HasValue){
                await desk.Configure(minutes.Value);
                Notice="Duration saved for new temporary holds.";
            }else{
                if(!confirmed) return BadRequest();
                await desk.Release(id,reason);
                Notice="Hold released.";
            }
        }
        catch(UnauthorizedAccessException){return Forbid();}
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){
            Notice="The booking changed. Review active holds before trying again.";
        }
        return RedirectToPage();
    }
}