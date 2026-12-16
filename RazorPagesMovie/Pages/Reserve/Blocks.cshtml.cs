using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

[Authorize]
public sealed class BlocksModel(RazorPagesMovieContext db):PageModel
{
    public record Pick(Guid BlockId,string Label,DateTime CutoffUtc,Guid QuoteId,string Document,string State,int? ReservationId);
    public List<(Pick Pick,DeskQuote Sale)> Picks {get;}=[];
    public Dictionary<int,string> Rooms {get;set;}=[];
    [TempData] public string? Notice {get;set;}
    bool Allowed=>db.RequiresPropertyScope && db.CanManageProperty;
    IQueryable<Pick> Mine()
    {
        var (t,h)=DeskPolicy.Scope(db);
        return db.Database.SqlQuery<Pick>($"""
            SELECT b.BlockId,b.Label,b.CutoffUtc,b.QuoteId,q.Document,
              CASE WHEN q.State='Held' AND q.ExpiresUtc<=SYSUTCDATETIME() THEN 'Expired' ELSE q.State END AS State,
              q.ReservationId FROM dbo.GroupPicks b JOIN dbo.DeskQuotes q
              ON b.TenantId=q.TenantId AND b.HotelId=q.HotelId AND b.QuoteId=q.Id
              WHERE b.TenantId={t} AND b.HotelId={h} AND q.Actor={db.Actor}
            """);
    }
    public async Task<IActionResult> OnGetAsync()
    {
        if(!Allowed) return Forbid();
        Rooms=await db.AccommodationUnits.Where(x=>!x.Retired).OrderBy(x=>x.Number).ToDictionaryAsync(x=>x.RoomId,x=>x.Number);
        foreach(var pick in await Mine().OrderByDescending(x=>x.CutoffUtc).ToListAsync())
            Picks.Add((pick,JsonSerializer.Deserialize<DeskQuote>(pick.Document)!));
        return Page();
    }
    public async Task<IActionResult> OnPostBlockAsync(string label,DateTime start,DateTime end,DateTime hotelCutoff,
        string currency,int adults,int[] units)
    {
        if(!Allowed) return Forbid();
        if(!ModelState.IsValid || start<=ReservationBookingGuard.HotelToday(db) || end<=start || (end-start).Days>366)
        { Notice="Check dates, rooms and occupancy."; return RedirectToPage(); }
        if (!HotelClock.TryCutoff(hotelCutoff, db.HotelTimeZoneId, out var cutoffUtc))
        {
            Notice="Choose a valid hotel time outside a skipped or repeated hour.";
            return RedirectToPage();
        }
        try
        {
            await new DeskBooking(db).Block(label,start,end,cutoffUtc,currency,adults,units);
            Notice="Group held. Review each room before pickup.";
        }
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){Notice="Inventory changed. Review again.";}
        return RedirectToPage();
    }
    public async Task<IActionResult> OnPostPickAsync(Guid quote,bool release,bool verified,string? guest,string? document,
        string? address,string? country,string? phone)
    {
        if(!Allowed) return Forbid();
        if(!verified || !ModelState.IsValid || !await Mine().AnyAsync(x=>x.QuoteId==quote)) return BadRequest();
        try
        {
            var result=await new DeskBooking(db).Execute(quote,release?"release":"confirm",
                release?null:new Contact(guest??"",document??"",address??"",country??"",phone??"",null));
            Notice=release?"Released.":$"Confirmed reservation #{result.ReservationId}.";
        }
        catch(PricingUnavailable ex){Notice=ex.Message;}
        catch(Exception ex) when(ReservationBookingGuard.IsConcurrencyConflict(ex)){Notice="Review the latest pickup status.";}
        return RedirectToPage();
    }
}