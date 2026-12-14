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
    {
        var price = new Money { USD = 50, LKR = 15000 };
        if (expected == 0) Assert.Throws<ArgumentException>(() => price.Get(currency!));
        else Assert.Equal(expected, price.Get(currency!));
    }

    [Fact]
    public void CrossYearKeepsBookedRateAndExcludesDeparture()
    {
        const decimal rate = 52.25m;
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
        var date = new DateTime(2030,12,31);
        var season = new Money { USD = 110, LKR = 33000 };
        var calendar = new RateCalendar { Base = new Money { USD = 80, LKR = 24000 },
            Windows = [new(date,date.AddDays(1),season,10)] };
        var version = RateCalendar.Publish("Twin",1,calendar,"test");
        var fx = new ExchangeRate { Id = 3, ExchangeRateName = "USD", ExchangeRateAmount = 300 };
        var night = TypePricing.Resolve(version,calendar,date,"USD") with
            { RoomId = 17, LkrPerUsd = fx.ExchangeRateAmount, ExchangeRateId = fx.Id };
        season.USD = 200;
        fx.ExchangeRateAmount = 400;
        Assert.Equal(110m, night.Gross);
        Assert.Equal(10m, night.IncludedTax);
        Assert.Equal(300m, night.LkrPerUsd);
        Assert.Equal(version.Id, night.Tariff);
        Assert.Equal(3, night.ExchangeRateId);
        var regular = TypePricing.Resolve(version,calendar,date.AddDays(1),"USD") with { RoomId = 17 };
        Assert.Null(regular.LkrPerUsd);
        Assert.Equal(190m, StayBook.Totals([night, regular])[17]);
    }
}
