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
            InitialCatalog = $"HotelPhase05Audit_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        await using var database = new RazorPagesMovieContext(options);

        try
        {
            await database.Database.MigrateAsync();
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

            await using var sql = new SqlConnection(connection.ConnectionString);
            await sql.OpenAsync();
            await using var command = sql.CreateCommand();
            command.CommandText = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "phase05-audit.sql"));
            var findings = new Dictionary<string, long>();
            await using (var reader = await command.ExecuteReaderAsync())
            {
                while (await reader.ReadAsync())
                    findings.Add(reader.GetString(0), reader.GetInt64(1));
            }

            Assert.Equal(21, findings.Count);
            Assert.Equal(1L, findings["Assignments without room"]);
            Assert.Equal(1L, findings["Billing lines with missing reservation"]);
            Assert.Equal(1L, findings["Finalized net total differs from active ledger"]);
            Assert.Equal(1L, findings["Overlapping active stay pairs"]);
            Assert.Equal(0L, findings["Assignments without reservation"]);
            Assert.Equal(0L, findings["Active reservations without active assignment"]);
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
            !new SqlConnectionStringBuilder(value).DataSource.StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase))
            Skip = $"Set {LocalSqlServerFactAttribute.ConnectionVariable} to a disposable Windows LocalDB instance.";
    }
}
