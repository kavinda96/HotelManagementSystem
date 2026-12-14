using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using System.Text.Json;
using Xunit;

namespace HotelManagementSystem.Tests;

public class PlanPricingTests
{
    private static readonly DateTime Start = new(2031, 1, 10);

    [Fact]
    public void StayAndLeadBoundsAreInclusive()
    {
        var p = new PlanTerms { Minimum = 2, Maximum = 4, Lead = 3, Advance = 8 };
        Assert.True(p.Allows(Start, Start.AddDays(2), Start.AddDays(-3)));
        Assert.True(p.Allows(Start, Start.AddDays(4), Start.AddDays(-8)));
        Assert.False(p.Allows(Start, Start.AddDays(1), Start.AddDays(-3)));
        Assert.False(p.Allows(Start, Start.AddDays(5), Start.AddDays(-3)));
        Assert.False(p.Allows(Start, Start.AddDays(2), Start.AddDays(-2)));
        Assert.False(p.Allows(Start, Start.AddDays(2), Start.AddDays(-9)));
    }

    [Fact]
    public void ClosuresUseArrivalDepartureOrOccupiedNights()
    {
        var p = new PlanTerms { From = Start, Until = Start.AddDays(2), StopSell = true };
        var today = Start.AddDays(-5);
        Assert.True(p.Allows(today, Start, today));
        Assert.False(p.Allows(today, Start.AddDays(3), today));
        Assert.True(p.Allows(Start.AddDays(2), Start.AddDays(3), today));
        p.StopSell = false;
        p.NoDeparture = true;
        Assert.False(p.Allows(today, Start, today));
        Assert.True(p.Allows(today, Start.AddDays(2), today));
        p.NoArrival = true;
        Assert.False(p.Allows(Start, Start.AddDays(3), today));
        Assert.True(p.Allows(today, Start.AddDays(3), today));
    }

    [Fact]
    public void MixedSeasonAndBothAgeBandsIncludeTaxAndKeepCurrencyIndependent()
    {
        var rules = new PlanTerms
        {
            From = Start, Until = Start.AddDays(1), IncludedAdults = 1,
            Seasonal = new() { USD = 20, LKR = 6000 }, Nightly = new() { USD = 10, LKR = 3000 },
            Young = new() { USD = 1, LKR = 300 }, Child = new() { USD = 4, LKR = 1200 },
            ExtraAdult = new() { USD = 5, LKR = 1500 }
        };
        Assert.True(rules.Valid());
        var plan = new RatePlan { Rules = JsonSerializer.Serialize(rules) };
        var quote = new PlanQuote(plan, 2, [5, 6], [1]);
        var n = new Night(1, Start, 100, 10, 9.09m, 1, null, null);
        var usd = quote.Apply([n, n with { Date = Start.AddDays(1) }], "USD");
        Assert.Equal(250m, usd.Sum(x => x.Gross));
        Assert.Equal(11.82m, usd[0].IncludedTax);
        Assert.Equal(39000m, quote.Apply([n with { Gross = 30000 }], "LKR").Single().Gross);
        Assert.NotEqual(PlanQuote.Stamp(usd), PlanQuote.Stamp(usd.AsEnumerable().Reverse()));
        rules.YoungThrough = rules.ChildThrough;
        Assert.False(rules.Valid());
        Assert.False(new Money { USD = 0.001m }.Valid());
    }
}
