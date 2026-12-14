using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

public sealed record CatalogueRow(string Key, string Name, AccommodationType? Type,
    Room[] Rooms, string[] Errors, bool MixedRates, string Preview);
public sealed record CatalogueView(List<CatalogueRow> Rows, Dictionary<int, AccommodationUnit> Units,
    List<Room> Unclassified, HashSet<int> Seasonal);
public sealed class CatalogueCommand
{
    public Guid RequestId { get; set; }
    public string Key { get; set; } = "";
    public string Preview { get; set; } = "";
    public DateTime? ActiveFrom { get; set; }
    public DateTime? ActiveUntil { get; set; }
    public string? Code { get; set; }
    public int? RoomId { get; set; }
    public int? Adults { get; set; }
    public int? Children { get; set; }
    public string? Layout { get; set; }
    public string? Amenities { get; set; }
    public string? Accessibility { get; set; }
    public bool Retire { get; set; }
}

public sealed class AccommodationCatalogue(RazorPagesMovieContext db, IConfiguration config)
{
    public bool Writable => db.RequiresPropertyScope && db.CanManageProperty &&
        config.GetValue("Catalogue:WritesEnabled", true);
    private static string Hash(object data) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data)));

    public static string[] Inspect(string key, IEnumerable<Room> rooms, HashSet<string> duplicates)
    {
        var issues = new List<string>();
        if (key.Length is 0 or > 80 || key != key.Trim() || key.Any(char.IsControl))
            issues.Add("Review the legacy type key.");
        foreach (var room in rooms)
        {
            var number = room.RoomNo?.Trim() ?? "";
            if (number.Length is 0 or > 32 || number != room.RoomNo || number.Any(char.IsControl) || duplicates.Contains(number))
                issues.Add($"Room ID {room.Id} has a missing, invalid or duplicate number.");
            if (room.BedsCount is null or < 1 or > 100)
                issues.Add($"Room ID {room.Id} needs a verified bed count (1–100).");
        }
        return issues.ToArray();
    }

    public async Task<CatalogueView> Read()
    {
        if (!db.RequiresPropertyScope || !StaffPolicy.Allows(db.Access, "/Catalogue"))
            throw new UnauthorizedAccessException();
        var rooms = await db.Room.AsNoTracking().OrderBy(r => r.RoomNo).ThenBy(r => r.Id).ToListAsync();
        var names = await RoomTypeNames.Load(db);
        var types = await db.AccommodationTypes.ToDictionaryAsync(t => t.LegacyKey);
        var units = await db.AccommodationUnits.ToDictionaryAsync(u => u.RoomId);
        var seasons = await db.Seasons.AsNoTracking().Where(s => !s.Retired).OrderBy(s => s.Id).ToListAsync();
        var duplicates = rooms.GroupBy(r => r.RoomNo?.Trim() ?? "", StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = new List<CatalogueRow>();
        foreach (var (key, name) in names)
        {
            var group = rooms.Where(r => r.RoomType == key).ToArray();
            var type = types.GetValueOrDefault(key);
            var errors = Inspect(key, group, duplicates).ToList();
            if (names.Count(n => string.Equals(n.Key.Trim(), key.Trim(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n.Value.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase)) > 1)
                errors.Add("Resolve overlapping legacy keys or display names.");
            var preview = Hash(new { key, name, type, group, units = group.Select(r => units.GetValueOrDefault(r.Id)),
                rates = seasons.Where(s => group.Any(r => r.Id == s.RoomId)) });
            rows.Add(new(key, name, type, group, errors.ToArray(),
                group.Select(r => (r.PriceUSD, r.Price)).Distinct().Skip(1).Any(), preview));
        }
        return new(rows, units, rooms.Where(r => string.IsNullOrWhiteSpace(r.RoomType)).ToList(),
            seasons.Select(s => s.RoomId).ToHashSet());
    }

    public static bool Valid(CatalogueCommand c) =>
        !(c.ActiveFrom?.Date >= c.ActiveUntil?.Date) && c.Adults is not (< 1 or > 999) && c.Children is not (< 0 or > 999) &&
        (c.Layout?.Length ?? 0) <= 120 && (c.Amenities?.Length ?? 0) <= 400 &&
        (c.Accessibility?.Length ?? 0) <= 400 &&
        !new[] { c.Layout, c.Amenities, c.Accessibility }.Any(v => v?.Any(char.IsControl) == true) &&
        (c.RoomId.HasValue || (c.Adults.HasValue && c.Children.HasValue &&
            !string.IsNullOrWhiteSpace(c.Layout) && !string.IsNullOrWhiteSpace(c.Code) &&
            c.Code.Length <= 32 && c.Code.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')));

    public async Task<string?> CreateRooms(Room input, Guid requestId)
    {
        if (!db.CanManageProperty || string.IsNullOrWhiteSpace(db.Actor) ||
            db.RequiresPropertyScope && !Writable) throw new UnauthorizedAccessException();
        var numbers = (input.RoomNo ?? "").Split(',', StringSplitOptions.TrimEntries);
        if (requestId == Guid.Empty || input.Id != 0 || numbers.Length > 100 ||
            input.Price <= 0 || input.PriceUSD <= 0 || input.BedsCount is null or < 1 or > 100 ||
            input.IsAvailable is not (0 or 1) || decimal.Round(input.Price, 2) != input.Price ||
            decimal.Round(input.PriceUSD, 2) != input.PriceUSD)
            return "Check batch size (1–100), positive rates with up to two decimals, availability and beds (1–100).";
        var digest = Hash(new { db.Actor, numbers, input.RoomType, input.Price, input.PriceUSD, input.BedsCount, input.IsAvailable });
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            if (db.RequiresPropertyScope)
            {
                var prior = await db.CatalogueChanges.SingleOrDefaultAsync(c => c.RequestId == requestId);
                if (prior != null) return prior.Digest == digest ? null : "Request conflict. Reload before submitting a new batch.";
                if (await db.AccommodationTypes.AnyAsync(t => t.LegacyKey == input.RoomType && t.Retired))
                    return "Choose an active accommodation type.";
            }
            if (!(await RoomTypeNames.Load(db)).ContainsKey(input.RoomType ?? ""))
                return "Choose a room type from this property.";
            var used = (await db.Room.Select(r => r.RoomNo).ToListAsync())
                .Select(n => n?.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var errors = new List<string>();
            for (int i = 0; i < numbers.Length; i++)
            {
                var number = numbers[i];
                if (number.Length is 0 or > 32 || number.Any(char.IsControl))
                    errors.Add($"Entry {i+1} needs 1–32 characters.");
                else if (!used.Add(number))
                    errors.Add($"Entry {i+1} duplicates a room number.");
            }
            if (errors.Count > 0) return string.Join(" ", errors) + " No rooms were added.";
            foreach (var number in numbers)
                db.Room.Add(new Room { RoomNo = number, RoomType = input.RoomType, BedsCount = input.BedsCount,
                    Price = input.Price, PriceUSD = input.PriceUSD, IsAvailable = input.IsAvailable });
            if (db.RequiresPropertyScope)
                db.CatalogueChanges.Add(new CatalogueChange { RequestId = requestId, TargetId = requestId,
                    Digest = digest, Actor = db.Actor, RecordedUtc = DateTime.UtcNow });
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return null;
        }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex) ||
            ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return "Room numbers changed. Check existing rooms before retrying.";
        }
    }

    public async Task<string> Apply(CatalogueCommand command)
    {
        if (!Writable || string.IsNullOrWhiteSpace(db.Actor)) throw new UnauthorizedAccessException();
        if (command.ActiveFrom?.Date >= command.ActiveUntil?.Date)
            return "Last departure must be after the first night.";
        if (command.RequestId == Guid.Empty || !Valid(command))
            return "Check code, layout, adults (1–999) and children (0–999).";
        var digest = Hash(new { db.Actor, command });
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
            var prior = await db.CatalogueChanges.SingleOrDefaultAsync(c => c.RequestId == command.RequestId);
            if (prior != null) return prior.Digest == digest ? "Already saved." : "Request conflict. Refresh and review.";
            var view = await Read();
            var row = view.Rows.SingleOrDefault(r => r.Key == command.Key);
            if (row == null || row.Preview != command.Preview || row.Errors.Length > 0 || row.Type?.Retired == true)
                return "Catalogue changed or unavailable. Review the current preview.";
            var change = new CatalogueChange { RequestId = command.RequestId, Digest = digest,
                RecordedUtc = DateTime.UtcNow, Actor = db.Actor };
            if (command.RoomId is int id)
            {
                if (!view.Units.TryGetValue(id, out var unit) || unit.Retired ||
                    row.Type?.Id != unit.TypeId || !row.Rooms.Any(r => r.Id == id))
                    return "Unit unavailable. Refresh and review.";
                change.TargetId = unit.Id;
                if (command.Retire)
                {
                    if (await db.ProductUnits.AnyAsync(m => m.UnitId == unit.Id &&
                        db.InventoryProducts.Any(p => p.Id == m.ProductId && !p.Retired)))
                        return "Close linked offers before retiring this room.";
                    if (await HasCommitments(db, id)) return "Release holds or reassign active stays before retirement.";
                    var room = await db.Room.SingleAsync(r => r.Id == id);
                    room.IsAvailable = 0;
                    unit.Retired = true;
                }
                else
                {
                    unit.Adults = command.Adults;
                    unit.Children = command.Children;
                    unit.Layout = command.Layout?.Trim();
                    unit.Amenities = command.Amenities?.Trim();
                    unit.Accessibility = command.Accessibility?.Trim();
                }
            }
            else
            {
                var code = command.Code!.ToUpperInvariant();
                if (await db.AccommodationTypes.AnyAsync(t => t.Code == code && t.LegacyKey != row.Key))
                    return "That code is already in use at this property.";
                var type = row.Type ?? new AccommodationType { LegacyKey = row.Key };
                if (command.Retire)
                {
                    if (row.Type == null || row.Rooms.Any(r => view.Units.GetValueOrDefault(r.Id)?.Retired != true))
                        return "Retire all units before retiring their type.";
                    type.Retired = true;
                }
                else
                {
                    if (row.Type == null) db.AccommodationTypes.Add(type);
                    var from = command.ActiveFrom?.Date;
                    var until = command.ActiveUntil?.Date;
                    if (from != type.ActiveFrom || until != type.ActiveUntil)
                    {
                        var ids = row.Rooms.Select(r => r.Id).ToList();
                        if (await db.Holds.AnyAsync(h => ids.Contains(h.RoomId) && h.ReleasedUtc == null &&
                            h.ExpiresUtc > DateTime.UtcNow && (h.Start < from || h.End > until)) ||
                            await db.RoomReservationcs.AnyAsync(a => ids.Contains(a.RoomId) && a.Status == 1 &&
                                (a.CheckInDate < from || a.CheckOutDate > until) &&
                                db.Reservations.Any(s => s.Id == a.ResevationId && s.validity == 1 &&
                                    (s.status == ReservationLifecycle.Booked || s.status == ReservationLifecycle.CheckedIn))))
                            return "Active dates would exclude a hold or existing stay.";
                    }
                    type.ActiveFrom = from;
                    type.ActiveUntil = until;
                    type.Code = code;
                    type.Adults = command.Adults!.Value;
                    type.Children = command.Children!.Value;
                    type.Layout = command.Layout!.Trim();
                    type.Amenities = command.Amenities?.Trim() ?? "";
                    type.Accessibility = command.Accessibility?.Trim() ?? "";
                }
                type.Revision = command.RequestId;
                change.TargetId = type.Id;
                await db.SaveChangesAsync();
                var added = row.Rooms.Where(r => !view.Units.ContainsKey(r.Id)).ToArray();
                foreach (var room in added)
                    db.AccommodationUnits.Add(new AccommodationUnit { TypeId = type.Id,
                        RoomId = room.Id, Number = room.RoomNo!.ToUpperInvariant() });
                var pending = db.AccommodationUnits.Local.Where(u => db.Entry(u).State == EntityState.Added).ToList();
                await db.SaveChangesAsync();
                foreach (var unit in pending)
                    for (var i = 1; i <= added.Single(r => r.Id == unit.RoomId).BedsCount; i++)
                        db.PhysicalBeds.Add(new PhysicalBed { UnitId = unit.Id, Position = i });
                change.Mapped = added.Length;
            }
            db.CatalogueChanges.Add(change);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return command.Retire ? "Retired. History retained." : $"Saved. Newly mapped rooms: {change.Mapped}.";
        }
        catch (Exception ex) when (ReservationBookingGuard.IsConcurrencyConflict(ex) ||
            ex is DbUpdateConcurrencyException || ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 })
        {
            return "Concurrent change or duplicate identifier. Refresh and review.";
        }
    }

    public static IQueryable<Room> Sellable(RazorPagesMovieContext db, DateTime start, DateTime end)
    {
        var rooms = db.Room.Where(r => r.IsAvailable == 1);
        return !db.RequiresPropertyScope ? rooms : rooms.Where(r =>
            !db.InventoryBlocks.Any(b => b.RoomId == r.Id && b.ReleasedUtc == null && b.Start < end && b.End > start) &&
            !db.AccommodationTypes.Any(t => t.LegacyKey == r.RoomType &&
                (t.Retired || t.ActiveFrom > start || t.ActiveUntil < end)));
    }

    public static async Task<bool> HasCommitments(RazorPagesMovieContext db, int id) =>
        await db.Holds.AnyAsync(h => h.RoomId == id && h.ReleasedUtc == null && h.ExpiresUtc > DateTime.UtcNow) ||
        await db.RoomReservationcs.AnyAsync(a => a.RoomId == id && a.Status == 1 &&
            db.Reservations.Any(s => s.Id == a.ResevationId && s.validity == 1 &&
                (s.status == ReservationLifecycle.Booked || s.status == ReservationLifecycle.CheckedIn)));
}
