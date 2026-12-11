using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;
using RazorPagesMovie.Services;

namespace RazorPagesMovie.Data
{
    public class RazorPagesMovieContext : IdentityDbContext<ApplicationUser>
    {
        public RazorPagesMovieContext(DbContextOptions<RazorPagesMovieContext> options)
            : base(options)
        {
        }

        public DbSet<RazorPagesMovie.Models.Room> Room { get; set; } = default!;
        public DbSet<RazorPagesMovie.Models.Reservations> Reservations { get; set; } = default!;

        public DbSet<RazorPagesMovie.Models.Food> Food { get; set; } = default!;

        public DbSet<RazorPagesMovie.Models.Beverage> Beverage { get; set; } = default!;
        public DbSet<RazorPagesMovie.Models.ThirdPartyHandlers> ThirdPartyHandlers { get; set; } = default!;

        public DbSet<Bill> BillingTransactions { get; set; } = default!;

         public DbSet<RazorPagesMovie.Models.ExchangeRate> ExchangeRate { get; set; } = default!;

        public DbSet<RazorPagesMovie.Models.RoomReservationcs> RoomReservationcs { get; set; } = default!;

        public DbSet<RazorPagesMovie.Models.SysPara> SysPara { get; set; } = default!; 

        public DbSet<ApplicationUser> ApplicationUsers { get; set; }
        
        public DbSet<RazorPagesMovie.Models.ReservationNotes> ReservationNotes { get; set; } = default!;

        public DbSet<RoomChargeResult> RoomChargeResults { get; set; }
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            PropertyOwnershipModel.Configure(modelBuilder);

            // Configure RoomChargeResult as keyless
            modelBuilder.Entity<RoomChargeResult>().HasNoKey();
        }


        public async Task<DashboardViewModel> GetDashboardValuesAsync()
        {
            var today = ReservationBookingGuard.HotelToday();
            var tomorrow = today.AddDays(1);
            var dayAfterTomorrow = tomorrow.AddDays(1);
            var reservations = Reservations.Where(reservation => reservation.validity == 1);
            var assigned = reservations.Where(reservation => RoomReservationcs.Any(room =>
                room.ResevationId == reservation.Id && room.Status == 1));
            var occupied = ReservationBookingGuard.OccupiedRooms(this);
            var reservedTonight = ReservationBookingGuard.OverlappingRooms(this, today, tomorrow);

            var stays = await assigned.GroupBy(_ => 1).Select(group => new
            {
                Upcoming = group.Count(r => r.status == ReservationLifecycle.Booked && r.CheckInDate >= today),
                Active = group.Count(r => r.status == ReservationLifecycle.CheckedIn),
                Arrivals = group.Count(r => r.status == ReservationLifecycle.Booked &&
                    r.CheckInDate >= today && r.CheckInDate < tomorrow),
                Departures = group.Count(r => r.status == ReservationLifecycle.CheckedIn &&
                    r.ExpectedCheckOutDate >= today && r.ExpectedCheckOutDate < tomorrow),
                ArrivalsTomorrow = group.Count(r => r.status == ReservationLifecycle.Booked &&
                    r.CheckInDate >= tomorrow && r.CheckInDate < dayAfterTomorrow),
                DeparturesTomorrow = group.Count(r => r.status == ReservationLifecycle.CheckedIn &&
                    r.ExpectedCheckOutDate >= tomorrow && r.ExpectedCheckOutDate < dayAfterTomorrow)
            }).SingleOrDefaultAsync();

            return new DashboardViewModel
            {
                TotalReservation = await reservations.CountAsync(),
                UpcomingReservation = stays?.Upcoming ?? 0,
                ActiveReservation = stays?.Active ?? 0,
                TotalRooms = await Room.CountAsync(),
                AvailableRoomCountToday = await Room.CountAsync(room => room.IsAvailable == 1 &&
                    !reservedTonight.Any(stay => stay.RoomId == room.Id)),
                OccupiedRoomCountToday = await Room.CountAsync(room => occupied.Any(stay => stay.RoomId == room.Id)),
                IntendedCheckinCountToday = stays?.Arrivals ?? 0,
                IntendedCheckOutCountToday = stays?.Departures ?? 0,
                IntendedCheckinCountTomorrow = stays?.ArrivalsTomorrow ?? 0,
                IntendedCheckOutCountTomorrow = stays?.DeparturesTomorrow ?? 0
            };
        }

    }
    public class RoomChargeResult
    {
        public decimal TotalRoomCharge { get; set; }
    }
}