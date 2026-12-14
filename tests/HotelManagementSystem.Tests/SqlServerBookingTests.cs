using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;
using RazorPagesMovie.Pages.Reserve;
using RazorPagesMovie.Services;
using Xunit;

namespace HotelManagementSystem.Tests;

public sealed class SqlServerBookingTests
{
    [LocalSqlServerFact]
    public async Task OverlappingCreatesCommitOneCompleteReservation()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {
            InitialCatalog = $"HotelManagementTests_{Guid.NewGuid():N}"
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RazorPagesMovieContext>(options => options.UseSqlServer(connection.ConnectionString));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<RazorPagesMovieContext>();
        await using var provider = services.BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var database = setup.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();

        try
        {
            await database.Database.MigrateAsync();
            var room = new Room { RoomNo = "TEST-101", RoomType = "Test", PriceUSD = 999, BedsCount = 1, IsAvailable = 1 };
            var user = new ApplicationUser { UserName = "booking-test", SecondaryUserId = 1 };
            database.AddRange(room, user, RateCalendar.Publish("Test", 1, new() { Base = new() { USD = 65, LKR = 19500 } }, "fixture"));
            await database.SaveChangesAsync();

            var start = new DateTime(2035, 5, 10);
            var end = start.AddDays(2);
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task<IActionResult> CreateAsync(string guest)
            {
                await using var scope = provider.CreateAsyncScope();
                var context = scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var http = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, user.Id)], "test"))
                };
                http.Request.Form = new FormCollection(new Dictionary<string, StringValues>
                {
                    ["checkInDate"] = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ["checkOutDate"] = end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    [$"preview-USD-{room.Id}"] = "130",
                    [$"version-{room.Id}"] = (await context.TypeRates.SingleAsync()).Id.ToString("N"),
                    ["SelectedRoomIds"] = room.Id.ToString(CultureInfo.InvariantCulture)
                });
                var page = new CreateModel(context, new ReservationService(context), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = new Reservations
                    {
                        SelectedCurrency = "USD", CustomerName = guest, NIN = "TEST-001", Address = "Example Street",
                        Country = "Example", Mobile = "+1 202-555-0100", GuestCount = 1
                    }
                };
                await gate.Task;
                return await page.OnPostAsync();
            }

            var requests = new[] { CreateAsync("Guest A"), CreateAsync("Guest B") };
            gate.SetResult();
            var results = await Task.WhenAll(requests);
            Assert.Single(results.OfType<RedirectToPageResult>());
            Assert.Single(results.OfType<PageResult>());

            var reservation = Assert.Single(await database.Reservations.AsNoTracking().ToListAsync());
            var booking = Assert.Single(await database.RoomReservationcs.AsNoTracking().ToListAsync());
            Assert.Equal(reservation.Id, booking.ResevationId);
            Assert.Equal(room.Id, booking.RoomId);
            Assert.Equal(65m, booking.roomPrice);
            Assert.Contains("Arrival is booked", await new ReservationLifecycle(database)
                .ApplyAsync(reservation.Id, ReservationAction.CheckIn));
            Assert.Contains("manager", await new ReservationLifecycle(database)
                .ApplyAsync(reservation.Id, ReservationAction.EarlyCheckIn, 1, 65));
            Assert.False(await ReservationBookingGuard.HasConflictAsync(database, [room.Id], end, end.AddDays(1)));
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    [LocalSqlServerFact]
    public async Task ConcurrentCheckoutPostsOneRoomChargeAndCancellationReleasesAssignedRooms()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {
            InitialCatalog = $"HotelManagementTests_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<RazorPagesMovieContext>()
            .UseSqlServer(connection.ConnectionString).Options;
        await using var database = new RazorPagesMovieContext(options);

        try
        {
            await database.Database.MigrateAsync();
            var today = ReservationBookingGuard.HotelToday();
            var rooms = new[]
            {
                new Room { RoomNo = "101", BedsCount = 1, IsAvailable = 1, PriceUSD = 50 },
                new Room { RoomNo = "102", BedsCount = 1, IsAvailable = 1, PriceUSD = 75 }
            };
            var cancelled = NewReservation("Cancelled", today.AddDays(2));
            var stay = NewReservation("Checked out", today);
            database.AddRange(rooms);
            database.AddRange(cancelled, stay);
            await database.SaveChangesAsync();
            foreach (var reservation in new[] { cancelled, stay })
            {
                foreach (var room in rooms)
                {
                    database.RoomReservationcs.Add(new RoomReservationcs
                    {
                        RoomId = room.Id, ResevationId = reservation.Id, Status = 1,
                        roomPrice = room.PriceUSD,
                        CheckInDate = reservation.CheckInDate, CheckOutDate = reservation.ExpectedCheckOutDate
                    });
                }
            }
            await database.SaveChangesAsync();

            async Task<string?> ApplyAsync(int id, ReservationAction action)
            {
                await using var context = new RazorPagesMovieContext(options);
                return await new ReservationLifecycle(context).ApplyAsync(id, action);
            }

            Assert.NotNull(await ApplyAsync(stay.Id, ReservationAction.CheckOut));
            Assert.NotNull(await ApplyAsync(stay.Id, ReservationAction.Finalize));
            Assert.Null(await ApplyAsync(cancelled.Id, ReservationAction.Cancel));
            Assert.NotNull(await ApplyAsync(cancelled.Id, ReservationAction.CheckIn));
            Assert.False(await ReservationBookingGuard.HasConflictAsync(database, [rooms[0].Id],
                cancelled.CheckInDate, cancelled.ExpectedCheckOutDate));
            Assert.All(await database.RoomReservationcs.AsNoTracking()
                .Where(room => room.ResevationId == cancelled.Id).ToListAsync(), room => Assert.Equal(2, room.Status));

            Assert.Null(await ApplyAsync(stay.Id, ReservationAction.CheckIn));
            Assert.NotNull(await ApplyAsync(stay.Id, ReservationAction.CheckIn));
            Assert.NotNull(await ApplyAsync(stay.Id, ReservationAction.Cancel));
            var following = NewReservation("Following stay", today.AddDays(2));
            database.Reservations.Add(following);
            await database.SaveChangesAsync();
            database.RoomReservationcs.Add(new RoomReservationcs
            {
                RoomId = rooms[1].Id, ResevationId = following.Id, Status = 1,
                CheckInDate = following.CheckInDate, CheckOutDate = following.ExpectedCheckOutDate
            });
            await database.SaveChangesAsync();
            await using (var changeContext = new RazorPagesMovieContext(options))
            {
                var lifecycle = new ReservationLifecycle(changeContext);
                Assert.NotNull(await lifecycle.ChangeCheckoutAsync(stay.Id, today));
                Assert.NotNull(await lifecycle.ChangeCheckoutAsync(stay.Id, today.AddDays(3)));
            }

            var originalEnd = await database.Reservations.AsNoTracking().Where(row => row.Id == stay.Id)
                .Select(row => row.ExpectedCheckOutDate).SingleAsync();
            Assert.Equal(today.AddDays(2), originalEnd);
            Assert.All(await database.RoomReservationcs.AsNoTracking().Where(room => room.ResevationId == stay.Id)
                .ToListAsync(), room => Assert.Equal(originalEnd, room.CheckOutDate));
            var dashboard = await database.GetDashboardValuesAsync();
            Assert.Equal(2, dashboard.TotalRooms);
            Assert.Equal(2, dashboard.OccupiedRoomCountToday);
            Assert.Equal(0, dashboard.AvailableRoomCountToday);

            rooms[0].PriceUSD = 999;
            await database.SaveChangesAsync();
            var results = await Task.WhenAll(ApplyAsync(stay.Id, ReservationAction.CheckOut),
                ApplyAsync(stay.Id, ReservationAction.CheckOut));
            Assert.Single(results, result => result == null);
            Assert.NotNull(await ApplyAsync(stay.Id, ReservationAction.CheckOut));
            var entries = await database.BillingTransactions.AsNoTracking()
                .Where(entry => entry.InvoiceNo == stay.Id).OrderBy(entry => entry.Id).ToListAsync();
            Assert.Equal(3, entries.Count);
            Assert.Null(entries[0].ItemPrice);
            Assert.Equal(250m, entries[1].ItemPrice);
            Assert.Equal(-25m, entries[2].ItemPrice);
            Assert.Null(await ApplyAsync(stay.Id, ReservationAction.Finalize));
            Assert.NotNull(await ApplyAsync(stay.Id, ReservationAction.Finalize));

            var final = await database.Reservations.AsNoTracking().SingleAsync(row => row.Id == stay.Id);
            Assert.Equal(ReservationLifecycle.Finalized, final.status);
            Assert.Equal(250m, final.TotalAmount);
            Assert.Equal(225m, final.TotalFinalAmount);
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }

    private static Reservations NewReservation(string name, DateTime start) => new()
    {
        CustomerName = name, NIN = "TEST", Address = "Example", Country = "Example",
        Mobile = "+1 202-555-0100", CheckInDate = start, ExpectedCheckOutDate = start.AddDays(2),
        SelectedCurrency = "USD", GuestCount = 2, DiscountRate = 10
    };

}

public sealed class LocalSqlServerFactAttribute : FactAttribute
{
    internal const string ConnectionVariable = "HOTEL_TEST_SQLSERVER";

    public LocalSqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
            Skip = $"Set {ConnectionVariable} to a disposable SQL Server developer instance.";
    }
}
