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
        c.Adults is not (< 1 or > 999) && c.Children is not (< 0 or > 999) &&
        (c.Layout?.Length ?? 0) <= 120 && (c.Amenities?.Length ?? 0) <= 400 &&
        (c.Accessibility?.Length ?? 0) <= 400 &&
        !new[] { c.Layout, c.Amenities, c.Accessibility }.Any(v => v?.Any(char.IsControl) == true) &&
        (c.RoomId.HasValue || (c.Adults.HasValue && c.Children.HasValue &&
            !string.IsNullOrWhiteSpace(c.Layout) && !string.IsNullOrWhiteSpace(c.Code) &&
            c.Code.Length <= 32 && c.Code.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')));

    public async Task<string> Apply(CatalogueCommand command)
    {
        if (!Writable || string.IsNullOrWhiteSpace(db.Actor)) throw new UnauthorizedAccessException();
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

    public static async Task<bool> HasCommitments(RazorPagesMovieContext db, int id) =>
        await db.Holds.AnyAsync(h => h.RoomId == id && h.ReleasedUtc == null && h.ExpiresUtc > DateTime.UtcNow) ||
        await db.RoomReservationcs.AnyAsync(a => a.RoomId == id && a.Status == 1 &&
            db.Reservations.Any(s => s.Id == a.ResevationId && s.validity == 1 &&
                (s.status == ReservationLifecycle.Booked || s.status == ReservationLifecycle.CheckedIn)));
}
