using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RazorPagesMovie.Models;

[Index("TenantId", "HotelId", nameof(Code), nameof(Version), IsUnique = true)]
public sealed class RatePlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(24)] public string Code { get; set; } = "";
    public int Version { get; set; }
    public bool Closed { get; set; }
    public string Rules { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime PublishedUtc { get; set; } = DateTime.UtcNow;
    public PlanTerms Terms => JsonSerializer.Deserialize<PlanTerms>(Rules)!;
}

public sealed class PlanTerms
{
    public bool PartnerOnly { get; set; }
    [Required, MaxLength(80)] public string Name { get; set; } = "";
    [Required, MaxLength(120)] public string Meals { get; set; } = "";
    [Required, MaxLength(400)] public string Cancellation { get; set; } = "";
    [Required, MaxLength(400)] public string Deposit { get; set; } = "";
    [Range(1,10)] public int IncludedAdults { get; set; } = 2;
    [Range(0,17)] public int YoungThrough { get; set; } = 5;
    // Historical plan metadata only. Accommodation sets the child age limit.
    [Range(1,17)] public int ChildThrough { get; set; } = 12;
    [Range(1,366)] public int Minimum { get; set; } = 1;
    [Range(1,366)] public int Maximum { get; set; } = 366;
    [Range(0,3650)] public int Lead { get; set; }
    [Range(0,3650)] public int Advance { get; set; } = 3650;
    public Guid[] Types { get; set; } = [];
    public string Mode { get; set; } = "Fixed";
    public decimal Percent { get; set; }
    public bool Subtract { get; set; }
    public Money Meal { get; set; } = new();
    public Money Nightly { get; set; } = new();
    public Money ExtraAdult { get; set; } = new();
    public Money Young { get; set; } = new();
    public Money Child { get; set; } = new();
    public DateTime? From { get; set; }
    public DateTime? Until { get; set; }
    public Money Seasonal { get; set; } = new();
    public bool StopSell { get; set; }
    public bool NoArrival { get; set; }
    public bool NoDeparture { get; set; }

    public bool Valid() => Mode is "Absolute" or "Fixed" or "Percent" &&
        Percent is > -100 and <= 1000 && decimal.Round(Percent,2) == Percent &&
        (Mode == "Percent" || Percent == 0) && (Mode == "Fixed" || !Subtract) &&
        (Mode != "Absolute" || Nightly.USD > 0 && Nightly.LKR > 0 &&
            (From == null || Seasonal.USD > 0 && Seasonal.LKR > 0)) &&
        Meal.Valid() && Minimum <= Maximum && Lead <= Advance && YoungThrough is >= 0 and <= 17 &&
        (From == null && Until == null && !StopSell && !NoArrival && !NoDeparture && Seasonal == new Money()
         || From < Until && From == From?.Date && Until == Until?.Date) &&
        new[] { Nightly, ExtraAdult, Young, Child, Seasonal }.All(m => m.Valid());

    public bool Allows(DateTime start, DateTime end, DateTime today) => Rejection(start,end,today) == null;

    public string? Rejection(DateTime start, DateTime end, DateTime today)
    {
        int days = (end-start).Days, lead = (start-today).Days;
        if (days < Minimum || days > Maximum) return $"This plan requires {Minimum}–{Maximum} nights. You selected {days}.";
        if (lead < Lead || lead > Advance) return $"Book {Lead}–{Advance} days ahead. Property date is {today:yyyy-MM-dd}, arrival is {start:yyyy-MM-dd}.";
        if (StopSell && start < Until && end > From) return "Sales are closed for one or more selected nights.";
        if (NoArrival && start >= From && start < Until) return "This plan is closed to arrivals on the selected date.";
        if (NoDeparture && end >= From && end < Until) return "This plan is closed to departures on the selected date.";
        return null;
    }
}
public sealed record Money
{
    public decimal USD { get; set; }
    public decimal LKR { get; set; }
    public bool Valid() => new[]{ USD, LKR }.All(x => x >= 0 && x <= 99999999 && decimal.Round(x,2) == x);
    public decimal Get(string currency) => currency switch { "USD" => USD, "LKR" => LKR, _ => throw new ArgumentException(nameof(currency)) };
}
