using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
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
        public DbSet<AccommodationType> AccommodationTypes => Set<AccommodationType>();
        public DbSet<AccommodationUnit> AccommodationUnits => Set<AccommodationUnit>();
        public DbSet<PhysicalBed> PhysicalBeds => Set<PhysicalBed>();
        public DbSet<CatalogueChange> CatalogueChanges => Set<CatalogueChange>();
        public DbSet<InventoryProduct> InventoryProducts => Set<InventoryProduct>();
        public DbSet<ProductUnit> ProductUnits => Set<ProductUnit>();
        public DbSet<LinkedClaim> LinkedClaims => Set<LinkedClaim>();
        public DbSet<InventoryBlock> InventoryBlocks => Set<InventoryBlock>();
        public DbSet<TypeRate> TypeRates => Set<TypeRate>();
        public DbSet<UnitRecord> UnitRecords => Set<UnitRecord>();
        public DbSet<RatePlan> RatePlans => Set<RatePlan>();
        public DbSet<InventoryHold> Holds => Set<InventoryHold>();
        public DbSet<Season> Seasons => Set<Season>();
        public DbSet<StayRevision> Revisions => Set<StayRevision>();
        internal bool DomainRouting {get;set;}
        internal StaffAddress? Address {get;set;}
        internal async Task<bool> AllowsAddress(Guid tenant,Guid hotel,CancellationToken cancellation)
        {
            if(!DomainRouting) return true;
            if(Address is {} bound) return bound.TenantId==tenant && bound.HotelId==hotel;
            // Existing Azure address remains usable, but cannot bypass a suspension.
            return !await Database.SqlQuery<int>($"""
                SELECT 1 AS [Value] FROM dbo.KeeperStaffDomains
                WHERE TenantId={tenant} AND HotelId={hotel} AND Active=0 AND Retired=0
                """).AnyAsync(cancellation);
        }

        internal async Task<bool> AllowsStaffUser(string? id,CancellationToken cancellation)
        {
            if(string.IsNullOrEmpty(id)) return false;
            var rows=await Set<HotelMembership>().AsNoTracking().Where(m=>m.UserId==id && m.IsActive)
                .Take(2).ToListAsync(cancellation);
            return rows.Count==1 && await AllowsAddress(rows[0].TenantId,rows[0].HotelId,cancellation);
        }

        internal bool DirectConversion {get;set;}
        public string Actor { get; internal set; } = "";
        private bool ScopeRequired { get; set; }
        internal Guid? ActiveTenantId { get; set; }
        internal Guid? ActiveHotelId { get; set; }
        public bool RequiresPropertyScope => ScopeRequired;

        public string HotelTimeZoneId { get; private set; } = "Asia/Colombo";
        public HotelRights? Rights { get; internal set; }
        internal StaffStore? Staff { get; set; }
        public bool CanVisit(string page)=>Rights?.Page(page)??(page is not ("/Staff" or "/BookingRequests" or "/Expenses" or "/Stock") && StaffPolicy.Allows(Access,page));
        public StaffAccess Access { get; internal set; }
        public bool CanManageProperty => Access.HasFlag(StaffAccess.Manager);
        private bool RateJob { get; set; }

        internal async Task RequireRateTargetAsync(Guid tenantId, Guid hotelId, CancellationToken token)
        {
            await BindJobAsync(tenantId, hotelId, token);
            RateJob = true;
        }

        internal async Task BindJobAsync(Guid tenantId, Guid hotelId, CancellationToken token)
        {
            if (ScopeRequired || ChangeTracker.Entries().Any())
                throw new InvalidOperationException("Property jobs require a fresh context.");
            RequirePropertyScope();
            var zone = await Set<Hotel>().Where(h => h.Id == hotelId && h.TenantId == tenantId)
                .Select(h => h.TimeZoneId).SingleOrDefaultAsync(token);
            if (zone == null)
                throw new InvalidOperationException("Unknown property job target.");
            ActiveTenantId = tenantId;
            ActiveHotelId = hotelId;
            HotelTimeZoneId = RazorPagesMovie.Services.HotelClock.Zone(zone).Id;
        }

        internal void RequirePropertyScope() => ScopeRequired = true;

        internal async Task<bool> ResolvePropertyScopeAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
        {
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!ScopeRequired || ActiveHotelId.HasValue || principal.Identity?.IsAuthenticated != true ||
                string.IsNullOrWhiteSpace(userId))
                return false;

            // A property selector and explicit switching policy are outside this rehearsal.
            var memberships = await Set<HotelMembership>().AsNoTracking()
                .Where(row => row.UserId == userId && row.IsActive)
                .Join(Set<Hotel>(), row => new { row.TenantId, Id = row.HotelId },
                    hotel => new { hotel.TenantId, hotel.Id },
                    (row, hotel) => new { row.TenantId, row.HotelId, hotel.TimeZoneId })
                .Take(2).ToListAsync(cancellationToken);
            if (memberships.Count != 1 || !await AllowsAddress(memberships[0].TenantId,memberships[0].HotelId,cancellationToken))
                return false;

            HotelTimeZoneId = memberships[0].TimeZoneId;
            ActiveTenantId = memberships[0].TenantId;
            ActiveHotelId = memberships[0].HotelId;
            var grant = memberships[0].HotelId.ToString("D");
            var grants = await UserClaims.AsNoTracking()
                .Where(c => c.UserId == userId && c.ClaimValue == grant)
                .Select(c => c.ClaimType!).ToListAsync(cancellationToken);
            Access = StaffPolicy.Grants(grants);
            if(await UserClaims.AnyAsync(c=>(c.ClaimType=="hotel:owner" || c.ClaimType=="hotel:managed") && c.ClaimValue==grant,cancellationToken))
            {
                Staff=new StaffStore(this);
                await Staff.Load();
                Rights=await Staff.Resolve(userId);
                if(Rights==null || (!Rights.Owner && Rights.Actions.Count==0))return false;
                Access=Rights.Owner?StaffAccess.Manager:StaffAccess.None;
            }
            return true;
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ApplyPropertyScope();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ApplyPropertyScope();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void ApplyPropertyScope()
        {
            foreach (var hotel in ChangeTracker.Entries<Hotel>())
                if (hotel.State == EntityState.Added || hotel.Property(h => h.TimeZoneId).IsModified)
                    RazorPagesMovie.Services.HotelClock.Zone(hotel.Entity.TimeZoneId);
            if (ChangeTracker.Entries().Any(e => e.Entity is TypeRate or UnitRecord &&
                e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Operational and price versions are append-only.");
            if (ChangeTracker.Entries<RatePlan>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Published plan versions are immutable.");
            if (ChangeTracker.Entries<StayRevision>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Stay revisions are append-only.");
            if (!ScopeRequired)
                return;

            foreach (var entry in ChangeTracker.Entries().Where(entry =>
                (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted) &&
                (entry.Entity is Tenant or Hotel or HotelMembership || entry.Metadata.FindProperty("HotelId") != null)))
            {
                var allowed = RateJob
                    ? entry.Entity is Models.Food or Models.ExchangeRate
                    : entry.Entity is (Models.Reservations or Models.RoomReservationcs or StayRevision) &&
                      (Access & (StaffAccess.Manager | StaffAccess.Desk | StaffAccess.Cashier)) != 0 ||
                      entry.Entity is (InventoryHold or LinkedClaim) && (Access & (StaffAccess.Manager | StaffAccess.Desk)) != 0 ||
                      entry.Entity is (Bill or Models.ReservationNotes) &&
                      (Access & (StaffAccess.Manager | StaffAccess.Cashier)) != 0 ||
                      CanManageProperty && entry.Entity is (TypeRate or UnitRecord or RatePlan or InventoryProduct or ProductUnit or InventoryBlock or AccommodationType or AccommodationUnit or PhysicalBed or CatalogueChange or Season or Models.Room or Models.Food or Models.Beverage or Models.ThirdPartyHandlers or Models.SysPara);
                if (!ActiveTenantId.HasValue || !ActiveHotelId.HasValue || !allowed)
                    throw new InvalidOperationException("This operation requires verified property scope.");

                var tenant = entry.Property("TenantId");
                var hotel = entry.Property("HotelId");
                if (entry.State == EntityState.Added)
                {
                    tenant.CurrentValue = ActiveTenantId;
                    hotel.CurrentValue = ActiveHotelId;
                }
                else if (!Equals(tenant.OriginalValue, ActiveTenantId) || !Equals(tenant.CurrentValue, ActiveTenantId) ||
                    !Equals(hotel.OriginalValue, ActiveHotelId) || !Equals(hotel.CurrentValue, ActiveHotelId))
                    throw new InvalidOperationException("The record is outside the active property.");
            }
        }

        private void FilterPropertyRows<TEntity>(ModelBuilder model) where TEntity : class =>
            model.Entity<TEntity>().HasQueryFilter(row => !ScopeRequired ||
                (ActiveTenantId.HasValue && ActiveHotelId.HasValue &&
                 EF.Property<Guid?>(row, "TenantId") == ActiveTenantId &&
                 EF.Property<Guid?>(row, "HotelId") == ActiveHotelId));

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<RoomChargeResult>().Property(x => x.TotalRoomCharge).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Bill>().Property(x => x.ItemPrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Bill>().Property(x => x.itemVat).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<RoomReservationcs>().Property(x => x.roomPrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Reservations>().Property(x => x.DiscountRate).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Reservations>().Property(x => x.DiscountedPrice).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Reservations>().Property(x => x.TotalAmount).HasColumnType("decimal(18,2)");
            modelBuilder.Entity<Reservations>().Property(x => x.TotalFinalAmount).HasColumnType("decimal(18,2)");
            PropertyOwnershipModel.Configure(modelBuilder);
            FilterPropertyRows<InventoryHold>(modelBuilder);
            FilterPropertyRows<Season>(modelBuilder);
            FilterPropertyRows<StayRevision>(modelBuilder);
            FilterPropertyRows<AccommodationType>(modelBuilder);
            FilterPropertyRows<AccommodationUnit>(modelBuilder);
            FilterPropertyRows<PhysicalBed>(modelBuilder);
            FilterPropertyRows<CatalogueChange>(modelBuilder);
            FilterPropertyRows<InventoryProduct>(modelBuilder);
            FilterPropertyRows<ProductUnit>(modelBuilder);
            FilterPropertyRows<LinkedClaim>(modelBuilder);
            FilterPropertyRows<InventoryBlock>(modelBuilder);
            FilterPropertyRows<RatePlan>(modelBuilder);
            FilterPropertyRows<TypeRate>(modelBuilder);
            FilterPropertyRows<UnitRecord>(modelBuilder);
            FilterPropertyRows<Room>(modelBuilder);
            FilterPropertyRows<Reservations>(modelBuilder);
            FilterPropertyRows<RoomReservationcs>(modelBuilder);
            FilterPropertyRows<ThirdPartyHandlers>(modelBuilder);
            FilterPropertyRows<SysPara>(modelBuilder);
            FilterPropertyRows<Bill>(modelBuilder);
            FilterPropertyRows<ReservationNotes>(modelBuilder);
            FilterPropertyRows<Food>(modelBuilder);
            FilterPropertyRows<Beverage>(modelBuilder);
            FilterPropertyRows<ExchangeRate>(modelBuilder);

            // Configure RoomChargeResult as keyless
            modelBuilder.Entity<RoomChargeResult>().HasNoKey();
        }


        public async Task<DashboardViewModel> GetDashboardValuesAsync()
        {
            var today = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, HotelTimeZoneId).Date;
            var tomorrow = today.AddDays(1);
            var dayAfterTomorrow = tomorrow.AddDays(1);
            var reservations = Reservations.Where(reservation => reservation.validity == 1);
            var assigned = reservations.Where(reservation => RoomReservationcs.Any(room =>
                room.ResevationId == reservation.Id && room.Status == 1));
            var occupied = ReservationBookingGuard.OccupiedRooms(this);
            var held = new RoomHolds(this).Active(today, tomorrow);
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
                AvailableRoomCountToday = await AccommodationCatalogue.Sellable(this, today, tomorrow).CountAsync(room => room.IsAvailable == 1 &&
                    !held.Any(h => h.RoomId == room.Id) && !reservedTonight.Any(stay => stay.RoomId == room.Id)),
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