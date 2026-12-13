using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed class RoomHolds(RazorPagesMovieContext db)
{
    public IQueryable<InventoryHold> Active(DateTime start, DateTime end) =>
        db.Holds.Where(h => h.ReleasedUtc == null && h.ExpiresUtc > DateTime.UtcNow &&
            h.Start < end && h.End > start);

    public async Task<Guid?> Acquire(List<int> ids, DateTime start, DateTime end)
    {
        if (!StaffPolicy.Allows(db.Access, "/Reserve/Create") || string.IsNullOrEmpty(db.Actor) ||
            start < ReservationBookingGuard.HotelToday() || start >= end || (end-start).Days > 366 ||
            ids.Count is 0 or > 100 || ids.Distinct().Count() != ids.Count) return null;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            if (await db.Room.CountAsync(r => ids.Contains(r.Id) && r.IsAvailable == 1) != ids.Count ||
                await ReservationBookingGuard.HasConflictAsync(db, ids, start, end)) return null;
            var token = Guid.NewGuid();
            var expires = DateTime.UtcNow.AddMinutes(10);
            foreach (var id in ids)
                db.Holds.Add(new InventoryHold { Token = token, Actor = db.Actor, RoomId = id,
                    Start = start, End = end, ExpiresUtc = expires });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return token;
        }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex)) { return null; }
    }

    public async Task<bool> Release(Guid token)
    {
        if (!StaffPolicy.Allows(db.Access, "/Reserve/Create") || string.IsNullOrEmpty(db.Actor)) return false;
        return await db.Holds.Where(h => h.Token == token && h.Actor == db.Actor && h.ReleasedUtc == null)
            .ExecuteUpdateAsync(set => set.SetProperty(h => h.ReleasedUtc, DateTime.UtcNow)) > 0;
    }

    public async Task<List<InventoryHold>?> Claim(Guid token, List<int> ids, DateTime start, DateTime end)
    {
        if (db.Database.CurrentTransaction == null || string.IsNullOrEmpty(db.Actor) ||
            !StaffPolicy.Allows(db.Access, "/Reserve/Create")) return null;
        var rows = await Active(start, end).Where(h => h.Token == token && h.Actor == db.Actor).ToListAsync();
        if (rows.Count != ids.Count || rows.Any(h => h.Start != start || h.End != end || !ids.Contains(h.RoomId)))
            return null;
        return rows;
    }
}
