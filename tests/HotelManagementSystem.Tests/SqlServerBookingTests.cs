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
            var room = new Room { RoomNo = "TEST-101", IsAvailable = 1 };
            var user = new ApplicationUser { UserName = "booking-test", SecondaryUserId = 1 };
            database.AddRange(room, user);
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
                    ["SelectedRoomIds"] = room.Id.ToString(CultureInfo.InvariantCulture)
                });
                var page = new CreateModel(context, new ReservationService(context), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = new Reservations
                    {
                        CustomerName = guest, NIN = "TEST-001", Address = "Example Street",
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
            Assert.False(await ReservationBookingGuard.HasConflictAsync(database, [room.Id], end, end.AddDays(1)));
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }
    }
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
