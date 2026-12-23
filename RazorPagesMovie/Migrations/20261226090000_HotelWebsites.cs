using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261226090000_HotelWebsites")]
public sealed class HotelWebsites : Migration
{
    protected override void Up(MigrationBuilder b)
    {
        b.Sql("""
        CREATE TABLE dbo.HotelWebsites(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Published nvarchar(max) NULL CHECK(ISJSON(Published)=1),
          PRIMARY KEY(TenantId,HotelId), FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        """);
        b.Sql("""
        CREATE PROCEDURE dbo.PublicWebsite @Domain varchar(253) AS
        BEGIN
          SET NOCOUNT ON;
          SELECT w.Published FROM dbo.DirectSites s JOIN dbo.HotelWebsites w
            ON w.TenantId=s.TenantId AND w.HotelId=s.HotelId
          WHERE s.PrincipalName=USER_NAME() AND s.DomainName=@Domain AND s.Enabled=1;
        END
        """);
        b.Sql("GRANT EXECUTE ON dbo.PublicWebsite TO KeeperBookingApi;");
    }
    protected override void Down(MigrationBuilder b)
    {
        b.Sql("DROP PROCEDURE dbo.PublicWebsite; DROP TABLE dbo.HotelWebsites;");
    }
}
