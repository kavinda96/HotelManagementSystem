using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace RazorPagesMovie.Models;

// LegacyKey is the existing Room.RoomType token, never a hotel identifier.
[Index("TenantId", "HotelId", nameof(Code), IsUnique = true)]
[Index("TenantId", "HotelId", nameof(LegacyKey), IsUnique = true)]
public sealed class AccommodationType
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(80)] public string LegacyKey { get; set; } = "";
    [MaxLength(32)] public string Code { get; set; } = "";
    public DateTime? ActiveFrom { get; set; }
    public DateTime? ActiveUntil { get; set; }
    public int Adults { get; set; }
    public int Children { get; set; }
    [MaxLength(120)] public string Layout { get; set; } = "";
    [MaxLength(400)] public string Amenities { get; set; } = "";
    [MaxLength(400)] public string Accessibility { get; set; } = "";
    public bool Retired { get; set; }
    public Guid Revision { get; set; }
    [Timestamp] public byte[] Version { get; set; } = null!;
}

[Index("TenantId", "HotelId", nameof(RoomId), IsUnique = true)]
[Index("TenantId", "HotelId", nameof(Number), IsUnique = true)]
public sealed class AccommodationUnit
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TypeId { get; set; }
    public int RoomId { get; set; }
    [MaxLength(32)] public string Number { get; set; } = "";
    public int? Adults { get; set; }
    public int? Children { get; set; }
    [MaxLength(120)] public string? Layout { get; set; }
    [MaxLength(400)] public string? Amenities { get; set; }
    [MaxLength(400)] public string? Accessibility { get; set; }
    public bool Retired { get; set; }
    [Timestamp] public byte[] Version { get; set; } = null!;
}

[Index("TenantId", "HotelId", nameof(UnitId), nameof(Position), IsUnique = true)]
public sealed class PhysicalBed
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UnitId { get; set; }
    public int Position { get; set; }
}

[Index("TenantId", "HotelId", nameof(RequestId), IsUnique = true)]
public sealed class CatalogueChange
{
    public long Id { get; set; }
    public Guid RequestId { get; set; }
    [MaxLength(64)] public string Digest { get; set; } = "";
    [MaxLength(450)] public string Actor { get; set; } = "";
    public DateTime RecordedUtc { get; set; }
    public Guid TargetId { get; set; }
    public int Mapped { get; set; }
}
