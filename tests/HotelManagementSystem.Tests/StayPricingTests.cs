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
