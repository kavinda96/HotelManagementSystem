using System;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class HotelDateTests
{
    [Fact]
    public void SqlUtcHistoryUsesThePropertyOffset()
    {
        var sql = new DateTime(2026, 12, 16, 14, 15, 0);
        Assert.Equal("16 Dec 2026 · 19:45 UTC+05:30", HotelClock.Display(sql, "Asia/Colombo"));
        Assert.Equal("16 Dec 2026 · 14:15 UTC+00:00", HotelClock.Display(sql, "UTC"));
        Assert.True(HotelClock.TryCutoff(sql.AddMinutes(330), "Asia/Colombo", out var utc));
        Assert.Equal(sql, utc);
        Assert.Equal(DateTimeKind.Utc, utc.Kind);
        Assert.Throws<InvalidOperationException>(() => HotelClock.Zone("Invalid/Zone"));
    }

    [Fact]
    public void RejectsSkippedAndRepeatedLocalCutoffs()
    {
        Assert.False(HotelClock.TryCutoff(new DateTime(2026, 3, 8, 2, 30, 0), "America/New_York", out _));
        Assert.False(HotelClock.TryCutoff(new DateTime(2026, 11, 1, 1, 30, 0), "America/New_York", out _));
    }

    [Theory]
    [InlineData("Asia/Colombo", 18, 29, 15)]
    [InlineData("Asia/Colombo", 18, 30, 16)]
    [InlineData("Asia/Colombo", 22, 9, 16)]
    [InlineData("UTC", 22, 9, 15)]
    public void ArrivalDayUsesPropertyMidnight(string zone, int hour, int minute, int day)
    {
        var utc = new DateTime(2026, 12, 15, hour, minute, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 12, day), ReservationBookingGuard.HotelLocalTime(utc, zone).Date);
    }
}
