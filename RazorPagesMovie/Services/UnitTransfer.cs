using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed class UnitTransfer(RazorPagesMovieContext db)
{
    private async Task UpdateNumbers(Reservations stay,List<Night> nights)
    {
        var units=nights.DistinctBy(n=>n.RoomId).ToArray();
        var ids=units.Select(n=>n.RoomId).ToList();
        var numbers=await db.Room.Where(r=>ids.Contains(r.Id)).ToDictionaryAsync(r=>r.Id,r=>r.RoomNo);
        stay.SelectedRooms=string.Join(",",ids);
        stay.SelectedRoomsNos=string.Join(", ",units.Select(n=>numbers[n.RoomId]+(n.Allocation is {Exact:false}?" (provisional)":"")));
    }

    public async Task<string?> Move(int id, int source, int target, long revision, bool confirm=false)
    {
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access, "/Reserve/Edit") || string.IsNullOrEmpty(db.Actor))
            throw new UnauthorizedAccessException();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var stay = await db.Reservations.SingleOrDefaultAsync(r => r.Id == id &&
                r.validity == 1 && r.status == ReservationLifecycle.Booked);
            if (stay == null || confirm != (source == target) || await new LinkedInventory(db).ProductFor(id) != null ||
                await db.Revisions.Where(v => v.ReservationId == id).MaxAsync(v => (long?)v.Id) != revision)
                return "Booking changed or unavailable. Reload before moving.";
            var assignments = await db.RoomReservationcs.Where(r => r.ResevationId == id && r.Status == 1).ToListAsync();
            var old = assignments.SingleOrDefault(r => r.RoomId == source);
            if (old == null || !confirm && assignments.Any(r => r.RoomId == target) ||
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
            if (confirm)
            {
                if (first.Allocation is not {Exact:false} selected || first.TypeKey!=type.LegacyKey)
                    return "Only a provisional room can be confirmed.";
                await new DeskPolicy(db).CheckArrival(stay,ids:assignments.Select(x=>x.RoomId).ToList());
                var (tenantId,hotelId)=DeskPolicy.Scope(db);
                var locked=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.DeskClaims SET Exact=1 WHERE TenantId={tenantId} AND HotelId={hotelId}
                      AND QuoteId={selected.QuoteId} AND LineId={selected.LineId} AND RoomId={source} AND Exact=0
                    """);
                if (locked!=(stay.ExpectedCheckOutDate-stay.CheckInDate).Days) return "Inventory changed. Review the allocation.";
                var updatedNights=nights.Select(n=>n.RoomId==source ? n with {Allocation=selected with {Exact=true}} : n).ToList();
                await UpdateNumbers(stay,updatedNights);
                await book.SaveRecord(stay,"ConfirmAssignment",updatedNights);
                await tx.CommitAsync();
                return null;
            }
            if (first.Allocation is {} a)
            {
                if (a.Exact || type.Retired || first.TypeKey!=type.LegacyKey ||
                    a.Access.Length>0 && !(to.Accessibility??type.Accessibility??"").Split(',',StringSplitOptions.TrimEntries).Contains(a.Access,StringComparer.OrdinalIgnoreCase))
                    return "The exact room, type or accessibility commitment prevents this move.";
                var rule=(await new DeskPolicy(db).Read()).GetValueOrDefault(type.Id)??OccupancyRules.Default(type);
                if (rule.Version!=a.PolicyVersion || (to.Adults??type.Adults)<(from.Adults??type.Adults))
                    return "Capacity or policy changed. Review the accepted allocation.";
                rule.Check(a.Guests,a.Beds,a.Cots,to.Adults??type.Adults,to.Children??type.Children);
                var (tenant,hotel)=DeskPolicy.Scope(db);
                await DeskBooking.Expire(db);
                var updated=await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE dbo.DeskClaims SET RoomId={target} WHERE TenantId={tenant} AND HotelId={hotel}
                    AND QuoteId={a.QuoteId} AND LineId={a.LineId} AND RoomId={source} AND Exact=0
                    """);
                if (updated!=(stay.ExpectedCheckOutDate-stay.CheckInDate).Days) return "Review inventory claims.";
            }
            else if (first.Plan is { } plan && (plan.Adults > (to.Adults ?? type.Adults) || plan.Ages.Length > (to.Children ?? type.Children)))
                return "Destination capacity is insufficient.";
            if (first.Plan == null && ((to.Adults ?? type.Adults) < (from.Adults ?? type.Adults) ||
                (to.Children ?? type.Children) < (from.Children ?? type.Children)))
                return "Choose a destination with equivalent or greater capacity.";
            old.Status = 2;
            db.RoomReservationcs.Add(new RoomReservationcs { RoomId = target, ResevationId = id, Status = 1,
                CheckInDate = old.CheckInDate, CheckOutDate = old.CheckOutDate, roomPrice = old.roomPrice });
            var moved=nights.Select(n => n.RoomId == source ? n with { RoomId = target } : n).ToList();
            await UpdateNumbers(stay,moved);
            await book.SaveRecord(stay,"Reassign",moved,new Dictionary<int,int> { [source] = target });
            await tx.CommitAsync();
            return null;
        }
        catch (PricingUnavailable ex) { return ex.Message; }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex)) { return "Availability changed. Reload before retrying."; }
    }
}