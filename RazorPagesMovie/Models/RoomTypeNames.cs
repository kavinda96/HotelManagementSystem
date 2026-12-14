namespace RazorPagesMovie.Models;

public static class RoomTypeNames
{
    public static readonly IReadOnlyDictionary<string, string> Options = new Dictionary<string, string>
    {
        ["1"] = "Standard Double",
        ["2"] = "Standard Triple",
        ["3"] = "Deluxe A/C Double",
        ["4"] = "Deluxe A/C Triple",
        ["5"] = "Deluxe A/C Double Sea View Common Balcony",
        ["6"] = "Deluxe A/C Triple Sea View Common Balcony",
        ["7"] = "Deluxe A/C Double Sea View Private Balcony",
        ["8"] = "Deluxe A/C Triple Sea View Private Balcony"
    };

    public static string Display(string? code) =>
        string.IsNullOrWhiteSpace(code) ? "Unclassified" : Options.GetValueOrDefault(code, code);
}
