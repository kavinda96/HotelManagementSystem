using RazorPagesMovie.Models;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class ReservationLifecycleTests
{
    [Theory]
    [InlineData(0, ReservationAction.CheckIn, true)]
    [InlineData(0, ReservationAction.CheckOut, false)]
    [InlineData(0, ReservationAction.Finalize, false)]
    [InlineData(0, ReservationAction.Cancel, true)]
    [InlineData(1, ReservationAction.CheckIn, false)]
    [InlineData(1, ReservationAction.CheckOut, true)]
    [InlineData(1, ReservationAction.Cancel, false)]
    [InlineData(2, ReservationAction.CheckOut, false)]
    [InlineData(2, ReservationAction.Finalize, true)]
    [InlineData(3, ReservationAction.Cancel, false)]
    [InlineData(3, ReservationAction.Finalize, false)]
    public void ValidReservationPermitsOnlyTheApplicableTransition(int status, ReservationAction action, bool expected)
    {
        Assert.Equal(expected, ReservationLifecycle.CanApply(1, status, action));
        Assert.False(ReservationLifecycle.CanApply(2, status, action));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(1, true, true)]
    [InlineData(2, false, true)]
    [InlineData(3, false, false)]
    public void StayAndBillEditsAreClosedAtTheAppropriateStep(int status, bool stay, bool bill)
    {
        var reservation = new Reservations { status = status };
        Assert.Equal(stay, ReservationLifecycle.CanChangeStay(reservation));
        Assert.Equal(bill, ReservationLifecycle.CanChangeBill(reservation));
        reservation.validity = 2;
        Assert.False(ReservationLifecycle.CanChangeStay(reservation));
        Assert.False(ReservationLifecycle.CanChangeBill(reservation));
    }
}
