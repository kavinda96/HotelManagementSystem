using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Pages.Reserve;

public partial class CreateModel
{
    public async Task<IActionResult> OnPostVoucherAsync(Guid property, int partner, string? reference,
        string? room, string? board, string? arrival, string? departure, int adults,
        Guid? category, string? meal, long? revision, bool remember = false, string? layout = null, string? amenity = null)
    {
        Response.Headers.CacheControl = "no-store";
        var db = _context;
        var pricing = new SourcePricing(db);
        if (!db.RequiresPropertyScope || db.ActiveHotelId != property ||
            !db.CanVisit("/Reserve/Create") || !pricing.Allowed("price.external")) return Forbid();
        if (!await db.ThirdPartyHandlers.AnyAsync(x=>x.Id==partner) ||
            (await pricing.Rules()).Any(x=>x.PartnerId==partner && !x.Active)) return BadRequest();

        var label = room?.Trim().ToUpperInvariant() ?? "";
        var basis = board?.Trim().ToUpperInvariant() ?? "";
        if (layout?.Length>120 || amenity?.Length>100 || label.Length > 120 || basis.Length > 60 || label.Any(char.IsControl) || basis.Any(char.IsControl))
            return BadRequest();
        var types = await db.AccommodationTypes.Where(x=>!x.Retired).OrderBy(x=>x.Code)
            .Select(x=>new {x.Id,x.Code}).ToListAsync();
        if (category.HasValue && !types.Any(x=>x.Id==category)) return BadRequest();
        var manager = db.Staff!=null && db.Rights?.CanSetLanguage == true;
        bool Matches(VoucherRule rule) => rule.Partner==partner && rule.Room==label && rule.Board==basis;
        if (remember)
        {
            if (!manager || db.Staff is not {} store) return Forbid();
            if (category is not Guid id || meal is not ("BB" or "RO") || label=="" || basis=="") return BadRequest();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            await store.Load(true);
            if (!await store.Member(db.Actor) || (await store.Resolve(db.Actor)) is not {CanSetLanguage:true} rights ||
                !rights.Has("price.external") || !rights.Has("create")) return Forbid();
            if (revision!=store.Version) return StatusCode(409);
            var rules = store.State.VoucherRules;
            rules.RemoveAll(Matches);
            if (rules.Count>=500) return BadRequest();
            rules.Add(new(partner,label,basis,id,meal));
            await store.Save("Voucher mapping saved",partner.ToString(),$"{id} {meal}",false);
            await tx.CommitAsync();
            return new JsonResult(new {saved=true});
        }

        var mapping = db.Staff?.State.VoucherRules.FirstOrDefault(x=>Matches(x) && types.Any(t=>t.Id==x.Category));
        var suggested = mapping?.Category ?? types.FirstOrDefault(t=>t.Code.Equals(label,StringComparison.OrdinalIgnoreCase))?.Id;
        var ext = reference?.Trim().ToUpperInvariant();
        if (ext?.Length>80) return BadRequest();
        var key = "P-"+partner;
        var duplicate = !string.IsNullOrEmpty(ext) && (await db.Database.SqlQuery<int>($"""
            SELECT StayId AS [Value] FROM dbo.SalePrices
            WHERE TenantId={db.ActiveTenantId} AND HotelId={property} AND SourceKey={key} AND ExternalRef={ext}
            """).AnyAsync() || await db.Reservations.AnyAsync(x=>x.ThirdPartyHandlerId==partner &&
                x.BookingReference!=null && x.BookingReference.Trim().ToUpper()==ext));
        List<RoomRoute>? routes = null;
        if (!duplicate && SmartAllocation.Enabled(db) && adults is >=1 and <=20 &&
            ReservationBookingGuard.TryReadDates(arrival??"",departure??"",out var start,out var end) &&
            start>=ReservationBookingGuard.HotelToday(db) && (end-start).Days<=366)
            routes = await SmartAllocation.Find(db,start,end,adults,1,null,layout?.Trim()??"",amenity?.Trim()??"",category??suggested);
        return new JsonResult(new {types, mapping, suggested, manager, revision=db.Staff?.Version, duplicate,
            routes=routes?.Select(r=>new {first=r.First.Number, second=r.Second?.Number,
                category=r.First.Category, next=r.Second?.Category, move=r.Move.ToString("yyyy-MM-dd"),
                units=r.Second==null ? null : $"{r.First.Id},{r.Second.Id}"})});
    }
}
