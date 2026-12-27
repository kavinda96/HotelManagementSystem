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
            string[] expectedTail = [
                "20261215120000_CommercialDesk",
                "20261216090000_PropertyOperations",
                "20261216120000_BedCare",
                "20261216160000_TentativeStays",
                "20261217090000_ShortHolds",
                "20261218090000_FinancialJournal",
                "20261220090000_StaffControl",
                "20261221090000_StayReceipts",
                "20261222090000_SourcePricing",
                "20261223090000_AdvanceAssignments",
                "20261224090000_OperationalStorage",
                "20261225090000_DirectRequests",
                "20261226090000_HotelWebsites",
                "20261227090000_ExpenseEvents",
                "20261228090000_StockLedger"
            ];
            if (applied.Length is <3 or >24 || !known.Take(applied.Length).SequenceEqual(applied) ||
                !known.TakeLast(expectedTail.Length).SequenceEqual(expectedTail))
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
