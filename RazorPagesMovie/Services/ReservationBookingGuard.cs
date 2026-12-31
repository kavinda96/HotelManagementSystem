using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public static class ReservationBookingGuard
{
    public static DateTime HotelLocalTime(DateTime utc, string timeZoneId) =>
        TimeZoneInfo.ConvertTimeBySystemTimeZoneId(utc, timeZoneId);

    public static DateTime HotelToday(RazorPagesMovieContext? db = null) =>
        HotelLocalTime(DateTime.UtcNow, db?.HotelTimeZoneId ?? "Asia/Colombo").Date;

    public static bool TryReadDates(string checkIn, string checkOut, out DateTime start, out DateTime end)
    {
        var validStart = DateTime.TryParseExact(checkIn, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out start);
        var validEnd = DateTime.TryParseExact(checkOut, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out end);
        return validStart && validEnd && start < end;
    }

    public static bool TryReadRoomIds(string input, out List<int> roomIds)
    {
        roomIds = new List<int>();
        foreach (var value in input.Split(','))
        {
            if (!int.TryParse(value, out var id) || id <= 0 || roomIds.Contains(id))
                return false;
            roomIds.Add(id);
        }
        return roomIds.Count > 0;
    }

    // Call within the same serializable transaction as the subsequent write.
    // Stays use [check-in, check-out): same-day turnover is allowed.
    public static async Task<bool> HasConflictAsync(RazorPagesMovieContext context, List<int> roomIds,
        DateTime start, DateTime end, int? excludeReservationId = null, Guid? claimed = null, Guid? bed = null)
    {
        if (context.RequiresPropertyScope && await AccommodationCatalogue.Sellable(context, start, end)
            .CountAsync(r => roomIds.Contains(r.Id)) != roomIds.Count) return true;
        var holds = new RoomHolds(context).Active(start, end);
        if (claimed.HasValue) holds = holds.Where(h => h.Token != claimed.Value);
        var linked = new LinkedInventory(context);
        if (excludeReservationId is int existing)
            bed = (await linked.ProductFor(existing))?.BedId;
        return await linked.ConflictingHolds(holds, bed).AnyAsync(h => roomIds.Contains(h.RoomId)) ||
            await linked.ConflictingStays(OverlappingRooms(context, start, end, excludeReservationId), bed)
            .AnyAsync(room => roomIds.Contains(room.RoomId));
    }

    public static IQueryable<RazorPagesMovie.Models.RoomReservationcs> OverlappingRooms(
        RazorPagesMovieContext context, DateTime start, DateTime end, int? excludeReservationId = null)
    {
        var checkIn = start.Date;
        var checkOut = end.Date;
        var firstDeparture = checkIn.AddDays(1);
        var query = from room in context.RoomReservationcs
                    join reservation in context.Reservations on room.ResevationId equals reservation.Id
                    where room.Status == 1 && reservation.validity == 1 &&
                          (reservation.status == ReservationLifecycle.Booked ||
                           reservation.status == ReservationLifecycle.CheckedIn) &&
                          room.CheckInDate < checkOut && room.CheckOutDate >= firstDeparture
                    select room;
        return excludeReservationId is int id ? query.Where(room => room.ResevationId != id) : query;
    }

    public static IQueryable<RazorPagesMovie.Models.RoomReservationcs> OccupiedRooms(RazorPagesMovieContext context) =>
        from room in context.RoomReservationcs
        join reservation in context.Reservations on room.ResevationId equals reservation.Id
        where room.Status == 1 && reservation.validity == 1 && reservation.status == ReservationLifecycle.CheckedIn &&
            (!context.Revisions.Any(v=>v.ReservationId==reservation.Id && v.Action=="SplitCreate") ||
             (context.Revisions.Any(v=>v.ReservationId==reservation.Id && v.Action=="SplitTransfer")
                ? room.CheckOutDate==reservation.ExpectedCheckOutDate : room.CheckInDate==reservation.CheckInDate))
        select room;

    public static bool IsConcurrencyConflict(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is DbUpdateConcurrencyException ||
                current is SqlException sql && (sql.Number == 1205 || sql.Number == 1222))
                return true;
        }
        return false;
    }
}
