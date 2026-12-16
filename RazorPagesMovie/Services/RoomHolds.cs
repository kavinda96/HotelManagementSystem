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

    public async Task<Guid?> Acquire(List<int> ids, DateTime start, DateTime end, Guid? productId = null, QuickSelection? snapshot = null)
    {
        if (!StaffPolicy.Allows(db.Access, "/Reserve/Create") || string.IsNullOrEmpty(db.Actor) ||
            start < ReservationBookingGuard.HotelToday(db) || start >= end || (end-start).Days > 366 ||
            ids.Count is 0 or > 100 || ids.Distinct().Count() != ids.Count) return null;
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var product = productId.HasValue ? await new LinkedInventory(db).Resolve(productId.Value, ids) : null;
            if (productId.HasValue && product == null) return null;
            if (await db.Room.CountAsync(r => ids.Contains(r.Id) && r.IsAvailable == 1) != ids.Count ||
                await ReservationBookingGuard.HasConflictAsync(db, ids, start, end, bed: product?.BedId)) return null;
            var token = Guid.NewGuid();
            var desk=new HoldDesk(db);
            var expires = DateTime.UtcNow.AddMinutes(await desk.Minutes());
            foreach (var id in ids)
                db.Holds.Add(new InventoryHold { Token = token, Actor = db.Actor, RoomId = id,
                    Start = start, End = end, ExpiresUtc = expires });
            if (product != null)
                db.LinkedClaims.Add(new LinkedClaim { ProductId = product.Id, HoldToken = token });
            await db.SaveChangesAsync();
            await desk.Track("Quick",token,[token],expires,snapshot);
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

    public async Task<List<InventoryHold>?> Claim(Guid token, List<int> ids, DateTime start, DateTime end, Guid? productId = null)
    {
        if (db.Database.CurrentTransaction == null || string.IsNullOrEmpty(db.Actor) ||
            !StaffPolicy.Allows(db.Access, "/Reserve/Create")) return null;
        var rows = await Active(start, end).Where(h => h.Token == token && h.Actor == db.Actor).ToListAsync();
        if (rows.Count != ids.Count || rows.Any(h => h.Start != start || h.End != end || !ids.Contains(h.RoomId)))
            return null;
        if (db.RequiresPropertyScope && await db.LinkedClaims.Where(c => c.HoldToken == token)
            .Select(c => (Guid?)c.ProductId).SingleOrDefaultAsync() != productId) return null;
        return rows;
    }
}
