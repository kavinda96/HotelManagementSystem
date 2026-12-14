using Microsoft.EntityFrameworkCore;
using RazorPagesMovie.Models;

namespace RazorPagesMovie.Data;

internal static class PropertyOwnershipModel
{
    private static readonly Type[] PropertyOwnedTypes =
    [
        typeof(Room), typeof(Reservations), typeof(RoomReservationcs), typeof(ReservationNotes),
        typeof(Bill), typeof(SysPara), typeof(ExchangeRate), typeof(Food),
        typeof(Beverage), typeof(ThirdPartyHandlers), typeof(InventoryHold), typeof(Season), typeof(StayRevision),
        typeof(AccommodationType), typeof(AccommodationUnit), typeof(PhysicalBed), typeof(CatalogueChange),
        typeof(InventoryProduct), typeof(ProductUnit), typeof(LinkedClaim), typeof(InventoryBlock), typeof(RatePlan), typeof(TypeRate), typeof(UnitRecord)
    ];

    internal static void Configure(ModelBuilder model)
    {
        var tenant = model.Entity<Tenant>();
        tenant.ToTable("Tenants");
        tenant.Property(row => row.Code).HasMaxLength(64);
        tenant.Property(row => row.Name).HasMaxLength(200);
        tenant.HasIndex(row => row.Code).IsUnique();

        var hotel = model.Entity<Hotel>();
        hotel.ToTable("Hotels");
        hotel.Property(row => row.Code).HasMaxLength(64);
        hotel.Property(row => row.Name).HasMaxLength(200);
        hotel.Property(row => row.TimeZoneId).HasMaxLength(100);
        hotel.HasIndex(row => new { row.TenantId, row.Code }).IsUnique();
        hotel.HasAlternateKey(row => new { row.TenantId, row.Id });
        hotel.HasOne<Tenant>().WithMany().HasForeignKey(row => row.TenantId).OnDelete(DeleteBehavior.Restrict);

        var membership = model.Entity<HotelMembership>();
        membership.ToTable("HotelMemberships");
        membership.HasKey(row => new { row.UserId, row.TenantId, row.HotelId });
        membership.HasOne<ApplicationUser>().WithMany().HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
        membership.HasOne<Hotel>().WithMany().HasForeignKey(row => new { row.TenantId, row.HotelId })
            .HasPrincipalKey(row => new { row.TenantId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        foreach (var type in PropertyOwnedTypes)
        {
            var entity = model.Entity(type);
            entity.Property<Guid?>("TenantId");
            entity.Property<Guid?>("HotelId");
            entity.HasOne(typeof(Hotel)).WithMany().HasForeignKey("TenantId", "HotelId")
                .HasPrincipalKey("TenantId", "Id").OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table => table.HasCheckConstraint($"CK_{entity.Metadata.GetTableName()}_PropertyScope",
                "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)"));
        }
    }
}
