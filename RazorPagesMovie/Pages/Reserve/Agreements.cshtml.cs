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
    public SourceRule[] Channels {get;private set;}=[];
    public List<ChannelTask> Tasks {get;private set;}=[];
    public record Profile(string? Contact,string? Category,string? Country,string? Registration,string? Currency,
        string? Arrangement,decimal CreditLimit,int CreditDays,string? Frequency,decimal Fee,string? Notes);
    public record PriceRow(int StayId,string SourceKey,string? ExternalRef,string Actor,DateTime RecordedUtc,string Document);
    public List<PriceRow> Prices {get;private set;}=[];
    public async Task<IActionResult> OnPostSourceAsync(string sourceKey,string label,bool active,bool manual,decimal adjustment,int? partnerId,Profile profile)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty)return Forbid();
        var (t,h)=DeskPolicy.Scope(db);
        var code=sourceKey?.Trim().ToUpperInvariant()??"";
        if(!ModelState.IsValid || !System.Text.RegularExpressions.Regex.IsMatch(code,"^[A-Z0-9_]{1,40}$") ||
           string.IsNullOrWhiteSpace(label) || label.Length>80 || adjustment is <=-100 or >1000 ||
           adjustment!=decimal.Round(adjustment,2) || code=="DIRECT" && (!active || manual || partnerId!=null) ||
           profile.CreditLimit is <0 or >9999999999m || profile.CreditDays is <0 or >3650 || profile.Fee is <0 or >100 ||
           JsonSerializer.Serialize(profile).Length>4000)
            return BadRequest("Check code, name, credit and rate settings.");
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var rules=await new SourcePricing(db).Rules();
        if(rules.Any(r=>r.Code==code && r.PartnerId!=partnerId) || partnerId.HasValue &&
            (!await db.ThirdPartyHandlers.AnyAsync(p=>p.Id==partnerId) || rules.Any(r=>r.PartnerId==partnerId && r.Code!=code)))
            return BadRequest("Choose a unique code and an existing partner.");
        var data=partnerId.HasValue?JsonSerializer.Serialize(profile):null;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.SourceRules SET Label={label.Trim()},Active={active},Manual={manual},Adjustment={adjustment},
                UpdatedBy={db.Actor},Profile={data}
            WHERE TenantId={t} AND HotelId={h} AND Code={code};
            IF @@ROWCOUNT=0 INSERT dbo.SourceRules(TenantId,HotelId,Code,Label,Active,Manual,Adjustment,PartnerId,Profile,UpdatedBy)
                VALUES({t},{h},{code},{label.Trim()},{active},{manual},{adjustment},{partnerId},{data},{db.Actor});
            """);
        await tx.CommitAsync();
        Notice="Source saved. Existing prices are unchanged.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostTaskAsync(long taskId,string? assigned,string? notes,bool complete)
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty)return Forbid();
        var (t,h)=DeskPolicy.Scope(db);
        if(assigned?.Length>100 || notes?.Length>300)return BadRequest();
        var count=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.ChannelUpdates SET Assigned={assigned},Notes={notes},
              CompletedUtc=CASE WHEN {complete}=1 THEN SYSUTCDATETIME() END,
              CompletedBy=CASE WHEN {complete}=1 THEN {db.Actor} END
            WHERE TenantId={t} AND HotelId={h} AND Id={taskId} AND CompletedUtc IS NULL
            """);
        if(count!=1)return NotFound();
        return RedirectToPage();
    }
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
        Channels=await new SourcePricing(db).Rules();
        Tasks=await db.Database.SqlQuery<ChannelTask>($"""
            SELECT Id,Label,EventName,CreatedUtc,Assigned,Notes,CompletedUtc,CompletedBy FROM dbo.ChannelUpdates
            WHERE TenantId={t} AND HotelId={h}
            """).OrderBy(x=>x.CompletedUtc!=null).ThenByDescending(x=>x.Id).Take(150).ToListAsync();
        Prices=await db.Database.SqlQuery<PriceRow>($"""
            SELECT StayId,SourceKey,ExternalRef,Actor,RecordedUtc,Document FROM dbo.SalePrices
            WHERE TenantId={t} AND HotelId={h}
            """).OrderByDescending(x=>x.RecordedUtc).Take(100).ToListAsync();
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