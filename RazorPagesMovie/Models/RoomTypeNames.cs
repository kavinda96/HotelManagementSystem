using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Models;

public static class RoomTypeNames
{
    // Decode only identifiers already in use by this property. Never seed new hotels.
    private static readonly IReadOnlyDictionary<string, string> Options = new Dictionary<string, string>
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

    public const string Prefix = "ROOMTYPE:";
    public static async Task<Dictionary<string, string>> Load(RazorPagesMovieContext db)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var code in await db.Room.AsNoTracking().Select(r => r.RoomType).ToListAsync())
            if (!string.IsNullOrWhiteSpace(code))
                names[code] = Options.GetValueOrDefault(code, code);
        var rows = await db.SysPara.AsNoTracking().Where(s => s.Key.StartsWith(Prefix)).ToListAsync();
        foreach (var row in rows)
            names[row.Key[Prefix.Length..]] = row.Value;
        return names.OrderBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase).ToDictionary();
    }

    public static string Display(IReadOnlyDictionary<string,string> names, string? code) =>
        string.IsNullOrWhiteSpace(code) ? "Unclassified" : names.GetValueOrDefault(code, code);
}
