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
            if (applied.Length is not (3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 19 or 20 or 21 or 22) || !known.Take(applied.Length).SequenceEqual(applied) ||
                known[^13] != "20261215120000_CommercialDesk" || known[^12] != "20261216090000_PropertyOperations" ||
                known[^11] != "20261216120000_BedCare" || known[^10] != "20261216160000_TentativeStays" || known[^9] != "20261217090000_ShortHolds" || known[^8] != "20261218090000_FinancialJournal" || known[^7] != "20261220090000_StaffControl" || known[^6] != "20261221090000_StayReceipts" || known[^5] != "20261222090000_SourcePricing" || known[^4] != "20261223090000_AdvanceAssignments" || known[^3] != "20261224090000_OperationalStorage" || known[^2] != "20261225090000_DirectRequests" || known.Last() != "20261226090000_HotelWebsites")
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
                     "PhysicalBeds", "CatalogueChanges", "AccommodationUnits", "InventoryProducts", "ProductUnits", "LinkedClaims", "InventoryBlocks", "RatePlans", "TypeRates", "UnitRecords",
                     "CommercialVersions", "ReservationLines", "ReservationLineVersions", "ReservationLineAssignments",
                     "ReservationLineNights", "ReservationPartySlots", "ReservationGuestNights", "DeskPolicies",
                     "DeskQuotes", "DeskDecisions", "DeskClaims", "GuestCards", "GuestRegistration", "GuestEvents", "UnitCare", "GroupPicks", "TradeTerms", "MixedOrders", "TentativeEvents", "ShortHolds", "ShortHoldLimits", "FinancialJournal", "StayReceipts", "SourceRules", "SalePrices", "ChannelUpdates", "ManualPricePolicy", "PriceAmendments" })
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(table));
            // D1 adds legacy booking headers. Hash only pre-existing, unchanged contracts.
            var order=table switch
            {
                "PriceAmendments"=>"TenantId,HotelId,StayId,RevisionId",
                "ManualPricePolicy"=>"TenantId,HotelId",
                "SourceRules"=>"TenantId,HotelId,Code",
                "SalePrices"=>"TenantId,HotelId,StayId",
                "CommercialVersions"=>"TenantId,HotelId,ReservationId,RevisionId",
                "ReservationLines"=>"TenantId,HotelId,ReservationId,LineId",
                "ReservationLineVersions"=>"TenantId,HotelId,ReservationId,RevisionId,LineId",
                "ReservationLineAssignments"=>"TenantId,HotelId,ReservationId,RevisionId,LineId,RoomId",
                "ReservationLineNights"=>"TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate",
                "ReservationPartySlots"=>"TenantId,HotelId,ReservationId,RevisionId,Slot",
                "ReservationGuestNights"=>"TenantId,HotelId,ReservationId,RevisionId,Slot,ServiceDate",
                "DeskPolicies"=>"TenantId,HotelId,TypeId,Version",
                "DeskDecisions"=>"TenantId,HotelId,QuoteId,LineId,RuleCode,Decision",
                "GroupPicks"=>"TenantId,HotelId,QuoteId",
                "GuestRegistration"=>"TenantId,HotelId,ReservationId,Slot",
                "GuestCards" or "DeskQuotes"=>"TenantId,HotelId,Id",
                "DeskClaims"=>"TenantId,HotelId,RoomId,ServiceDate",
                _=>"Id"
            };
            await using var command = Command(copy, $"IF OBJECT_ID('dbo.{table}') IS NOT NULL SELECT * FROM dbo.[{table}] ORDER BY {order};");
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var values = new object[reader.FieldCount];
                reader.GetValues(values);
                // Historical inspections predate BedId. Normalize only the new trailing NULL.
                if(table=="UnitCare" && reader.GetName(reader.FieldCount-1)=="BedId" && values[^1] is DBNull)
                    values=values[..^1];
                hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(values));
            }
        }
        return hash.GetHashAndReset();
    }
}
