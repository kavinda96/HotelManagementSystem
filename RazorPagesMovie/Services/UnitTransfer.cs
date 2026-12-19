using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed class UnitTransfer(RazorPagesMovieContext db)
{
    public async Task<string?> Move(int id, int source, int target, long revision)
    {
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access, "/Reserve/Edit") || string.IsNullOrEmpty(db.Actor))
            throw new UnauthorizedAccessException();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var stay = await db.Reservations.SingleOrDefaultAsync(r => r.Id == id &&
                r.validity == 1 && r.status == ReservationLifecycle.Booked);
            if (stay == null || source == target || await new LinkedInventory(db).ProductFor(id) != null ||
                await db.Revisions.Where(v => v.ReservationId == id).MaxAsync(v => (long?)v.Id) != revision)
                return "Booking changed or unavailable. Reload before moving.";
            var assignments = await db.RoomReservationcs.Where(r => r.ResevationId == id && r.Status == 1).ToListAsync();
            var old = assignments.SingleOrDefault(r => r.RoomId == source);
            if (old == null || assignments.Any(r => r.RoomId == target) ||
                await ReservationBookingGuard.HasConflictAsync(db,[target],stay.CheckInDate,stay.ExpectedCheckOutDate,id))
                return "Target is unavailable.";
            var room = await db.Room.SingleOrDefaultAsync(r => r.Id == target && r.IsAvailable == 1);
            var from = await db.AccommodationUnits.SingleOrDefaultAsync(u => u.RoomId == source);
            var to = await db.AccommodationUnits.SingleOrDefaultAsync(u => u.RoomId == target && !u.Retired);
            if (room == null || from == null || to == null || from.TypeId != to.TypeId)
                return "Choose a mapped unit of the same type.";
            var type = await db.AccommodationTypes.SingleAsync(t => t.Id == from.TypeId);
            var book = new StayBook(db);
            var nights = await book.ForStay(stay,assignments);
            var first = nights.First(n => n.RoomId == source);
            if (first.Plan is { } plan && (plan.Adults > (to.Adults ?? type.Adults) || plan.Ages.Length > (to.Children ?? type.Children)))
                return "Destination capacity is insufficient.";
            if (first.Plan == null && ((to.Adults ?? type.Adults) < (from.Adults ?? type.Adults) ||
                (to.Children ?? type.Children) < (from.Children ?? type.Children)))
                return "Choose a destination with equivalent or greater capacity.";
            old.Status = 2;
            db.RoomReservationcs.Add(new RoomReservationcs { RoomId = target, ResevationId = id, Status = 1,
                CheckInDate = old.CheckInDate, CheckOutDate = old.CheckOutDate, roomPrice = old.roomPrice });
            var ids = assignments.Select(a => a.RoomId == source ? target : a.RoomId).ToList();
            var numbers = await db.Room.Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id,r => r.RoomNo);
            stay.SelectedRooms = string.Join(",",ids);
            stay.SelectedRoomsNos = string.Join(",",ids.Select(i => numbers[i]));
            await book.SaveRecord(stay,"Reassign",nights.Select(n => n.RoomId == source ? n with { RoomId = target } : n).ToList(), new Dictionary<int,int> { [source] = target });
            await tx.CommitAsync();
            return null;
        }
        catch (PricingUnavailable ex) { return ex.Message; }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex)) { return "Availability changed. Reload before retrying."; }
    }
}