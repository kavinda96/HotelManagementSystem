using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public sealed record OccupancyRules
{
    public int Version { get; init; }
    public int Priority { get; init; } = 50;
    public int Normal { get; init; }
    public int Physical { get; init; }
    public int ExtraBeds { get; init; }
    public int Infants { get; init; }
    public int Cots { get; init; }
    public int ChildThrough { get; init; } = 12;
    public int Supervision { get; init; } = 1;
    public bool ShareBed { get; init; }
    public bool SeparateApprover { get; init; }
    public bool OccupancyApproval { get; init; }
    public bool StayApproval { get; init; }
    public bool SalesApproval { get; init; }
    public Money Extra { get; init; } = new();
    public Money Cot { get; init; } = new();
    public string Evidence { get; init; } = "";
    public static OccupancyRules Default(AccommodationType t) => new(){Normal=t.Adults,Physical=t.Adults};
    public bool Valid(AccommodationType t) => Priority is >=0 and <=100 && Normal >= 1 && Normal <= t.Adults+t.Children &&
        Physical >= Normal && Physical <= 100 && ExtraBeds is >= 0 and <= 20 &&
        Infants is >= 0 and <= 20 && Cots is >= 0 and <= 20 && ChildThrough is >= 1 and <= 17 &&
        Supervision >= 1 && Supervision <= t.Adults && Extra.Valid() && Cot.Valid() &&
        !string.IsNullOrWhiteSpace(Evidence) && Evidence.Length <= 300;

    public bool Fits(PartySlot[] party, int adults, int children)
    {
        try { return Check(party,0,0,adults,children) == null; }
        catch (PricingUnavailable) { return false; }
    }

    // A linked group can reserve unused rooms. Each occupied room must still
    // accommodate its own adults without equipment or approval.
    public static bool FitsGroup(int count, IEnumerable<(OccupancyRules Rules,int Adults)> rooms)
    {
        if (count is <1 or >100) return false;
        var possible = new bool[count+1];
        possible[0]=true;
        foreach (var (rules,adults) in rooms)
        {
            var max=Math.Min(adults,Math.Min(rules.Physical,rules.Normal));
            for (int placed=count-1; placed>=0; placed--)
                if (possible[placed])
                    for (int n=rules.Supervision; n<=max && placed+n<=count; n++)
                        possible[placed+n]=true;
            if (possible[count]) return true;
        }
        return false;
    }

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

    // Counts follow the selected room IDs. Never trust browser totals or policy versions.
    public static Dictionary<int,PartySlot[]> SplitGuests(List<int> ids, int count, int[] counts)
    {
        if (count is <1 or >100 || ids.Count != counts.Length || ids.Distinct().Count()!=ids.Count ||
            counts.Any(n=>n is <1 or >100) || counts.Sum(n=>(long)n)!=count)
            throw new PricingUnavailable("Assign at least one adult to each room and match the total guest count.");
        var next=1;
        var result=new Dictionary<int,PartySlot[]>();
        for(var i=0;i<ids.Count;i++)
        {
            result[ids[i]]=Enumerable.Range(next,counts[i]).Select(n=>new PartySlot(n,"Adult",null)).ToArray();
            next+=counts[i];
        }
        return result;
    }

    public async Task<Dictionary<int,Allocation>?> Quick(List<int> ids,int count,SoldPlan? plan,InventoryProduct? product,
        int[]? counts=null)
    {
        if (!db.RequiresPropertyScope) return null;
        if (product?.BedId!=null && count!=1) throw new PricingUnavailable("A bed requires one guest.");
        var multi=ids.Count>1 && product==null;
        if(!await db.Room.AnyAsync(r=>ids.Contains(r.Id) && db.AccommodationTypes.Any(t=>t.LegacyKey==r.RoomType))) return null;
        var units=await (from u in db.AccommodationUnits join t in db.AccommodationTypes on u.TypeId equals t.Id
            where ids.Contains(u.RoomId) select new {u,t}).ToArrayAsync();
        // Any catalogued sale requires complete mapping.
        if(units.Length!=ids.Count || units.Select(x=>x.u.RoomId).Distinct().Count()!=ids.Count || units.Any(x=>x.u.Retired || x.t.Retired))
            throw new PricingUnavailable("A selected room or accommodation type is inactive or missing its mapping. Check Rooms and units.");
        if(multi && (counts==null || plan!=null))
            throw new PricingUnavailable("Review guests per room or use Multi Booking for individual rate plans.");
        var split=multi ? SplitGuests(ids,count,counts!) : null;
        var allocations=multi ? new Dictionary<int,Allocation>() : null;
        var quoteId=multi ? Guid.NewGuid() : Guid.Empty;
        var policies=await Read();
        if (product!=null)
        {
            if (!OccupancyRules.FitsGroup(count,units.Select(x=>
                (policies.GetValueOrDefault(x.t.Id)??OccupancyRules.Default(x.t), x.u.Adults??x.t.Adults))))
                throw new PricingUnavailable("Check group capacity and minimum adults per occupied room.");
            return null;
        }
        foreach(var x in units)
        {
            var adults=x.u.Adults??x.t.Adults;
            var children=x.u.Children??x.t.Children;
            var rules=policies.GetValueOrDefault(x.t.Id)??OccupancyRules.Default(x.t);
            var ages=plan?.Ages??[];
            var day=ReservationBookingGuard.HotelToday(db);
            var party=split?[x.u.RoomId] ?? new DeskRequest(day,day.AddDays(1),count-ages.Length,ages,0,"USD",[]).Party();
            if(rules.Check(party,0,0,adults,children)!=null)
                throw new PricingUnavailable("Use the reservation builder to request approval.");
            if(allocations!=null)
                allocations[x.u.RoomId]=new Allocation(quoteId,Guid.NewGuid(),party,rules.Version,true,0,0,"");
        }
        return allocations;
    }

    public async Task CheckArrival(Reservations stay,List<int> ids)
    {
        if (!db.RequiresPropertyScope) return;
        var json=await db.Revisions.Where(x=>x.ReservationId==stay.Id).OrderByDescending(x=>x.Id)
            .Select(x=>x.Snapshot).FirstOrDefaultAsync();
        if(json==null) return;
        var snap=JsonSerializer.Deserialize<StaySnapshot>(json)!;
        if(!snap.Nights.Any(n=>n.Allocation!=null)) return;
        var policies=await Read();
        var units=await (from u in db.AccommodationUnits join t in db.AccommodationTypes on u.TypeId equals t.Id
            where ids.Contains(u.RoomId) && !u.Retired && !t.Retired select new {u,t}).ToListAsync();
        if(units.Count!=ids.Count) throw new PricingUnavailable("Review the booked units before arrival.");
        foreach(var x in units)
        {
            var night=snap.Nights.FirstOrDefault(n=>n.RoomId==x.u.RoomId);
            var a=night?.Allocation??throw new PricingUnavailable("Review guest allocation before arrival.");
            var rules=policies.GetValueOrDefault(x.t.Id)??OccupancyRules.Default(x.t);
            if(night!.TypeKey!=x.t.LegacyKey || a.Access.Length>0 &&
                !(x.u.Accessibility??x.t.Accessibility??"").Split(',',StringSplitOptions.TrimEntries).Contains(a.Access,StringComparer.OrdinalIgnoreCase))
                throw new PricingUnavailable("Review type and accessibility commitments before arrival.");
            if(rules.Check(a.Guests,a.Beds,a.Cots,x.u.Adults??x.t.Adults,x.u.Children??x.t.Children)!=null &&
                (rules.Version!=a.PolicyVersion || !await db.Database.SqlQuery<int>($"""
                    SELECT 1 AS [Value] FROM dbo.DeskDecisions
                    WHERE TenantId={db.ActiveTenantId} AND HotelId={db.ActiveHotelId} AND LineId={a.LineId}
                    AND QuoteId={a.QuoteId} AND Decision='Approved' AND RuleCode='Occupancy'
                    """).AnyAsync()))
                throw new PricingUnavailable("Review the occupancy approval before arrival.");
        }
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
