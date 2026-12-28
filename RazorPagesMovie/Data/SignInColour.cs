using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Data;

// Anonymous branding is deployment-wide. Never select a hotel from login input.
public static class SignInColour
{
    public static async Task<string?> ReadAsync(RazorPagesMovieContext db, string? code, CancellationToken aborted)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var hotels = db.Set<Hotel>().AsNoTracking();
            if (!string.IsNullOrWhiteSpace(code))
                hotels = hotels.Where(h => h.Code == code);

            var matches = await hotels.Select(h => new { h.TenantId, h.Id })
                .Take(2).ToListAsync(timeout.Token);
            if (matches.Count != 1) return null;

            var hotel = matches[0];
            var hex = await db.Database.SqlQuery<string>($"""
                SELECT COALESCE(JSON_VALUE(Document, '$.DeskColour'), '') AS [Value]
                FROM dbo.StaffControl
                WHERE TenantId = {hotel.TenantId} AND HotelId = {hotel.Id}
                """).SingleOrDefaultAsync(timeout.Token);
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
