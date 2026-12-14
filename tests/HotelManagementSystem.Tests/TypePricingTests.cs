using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using System.Text.Json;
using Xunit;

namespace HotelManagementSystem.Tests;

public class TypePricingTests
{
    private static Money Pair(decimal usd) => new() { USD = usd, LKR = usd * 300 };

    [Fact]
    public void DateBeatsSeasonThenConfiguredWeekendThenBase()
    {
        var fri = new DateTime(2030,1,4);
        var calendar = new RateCalendar { Base = Pair(100), Weekend = Pair(125), WeekendDays = [DayOfWeek.Friday],
            Windows = [new(fri.AddDays(6), fri.AddDays(10), Pair(150),10),
                       new(fri.AddDays(8), fri.AddDays(9), Pair(190), 5)] };
        Assert.True(calendar.Valid());
        Assert.Equal(125m,calendar.Resolve(fri).Amount.USD);
        Assert.Equal(100m,calendar.Resolve(fri.AddDays(1)).Amount.USD);
        Assert.Equal(150m,calendar.Resolve(fri.AddDays(7)).Amount.USD);
        Assert.Equal(190m,calendar.Resolve(fri.AddDays(8)).Amount.USD);
        Assert.Equal(100m,calendar.Resolve(fri.AddDays(10)).Amount.USD);
        calendar.Windows.Add(new(fri,fri.AddDays(9),Pair(200),0));
        Assert.False(calendar.Valid());
    }

    [Theory]
    [InlineData("Absolute", 88, 0, 93)]
    [InlineData("Percent", 0, -10, 95)]
    [InlineData("Fixed", 15, 0, 120)]
    public void CalculationIncludesMealOnce(string mode,int amount,int percent,int expected)
    {
        var terms = new PlanTerms { Mode = mode, Percent = percent, Nightly = Pair(amount), Meal = Pair(5) };
        var plan = new RatePlan { Rules = JsonSerializer.Serialize(terms) };
        var quote = new PlanQuote(plan,2,[],[]);
        var cal = new RateCalendar { Base = Pair(100) };
        var row = RateCalendar.Publish("Twin",1,cal,"test");
        foreach (var currency in new[]{"USD","LKR"})
        {
            var night = TypePricing.Resolve(row,cal,new DateTime(2030,1,1),currency);
            Assert.Equal(Pair(expected).Get(currency),quote.Apply([night],currency).Single().Gross);
        }
    }

    [Fact]
    public void IncompletePricesFailClosed()
    {
        Assert.Throws<ArgumentException>(() => RateCalendar.Publish("Suite",1,
            new RateCalendar { Base = new Money { USD = 10 } },"test"));
    }
}