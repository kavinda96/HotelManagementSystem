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

public sealed class PropertyReservationScopeTests
{
    [Phase05LocalDbFact]
    public async Task ReservationHandlersKeepReadsAndWritesWithinVerifiedMembership()
    {
        var connection = new SqlConnectionStringBuilder(
            Environment.GetEnvironmentVariable(LocalSqlServerFactAttribute.ConnectionVariable))
        {
            InitialCatalog = $"HotelPhase05Tenancy_{Guid.NewGuid():N}"
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<RazorPagesMovieContext>(options => options.UseSqlServer(connection.ConnectionString));
        services.AddIdentityCore<ApplicationUser>().AddEntityFrameworkStores<RazorPagesMovieContext>();
        await using var provider = services.BuildServiceProvider();
        await using var setup = provider.CreateAsyncScope();
        var database = setup.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        var start = new DateTime(2035, 5, 10);

        try
        {
            await database.Database.MigrateAsync();
            var tenant = new Tenant { Code = "scope-test", Name = "Synthetic tenant" };
            database.Add(tenant);
            await database.SaveChangesAsync();
            var first = new Hotel { TenantId = tenant.Id, Code = "first", Name = "First", TimeZoneId = "UTC" };
            var other = new Hotel { TenantId = tenant.Id, Code = "other", Name = "Other", TimeZoneId = "UTC" };
            var member = new ApplicationUser { UserName = "first-member", SecondaryUserId = 1 };
            var outsider = new ApplicationUser { UserName = "outsider", SecondaryUserId = 2 };
            database.AddRange(first, other, member, outsider);
            await database.SaveChangesAsync();
            database.AddRange(
                new HotelMembership { UserId = member.Id, TenantId = tenant.Id, HotelId = first.Id, IsActive = true },
                new HotelMembership { UserId = outsider.Id, TenantId = tenant.Id, HotelId = other.Id, IsActive = false });
            var firstRoom = new Room { RoomNo = "101", BedsCount = 1, IsAvailable = 1 };
            var otherRoom = new Room { RoomNo = "101", BedsCount = 1, IsAvailable = 1 };
            var otherStay = Guest("Other property guest", start);
            var handler = new ThirdPartyHandlers
            {
                CompanyName = "Synthetic agency", Address = "Example", ContactNo = "555-0100", Email = "agency@example.test"
            };
            Stamp(firstRoom, first);
            Stamp(otherRoom, other);
            Stamp(otherStay, other);
            Stamp(handler, other);
            await database.SaveChangesAsync();
            Stamp(new RoomReservationcs
            {
                ResevationId = otherStay.Id, RoomId = otherRoom.Id, Status = 1,
                CheckInDate = start, CheckOutDate = start.AddDays(2)
            }, other);
            await database.SaveChangesAsync();

            async Task RequestAsync(string userId, string path,
                Func<RazorPagesMovieContext, DefaultHttpContext, UserManager<ApplicationUser>, Task> run)
            {
                await using var request = provider.CreateAsyncScope();
                var context = request.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
                var users = request.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
                var http = Http(userId, path, firstRoom.Id);
                var called = false;
                await new PropertyReservationScopeMiddleware(async _ =>
                {
                    called = true;
                    await run(context, http, users);
                }).InvokeAsync(http, context);
                Assert.True(called);
            }

            async Task AssertDeniedAsync(string userId, string path)
            {
                await using var context = new RazorPagesMovieContext(
                    new DbContextOptionsBuilder<RazorPagesMovieContext>().UseSqlServer(connection.ConnectionString).Options);
                var http = Http(userId, path, firstRoom.Id);
                await new PropertyReservationScopeMiddleware(_ => throw new InvalidOperationException("Request was admitted."))
                    .InvokeAsync(http, context);
                Assert.Equal(StatusCodes.Status403Forbidden, http.Response.StatusCode);
            }

            await AssertDeniedAsync(outsider.Id, "/Reserve/Index");
            await AssertDeniedAsync(member.Id, "/Billing/Index");

            await RequestAsync(member.Id, "/Reserve/Index", async (db, _, _) =>
            {
                Assert.Empty(await db.Reservations.ToListAsync());
                var available = await new ReservationService(db).GetAvailableRooms(start, start.AddDays(2));
                Assert.Equal(firstRoom.Id, Assert.Single(available).Id);
            });

            await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
            {
                http.Request.Form = Http(member.Id, "/Reserve/Create", otherRoom.Id).Request.Form;
                var page = new CreateModel(db, new ReservationService(db), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("Rejected room", start)
                };
                Assert.IsType<PageResult>(await page.OnPostAsync());
                Assert.Empty(await db.Reservations.ToListAsync());
            });

            await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
            {
                var guest = Guest("Rejected agency", start);
                guest.ThirdPartyHandlerId = handler.Id;
                var page = new CreateModel(db, new ReservationService(db), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = guest
                };
                Assert.IsType<PageResult>(await page.OnPostAsync());
                Assert.Empty(await db.Reservations.ToListAsync());
            });

            await RequestAsync(member.Id, "/Reserve/Create", async (db, http, users) =>
            {
                var page = new CreateModel(db, new ReservationService(db), users)
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("First property guest", start)
                };
                Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
                Assert.Equal(first.Id, await db.Reservations.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
                Assert.Equal(first.Id, await db.RoomReservationcs.Select(row => EF.Property<Guid?>(row, "HotelId")).SingleAsync());
                Assert.Empty(await new ReservationService(db).GetAvailableRooms(start, start.AddDays(2)));
            });

            await RequestAsync(member.Id, "/Reserve/Edit", async (db, http, _) =>
            {
                var page = new EditModel(db, new ReservationService(db))
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("Forged edit", start)
                };
                page.Reservations.Id = otherStay.Id;
                Assert.IsType<NotFoundResult>(await page.OnPostAsync());
                Assert.IsType<NotFoundResult>(await page.OnGetAvailableRoomsAsync(
                    "2035-05-10", "2035-05-12", [], otherStay.Id));
            });

