using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public static class ReservationAmounts
{
    // Only load evidence for open reservations on this page. Never quote current rates.
    public static async Task LoadAsync(RazorPagesMovieContext db, IList<ReservationViewModel> page)
    {
        var open = page.Where(r => r.Status != ReservationLifecycle.Finalized).ToArray();
        if (open.Length == 0) return;
        var ids = open.Select(r => r.Id).ToArray();
        var snapshots = new Dictionary<int, string>();
        if (db.RequiresPropertyScope)
        {
            var latest = db.Revisions.Where(r => ids.Contains(r.ReservationId))
                .GroupBy(r => r.ReservationId).Select(g => g.Max(r => r.Id));
            snapshots = await db.Revisions.AsNoTracking().Where(r => latest.Contains(r.Id))
                .Select(r => new { r.ReservationId, r.Snapshot })
                .ToDictionaryAsync(r => r.ReservationId, r => r.Snapshot);
        }

        var legacy = ids.Except(snapshots.Keys).ToArray();
        var assignments = legacy.Length == 0 ? new List<RoomReservationcs>() :
            await db.RoomReservationcs.AsNoTracking()
                .Where(a => legacy.Contains(a.ResevationId) && a.Status == 1).ToListAsync();
        var rooms = assignments.ToLookup(a => a.ResevationId);
        foreach (var stay in open)
            stay.BookingValue = snapshots.TryGetValue(stay.Id, out var json)
                ? Accepted(stay, json) : Legacy(stay, rooms[stay.Id].ToArray());
    }

    public static decimal? Accepted(ReservationViewModel stay, string json)
    {
        try
        {
            var snapshot = JsonSerializer.Deserialize<StaySnapshot>(json);
            if (snapshot?.Nights is not { Count: > 0 } nights ||
                snapshot.Currency != stay.SelectedCurrency ||
                snapshot.Arrival.Date != stay.CheckInDate.Date ||
                snapshot.Departure.Date != stay.ExpectedCheckOutDate.Date)
                return null;
            var days = (snapshot.Departure.Date - snapshot.Arrival.Date).Days;
            if (days <= 0 || nights.Any(n => n == null || n.Date.Date < snapshot.Arrival.Date ||
                    n.Date.Date >= snapshot.Departure.Date) ||
                nights.Select(n => n.Date.Date).Distinct().Count() != days)
                return null;
            return nights.Sum(n => n.Gross);
        }
        catch (JsonException) { return null; }
    }

    public static decimal? Legacy(ReservationViewModel stay, RoomReservationcs[] rooms)
    {
        var start = stay.CheckInDate.Date;
        var end = stay.ExpectedCheckOutDate.Date;
        if (rooms.Length == 0 || end <= start ||
            rooms.Any(a => a.roomPrice <= 0 || a.CheckInDate.Date > start || a.CheckOutDate.Date < end) ||
            rooms.Select(a => a.RoomId).Distinct().Count() != rooms.Length)
            return null;
        if (!string.IsNullOrWhiteSpace(stay.SelectedRooms))
        {
            var expected = stay.SelectedRooms.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (!rooms.Select(a => a.RoomId.ToString()).ToHashSet().SetEquals(expected)) return null;
        }
        return rooms.Sum(a => a.roomPrice) * (end - start).Days;
    }
}
