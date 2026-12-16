using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261217090000_ShortHolds")]
public sealed class ShortHolds : Migration
{
    protected override void Up(MigrationBuilder migration)=>migration.Sql("""
        CREATE TABLE dbo.ShortHolds(
          Id uniqueidentifier PRIMARY KEY, TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          OwnerId nvarchar(450) NOT NULL, Workflow varchar(10) NOT NULL CHECK(Workflow IN ('Quick','Builder','Mixed')),
          LinkId uniqueidentifier NOT NULL, Tokens nvarchar(max) NOT NULL CHECK(ISJSON(Tokens)=1),
          Selection nvarchar(max) NULL, CreatedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
          ExpiresUtc datetime2 NOT NULL, ReleasedUtc datetime2 NULL, ReleasedBy nvarchar(450) NULL,
          ReleaseReason nvarchar(250) NULL,
          UNIQUE(TenantId,HotelId,LinkId)
        );
        CREATE INDEX IX_ShortHolds_Property ON dbo.ShortHolds(TenantId,HotelId,ExpiresUtc);
        CREATE TABLE dbo.ShortHoldLimits(
          Id bigint IDENTITY PRIMARY KEY,TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Actor nvarchar(450) NOT NULL, Minutes int NOT NULL CHECK(Minutes BETWEEN 1 AND 60),
          RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME()
        );
        """);
    protected override void Down(MigrationBuilder migration)=>migration.Sql("""
        IF EXISTS(SELECT 1 FROM dbo.ShortHolds) OR EXISTS(SELECT 1 FROM dbo.ShortHoldLimits)
          THROW 51000,'Preserve hold history before rollback.',1;
        DROP TABLE dbo.ShortHoldLimits;
        DROP TABLE dbo.ShortHolds;
        """);
}
