using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace RazorPagesMovie.Models;

// A product is either one independently sold bed or a fixed set of whole rooms.
// Membership can only target physical units, never another product.
[Index("TenantId","HotelId",nameof(Name), IsUnique = true)]
public sealed class InventoryProduct
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(80)] public string Name { get; set; } = "";
    public Guid? BedId { get; set; }
    [Precision(18,2)] public decimal? USD { get; set; }
    [Precision(18,2)] public decimal? LKR { get; set; }
    public bool Retired { get; set; }
}

[Index("TenantId","HotelId",nameof(ProductId),nameof(UnitId), IsUnique = true)]
public sealed class ProductUnit
{
    public long Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid UnitId { get; set; }
}

[Index("TenantId","HotelId",nameof(ReservationId), IsUnique = true)]
[Index("TenantId","HotelId",nameof(HoldToken), IsUnique = true)]
public sealed class LinkedClaim
{
    public long Id { get; set; }
    public Guid ProductId { get; set; }
    public int? ReservationId { get; set; }
    public Guid? HoldToken { get; set; }
}

[Index("TenantId","HotelId",nameof(RoomId),nameof(Start),nameof(End))]
public sealed class InventoryBlock
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int RoomId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    [MaxLength(150)] public string Reason { get; set; } = "";
    [MaxLength(450)] public string Actor { get; set; } = "";
    public DateTime? ReleasedUtc { get; set; }
    [MaxLength(450)] public string? ReleasedBy { get; set; }
}