            await RequestAsync(member.Id, "/Reserve/Edit", async (db, http, _) =>
            {
                var own = await db.Reservations.SingleAsync();
                var page = new EditModel(db, new ReservationService(db))
                {
                    PageContext = new PageContext { HttpContext = http },
                    Reservations = Guest("Edited own guest", start)
                };
                page.Reservations.Id = own.Id;
                Assert.IsType<RedirectToPageResult>(await page.OnPostAsync());
                Assert.Equal("Edited own guest", await db.Reservations.Select(row => row.CustomerName).SingleAsync());
            });

            await RequestAsync(member.Id, "/Reserve/Delete", async (db, _, _) =>
            {
                var lifecycle = new ReservationLifecycle(db);
                Assert.NotNull(await lifecycle.ApplyAsync(otherStay.Id, ReservationAction.Cancel));
                var ownId = await db.Reservations.Select(row => row.Id).SingleAsync();
                Assert.Null(await lifecycle.ApplyAsync(ownId, ReservationAction.Cancel));
                Assert.Equal(firstRoom.Id, Assert.Single(await new ReservationService(db)
                    .GetAvailableRooms(start, start.AddDays(2))).Id);
            });
            Assert.Equal(1, await database.Reservations.Where(row => row.Id == otherStay.Id)
                .Select(row => row.validity).SingleAsync());
            Assert.Equal("Other property guest", await database.Reservations.Where(row => row.Id == otherStay.Id)
                .Select(row => row.CustomerName).SingleAsync());

            database.Add(new HotelMembership
            {
                UserId = member.Id, TenantId = tenant.Id, HotelId = other.Id, IsActive = true
            });
            await database.SaveChangesAsync();
            await AssertDeniedAsync(member.Id, "/Reserve/Index");
        }
        finally
        {
            await database.Database.EnsureDeletedAsync();
        }

        void Stamp(object entity, Hotel hotel)
        {
            var entry = database.Add(entity);
            entry.Property("TenantId").CurrentValue = hotel.TenantId;
            entry.Property("HotelId").CurrentValue = hotel.Id;
        }

        static DefaultHttpContext Http(string userId, string path, int roomId)
        {
            var http = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId)], "test"))
            };
            http.Request.RouteValues["page"] = path;
            http.Request.Form = new FormCollection(new Dictionary<string, StringValues>
            {
                ["checkInDate"] = "2035-05-10", ["checkOutDate"] = "2035-05-12", ["SelectedRoomIds"] = roomId.ToString()
            });
            return http;
        }
    }

    private static Reservations Guest(string name, DateTime start) => new()
    {
        CustomerName = name, NIN = "SCOPE-001", Address = "Example", Country = "Example",
        Mobile = "+1 202-555-0100", GuestCount = 1, CheckInDate = start, ExpectedCheckOutDate = start.AddDays(2)
    };
}
