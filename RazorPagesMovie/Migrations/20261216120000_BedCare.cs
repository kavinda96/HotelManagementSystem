using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261216120000_BedCare")]
public sealed class BedCare : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        ALTER TABLE dbo.UnitCare ADD BedId uniqueidentifier NULL;
        CREATE INDEX IX_UnitCare_BedHistory ON dbo.UnitCare(TenantId,HotelId,RoomId,BedId,Id DESC) INCLUDE(State);
        """);
    protected override void Down(MigrationBuilder builder) =>
        throw new NotSupportedException("Restore a reconciled backup to preserve bed inspection history.");
}
