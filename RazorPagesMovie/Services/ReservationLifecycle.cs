using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public enum ReservationAction { CheckIn, CheckOut, Finalize, Cancel }

public sealed class ReservationLifecycle(RazorPagesMovieContext context)
{
    public const int Booked = 0;
    public const int CheckedIn = 1;
    public const int CheckedOut = 2;
    public const int Finalized = 3;

    public static bool CanApply(int validity, int status, ReservationAction action) =>
        validity == 1 && status == (action switch
        {
            ReservationAction.CheckIn or ReservationAction.Cancel => Booked,
            ReservationAction.CheckOut => CheckedIn,
            ReservationAction.Finalize => CheckedOut,
            _ => -1
        });

    public static bool CanChangeStay(Reservations reservation) =>
        reservation.validity == 1 && reservation.status is Booked or CheckedIn;

    public static bool CanChangeBill(Reservations reservation) =>
        reservation.validity == 1 && reservation.status is Booked or CheckedIn or CheckedOut;

    public async Task<string?> ApplyAsync(int id, ReservationAction action)
    {
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var reservation = await context.Reservations.SingleOrDefaultAsync(row => row.Id == id);
            if (reservation == null || !CanApply(reservation.validity, reservation.status, action))
                return "The reservation no longer allows this action.";

            if (action == ReservationAction.Finalize)
            {
                var total = await context.BillingTransactions
                    .Where(bill => bill.InvoiceNo == id && bill.tranStatus == 1)
                    .SumAsync(bill => bill.ItemPrice * bill.ItemQty) ?? 0;
                reservation.TotalFinalAmount = total;
                reservation.TotalAmount = total - reservation.DiscountedPrice;
                reservation.status = Finalized;
            }
            else
            {
                var assignments = await context.RoomReservationcs
                    .Where(room => room.ResevationId == id && room.Status == 1).ToListAsync();
                if (action == ReservationAction.Cancel)
                {
                    reservation.validity = 2;
                    foreach (var assignment in assignments)
                        assignment.Status = 2;
                }
                else
                {
                    if (assignments.Count == 0 ||
                        assignments.Select(room => room.RoomId).Distinct().Count() != assignments.Count ||
                        assignments.Any(room => room.CheckOutDate.Date <= room.CheckInDate.Date))
                        return "The reservation needs valid room assignments before this action.";

                    if (action == ReservationAction.CheckIn)
                    {
                        var roomIds = assignments.Select(room => room.RoomId).ToList();
                        var today = ReservationBookingGuard.HotelToday();
                        if (assignments.Any(room => today < room.CheckInDate.Date || today >= room.CheckOutDate.Date) ||
                            await context.Room.CountAsync(room => roomIds.Contains(room.Id)) != roomIds.Count ||
                            await ReservationBookingGuard.OccupiedRooms(context).AnyAsync(room => roomIds.Contains(room.RoomId)))
                            return "Check-in requires assigned, unoccupied rooms within the booked stay dates.";

                        reservation.status = CheckedIn;
                        AddBill(id, $"Check In : Date: {reservation.CheckInDate:yyyy-MM-dd}");
                    }
                    else
                    {
                        var error = await CheckOutAsync(reservation, assignments);
                        if (error != null)
                            return error;
                    }
                }
            }

            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (Exception exception) when (ReservationBookingGuard.IsConcurrencyConflict(exception))
        {
            return "Another request changed the reservation. Refresh and try again.";
        }
    }

    public async Task<string?> ChangeCheckoutAsync(int id, DateTime newCheckout)
    {
        newCheckout = newCheckout.Date;
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var reservation = await context.Reservations.SingleOrDefaultAsync(row => row.Id == id);
            if (reservation == null || !CanChangeStay(reservation))
                return "The reservation no longer allows date changes.";

            var assignments = await context.RoomReservationcs
                .Where(room => room.ResevationId == id && room.Status == 1).ToListAsync();
            if (newCheckout <= reservation.CheckInDate.Date ||
                (reservation.status == CheckedIn && newCheckout < ReservationBookingGuard.HotelToday()) ||
                assignments.Count == 0 || assignments.Any(room => room.CheckInDate.Date >= newCheckout))
                return "Select a valid checkout date after check-in.";

            foreach (var room in assignments)
            {
                if (await ReservationBookingGuard.HasConflictAsync(context, [room.RoomId],
                    room.CheckInDate, newCheckout, id))
                    return "One or more rooms are booked for the requested dates.";
            }

            reservation.ExpectedCheckOutDate = newCheckout;
            foreach (var room in assignments)
                room.CheckOutDate = newCheckout;
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (Exception exception) when (ReservationBookingGuard.IsConcurrencyConflict(exception))
        {
            return "Another request changed the reservation. Refresh and try again.";
        }
    }

    private async Task<string?> CheckOutAsync(Reservations reservation, List<RoomReservationcs> assignments)
    {
        if (reservation.DiscountRate is < 0 or > 100)
            return "Set a discount between 0 and 100 before checkout.";

        var roomIds = assignments.Select(room => room.RoomId).ToList();
        var rooms = await context.Room.Where(room => roomIds.Contains(room.Id)).ToDictionaryAsync(room => room.Id);
        if (rooms.Count != roomIds.Count)
            return "One or more assigned rooms are missing.";

        decimal charge = 0;
        foreach (var assignment in assignments)
        {
            var room = rooms[assignment.RoomId];
            assignment.roomPrice = reservation.SelectedCurrency == "USD" ? room.PriceUSD : room.Price;
            charge += assignment.roomPrice * (assignment.CheckOutDate.Date - assignment.CheckInDate.Date).Days;
        }

        var nights = (reservation.ExpectedCheckOutDate.Date - reservation.CheckInDate.Date).Days;
        reservation.status = CheckedOut;
        reservation.RealCheckOutDate = ReservationBookingGuard.HotelToday();
        reservation.DiscountedPrice = 0;

        if (reservation.IsThirdPartyBooking)
        {
            AddBill(reservation.Id, "Check out : 3rd Party Booking", 0);
            return null;
        }

        AddBill(reservation.Id, $"Checkout:Charges for {nights} days stay", charge);
        if (reservation.DiscountRate > 0)
        {
            reservation.DiscountedPrice = -decimal.Round(charge * reservation.DiscountRate / 100, 2,
                MidpointRounding.AwayFromZero);
            AddBill(reservation.Id, $"Discounted Price {reservation.DiscountRate}%", reservation.DiscountedPrice);
        }
        return null;
    }

    private void AddBill(int id, string description, decimal? amount = null)
    {
        context.BillingTransactions.Add(new Bill
        {
            InvoiceNo = id, Category = "3", Description = description,
            ItemPrice = amount, ItemQty = amount.HasValue ? 1 : null
        });
    }
}
