using System;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class HotelDateTests
{
    [Theory]
    [InlineData(0,1,"2026-12-17T01:30")]
    [InlineData(1,6,"2026-12-17T06:30")]
    [InlineData(2,24,"2026-12-18T00:30")]
    [InlineData(7,48,"2026-12-19T00:30")]
    public void SuggestByHotelDay(int days,int hours,string expected)
    {
        var now=new DateTime(2026,12,16,19,0,0,DateTimeKind.Utc);
        var window=ExpiryWindow.For(now,new DateTime(2026,12,17).AddDays(days),"Asia/Colombo",48)!;
        Assert.Equal(hours,window.Hours);
        Assert.Equal(expected,window.Suggested);
    }

    [Fact]
    public void ArrivalAndOriginalLimitBoundExtensions()
    {
        var now=new DateTime(2026,12,16,23,45,0,DateTimeKind.Utc);
        Assert.Equal("2026-12-16T23:59",ExpiryWindow.For(now,now.Date,"UTC",48)!.Suggested);
        Assert.Null(ExpiryWindow.For(now,now.Date.AddDays(7),"UTC",2,now.AddHours(-1),now.AddHours(1)));
        Assert.Equal("2026-12-17T00:45",ExpiryWindow.For(now,now.Date.AddDays(7),"UTC",2,now.AddHours(-1),now.AddMinutes(5))!.Suggested);
    }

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
