using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public enum ReservationAction { CheckIn, CheckOut, Finalize, Cancel, EarlyCheckIn }

public sealed class ReservationLifecycle(RazorPagesMovieContext context)
{
    public const int Booked = 0;
    public const int CheckedIn = 1;
    public const int CheckedOut = 2;
    public const int Finalized = 3;

    public static bool CanApply(int validity, int status, ReservationAction action) =>
        validity == 1 && status == (action switch
        {
            ReservationAction.CheckIn or ReservationAction.EarlyCheckIn or ReservationAction.Cancel => Booked,
            ReservationAction.CheckOut => CheckedIn,
            ReservationAction.Finalize => CheckedOut,
            _ => -1
        });

    public static bool CanChangeStay(Reservations reservation) =>
        reservation.validity == 1 && reservation.status is Booked or CheckedIn;

    public static bool CanChangeBill(Reservations reservation) =>
        reservation.validity == 1 && reservation.status is Booked or CheckedIn or CheckedOut;

    public async Task<string?> ApplyAsync(int id, ReservationAction action, int approvedNights = 0, decimal approvedCharge = 0, Func<Task>? review = null)
    {
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            // Take the same property lock as the cashier before reading the stay.
            var journal=new FinancialDesk(context);
            if(action==ReservationAction.Finalize) await journal.PrepareInvoice(id);
            var reservation = await context.Reservations.SingleOrDefaultAsync(row => row.Id == id);
            if (reservation == null || !CanApply(reservation.validity, reservation.status, action))
                return "The reservation no longer allows this action.";

            if (action == ReservationAction.Finalize)
            {
                var total = await context.BillingTransactions
                    .Where(bill => bill.InvoiceNo == id && bill.tranStatus == 1)
                    .SumAsync(bill => bill.ItemPrice * bill.ItemQty) ?? 0;
                if(context.RequiresPropertyScope)
                {
                    var remaining=await journal.CheckoutDue(reservation,total);
                    if(remaining>0) return $"Receive the outstanding {reservation.SelectedCurrency} {remaining:N2} before finalizing.";
                    if(remaining<0) return $"Resolve the credit of {reservation.SelectedCurrency} {-remaining:N2} before finalizing.";
                }
                reservation.TotalFinalAmount = total;
                reservation.TotalAmount = total - reservation.DiscountedPrice;
                reservation.status = Finalized;
                await journal.Invoice(reservation);
            }
            else
            {
                var assignments = await context.RoomReservationcs
                    .Where(room => room.ResevationId == id && room.Status == 1).ToListAsync();
                if (action == ReservationAction.Cancel)
                {
                    if(review!=null) await review();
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

                    if (action is ReservationAction.CheckIn or ReservationAction.EarlyCheckIn)
                    {
                        bool early = action == ReservationAction.EarlyCheckIn;
                        if (early && await new PlanPricing(context).Locked(id)) return "Rebook to change contracted plan dates.";
                        if (early && !context.CanManageProperty)
                            return "A manager must approve early check-in.";
                        var roomIds = assignments.Select(room => room.RoomId).ToList();
                        await new DeskPolicy(context).CheckArrival(reservation,roomIds);
                        var today = ReservationBookingGuard.HotelToday(context);
                        var arrival = reservation.CheckInDate.Date;
                        var departure = reservation.ExpectedCheckOutDate.Date;
                        var split=context.RequiresPropertyScope && await SplitStay.Exists(context,id);
                        if(split)
                        {
                            await SplitStay.Locked(context,reservation,assignments);
                            if(early) return "Early check-in is unavailable for a split stay.";
                            var first=assignments.MinBy(a=>a.CheckInDate)!;
                            if(today>=first.CheckOutDate) return "The first room segment has ended. Review the stay before check-in.";
                            roomIds=[first.RoomId];
                            departure=first.CheckOutDate;
                        }
                        if (!split && assignments.Any(a => a.CheckInDate.Date != arrival || a.CheckOutDate.Date != departure))
                            return "Room dates differ from the reservation. Review the assignments.";
                        if (today >= departure)
                            return $"The booked stay ended on {departure:dd MMM yyyy}.";
                        if (today < arrival && !early)
                            return $"Arrival is booked for {arrival:dd MMM yyyy}. Early check-in requires manager approval.";
                        if (early && today >= arrival)
                            return "Refresh the booking and use regular check-in.";
                        var rooms = await context.Room.Where(r => roomIds.Contains(r.Id) && r.IsAvailable == 1)
                            .ToDictionaryAsync(r => r.Id);
                        if (rooms.Count != roomIds.Count)
                            return "An assigned room is missing or unavailable. Review the room assignment.";
                        var inventory = new LinkedInventory(context);
                        var sold = await inventory.ProductFor(id);
                        if(context.RequiresPropertyScope && !await new Housekeeping(context).Ready(roomIds.ToList(),sold?.BedId))
                            return "Housekeeping inspection required before arrival.";
                        var occupied = await inventory.ConflictingStays(ReservationBookingGuard.OccupiedRooms(context), sold?.BedId)
                            .FirstOrDefaultAsync(r => roomIds.Contains(r.RoomId));
                        if (occupied != null)
                            return $"Room {rooms[occupied.RoomId].RoomNo} is still occupied.";
                        if (await ReservationBookingGuard.HasConflictAsync(context, roomIds, today, departure, id))
                            return "Another booking overlaps the requested stay. Choose different rooms.";
                        if (early)
                        {
                            if (assignments.Any(a => a.roomPrice <= 0))
                                return "Review and save legacy room rates before approving early check-in.";
                            var nights = (arrival - today).Days;
                            if ((departure - today).Days > 366) return "Early arrival exceeds 366 nights.";
                            var added = await new StayBook(context).ForStay(reservation, assignments, today, arrival);
                            if (approvedNights != nights || approvedCharge != added.Sum(a => a.Gross))
                                return "The early arrival quote changed. Refresh and review the new charge.";
                            foreach (var assignment in assignments) assignment.CheckInDate = today;
                            reservation.CheckInDate = today;
                            AddBill(id, $"Manager early arrival: {arrival:yyyy-MM-dd} to {today:yyyy-MM-dd}");
                        }
                        reservation.status = CheckedIn;
                        // A late arrival supersedes a pending no-show or cancellation.
                        if (context.Staff is {} staff)
                        {
                            await staff.Load(true);
                            if (staff.State.Releases.Remove(id))
                                await staff.Save("Release superseded", id.ToString(), "Guest checked in", false);
                        }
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

            await new StayBook(context).RecordCurrent(reservation, action.ToString());
            // Publish only after a successful transition, including non-Billing entry points.
            var notice=action switch {
                ReservationAction.CheckIn=>"Guest checked in",
                ReservationAction.EarlyCheckIn=>"Guest checked in early",
                ReservationAction.CheckOut=>"Guest checked out",
                _=>null
            };
            if(notice!=null && context.RequiresPropertyScope)
                ActivityCommit.Add(context,notice,$"Reservation #{id}");
            await transaction.CommitAsync();
            return null;
        }
        catch (FinanceError error) { return error.Message; }
        catch (PricingUnavailable error) { return error.Message; }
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
            if (await new PlanPricing(context).Locked(id)) return "Rebook to change contracted plan dates.";
            if (reservation == null || !CanChangeStay(reservation))
                return "The reservation no longer allows date changes.";

            var assignments = await context.RoomReservationcs
                .Where(room => room.ResevationId == id && room.Status == 1).ToListAsync();
            if (newCheckout <= reservation.CheckInDate.Date ||
                (reservation.status == CheckedIn && newCheckout < ReservationBookingGuard.HotelToday(context)) ||
                assignments.Count == 0 || assignments.Any(room => room.CheckInDate.Date >= newCheckout))
                return "Select a valid checkout date after check-in.";

            foreach (var room in assignments)
            {
                if (await ReservationBookingGuard.HasConflictAsync(context, [room.RoomId],
                    room.CheckInDate, newCheckout, id))
                    return "One or more rooms are booked for the requested dates.";
            }

            if ((newCheckout - reservation.CheckInDate.Date).Days > 366) return "Maximum stay is 366 nights.";
            reservation.ExpectedCheckOutDate = newCheckout;
            foreach (var room in assignments)
                room.CheckOutDate = newCheckout;
            await new StayBook(context).RecordCurrent(reservation, "Change departure");
            await transaction.CommitAsync();
            return null;
        }
        catch (PricingUnavailable error) { return error.Message; }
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

        var accepted = await new StayBook(context).ForStay(reservation, assignments);
        var charge = accepted.Where(n=>DepartureTerms.Guest(n,reservation.IsThirdPartyBooking)).Sum(n=>n.Gross);
        var nights = (reservation.ExpectedCheckOutDate.Date - reservation.CheckInDate.Date).Days;
        if(accepted.Any(n=>n.Split))
        {
            var moved=await context.Revisions.AnyAsync(x=>x.ReservationId==reservation.Id && x.Action=="SplitTransfer");
            if(!moved && ReservationBookingGuard.HotelToday(context)>=assignments.Max(a=>a.CheckInDate)
                && ReservationBookingGuard.HotelToday(context)<reservation.ExpectedCheckOutDate)
                return "Review the scheduled room change before checkout.";
            roomIds=[(moved?assignments.MaxBy(a=>a.CheckInDate):assignments.MinBy(a=>a.CheckInDate))!.RoomId];
        }
        foreach(var roomId in roomIds)
            await new Housekeeping(context).Departure(roomId,reservation.Id);
        reservation.status = CheckedOut;
        reservation.RealCheckOutDate = ReservationBookingGuard.HotelToday(context);
        reservation.DiscountedPrice = 0;

        if (reservation.IsThirdPartyBooking)
        {
            AddBill(reservation.Id, charge>0 ? "Guest-paid extension" : "Check out : 3rd Party Booking", charge);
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
