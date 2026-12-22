using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using System.Text.Json;
using System.Globalization;

namespace RazorPagesMovie.Services;

public record SourceRule(string Code,string Label,bool Active,bool Manual,decimal Adjustment,int? PartnerId=null,string? Profile=null);
public record SaleInput(string Channel="DIRECT",string Method="Standard",string Mode="Total",
    string Values="",string Reason="",string External="",bool Verified=false,bool GuestPays=false);
public record SaleReview(string Key,string Label,decimal Adjustment,decimal[] Original,decimal[] Basis,decimal[] Final,
    string? Reference,SaleInput Input,string Currency,Guid? AgreementId,decimal Commission);
public record ChannelTask(long Id,string Label,string EventName,DateTime CreatedUtc,string? Assigned,string? Notes,DateTime? CompletedUtc,string? CompletedBy);

public sealed class SourcePricing(RazorPagesMovieContext db)
{
    public static readonly SourceRule[] Defaults = new[]{"Direct","Walk-in","Telephone","WhatsApp","Hotel website","Booking.com","Agoda","Airbnb","Expedia","Other"}
        .Select(x=>new SourceRule(x.Replace(" ","").Replace(".","").ToUpperInvariant(),x,true,false,0)).ToArray();
    public bool Allowed(string permission)=>db.Rights?.Has(permission)??db.CanManageProperty;

    public async Task<decimal?> ManualTax()
    {
        if(!db.RequiresPropertyScope || !Allowed("price.unlisted") || !Allowed("price.negotiate"))return null;
        var (t,h)=DeskPolicy.Scope(db);
        return await db.Database.SqlQuery<decimal?>($"""
            SELECT IncludedTax AS [Value] FROM dbo.ManualPricePolicy
            WHERE TenantId={t} AND HotelId={h} AND Enabled=1
            """).SingleOrDefaultAsync();
    }

    public async Task<SourceRule[]> Rules()
    {
        var (t,h)=DeskPolicy.Scope(db);
        var saved=await db.Database.SqlQuery<SourceRule>($"""
            SELECT Code,Label,Active,Manual,Adjustment,PartnerId,Profile FROM dbo.SourceRules
            WHERE TenantId={t} AND HotelId={h}
            """).ToListAsync();
        return Defaults.Select(x=>saved.Find(s=>s.Code==x.Code)??x)
            .Concat(saved.Where(s=>!Defaults.Any(x=>x.Code==s.Code))).ToArray();
    }

    static decimal Round(decimal value)=>decimal.Round(value,2,MidpointRounding.AwayFromZero);
    public static decimal[] Allocate(decimal[] weights,decimal total)
    {
        var sum=weights.Sum();
        if(weights.Length==0 || weights.Any(w=>w<0) || sum<=0 || total<0 || total>9999999999m || total!=Round(total))
            throw new PricingUnavailable("Check the accommodation total and currency precision.");
        decimal running=0,prior=0;
        return weights.Select(w=>{
            running+=w;
            var through=Round(total*running/sum);
            var share=through-prior;
            prior=through;
            return share;
        }).ToArray();
    }

    public static decimal[] Calculate(decimal[][] rooms,SaleInput input,decimal adjustment)
    {
        var original=rooms.SelectMany(r=>r).ToArray();
        if(rooms.Any(r=>r.Length==0) || original.Any(n=>n<=0) || original.Length==0)
            throw new PricingUnavailable("A valid base price is required for every night.");
        var basis=original.Select(n=>Round(n*(1+adjustment/100))).ToArray();
        if(basis.Any(n=>n<=0)) throw new PricingUnavailable("Check the source adjustment.");
        if(input.Method=="Standard")return basis;
        if(input.Method=="Complimentary")return new decimal[basis.Length];
        if(input.Method is not ("External" or "Negotiated") || input.Values==null || input.Values.Length>32000)
            throw new PricingUnavailable("Choose a valid pricing method.");
        var values=input.Values.Split([',','\n'],StringSplitOptions.None).Select(s=>
            decimal.TryParse(s.Trim(),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)
            && n==Round(n) && Math.Abs(n)<=9999999999m?n:throw new PricingUnavailable("Enter amounts with up to two decimals.")).ToArray();
        var total=basis.Sum();
        var final=input.Mode switch {
            "Total" when values.Length==1=>Allocate(basis,values[0]),
            "Night" when values.Length==1=>basis.Select(_=>values[0]).ToArray(),
            "Nights" when values.Length==basis.Length=>values,
            "Rooms" when values.Length==rooms.Length=>rooms.SelectMany((r,i)=>Allocate(r,values[i])).ToArray(),
            "Percent" when values.Length==1 && values[0] is >-100 and <=1000=>Allocate(basis,Round(total*(1+values[0]/100))),
            "Change" when values.Length==1=>Allocate(basis,total+values[0]),
            _=>throw new PricingUnavailable($"Check amount count. This quote has {rooms.Length} room lines and {basis.Length} room nights.")
        };
        if(final.Any(n=>n<=0) || final.Sum()>9999999999m)
            throw new PricingUnavailable("Every night needs a positive amount. Use Complimentary for a free stay.");
        return final;
    }

