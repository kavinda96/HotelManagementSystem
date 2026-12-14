using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;

namespace RazorPagesMovie.Models;

[Index("TenantId", "HotelId", nameof(RoomId), nameof(Start), nameof(End))]
[Index(nameof(Token), nameof(RoomId), IsUnique = true)]
public sealed class InventoryHold
{
    public long Id { get; set; }
    public Guid Token { get; set; }
    [MaxLength(450)] public string Actor { get; set; } = "";
    public int RoomId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public DateTime ExpiresUtc { get; set; }
    public DateTime? ReleasedUtc { get; set; }
    public int? ReservationId { get; set; }
}

[Index("TenantId", "HotelId", nameof(RoomId), nameof(Start), nameof(End))]
public sealed class Season
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    [Precision(18,2)] public decimal USD { get; set; }
    [Precision(18,2)] public decimal LKR { get; set; }
    [Precision(6,3)] public decimal IncludedTaxPercent { get; set; }
    public bool Retired { get; set; }
}

[Index("TenantId", "HotelId", nameof(ReservationId), nameof(Id))]
public sealed class StayRevision
{
    public long Id { get; set; }
    public int ReservationId { get; set; }
    public DateTime RecordedUtc { get; set; }
    [MaxLength(450)] public string Actor { get; set; } = "";
    [MaxLength(40)] public string Action { get; set; } = "";
    public string Fields { get; set; } = "";
    public string Snapshot { get; set; } = "";
}
