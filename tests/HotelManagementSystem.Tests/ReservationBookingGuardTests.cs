using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public class ReservationBookingGuardTests
{
    [Theory]
    [InlineData("2026-12-10", "2026-12-11", true)]
    [InlineData("2026-12-10", "2026-12-10", false)]
    [InlineData("2026-12-11", "2026-12-10", false)]
    [InlineData("2026-02-30", "2026-03-01", false)]
    [InlineData("", "2026-12-11", false)]
    [InlineData("10/12/2026", "2026-12-11", false)]
    [InlineData("2026-12-10", "", false)]
    public void ValidatesHotelDates(string checkIn, string checkOut, bool expected)
    {
        Assert.Equal(expected, ReservationBookingGuard.TryReadDates(checkIn, checkOut, out _, out _));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("1,2,3", true)]
    [InlineData("1,1", false)]
    [InlineData("0", false)]
    [InlineData("-1", false)]
    [InlineData("1,abc", false)]
    [InlineData("1,", false)]
    [InlineData("", false)]
    public void ValidatesRoomIds(string input, bool expected)
    {
        Assert.Equal(expected, ReservationBookingGuard.TryReadRoomIds(input, out _));
    }

    [Fact]
    public void ReturnsSelectedIds()
    {
        Assert.True(ReservationBookingGuard.TryReadRoomIds("2,5", out var ids));
        Assert.Equal(new[] { 2, 5 }, ids);
    }
}
