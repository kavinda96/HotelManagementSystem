using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class StayPricingTests
{
    [Theory]
    [InlineData("USD", 50)]
    [InlineData("LKR", 15000)]
    [InlineData("EUR", 0)]
    [InlineData(null, 0)]
    public void SelectsOnlySupportedCurrency(string? currency, int expected)
        => Assert.Equal(expected, StayPricing.Rate(new Room { PriceUSD = 50, Price = 15000 }, currency));

    [Fact]
    public void CrossYearKeepsBookedRateAndExcludesDeparture()
    {
        var rate = StayPricing.Rate(new Room { PriceUSD = 200 }, "USD", 52.25m);
        var arrival = new DateTime(2026, 12, 30);
        Assert.Equal(209m, StayPricing.Charge(rate, arrival, new DateTime(2027, 1, 3)));
        Assert.Throws<ArgumentOutOfRangeException>(() => StayPricing.Charge(rate, arrival, arrival));
    }
}

public class CommercialPricingTests
{
    [Fact]
    public void NightCapturesInclusiveTaxAndFxWithoutAddingTaxTwice()
    {
        var season = new Season { Id = 2, USD = 110, LKR = 33000, IncludedTaxPercent = 10 };
        var fx = new ExchangeRate { Id = 3, ExchangeRateName = "USD", ExchangeRateAmount = 300 };
        var night = StayBook.Price(17, new DateTime(2030, 12, 31), 80, "USD", season, fx);
        season.USD = 200;
        fx.ExchangeRateAmount = 400;
        Assert.Equal(110m, night.Gross);
        Assert.Equal(10m, night.IncludedTax);
        Assert.Equal(300m, night.LkrPerUsd);
        Assert.Equal(2, night.SeasonId);
        Assert.Equal(3, night.ExchangeRateId);
        var regular = StayBook.Price(17, night.Date.AddDays(1), 80, "USD", null, null);
        Assert.Null(regular.LkrPerUsd);
        Assert.Equal(190m, StayBook.Totals([night, regular])[17]);
    }
}
