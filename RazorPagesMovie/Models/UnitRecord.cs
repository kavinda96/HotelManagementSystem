using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RazorPagesMovie.Models;

[Index("TenantId", "HotelId", nameof(Code), nameof(Version), IsUnique = true)]
public sealed class UnitRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [MaxLength(80)] public string Code { get; set; } = "";
    public int Version { get; set; }
    public string Rules { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime PublishedUtc { get; set; } = DateTime.UtcNow;
}
