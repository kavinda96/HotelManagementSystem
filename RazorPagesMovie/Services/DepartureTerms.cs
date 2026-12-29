using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public record DepartureDecision(string Source,string Payer,string Reason,DateTime Previous,bool TermsReviewed);

public record DepartureSource(int StayId,string Key,string Label,Guid? AgreementId)
{
    public bool Partner => Key is not ("DIRECT" or "WALK-IN" or "TELEPHONE" or "WHATSAPP" or "HOTELWEBSITE");

    public static async Task<Dictionary<int,DepartureSource>> Load(RazorPagesMovieContext db,IEnumerable<int> ids)
    {
        var selected=ids.Distinct().ToArray();
        if(!db.RequiresPropertyScope || selected.Length==0) return [];
        if(db.ActiveTenantId is not Guid t || db.ActiveHotelId is not Guid h) return [];
        return await db.Database.SqlQuery<DepartureSource>($"""
            SELECT r.Id AS StayId,
              CASE WHEN r.IsThirdPartyBooking=1 OR r.ThirdPartyHandlerId IS NOT NULL THEN CONCAT('P-',r.ThirdPartyHandlerId)
                   ELSE COALESCE(s.SourceKey,'DIRECT') END AS [Key],
              COALESCE(JSON_VALUE(s.Document,'$.sale.Label'),p.CompanyName,
                CASE WHEN r.IsThirdPartyBooking=1 THEN 'Partner' ELSE 'Direct' END) AS Label,
              TRY_CONVERT(uniqueidentifier,JSON_VALUE(s.Document,'$.sale.AgreementId')) AS AgreementId
            FROM dbo.Reservations r
            LEFT JOIN dbo.SalePrices s ON s.TenantId=r.TenantId AND s.HotelId=r.HotelId AND s.StayId=r.Id
            LEFT JOIN dbo.ThirdPartyHandlers p ON p.Id=r.ThirdPartyHandlerId AND p.TenantId=r.TenantId AND p.HotelId=r.HotelId
            WHERE r.TenantId={t} AND r.HotelId={h} AND r.Id IN
              (SELECT [value] FROM OPENJSON({System.Text.Json.JsonSerializer.Serialize(selected)}))
            """).ToDictionaryAsync(x=>x.StayId);
    }
}

public static class DepartureTerms
{
    public static bool Guest(Night night,bool agency) =>
        night.Payer switch { null=>!agency,"Guest"=>true,"Partner" or "Free"=>false,
            _=>throw new PricingUnavailable("Review the payer for the added nights.") };

    public static decimal? GuestEstimate(StaySnapshot? sale,decimal? fallback)
    {
        if(sale==null) return fallback;
        if(!sale.Nights.Any(n=>n.Payer!=null)) return sale.Agency?null:fallback;
        return sale.Nights.Where(n=>Guest(n,sale.Agency)).Sum(n=>n.Gross);
    }

    public static Night Assign(Night night,string payer,decimal adjustment)
    {
        if(payer is not ("Guest" or "Partner" or "Free")) throw new PricingUnavailable("Select a payer.");
        var charge=payer=="Free"?0:SourcePricing.Calculate([[night.Gross]],new SaleInput(),adjustment)[0];
        return SourcePricing.Reprice(night,charge) with {Payer=payer};
    }
}
