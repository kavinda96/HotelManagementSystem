using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;
using System.Text.Json;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public sealed class AgreementsModel(RazorPagesMovieContext db):PageModel
{
    public Dictionary<int,string> Sources {get;set;}=[];
    public Dictionary<Guid,string> Plans {get;set;}=[];
    public List<Agreement> Terms {get;set;}=[];
    public record Evidence(int ReservationId,string Document,bool Active);
    public List<(int Stay,DeskQuote Quote,bool Active)> Bookings {get;}=[];
    [TempData] public string? Notice {get;set;}
    public async Task<IActionResult> OnGetAsync()
    {
        if(!db.RequiresPropertyScope || !db.CanManageProperty) return Forbid();
        var (t,h)=DeskPolicy.Scope(db);
        Sources=await db.ThirdPartyHandlers.ToDictionaryAsync(x=>x.Id,x=>x.CompanyName??"");
        Plans=await new PlanPricing(db).Latest().Where(x=>!x.Closed).ToDictionaryAsync(x=>x.Id,x=>x.Code);
        Terms=await new TradeTerms(db).Current().OrderBy(x=>x.Code).ToListAsync();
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
            Notice=ModelState.IsValid && await new TradeTerms(db).Publish(partner,plan,code,starts,ends,commission)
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