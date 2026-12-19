using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class TentativeModel(RazorPagesMovieContext db):PageModel
{
    public List<TentativeSummary> Items { get; private set; }=[];
    public List<TentativeChange> Changes { get; private set; }=[];
    public int Limit { get; private set; }
    [TempData] public string? Notice { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!db.RequiresPropertyScope) return Forbid();
        var service=new TentativeStays(db);
        Limit=await service.Limit();
        var mine=service.Mine();
        Items=await mine.Where(x=>x.State=="Held").OrderBy(x=>x.DeadlineUtc).ToListAsync();
        Items.AddRange(await mine.Where(x=>x.State!="Held").OrderByDescending(x=>x.RecordedUtc).Take(30).ToListAsync());
        var ids=Items.Select(x=>x.QuoteId).ToArray();
        if(ids.Length>0) Changes=await service.History().Where(x=>ids.Contains(x.QuoteId)).OrderBy(x=>x.RecordedUtc).ToListAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string action,Guid id,int hours,DateTime deadline,
        string? name,string? document,string? address,string? country,string? mobile,string? email)
    {
        if(!db.RequiresPropertyScope) return Forbid();
        try
        {
            var service=new TentativeStays(db);
            if(action=="limit")
            {
                await service.Configure(hours);
                Notice="Maximum updated for new holds and extensions.";
            }
            else
            {
                if(action is not ("extend" or "release" or "confirm") ||
                    !await service.Mine().AnyAsync(x=>x.QuoteId==id)) return NotFound();
                var guest=action=="confirm"?new Contact(name??"",document??"",address??"",country??"",mobile??"",email):null;
                var result=await new DeskBooking(db).Execute(id,action,guest,extendTo:deadline);
                Notice=action=="confirm"?$"Confirmed reservation #{result.ReservationId}":action=="extend"?"Deadline extended.":"Rooms released.";
            }
        }
        catch(UnauthorizedAccessException){return Forbid();}
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex) ||
            ex is Microsoft.Data.SqlClient.SqlException {Number:2601 or 2627 or 51000})
        {Notice="Inventory changed. Check the current status before trying again.";}
        return RedirectToPage();
    }
}
