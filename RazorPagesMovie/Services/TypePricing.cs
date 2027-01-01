using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;

namespace RazorPagesMovie.Services;

public record PriceWindow(DateTime Start, DateTime End, Money Amount, decimal Tax);
public sealed record Occasion(Guid Id,string Name,DateTime Start,DateTime End,decimal Percent,decimal USD,decimal LKR)
{
    public Money Apply(Money basis)
    {
        decimal Adjust(decimal amount,decimal delta) =>
            decimal.Round(amount * (1 + Percent/100m) + delta,2,MidpointRounding.AwayFromZero);
        return new() { USD=Adjust(basis.USD,USD), LKR=Adjust(basis.LKR,LKR) };
    }
    public bool Valid(Money basis) => Id!=Guid.Empty && !string.IsNullOrWhiteSpace(Name) && Name.Length<=80 &&
        Start!=default && Start==Start.Date && End==End.Date && End>Start &&
        Percent is >-100 and <=1000 && USD is >=-99999999 and <=99999999 && LKR is >=-99999999 and <=99999999 &&
        (Percent!=0 ? USD==0 && LKR==0 : USD!=0 || LKR!=0) &&
        new[]{Percent,USD,LKR}.All(n=>decimal.Round(n,2)==n) && RateCalendar.Positive(Apply(basis));
}
public sealed class RateCalendar
{
    public Money Base { get; set; } = new();
    public Money Bed { get; set; } = new();
    public Money Weekend { get; set; } = new();
    public decimal Tax { get; set; }
    public DayOfWeek[] WeekendDays { get; set; } = [DayOfWeek.Saturday, DayOfWeek.Sunday];
    public List<Occasion> Occasions { get; set; } = [];
    public List<PriceWindow> Windows { get; set; } = [];
    public string Decision { get; set; } = "";

    public static bool Positive(Money m) => m.Valid() && m.USD > 0 && m.LKR > 0;
    public static bool ValidTax(decimal x) => x is >= 0 and <= 100 && decimal.Round(x,3) == x;
    public bool Valid() => Positive(Base) && (Bed == new Money() || Positive(Bed)) && (Weekend == new Money() || Positive(Weekend)) &&
        WeekendDays.All(d => Enum.IsDefined(d)) && ValidTax(Tax) && Windows.All(w =>
        w.Start == w.Start.Date && w.End == w.End.Date && w.End > w.Start && Positive(w.Amount) && ValidTax(w.Tax)) &&
        Occasions.All(o=>o.Valid(Base)) && Occasions.Select(o=>o.Id).Distinct().Count()==Occasions.Count &&
        !Windows.Select(w=>(w.Start,w.End)).Concat(Occasions.Select(o=>(o.Start,o.End))).GroupBy(w => (w.End-w.Start).Days == 1).Any(g =>
        {
            var ordered = g.OrderBy(w => w.Start).ToArray();
            return ordered.Zip(ordered.Skip(1)).Any(pair => pair.First.End > pair.Second.Start);
        });

    public static RateCalendar Read(TypeRate rate) => JsonSerializer.Deserialize<RateCalendar>(rate.Rules)!;
    public static TypeRate Publish(string key, int version, RateCalendar calendar, string actor)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 80 || !calendar.Valid())
            throw new ArgumentException("Check both currencies, tax and date overlaps.");
        return new() { Code = key, Version = version, Actor = actor, Rules = JsonSerializer.Serialize(calendar) };
    }
    public (Money Amount, decimal Tax, string Source) Resolve(DateTime date)
    {
        var window = Windows.Where(w => w.Start <= date && date < w.End).MinBy(w => w.End-w.Start);
        var occasion = Occasions.Where(o=>o.Start<=date && date<o.End).MinBy(o=>o.End-o.Start);
        if (occasion!=null && (window==null || occasion.End-occasion.Start < window.End-window.Start))
            return (occasion.Apply(Base), Tax, occasion.Name);
        if (window != null) return (window.Amount, window.Tax, (window.End-window.Start).Days == 1 ? "Date" : "Season");
        return Weekend.USD > 0 && WeekendDays.Contains(date.DayOfWeek) ? (Weekend, Tax, "Weekend") : (Base, Tax, "Default");
    }
}

