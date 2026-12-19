using System;
using System.Text.Json;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;

public class ReservationAmountsTests
{
    private static ReservationViewModel Stay() => new()
    {
        CheckInDate = new DateTime(2030, 1, 1), ExpectedCheckOutDate = new DateTime(2030, 1, 3),
        SelectedCurrency = "USD", SelectedRooms = "3,4", TotalAmount = 0
    };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void OpenStayUsesAcceptedNightlyGross(int status)
    {
        var stay = Stay();
        stay.Status = status;
        Night Price(int room,int offset,decimal gross) =>
            new(room,stay.CheckInDate.AddDays(offset),gross,0,0,null,null,null);
        var snapshot = new StaySnapshot(stay.CheckInDate,stay.ExpectedCheckOutDate,"USD",4,
            false,null,0,0,1,0,[Price(3,0,35),Price(4,0,35),Price(3,1,40),Price(4,1,40)]);
        var json = JsonSerializer.Serialize(snapshot);
        stay.BookingValue = ReservationAmounts.Accepted(stay,json);
        Assert.Equal(150m,stay.DisplayAmount);
        Assert.Equal("Booking value",stay.AmountLabel);
        stay.SelectedCurrency = "LKR";
        Assert.Null(ReservationAmounts.Accepted(stay,json));
    }

    [Fact]
    public void FinalAmountIncludesAnyPostedDiscount()
    {
        var stay = Stay();
        stay.Status = ReservationLifecycle.Finalized;
        stay.BookingValue = 150;
        stay.TotalAmount = 180;
        stay.TotalFinalAmount = 165;
        Assert.Equal(165m,stay.DisplayAmount);
        Assert.Equal("Final amount",stay.AmountLabel);
        stay.TotalFinalAmount = 0;
        Assert.Equal(0m,stay.DisplayAmount);
    }

    [Fact]
    public void LegacyRatesRequireCompleteAssignments()
    {
        var stay = Stay();
        RoomReservationcs Room(int id) => new() { RoomId=id,roomPrice=35,
            CheckInDate=stay.CheckInDate,CheckOutDate=stay.ExpectedCheckOutDate };
        Assert.Equal(140m,ReservationAmounts.Legacy(stay,[Room(3),Room(4)]));
        Assert.Null(ReservationAmounts.Legacy(stay,[Room(3)]));
        Assert.Null(ReservationAmounts.Accepted(stay,"{}"));
    }
}
