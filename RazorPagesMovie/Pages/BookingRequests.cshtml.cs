using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using System.Text.Json;
using Keeper.Direct;
using System.Data;

namespace RazorPagesMovie.Pages;

public sealed class BookingRequestsModel(RazorPagesMovieContext db,DirectDesk desk):PageModel
{
    [BindProperty] public DirectPolicy Policy {get;set;}=new();
    public List<DirectRecord> All {get;private set;}=[];
    public List<DirectRecord> Results {get;private set;}=[];
    public List<DirectEvent> History {get;private set;}=[];
    public DirectRecord? Selected {get;private set;}
    public string Availability {get;private set;}="";
    [TempData] public string? Notice {get;set;}
    public bool Can(string action)=>db.Rights?.Has("direct."+action)==true;
    public string[] Types {get;private set;}=[];
    public int PageNumber {get;private set;}
    public async Task<IActionResult> OnGetAsync(string? reference,string? status,string? search,DateTime? from,DateTime? to,int index=1)
    {
        if(!Can("review"))return Forbid();
        Policy=await desk.Policy();
        from??=DateTime.UtcNow.Date.AddDays(-30);
        to??=DateTime.UtcNow.Date;
        if(to<from || to>new DateTime(9998,12,31) || (to-from).Value.TotalDays>366)return BadRequest();
        var until=to.Value.Date.AddDays(1);
        var rows=await db.Database.SqlQuery<string>($"""
            SELECT Document AS [Value] FROM dbo.BookingRequests WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND GuestHash IS NOT NULL AND JSON_VALUE(Document,'$.Submitted') IS NOT NULL
            AND Created>={from} AND Created<{until} ORDER BY Created DESC,Ref
            """).ToListAsync();
        All=rows.Select(x=>JsonSerializer.Deserialize<DirectRecord>(x)!).ToList();
        Results=All.Where(r=>(string.IsNullOrWhiteSpace(status)||r.State==status) &&
            $"{r.Ref} {r.Guest?.Name} {r.Guest?.Email}".Contains(search?.Trim()??"",StringComparison.OrdinalIgnoreCase)).ToList();
        PageNumber=Math.Clamp(index,1,Math.Max(1,(Results.Count+19)/20));
        if(reference!=null)
        {
            Selected=await desk.Find(reference);
            if(Selected?.Submitted==null)return NotFound();
            History=await desk.Events(reference);
            if(Selected.Active()){
                Types=await db.AccommodationTypes.Where(t=>!t.Retired).Select(t=>t.Code).ToArrayAsync();
                try{
                    var latest=await desk.Price(Selected.Current.Stay,Policy,Selected.Hold);
                    Availability=latest.Conditions()==Selected.Current.Conditions()?"Available now · checked again at confirmation":
                        $"Terms changed · {latest.Stay.Currency} {latest.Quote.Total:N2}. Send a revised offer.";
                }catch(PricingUnavailable){Availability="Unavailable under current rules. Offer different dates or rooms, or decline.";}
            }
        }
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(string operation,string? reference,int version,string? reason,
        DateOnly? arrival,DateOnly? departure,string[] types,decimal? amount,string? method,string? evidence,
        DateTime? day,decimal rate=0)
    {
        if(!Can("review"))return Forbid();
        try
        {
            await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            await desk.Lock();
            if(operation=="policy"){
                if(!ModelState.IsValid)throw new PricingUnavailable("Review the policy fields.");
                await desk.Configure(Policy);
                Notice="Booking policy saved.";
            }
            else
            {
                if(reference==null)return BadRequest();
                Selection? proposed=null;
                if(operation=="revise"){
                    var r=await desk.Find(reference);
                    if(r==null || arrival==null || departure==null || types.Length!=r.Current.Stay.Rooms.Length)return BadRequest();
                    proposed=r.Current.Stay with {Arrival=arrival.Value,Departure=departure.Value,
                        Rooms=r.Current.Stay.Rooms.Select((x,i)=>x with{Type=types[i]}).ToArray()};
                }
                var paid=operation=="verify"?new BookingPayment(amount??0,method??"",evidence,day,false,rate):null;
                await desk.Act(reference,version,operation,reason,proposed,paid);
                Notice="Request updated. Check the timeline for delivery status.";
            }
            await tx.CommitAsync();
        }
        catch(UnauthorizedAccessException){return Forbid();}
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(FinanceError){Notice="Payment could not be verified. Check the shift, business date, amount and rate. No booking was confirmed.";}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex) || ex is DbUpdateConcurrencyException)
        {Notice="Inventory or request changed. Review before trying again.";}
        return RedirectToPage(new {reference});
    }
}
