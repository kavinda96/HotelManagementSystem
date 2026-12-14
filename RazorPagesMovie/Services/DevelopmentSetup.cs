using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Data;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Services;

internal static class DevelopmentSetup
{
    private const string AdminRole = "Admin";

    public static async Task RunAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<RazorPagesMovieContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var settings = configuration.GetSection("DevelopmentSetup");

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (!await roles.RoleExistsAsync(AdminRole))
            RequireSuccess(await roles.CreateAsync(new IdentityRole(AdminRole)), "create the Admin role");

        if ((await users.GetUsersInRoleAsync(AdminRole)).Count == 0)
        {
            var email = settings["AdminEmail"]?.Trim();
            var password = settings["AdminPassword"];
            if (string.IsNullOrEmpty(email) || string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException("Set DevelopmentSetup:AdminEmail and DevelopmentSetup:AdminPassword locally.");

            if (await users.FindByNameAsync(email) != null || await users.FindByEmailAsync(email) != null)
                throw new InvalidOperationException("The bootstrap email already belongs to an account. Choose a new address.");

            var secondaryId = await users.Users.MaxAsync(user => (int?)user.SecondaryUserId) ?? 0;
            var admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                SecondaryUserId = checked(secondaryId + 1)
            };
            RequireSuccess(await users.CreateAsync(admin, password), "create the first administrator");
            RequireSuccess(await users.AddToRoleAsync(admin, AdminRole), "assign the Admin role");
        }

        if (settings.GetValue<bool>("SeedDemoData"))
            await SeedDemoDataAsync(context);

        await transaction.CommitAsync();
    }

    private static void RequireSuccess(IdentityResult result, string operation)
    {
        if (!result.Succeeded)
        {
            var codes = string.Join(", ", result.Errors.Select(error => error.Code));
            throw new InvalidOperationException($"Could not {operation}. Identity errors [{codes}].");
        }
    }

    private static async Task SeedDemoDataAsync(RazorPagesMovieContext context)
    {
        var hotelSettings = new Dictionary<string, string>
        {
            ["HOTELNAME"] = "Demo Hotel",
            ["PHONE"] = "+1 202-555-0100",
            ["ADDRESS1"] = "100 Example Street",
            ["ADDRESS2"] = "Demo City",
            ["EMAIL"] = "hotel@example.invalid"
        };

        foreach (var (key, value) in hotelSettings)
        {
            if (!await context.SysPara.AnyAsync(setting => setting.Key == key))
                context.SysPara.Add(new SysPara { Key = key, Value = value });
        }

        const string roomNumber = "DEMO-101";
        if (!await context.TypeRates.AnyAsync(r => r.Code == "Double"))
            context.TypeRates.Add(RateCalendar.Publish("Double", 1, new() { Base = new() { USD = 50, LKR = 15000 } }, "demo"));
        var room = await context.Room.FirstOrDefaultAsync(item => item.RoomNo == roomNumber);
        if (room == null)
        {
            room = new Room
            {
                RoomNo = roomNumber, RoomType = "Double", BedsCount = 2, IsAvailable = 1,
                Price = 0, PriceUSD = 0
            };
            context.Room.Add(room);
        }

        const string menuItem = "Demo breakfast";
        if (!await context.Food.AnyAsync(item => item.FoodName == menuItem))
        {
            context.Food.Add(new Food
            {
                FoodName = menuItem, FoodDescription = "Synthetic menu item",
                FoodType = 1, IsAvailable = 1, Price = 2500, PriceUSD = 8
            });
        }

        await context.SaveChangesAsync();

        var checkIn = ReservationBookingGuard.HotelToday().AddDays(1);
        var checkOut = checkIn.AddDays(2);
        const string reference = "DEMO-STAY-001";
        if (await context.Reservations.AnyAsync(item => item.BookingReference == reference) ||
            await ReservationBookingGuard.HasConflictAsync(context, [room.Id], checkIn, checkOut))
            return;

        var reservation = new Reservations
        {
            BookingReference = reference, CustomerName = "Demo Guest", NIN = "DEMO-001",
            Address = "100 Example Street", Country = "Example", Mobile = "+1 202-555-0101",
            CheckInDate = checkIn, ExpectedCheckOutDate = checkOut, GuestCount = 2,
            SelectedRooms = room.Id.ToString(), SelectedRoomsNos = roomNumber,
            SelectedCurrency = "LKR", MasterbillId = 0
        };
        context.Reservations.Add(reservation);
        await context.SaveChangesAsync();

        context.RoomReservationcs.Add(new RoomReservationcs
        {
            RoomId = room.Id, ResevationId = reservation.Id,
            CheckInDate = checkIn, CheckOutDate = checkOut, Status = 1, roomPrice = 15000
        });
        await context.SaveChangesAsync();
    }
}
