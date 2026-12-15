using System;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class HotelDateTests
{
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
