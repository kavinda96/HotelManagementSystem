using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using System.Text.Json;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public sealed class AgreementsModel(RazorPagesMovieContext db):PageModel
{
    public Dictionary<int,string> Sources {get;set;}=[];
    public Dictionary<Guid,string> Plans {get;set;}=[];
    public List<Agreement> Terms {get;set;}=[];
    public record Sample(string Name,List<Night> Nights,string? Problem);
    public List<Sample> Samples {get;}=[];
    public Agreement? Selected {get;private set;}
    public Guid? Preview {get;set;}
    public DateTime? Arrival {get;set;}
    public DateTime? Departure {get;set;}
    public int Guests {get;set;}=2;
    public string? Ages {get;set;}
    public string Currency {get;set;}="USD";
    public record Evidence(int ReservationId,string Document,bool Active);
    public List<(int Stay,DeskQuote Quote,bool Active)> Bookings {get;}=[];
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync(Guid? preview, DateTime? arrival, DateTime? departure,
        int guests=2, string? ages=null, string? currency=null)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        Preview=preview;
        Arrival=arrival;
        Departure=departure;
        Guests=guests;
        Ages=ages;
        Currency=currency??"USD";
        var (t,h)=DeskPolicy.Scope(db);
        Sources=await db.ThirdPartyHandlers.ToDictionaryAsync(x=>x.Id,x=>x.CompanyName??"");
        Plans=await new PlanPricing(db).Latest().Where(x=>!x.Closed).ToDictionaryAsync(x=>x.Id,x=>x.Code);
        Terms=await new TradeTerms(db).Current().OrderBy(x=>x.Code).ToListAsync();
        if(Preview.HasValue)
        {
            Selected=Terms.SingleOrDefault(a=>a.Id==Preview);
            if(Selected==null) return NotFound();
            var today=ReservationBookingGuard.HotelToday(db);
            var plan=await new PlanPricing(db).Latest().SingleOrDefaultAsync(x=>x.Id==Selected.PlanId && !x.Closed);
            var earliest=today.AddDays(plan?.Terms.Lead ?? 0);
            Arrival??=Selected.Starts>earliest?Selected.Starts:earliest;
            var duration=plan?.Terms.Minimum ?? 1;
            Departure??=Arrival.Value<=DateTime.MaxValue.AddDays(-duration)?Arrival.Value.AddDays(duration):Arrival.Value;
            if(plan==null) ModelState.AddModelError("","Plan closed or superseded. Publish a new agreement.");
            else if(!ModelState.IsValid || Arrival<Selected.Starts || Arrival<today || Departure>Selected.Ends ||
                Departure<=Arrival || Guests is <1 or >10 || Currency is not ("USD" or "LKR"))
                ModelState.AddModelError("","Check guest count, currency and dates within the agreement.");
            else
            {
                var names=await RoomTypeNames.Load(db);
                var ids=plan.Terms.Types;
                var pricing=new TypePricing(db);
                foreach(var type in await db.AccommodationTypes.AsNoTracking().Where(x=>!x.Retired && ids.Contains(x.Id)).OrderBy(x=>x.Code).ToListAsync())
                {
                    var name=RoomTypeNames.Display(names,type.LegacyKey);
                    try
                    {
                        var nights=await pricing.QuoteType(type.LegacyKey,Arrival.Value,Departure.Value,Currency,plan.Id.ToString(),Guests,Ages);
                        Samples.Add(new(name,nights,null));
                    }
                    catch(PricingUnavailable ex){Samples.Add(new(name,[],ex.Message));}
                }
                if(Samples.Count==0) ModelState.AddModelError("","No active accommodation types are eligible.");
            }
        }
        var rows=await db.Database.SqlQuery<Evidence>($"""
            SELECT TOP(100) q.ReservationId,q.Document,CONVERT(bit,CASE WHEN r.validity=1 THEN 1 ELSE 0 END) AS Active
            FROM dbo.DeskQuotes q JOIN dbo.Reservations r ON q.TenantId=r.TenantId AND q.HotelId=r.HotelId AND q.ReservationId=r.Id
            WHERE q.TenantId={t} AND q.HotelId={h} AND q.State='Confirmed' AND JSON_QUERY(q.Document,'$.Terms') IS NOT NULL
            ORDER BY q.ReservationId DESC
            """).ToListAsync();
        foreach(var row in rows) Bookings.Add((row.ReservationId,JsonSerializer.Deserialize<DeskQuote>(row.Document)!,row.Active));
        return Page();
    }
    public async Task<IActionResult> OnPostPublishAsync(int partner,Guid plan,string code,DateTime starts,DateTime ends,decimal commission)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        try
        {
            if(!ModelState.IsValid)
            {
                Notice="Check the submitted values for "+string.Join(", ",ModelState.Where(x=>x.Value?.Errors.Count>0)
                    .Select(x=>x.Key))+".";
                return RedirectToPage();
            }
            Notice=await new TradeTerms(db).Publish(partner,plan,code,starts,ends,commission)
                ? "Agreement published." : "Check source, plan, unique code, dates and commission.";
        }
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){ Notice="Agreement changed. Review again."; }
        return RedirectToPage();
    }
    public async Task<IActionResult> OnPostRetireAsync(Guid id)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        Notice=await new TradeTerms(db).Retire(id)?"Agreement retired.":"Agreement unavailable.";
        return RedirectToPage();
    }
}