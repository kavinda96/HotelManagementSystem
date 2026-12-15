using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public sealed record OccupancyRules
{
    public int Version { get; init; }
    public int Normal { get; init; }
    public int Physical { get; init; }
    public int ExtraBeds { get; init; }
    public int Infants { get; init; }
    public int Cots { get; init; }
    public int ChildThrough { get; init; } = 12;
    public int Supervision { get; init; } = 1;
    public bool ShareBed { get; init; }
    public bool OccupancyApproval { get; init; }
    public bool StayApproval { get; init; }
    public bool SalesApproval { get; init; }
    public Money Extra { get; init; } = new();
    public Money Cot { get; init; } = new();
    public string Evidence { get; init; } = "";
    public static OccupancyRules Default(AccommodationType t) => new(){Normal=t.Adults,Physical=t.Adults};
    public bool Valid(AccommodationType t) => Normal >= 1 && Normal <= t.Adults+t.Children &&
        Physical >= Normal && Physical <= 100 && ExtraBeds is >= 0 and <= 20 &&
        Infants is >= 0 and <= 20 && Cots is >= 0 and <= 20 && ChildThrough is >= 1 and <= 17 &&
        Supervision >= 1 && Supervision <= t.Adults && Extra.Valid() && Cot.Valid() &&
        !string.IsNullOrWhiteSpace(Evidence) && Evidence.Length <= 300;

    public static void ValidateParty(PartySlot[] slots, int count)
    {
        if (count < 1 || !slots.Select(s=>s.Slot).Order().SequenceEqual(Enumerable.Range(1,count)))
            throw new PricingUnavailable("Assign every guest exactly once. Check unallocated and repeated guest numbers.");
    }

    public ExceptionRule? Check(PartySlot[] party, int beds, int cots, int adults, int children)
    {
        var a=party.Count(p=>p.Kind=="Adult");
        var i=party.Count(p=>p.Kind=="Infant");
        var c=party.Count(p=>p.Kind=="Child");
        if (a < Supervision || a+c+i != party.Length || party.Any(p=>p.Kind=="Child" &&
                (!p.AgeYears.HasValue || p.AgeYears<0 || p.AgeYears>ChildThrough)))
            throw new PricingUnavailable($"Require {Supervision} supervising adult(s) per unit and child ages through {ChildThrough}.");
        if (party.Length>Physical || c>children || i>Infants || beds<0 || beds>ExtraBeds ||
            cots<0 || cots>Cots || cots>i || (!ShareBed && cots<i) || a>adults+beds ||
            party.Length>Normal+beds+cots)
            throw new PricingUnavailable($"Physical maximum {Physical}. Check adults, children, infants, cots and extra beds.");
        if (a<=adults && party.Length<=Normal) return null;
        if (!OccupancyApproval) throw new PricingUnavailable("Normal occupancy exceeded. Redistribute the party.");
        return new("Occupancy",$"{adults} adults, {Normal} total",$"{a} adults, {party.Length} total");
    }
}

public sealed record ExceptionRule(string Rule,string Original,string Requested);
public sealed record PolicyRow(Guid TypeId,string Rules);

public sealed class DeskPolicy(RazorPagesMovieContext db)
{
    public static (Guid Tenant,Guid Hotel) Scope(RazorPagesMovieContext context)
    {
        if (!context.RequiresPropertyScope || context.ActiveTenantId is not Guid t || context.ActiveHotelId is not Guid h ||
            string.IsNullOrWhiteSpace(context.Actor) || !StaffPolicy.Allows(context.Access,"/Reserve/Create"))
            throw new UnauthorizedAccessException();
        return (t,h);
    }

    public async Task<Dictionary<Guid,OccupancyRules>> Read()
    {
        var (t,h)=Scope(db);
        var rows=await db.Database.SqlQuery<PolicyRow>($"""
            SELECT p.TypeId,p.Rules FROM dbo.DeskPolicies p
            WHERE p.TenantId={t} AND p.HotelId={h} AND NOT EXISTS
              (SELECT 1 FROM dbo.DeskPolicies v WHERE v.TenantId=p.TenantId AND v.HotelId=p.HotelId
               AND v.TypeId=p.TypeId AND v.Version>p.Version)
            """).ToListAsync();
        return rows.ToDictionary(r=>r.TypeId,r=>JsonSerializer.Deserialize<OccupancyRules>(r.Rules)!);
    }

    public async Task Publish(Guid id, OccupancyRules rules)
    {
        var (t,h)=Scope(db);
        if (!db.CanManageProperty) throw new UnauthorizedAccessException();
        await using var tx=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var type=await db.AccommodationTypes.SingleOrDefaultAsync(x=>x.Id==id && !x.Retired);
        if (type==null || !rules.Valid(type)) throw new PricingUnavailable("Review capacity, approved evidence, age limits and equipment prices.");
        var current=(await Read()).GetValueOrDefault(id);
        if ((current?.Version ?? 0)!=rules.Version) throw new PricingUnavailable("Policy changed. Reload and review.");
        var next=rules with {Version=rules.Version+1};
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.DeskPolicies(TenantId,HotelId,TypeId,Version,Rules,Actor)
            VALUES({t},{h},{id},{next.Version},{JsonSerializer.Serialize(next)},{db.Actor})
            """);
        await tx.CommitAsync();
    }
}
