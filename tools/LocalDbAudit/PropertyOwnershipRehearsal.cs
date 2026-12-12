using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

public sealed record OwnershipRehearsalResult(
    bool Completed, IReadOnlyDictionary<string, long> Audit, IReadOnlyDictionary<string, long>? ScopedRows);

internal static class PropertyOwnershipRehearsal
{
    private const string InitialMigration = "20241029101952_InitialCreate";
    private const string OwnershipMigration = "20261211084606_AddPropertyOwnership";

    internal static async Task<IReadOnlyDictionary<string, long>> RunAsync(SqlConnection copy)
    {
        // The only caller hands us a freshly restored, randomly named LocalDB audit copy.
        if (!copy.Database.StartsWith("HotelPhase05Audit_", StringComparison.Ordinal) ||
            !string.Equals(new SqlConnectionStringBuilder(copy.ConnectionString).DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The rehearsal requires a disposable LocalDB audit copy.");

        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(copy).Options;
        await using var database = new RazorPagesMovieContext(options);
        var applied = (await database.Database.GetAppliedMigrationsAsync()).ToArray();
        if (!applied.SequenceEqual([InitialMigration]) && !applied.SequenceEqual([InitialMigration, OwnershipMigration]))
            throw new InvalidOperationException("The copy does not match the supported Phase 04 or Phase 05 schema history.");

        var before = await ReadBookingAndLedgerFingerprintAsync(copy);
        await database.GetService<IMigrator>().MigrateAsync(OwnershipMigration);

        await using var transaction = await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (await database.Set<Tenant>().AnyAsync() || await database.Set<Hotel>().AnyAsync() ||
            await database.Set<HotelMembership>().AnyAsync())
            throw new InvalidOperationException("The copy already has property ownership records. The rehearsal only handles an unassigned database.");

        var tenant = new Tenant { Id = Guid.NewGuid(), Code = "development", Name = "Development Tenant" };
        var hotel = new Hotel
        {
            Id = Guid.NewGuid(), TenantId = tenant.Id, Code = "development", Name = "Development Property",
            TimeZoneId = "Asia/Colombo"
        };
        database.AddRange(tenant, hotel);
        await database.SaveChangesAsync();

        var counts = new Dictionary<string, long>
        {
            ["Rooms"] = await AssignAsync<Room>(),
            ["Reservations"] = await AssignAsync<Reservations>(),
            ["Room assignments"] = await AssignAsync<RoomReservationcs>(),
            ["Reservation notes"] = await AssignAsync<ReservationNotes>(),
            ["Billing lines"] = await AssignAsync<Bill>(),
            ["Settings"] = await AssignAsync<SysPara>(),
            ["Exchange rates"] = await AssignAsync<ExchangeRate>(),
            ["Food items"] = await AssignAsync<Food>(),
            ["Beverages"] = await AssignAsync<Beverage>(),
            ["Third-party handlers"] = await AssignAsync<ThirdPartyHandlers>()
        };

        var after = await ReadBookingAndLedgerFingerprintAsync(copy, (SqlTransaction)transaction.GetDbTransaction());
        if (!before.AsSpan().SequenceEqual(after))
            throw new InvalidOperationException("Booking or invoice fields changed during the rehearsal.");

        await transaction.CommitAsync();
        return counts;

        async Task<long> AssignAsync<TEntity>() where TEntity : class
        {
            var rows = database.Set<TEntity>();
            var expected = await rows.LongCountAsync();
            if (await rows.AnyAsync(row => EF.Property<Guid?>(row, "TenantId") != null ||
                EF.Property<Guid?>(row, "HotelId") != null))
                throw new InvalidOperationException($"Unexpected ownership on {typeof(TEntity).Name} rows.");

            await rows.ExecuteUpdateAsync(update => update
                .SetProperty(row => EF.Property<Guid?>(row, "TenantId"), tenant.Id)
                .SetProperty(row => EF.Property<Guid?>(row, "HotelId"), hotel.Id));

            // The audit uses SET NOCOUNT ON, so verify persisted scope instead of the driver's affected-row count.
            var scoped = await rows.LongCountAsync(row => EF.Property<Guid?>(row, "TenantId") == tenant.Id &&
                EF.Property<Guid?>(row, "HotelId") == hotel.Id);
            if (scoped != expected)
                throw new InvalidOperationException($"Ownership verification failed for {typeof(TEntity).Name} rows.");
            return scoped;
        }
    }

    private static async Task<byte[]> ReadBookingAndLedgerFingerprintAsync(
        SqlConnection copy, SqlTransaction? transaction = null)
    {
        // Compare keys, dates, lifecycle, amounts and ledger references without printing customer data.
        await using var command = new SqlCommand("""
            SELECT HASHBYTES('SHA2_256', CONCAT(
                (SELECT Id, CheckInDate, ExpectedCheckOutDate, RealCheckOutDate, status, validity,
                        SelectedCurrency, DiscountRate, DiscountedPrice, TotalAmount, TotalFinalAmount
                 FROM dbo.Reservations ORDER BY Id FOR JSON PATH, INCLUDE_NULL_VALUES), N'|',
                (SELECT Id, RoomId, ResevationId, CheckInDate, CheckOutDate, Status, roomPrice
                 FROM dbo.RoomReservationcs ORDER BY Id FOR JSON PATH, INCLUDE_NULL_VALUES), N'|',
                (SELECT Id, InvoiceNo, Category, ItemPrice, ItemQty, itemVat, tranStatus
                 FROM dbo.BillingTransactions ORDER BY Id FOR JSON PATH, INCLUDE_NULL_VALUES)
            ));
            """, copy, transaction) { CommandTimeout = 300 };
        return (byte[])(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("Unable to compare booking and ledger values."));
    }
}
