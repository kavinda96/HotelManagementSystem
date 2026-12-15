using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;

public static partial class LocalDbAudit
{
    public static Task<string> CatalogueRehearsal(string source)
    {
        if (source != "HotelBlueSkyDev" && !(source.StartsWith("HotelPhase05Tenancy_", StringComparison.Ordinal)
            && Guid.TryParseExact(source["HotelPhase05Tenancy_".Length..], "N", out _)))
            throw new ArgumentException("Expected a supported development database.");
        return OnCopyAsync(source, async (target, restore) =>
        {
            await using var db = new RazorPagesMovieContext(new DbContextOptionsBuilder<RazorPagesMovieContext>()
                .UseSqlServer(target).Options);
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            var known = db.Database.GetMigrations().ToArray();
            if (applied.Length is not (3 or 4 or 5 or 6 or 7 or 8) || !known.Take(applied.Length).SequenceEqual(applied) ||
                known.Last() != "20261215090000_ReservationFoundation")
                throw new InvalidOperationException("Unexpected migration history.");
            var before = await Capture(target);
            await db.Database.MigrateAsync();
            await db.Database.MigrateAsync();
            var after = await Capture(target);
            var recovered = await restore();
            if (!before.SequenceEqual(after) || !before.SequenceEqual(recovered) ||
                (await db.Database.GetPendingMigrationsAsync()).Any())
                throw new InvalidOperationException("Catalogue rehearsal did not reconcile.");
            return $"Verified {applied.Last()} upgrade, repeat application and independent restore.";
        }, Capture);
    }

    private static async Task<byte[]> Capture(SqlConnection copy)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var table in new[] { "Room", "RoomReservationcs", "Reservations", "SysPara",
                     "BillingTransactions", "Holds", "Seasons", "Revisions", "AccommodationTypes",
                     "PhysicalBeds", "CatalogueChanges", "AccommodationUnits", "InventoryProducts", "ProductUnits", "LinkedClaims", "InventoryBlocks", "RatePlans", "TypeRates", "UnitRecords" })
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(table));
            await using var command = Command(copy, $"IF OBJECT_ID('dbo.{table}') IS NOT NULL SELECT * FROM dbo.[{table}] ORDER BY Id;");
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var values = new object[reader.FieldCount];
                reader.GetValues(values);
                hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(values));
            }
        }
        return hash.GetHashAndReset();
    }
}
