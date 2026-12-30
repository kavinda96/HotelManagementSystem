using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Data;

// Prefer the verified staff address, then deployment branding. Never select a hotel from login input.
public static class SignInColour
{
    public sealed record Branding(string Colour,string? LanguageCode);
    public static async Task<string?> ReadAsync(RazorPagesMovieContext db, string? code, CancellationToken aborted, WorkspaceText? text=null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var hotels = db.Set<Hotel>().AsNoTracking();
            if (db.Address is {} address)
                hotels = hotels.Where(h => h.TenantId == address.TenantId && h.Id == address.HotelId);
            else if (!string.IsNullOrWhiteSpace(code))
                hotels = hotels.Where(h => h.Code == code);

            var matches = await hotels.Select(h => new { h.TenantId, h.Id })
                .Take(2).ToListAsync(timeout.Token);
            if (matches.Count != 1) return null;

            var hotel = matches[0];
            var branding = await db.Database.SqlQuery<Branding>($"""
                SELECT COALESCE(JSON_VALUE(Document, '$.DeskColour'), '') AS Colour, JSON_VALUE(Document, '$.DeskLanguage') AS LanguageCode
                FROM dbo.StaffControl
                WHERE TenantId = {hotel.TenantId} AND HotelId = {hotel.Id}
                """).SingleOrDefaultAsync(timeout.Token);
            text?.SetSignInLanguage(branding?.LanguageCode);
            var hex=branding?.Colour;
            return hex is { Length: 7 } && hex[0] == '#' && hex.Skip(1).All(Uri.IsHexDigit)
                ? hex : null;
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException or OperationCanceledException or TimeoutException)
        {
            // An unavailable or uninitialised branding store must not block sign-in.
            return null;
        }
    }
}
