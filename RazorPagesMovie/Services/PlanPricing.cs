using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using System.Text.Json;
using System.Security.Cryptography;

namespace RazorPagesMovie.Services;

public record SoldPlan(Guid Id, string Code, int Version, string Name, string Meals, string Deposit,
    string Cancellation, int Adults, int[] Ages);
public record PlanQuote(RatePlan Plan, int Adults, int[] Ages, HashSet<int> Eligible)
{
    public SoldPlan Contract => new(Plan.Id, Plan.Code, Plan.Version, Plan.Terms.Name, Plan.Terms.Meals,
        Plan.Terms.Deposit, Plan.Terms.Cancellation, Adults, Ages);

    public List<Night> Apply(List<Night> nights, string currency)
    {
        var rules = Plan.Terms;
        var party = Math.Max(0, Adults - rules.IncludedAdults) * rules.ExtraAdult.Get(currency) +
            Ages.Sum(age => (age <= rules.YoungThrough ? rules.Young : rules.Child).Get(currency));
        var contract = new SoldPlan(Plan.Id,Plan.Code,Plan.Version,rules.Name,rules.Meals,rules.Deposit,
            rules.Cancellation,Adults,Ages);
        return nights.Select(n =>
        {
            var amount = (n.Date >= rules.From && n.Date < rules.Until ? rules.Seasonal : rules.Nightly).Get(currency);
            var basis = rules.Mode switch
            {
                "Absolute" => amount,
                "Percent" => decimal.Round(n.Gross * (1 + rules.Percent / 100m), 2, MidpointRounding.AwayFromZero) + amount,
                "Fixed" => n.Gross + (rules.Subtract ? -amount : amount),
                _ => throw new PricingUnavailable("Unknown rate calculation.")
            };
            if (basis <= 0) throw new PricingUnavailable("Plan adjustment exceeds the type price.");
            var gross = basis + party + rules.Meal.Get(currency);
            return n with { Gross = gross, Plan = contract, Supplement = gross - n.Gross,
                IncludedTax = TypePricing.IncludedTax(gross,n.TaxPercent) };
        }).ToList();
    }

    public static string Stamp(IEnumerable<Night> nights) => Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(nights.Select(n => new { n.RoomId, n.Date, n.Gross,
            n.TaxPercent, n.SeasonId, n.Tariff, n.TypeKey, n.Plan, n.Supplement }))));
}

public sealed class PlanPricing(RazorPagesMovieContext db)
{
    public IQueryable<RatePlan> Latest() => db.RatePlans.AsNoTracking().Where(p =>
        !db.RatePlans.Any(v => v.Code == p.Code && v.Version > p.Version));

    public async Task<PlanQuote?> Resolve(string key, int guests, string? children, DateTime start, DateTime end, bool includeUnits = true, bool explain = false, Agreement? agreement = null)
    {
        if (!db.RequiresPropertyScope || guests is < 1 or > 10 || !Guid.TryParse(key, out var id)) return null;
        var plan = await Latest().SingleOrDefaultAsync(p => p.Id == id && !p.Closed);
        PlanQuote? Reject(string message)
        {
            if (explain) throw new PricingUnavailable(message);
            return null;
        }
        if (plan == null) return Reject("Plan closed or superseded. Select the current published version.");
        if (plan.Terms.PartnerOnly && (includeUnits || !db.CanManageProperty) && agreement?.PlanId!=plan.Id)
            return Reject("Select an eligible trade agreement in the reservation builder.");
        var zone = db.HotelTimeZoneId;
        var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, zone).Date;
        var rules = plan.Terms;
        if (rules.Rejection(start,end,today) is string reason) return Reject(reason);
        var ages = new List<int>();
        if (!string.IsNullOrWhiteSpace(children))
            foreach (var value in children.Split(','))
            {
                if (!int.TryParse(value, out var age) || age is < 0 or > 17)
                    return Reject("Enter comma-separated child ages from 0 to 17.");
                if (ages.Count >= guests-1) return Reject("Include children in Guests and allow at least one adult.");
                ages.Add(age);
            }
        var adults = guests - ages.Count;

        if (!includeUnits) return new(plan, adults, ages.ToArray(), []);
        var eligible = rules.Types;
        var rooms = await (from u in db.AccommodationUnits join t in db.AccommodationTypes on u.TypeId equals t.Id
            where eligible.Contains(t.Id) && !u.Retired && !t.Retired
            select new { u.RoomId, Type=t, Adults=u.Adults ?? t.Adults, Children=u.Children ?? t.Children }).ToListAsync();
        var policies = await new DeskPolicy(db).Read();
        var party = new DeskRequest(start,end,adults,ages.ToArray(),0,"USD",[]).Party();
        var matches = rooms.Where(r => (policies.GetValueOrDefault(r.Type.Id) ?? OccupancyRules.Default(r.Type))
            .Fits(party,r.Adults,r.Children));
        return new(plan, adults, ages.ToArray(), matches.Select(r=>r.RoomId).ToHashSet());
    }

    public async Task<bool> Locked(int id)
    {
        if (!db.RequiresPropertyScope) return false;
        var data = await db.Revisions.Where(r => r.ReservationId == id).OrderByDescending(r => r.Id)
            .Select(r => r.Snapshot).FirstOrDefaultAsync();
        return data != null && JsonSerializer.Deserialize<StaySnapshot>(data)!.Nights.Any(n => n.Split || n.Plan != null || n.Allocation != null || n.Payer!=null);
    }
}
