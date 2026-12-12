using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class Phase05AuditTests
{
    [Phase05LocalDbFact]
    public async Task AuditCountsLegacyAnomaliesAndAllowsSameDayTurnover()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {
            InitialCatalog = $"HotelPhase05Fixture_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        await using var database = new RazorPagesMovieContext(options);

        try
        {
            await database.GetService<IMigrator>().MigrateAsync("20261211084606_AddPropertyOwnership");
            var start = new DateTime(2035, 5, 10);
            var room = new Room { RoomNo = "AUDIT-101", BedsCount = 1, IsAvailable = 1 };
            var first = Booking(start, start.AddDays(2));
            var overlap = Booking(start.AddDays(1), start.AddDays(2));
            var turnover = Booking(start.AddDays(2), start.AddDays(3));
            var finalized = Booking(start, start.AddDays(1));
            finalized.status = 3;
            finalized.TotalFinalAmount = 125;
            database.AddRange(room, first, overlap, turnover, finalized);
            await database.SaveChangesAsync();
            foreach (var booking in new[] { first, overlap, turnover })
                database.RoomReservationcs.Add(Assignment(booking, room.Id));
            database.RoomReservationcs.Add(Assignment(turnover, int.MaxValue));
            database.BillingTransactions.AddRange(
                new Bill { InvoiceNo = finalized.Id, ItemPrice = 100, ItemQty = 1, tranStatus = 1 },
                new Bill { InvoiceNo = long.MaxValue, ItemPrice = 10, ItemQty = 1, tranStatus = 1 });
            await database.SaveChangesAsync();

            var findings = await LocalDbAudit.RunAsync(connection.InitialCatalog);
            Assert.Equal(4, await database.Reservations.CountAsync());
            Assert.Equal(4, await database.RoomReservationcs.CountAsync());

            Assert.Equal(21, findings.Count);
            Assert.Equal(1L, findings["Assignments without room"]);
            Assert.Equal(1L, findings["Billing lines with missing reservation"]);
            Assert.Equal(1L, findings["Finalized net total differs from active ledger"]);
            Assert.Equal(1L, findings["Overlapping active stay pairs"]);
            Assert.Equal(0L, findings["Assignments without reservation"]);
            Assert.Equal(0L, findings["Active reservations without active assignment"]);
            var blocked = await LocalDbAudit.RehearseAsync(connection.InitialCatalog);
            Assert.False(blocked.Completed);
            Assert.Null(blocked.ScopedRows);

            // Existing orphans must stop enforcement without partially upgrading the schema.
            var invalid = await Assert.ThrowsAsync<SqlException>(() => database.Database.MigrateAsync());
            Assert.Equal(547, invalid.Number);
            Assert.Contains("FK_Assignment_PropertyRoom", invalid.Message);
            Assert.DoesNotContain("20261213010000_EnforcePropertyLinks", await database.Database.GetAppliedMigrationsAsync());
            Assert.Equal(4, await database.RoomReservationcs.CountAsync());
            Assert.Equal(1L, blocked.Audit["Assignments without room"]);

        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    private static Reservations Booking(DateTime arrival, DateTime departure) => new()
    {
        CustomerName = "Synthetic audit guest", NIN = "AUDIT-001", Address = "Example street",
        Country = "Example", Mobile = "+1 202-555-0100", GuestCount = 1,
        CheckInDate = arrival, ExpectedCheckOutDate = departure
    };

    private static RoomReservationcs Assignment(Reservations booking, int roomId) => new()
    {
        ResevationId = booking.Id, RoomId = roomId, Status = 1,
        CheckInDate = booking.CheckInDate, CheckOutDate = booking.ExpectedCheckOutDate
    };
}

public sealed class Phase05LocalDbFactAttribute : FactAttribute
{
    public Phase05LocalDbFactAttribute()
    {
        var value = Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable);
        if (string.IsNullOrWhiteSpace(value) ||
            !string.Equals(new SqlConnectionStringBuilder(value).DataSource, @"(localdb)\MSSQLLocalDB", StringComparison.OrdinalIgnoreCase))
            Skip = $"Set {LocalSqlServerFactAttribute.ConnectionVariable} to a disposable Windows LocalDB instance.";
    }
}