public sealed class PricingUnavailable(string message) : InvalidOperationException(message) { }

public sealed class TypePricing(RazorPagesMovieContext db)
{
    public async Task<Dictionary<string,TypeRate>> Current()
    {
        var source = db.TypeRates.AsNoTracking();
        if (!db.RequiresPropertyScope)
            source = source.Where(r => EF.Property<Guid?>(r,"TenantId") == null && EF.Property<Guid?>(r,"HotelId") == null);
        var rates = await source.Where(r => !source.Any(x =>
            x.Code == r.Code && x.Version > r.Version)).ToListAsync();
        return rates.Where(r => RateCalendar.Read(r).Valid()).ToDictionary(r => r.Code);
    }

    public static Night Resolve(TypeRate rate, RateCalendar calendar, DateTime date, string currency)
    {
        var (money,tax,source) = calendar.Resolve(date);
        var gross = money.Get(currency);
        if (gross <= 0) throw new PricingUnavailable("Publish a positive type price before booking.");
        return new Night(0, date, gross, tax, IncludedTax(gross,tax), null, null, null,
            TypeKey:rate.Code, Tariff:rate.Id, TariffVersion:rate.Version, Source:source);
    }

    public static string VersionStamp(IEnumerable<Night> nights) => string.Join(",",
        nights.OrderBy(n => n.RoomId).Select(n => n.Tariff).Distinct().Select(id => id?.ToString("N") ?? "historical"));

    public static decimal IncludedTax(decimal gross, decimal percent) =>
        decimal.Round(gross * percent / (100m + percent), 2, MidpointRounding.AwayFromZero);

    // Commercial quotation only. Allocation, holds and physical overrides remain inventory concerns.
    public async Task<List<Night>> QuoteType(string key, DateTime start, DateTime end, string currency,
        string? planId = null, int guests = 1, string? ages = null)
    {
        if (start != start.Date || end != end.Date || end <= start || (end-start).Days > 366 ||
            currency is not ("USD" or "LKR") || guests is < 1 or > 10)
            throw new PricingUnavailable("Check dates, guests and currency.");
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access,"/Availability/Index"))
            throw new UnauthorizedAccessException();
        var type = await db.AccommodationTypes.AsNoTracking().SingleOrDefaultAsync(t => t.LegacyKey == key && !t.Retired);
        if (type == null || type.ActiveFrom > start || type.ActiveUntil < end ||
            !(await Current()).TryGetValue(key,out var rate))
            throw new PricingUnavailable("Type unavailable or missing published pricing.");
        var policy = (await new DeskPolicy(db).Read()).GetValueOrDefault(type.Id) ?? OccupancyRules.Default(type);
        void CheckOccupancy(int adults,int[] children)
        {
            var party = new DeskRequest(start,end,adults,children,0,currency,[]).Party();
            if (policy.Check(party,0,0,type.Adults,type.Children) != null)
                throw new PricingUnavailable("Review occupancy in the reservation builder.");
        }
        var calendar = RateCalendar.Read(rate);
        var nights = Enumerable.Range(0,(end-start).Days)
            .Select(i => Resolve(rate,calendar,start.AddDays(i),currency)).ToList();
        if (string.IsNullOrEmpty(planId))
        {
            if (guests > type.Adults || !string.IsNullOrWhiteSpace(ages))
                throw new PricingUnavailable("Check adult capacity or select a child rate plan.");
            CheckOccupancy(guests,[]);
            return nights;
        }
        var plan = await new PlanPricing(db).Resolve(planId, guests, ages, start, end, includeUnits: false, explain: true);
        if (plan == null) throw new PricingUnavailable("Select a current rate plan.");
        if (!plan.Plan.Terms.Types.Contains(type.Id))
            throw new PricingUnavailable($"{plan.Plan.Code} v{plan.Plan.Version} excludes this type. Check eligible types in Plans and restrictions.");
        if (plan.Adults > type.Adults || plan.Ages.Length > type.Children)
            throw new PricingUnavailable($"Type capacity is {type.Adults} adults and {type.Children} children. You entered {plan.Adults} adults and {plan.Ages.Length} children.");
        CheckOccupancy(plan.Adults,plan.Ages);
        return plan.Apply(nights,currency);
    }
}
