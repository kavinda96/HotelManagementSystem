namespace RazorPagesMovie.Models;

public sealed class Tenant
{
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
}

public sealed class Hotel
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string TimeZoneId { get; set; }
}

public sealed class HotelMembership
{
    public Guid TenantId { get; set; }
    public Guid HotelId { get; set; }
    public required string UserId { get; set; }
    public bool IsActive { get; set; }
}
