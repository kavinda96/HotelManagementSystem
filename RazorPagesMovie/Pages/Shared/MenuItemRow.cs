namespace RazorPagesMovie.Pages.Shared;

public sealed record MenuItemRow(int Id, string? Name, int? Code, string Type,
    string? Description, decimal Price, decimal PriceUSD, int? Availability);
