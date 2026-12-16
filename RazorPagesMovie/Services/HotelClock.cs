using System.Globalization;

namespace RazorPagesMovie.Services;

public static class HotelClock
{
    public static TimeZoneInfo Zone(string id)
    {
        if (string.IsNullOrWhiteSpace(id) ||
            (id != "UTC" && !TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out _)) ||
            !TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            throw new InvalidOperationException("Configure a valid hotel time zone such as Asia/Colombo.");
        return zone;
    }

    // SQL datetime2 drops Kind. Only pass fields whose storage contract is UTC.
    public static string Display(DateTime utc, string zoneId) =>
        Display(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)), zoneId);

    public static string Display(DateTimeOffset instant, string zoneId) =>
        TimeZoneInfo.ConvertTime(instant, Zone(zoneId))
            .ToString("dd MMM yyyy · HH:mm 'UTC'zzz", CultureInfo.InvariantCulture);

    public static bool TryCutoff(DateTime wallTime, string zoneId, out DateTime utc)
    {
        utc = default;
        var zone = Zone(zoneId);
        if (wallTime.Kind != DateTimeKind.Unspecified || wallTime == default ||
            zone.IsInvalidTime(wallTime) || zone.IsAmbiguousTime(wallTime))
            return false;
        utc = TimeZoneInfo.ConvertTimeToUtc(wallTime, zone);
        return true;
    }
}
