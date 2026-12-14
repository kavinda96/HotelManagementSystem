using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public static class StayPricing
{
    // Existing assignments use zero until checkout. Only positive rates are new quotes.
    public static decimal Rate(Room room, string? currency, decimal locked = 0m) =>
        currency switch
        {
            "USD" => locked > 0 ? locked : room.PriceUSD,
            "LKR" => locked > 0 ? locked : room.Price,
            _ => 0m
        };

    // Compare the preview with the authoritative rates under the booking transaction.
    public static bool Matches(IFormCollection form, string? currency, Dictionary<int, decimal> rates)
        => rates.All(pair => decimal.TryParse(form[$"preview-{currency}-{pair.Key}"].ToString(),
            System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture,
            out var shown) && shown == pair.Value);

    public static decimal Charge(decimal rate, DateTime start, DateTime end)
    {
        int nights = (end.Date - start.Date).Days;
        if (rate < 0 || nights < 1) throw new ArgumentOutOfRangeException();
        return decimal.Round(rate * nights, 2, MidpointRounding.AwayFromZero);
    }
}