    public async Task<SaleReview> Review(SaleInput input,int? partner,string? reference,Agreement? agreement,string currency,Night[][] rooms)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var rules=await Rules();
        if(partner.HasValue && !await db.ThirdPartyHandlers.AnyAsync(x=>x.Id==partner))
            throw new PricingUnavailable("Select a partner at this hotel.");
        var rule=partner.HasValue ? rules.FirstOrDefault(r=>r.PartnerId==partner) ??
            new SourceRule("P-"+partner,await db.ThirdPartyHandlers.Where(x=>x.Id==partner).Select(x=>x.CompanyName).SingleOrDefaultAsync()
            ??throw new PricingUnavailable("Choose a partner at this hotel."),true,false,0,partner)
            :rules.FirstOrDefault(r=>r.PartnerId==null && r.Code==input.Channel);
        if(rule==null || !rule.Active || partner.HasValue && input.Channel!="DIRECT")
            throw new PricingUnavailable("Select an active source or partner.");
        var key=partner.HasValue?"P-"+partner:rule.Code;
        if(partner.HasValue && rule.Adjustment!=0 && db.Rights?.Has("price.contract")==false)
            throw new PricingUnavailable("Partner pricing permission required.");
        var ext=(partner.HasValue?reference:input.External)?.Trim().ToUpperInvariant();
        if(string.IsNullOrEmpty(ext)) ext=null;
        if(ext?.Length>80 || ext==null && (rule.Manual || key is "BOOKINGCOM" or "AGODA" or "EXPEDIA" or "AIRBNB"))
            throw new PricingUnavailable("Enter the external booking reference (up to 80 characters).");
        if(ext!=null && (await db.Database.SqlQuery<int>($"""
            SELECT StayId AS [Value] FROM dbo.SalePrices WITH(UPDLOCK,HOLDLOCK)
            WHERE TenantId={t} AND HotelId={h} AND SourceKey={key} AND ExternalRef={ext}
            """).AnyAsync() || partner.HasValue && await db.Reservations.AnyAsync(x=>x.ThirdPartyHandlerId==partner && x.BookingReference!=null && x.BookingReference.Trim().ToUpper()==ext)))
            throw new PricingUnavailable("This source already has a reservation with that reference.");
        if(input.Method=="Standard") input=input with {Mode="Total",Values="",Reason="",Verified=false};
        if(input.Reason?.Length>250 || input.Mode?.Length>20 || input.Values?.Length>32000 || input.External?.Length>80)
            throw new PricingUnavailable("Shorten the price details.");
        if(input.Method!="Standard" && (string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Length>250))
            throw new PricingUnavailable("Give a short reason for the agreed price.");
        if(input.Method=="External" && (!Allowed("price.external") || !input.Verified || ext==null || key=="DIRECT")
            || input.Method=="Complimentary" && !Allowed("price.free")
            || input.Method=="Negotiated" && !Allowed("price.negotiate"))
            throw new PricingUnavailable("Check pricing permission, source and verified external reference.");
        var amounts=rooms.Select(r=>r.Select(n=>n.Gross).ToArray()).ToArray();
        if(agreement!=null && (!partner.HasValue || agreement.HandlerId!=partner))throw new PricingUnavailable("Agreement partner changed.");
        var adjustment=agreement==null?rule.Adjustment:0;
        var unlisted=rooms.SelectMany(x=>x).Any(n=>n.Source=="Unlisted");
        if(unlisted && (input.Method!="Negotiated" || input.Mode is not ("Total" or "Night" or "Nights" or "Rooms")
            || agreement!=null || await ManualTax()==null || rooms.SelectMany(x=>x).Any(n=>n.Source!="Unlisted" || n.Supplement!=0)))
            throw new PricingUnavailable("Quote unrated rooms separately with explicit prices and no supplements.");
        var basis=unlisted?amounts.SelectMany(x=>x).ToArray():Calculate(amounts,new SaleInput(),adjustment);
        // Without a published basis, distribute the agreed amount evenly by room-night.
        var weights=unlisted?amounts.Select(x=>x.Select(_=>1m).ToArray()).ToArray():amounts;
        var final=Calculate(weights,input,unlisted?0:adjustment);
        var fee=agreement?.Fee(final.Sum())??0;
        if(agreement==null && rule.Profile!=null)
        {
            using var profile=JsonDocument.Parse(rule.Profile);
            if(profile.RootElement.TryGetProperty("Fee",out var percent))fee=Round(final.Sum()*percent.GetDecimal()/100);
        }
        if(!unlisted && input.Method=="Negotiated" && (final.Where((v,i)=>v>basis[i]).Any() && !Allowed("price.increase") ||
            final.Where((v,i)=>v<basis[i]).Any() && !Allowed("discount")))
            throw new PricingUnavailable("Price increase or discount permission required.");
        return new(key,rule.Label,adjustment,amounts.SelectMany(x=>x).ToArray(),basis,final,ext,input,currency,agreement?.Id,fee);
    }

    public async Task<bool> Permit(SaleReview sale,object identity)
    {
        if(sale.Basis.All(n=>n==0) || sale.Input.Method!="Negotiated" || db.Staff==null || db.Rights?.Owner==true)return true;
        var cut=sale.Final.Select((n,i)=>decimal.Ceiling((1-n/sale.Basis[i])*10000)/100).Max();
        return cut<=0 || await db.Staff.Permit("discount",cut,"%",
            $"Room price {sale.Currency} {sale.Basis.Sum()} to {sale.Final.Sum()} · max nightly cut {cut}%",new {sale,identity});
    }

    public static Night Reprice(Night n,decimal gross)=>n with { Gross=gross,
        IncludedTax=TypePricing.IncludedTax(gross,n.TaxPercent),Supplement=n.Supplement+gross-n.Gross };

    public async Task<DeskQuote> Apply(DeskQuote q)
    {
        if(q.Request.Sale==null && q.Request.Source==null && !(await Rules()).Any(x=>x.Code=="DIRECT" && x.Adjustment!=0))return q;
        var sale=await Review(q.Request.Sale??new(),q.Request.Source,q.Request.Reference,q.Terms,q.Request.Currency,q.Lines.Select(l=>l.Nights).ToArray());
        int i=0;
        return q with {Pricing=sale,Lines=q.Lines.Select(l=>l with {Nights=l.Nights.Select(n=>Reprice(n,sale.Final[i++])).ToArray()}).ToArray()};
    }

    public async Task Record(int id,string flow,SaleReview sale,List<Night> nights)
    {
        var (t,h)=DeskPolicy.Scope(db);
        var json=JsonSerializer.Serialize(new {flow,sale,nights=nights.Select(n=>new{n.RoomId,n.Date,n.Gross,n.IncludedTax,n.Plan})});
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.SalePrices(TenantId,HotelId,StayId,SourceKey,ExternalRef,Actor,Document)
            VALUES({t},{h},{id},{sale.Key},{sale.Reference},{db.Actor},{json})
            """);
    }

    private record SourceName(int StayId,string Label);
    public static async Task<Dictionary<int,string>> Labels(RazorPagesMovieContext db,IEnumerable<int> ids)
    {
        var selected=ids.Distinct().ToArray();
        if(!db.RequiresPropertyScope || selected.Length==0 || db.ActiveHotelId==null || db.ActiveTenantId==null)return [];
        return await db.Database.SqlQuery<SourceName>($"""
            SELECT StayId,JSON_VALUE(Document,'$.sale.Label') AS Label FROM dbo.SalePrices
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId}
            AND StayId IN (SELECT [value] FROM OPENJSON({JsonSerializer.Serialize(selected)}))
            """).ToDictionaryAsync(x=>x.StayId,x=>x.Label);
    }

    public static async Task Notify(RazorPagesMovieContext db,string change)
    {
        if(!db.RequiresPropertyScope || db.ActiveHotelId==null || db.ActiveTenantId==null)return;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.ChannelUpdates(TenantId,HotelId,Label,EventName)
            SELECT TenantId,HotelId,Label,{change} FROM dbo.SourceRules
            WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND Active=1 AND Manual=1
            """);
    }
}
