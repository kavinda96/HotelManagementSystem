using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Services;

public static class ReservationBookingGuard
{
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
    public static Task<bool> HasConflictAsync(RazorPagesMovieContext context, List<int> roomIds,
        DateTime start, DateTime end, int? excludeReservationId = null)
    {
        var checkIn = start.Date;
        var checkOut = end.Date;
        var query = context.RoomReservationcs.Where(r =>
            roomIds.Contains(r.RoomId) && r.Status == 1 &&
            r.CheckInDate.Date < checkOut && r.CheckOutDate.Date > checkIn);
        if (excludeReservationId is int reservationId)
            query = query.Where(r => r.ResevationId != reservationId);
        return query.AnyAsync();
    }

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
