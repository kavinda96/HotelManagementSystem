using System.Data;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed record LinkedOffer(InventoryProduct Product, int[] Rooms, string Description, decimal USD, decimal LKR);

public sealed class LinkedInventory(RazorPagesMovieContext db)
{
    public IQueryable<InventoryBlock> Blocks(DateTime start, DateTime end) =>
        db.InventoryBlocks.Where(b => b.ReleasedUtc == null && b.Start < end && b.End > start);

    public async Task<InventoryProduct?> ProductFor(int reservationId) =>
        !db.RequiresPropertyScope ? null : await (from link in db.LinkedClaims
            join p in db.InventoryProducts on link.ProductId equals p.Id
            where link.ReservationId == reservationId select p).SingleOrDefaultAsync();

    public async Task<InventoryProduct?> Resolve(Guid id, List<int> rooms)
    {
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access, "/Reserve/Create")) return null;
        var product = await db.InventoryProducts.SingleOrDefaultAsync(p => p.Id == id && !p.Retired);
        if (product == null) return null;
        var members = await (from m in db.ProductUnits
            join u in db.AccommodationUnits on m.UnitId equals u.Id
            where m.ProductId == id select new { u.Id, u.RoomId, u.Retired }).ToListAsync();
        if (members.Any(m => m.Retired) || !members.Select(m => m.RoomId).Order().SequenceEqual(rooms.Order()))
            return null;
        if (product.BedId is Guid bed)
        {
            if (members.Count != 1 || !await db.PhysicalBeds.AnyAsync(b => b.Id == bed && b.UnitId == members[0].Id))
                return null;
        }
        else if (members.Count < 2) return null;
        return product;
    }

    // Only a positively identified different bed permits sharing. Legacy assignments,
    // whole-room holds and bundles consume every bed of the affected room.
    public IQueryable<RoomReservationcs> ConflictingStays(IQueryable<RoomReservationcs> stays, Guid? bed)
    {
        if (bed == null) return stays;
        return stays.Where(a => !(from c in db.LinkedClaims
            join p in db.InventoryProducts on c.ProductId equals p.Id
            where c.ReservationId == a.ResevationId && p.BedId != null && p.BedId != bed select c.Id).Any());
    }

    public IQueryable<InventoryHold> ConflictingHolds(IQueryable<InventoryHold> holds, Guid? bed)
    {
        if (bed == null) return holds;
        return holds.Where(h => !(from c in db.LinkedClaims
            join p in db.InventoryProducts on c.ProductId equals p.Id
            where c.HoldToken == h.Token && p.BedId != null && p.BedId != bed select c.Id).Any());
    }

    public async Task<List<LinkedOffer>> Offers(DateTime start, DateTime end, List<Room> pricedRooms)
    {
        var offers = new List<LinkedOffer>();
        var tariffs = await new TypePricing(db).Current();
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access, "/Reserve/Create")) return offers;
        var products = await db.InventoryProducts.AsNoTracking().Where(p => !p.Retired).OrderBy(p => p.Name).ToListAsync();
        if (products.Count == 0) return offers;
        var members = (await (from m in db.ProductUnits
            join u in db.AccommodationUnits on m.UnitId equals u.Id
            select new { m.ProductId, u.RoomId, u.Retired, m.UnitId }).ToListAsync()).ToLookup(m => m.ProductId);
        var full = pricedRooms.ToDictionary(r => r.Id);
        var beds = await db.PhysicalBeds.AsNoTracking().ToDictionaryAsync(b => b.Id);
        var rooms = await AccommodationCatalogue.Sellable(db, start, end).AsNoTracking()
            .ToDictionaryAsync(r => r.Id);
        var sold = await (from a in ReservationBookingGuard.OverlappingRooms(db, start, end)
            join c in db.LinkedClaims on (int?)a.ResevationId equals c.ReservationId into matches
            from c in matches.DefaultIfEmpty()
            select new { a.RoomId, Product = (Guid?)c.ProductId }).ToListAsync();
        var held = await (from h in new RoomHolds(db).Active(start, end)
            join c in db.LinkedClaims on (Guid?)h.Token equals c.HoldToken into matches
            from c in matches.DefaultIfEmpty()
            select new { h.RoomId, Product = (Guid?)c.ProductId }).ToListAsync();
        var bedIds = await db.InventoryProducts.ToDictionaryAsync(p => p.Id, p => p.BedId);
        var busy = sold.Concat(held).ToLookup(x => x.RoomId, x => bedIds.GetValueOrDefault(x.Product ?? Guid.Empty));
        foreach (var p in products)
        {
            var group = members[p.Id].ToArray();
            if (group.Any(m => m.Retired)) continue;
            var ids = group.Select(m => m.RoomId).Order().ToArray();
            if (p.BedId is Guid bed)
            {
                if (ids.Length != 1 || !beds.TryGetValue(bed, out var physical) || physical.UnitId != group[0].UnitId ||
                    !rooms.TryGetValue(ids[0], out var room) || busy[room.Id].Any(b => b == null || b == bed)) continue;
                if (!tariffs.TryGetValue(room.RoomType ?? "", out var tariff)) continue;
                var amount = RateCalendar.Read(tariff).Bed;
                if (!RateCalendar.Positive(amount)) continue;
                var nights = (end-start).Days;
                offers.Add(new(p, ids, $"Room {room.RoomNo} · Bed {physical.Position}", amount.USD*nights, amount.LKR*nights));
            }
            else if (ids.Length >= 2 && ids.All(full.ContainsKey))
                offers.Add(new(p, ids, "Exclusive · " + string.Join(", ", ids.Select(i => full[i].RoomNo)),
                    ids.Sum(i => full[i].QuotedUsd), ids.Sum(i => full[i].QuotedLkr)));
        }
        return offers;
    }

    public async Task<string> Manage(string operation, string? name = null, Guid[]? units = null,
        Guid? bed = null, int roomId = 0,
        DateTime start = default, DateTime end = default, Guid id = default)
    {
        if (!db.RequiresPropertyScope || !db.CanManageProperty || string.IsNullOrWhiteSpace(db.Actor))
            throw new UnauthorizedAccessException();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            name = name?.Trim();
            if (operation == "release")
            {
                var block = await db.InventoryBlocks.SingleOrDefaultAsync(b => b.Id == id && b.ReleasedUtc == null);
                if (block == null) return "Block unavailable.";
                block.ReleasedUtc = DateTime.UtcNow;
                block.ReleasedBy = db.Actor;
            }
            else if (operation == "retire")
            {
                var product = await db.InventoryProducts.SingleOrDefaultAsync(p => p.Id == id && !p.Retired);
                if (product == null) return "Offer unavailable.";
                if (await db.LinkedClaims.AnyAsync(c => c.ProductId == id &&
                    db.Holds.Any(h => h.Token == c.HoldToken && h.ReleasedUtc == null && h.ExpiresUtc > DateTime.UtcNow)))
                    return "Release active holds before closing the offer.";
                product.Retired = true;
            }
            else if (operation == "block")
            {
                if (string.IsNullOrWhiteSpace(name) || name.Length > 150 || name.Any(char.IsControl) ||
                    start.Date != start || end.Date != end || end <= start || (end-start).Days > 366 ||
                    start < TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, db.HotelTimeZoneId).Date ||
                    !await db.Room.AnyAsync(r => r.Id == roomId)) return "Check room, dates and reason.";
                if (await Blocks(start,end).AnyAsync(b => b.RoomId == roomId) ||
                    await ReservationBookingGuard.OverlappingRooms(db,start,end).AnyAsync(a => a.RoomId == roomId) ||
                    await new RoomHolds(db).Active(start,end).AnyAsync(h => h.RoomId == roomId))
                    return "Room already booked, held or blocked. No changes made.";
                db.InventoryBlocks.Add(new InventoryBlock { RoomId = roomId, Start = start, End = end,
                    Actor = db.Actor, Reason = name });
            }
            else if (operation is "bed" or "bundle")
            {
                if (string.IsNullOrWhiteSpace(name) || name.Length > 80 || name.Any(char.IsControl) ||
                    await db.InventoryProducts.AnyAsync(p => p.Name == name)) return "Choose a unique offer name.";
                if (operation == "bed")
                {
                    var physical = await db.PhysicalBeds.SingleOrDefaultAsync(b => b.Id == bed);
                    if (physical == null || units?.Length > 0 || 
                        await db.InventoryProducts.AnyAsync(p => p.BedId == bed && !p.Retired))
                        return "Choose an unpublished bed.";
                    units = [physical.UnitId];
                }
                else if (bed != null || units == null || units.Length < 2)
                    return "Select at least two whole rooms.";
                if (units.Length > 100 || units.Distinct().Count() != units.Length ||
                    await db.AccommodationUnits.CountAsync(u => !u.Retired && units.Contains(u.Id)) != units.Length)
                    return "Select distinct mapped rooms from this property.";
                var product = new InventoryProduct { Name = name, BedId = bed };
                db.InventoryProducts.Add(product);
                await db.SaveChangesAsync();
                foreach (var unit in units)
                    db.ProductUnits.Add(new ProductUnit { ProductId = product.Id, UnitId = unit });
            }
            else return "Unknown operation.";
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return "Inventory updated.";
        }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex) ||
            ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return "Inventory changed. Refresh before retrying.";
        }
    }

    private static bool Rate(decimal? rate) => rate is > 0 and <= 999999999 && decimal.Round(rate.Value,2) == rate;
}
