using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261216160000_TentativeStays")]
public sealed class TentativeStays : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        CREATE TABLE dbo.TentativeEvents(
          Id bigint IDENTITY PRIMARY KEY, TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          QuoteId uniqueidentifier NULL, Actor nvarchar(450) NOT NULL, ActionName varchar(16) NOT NULL,
          RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), DeadlineUtc datetime2 NULL,
          Guest nvarchar(100) NULL, ContactInfo nvarchar(180) NULL, Reason nvarchar(250) NULL,
          MaxHours int NULL CHECK(MaxHours BETWEEN 1 AND 720),
          FOREIGN KEY(TenantId,HotelId,QuoteId) REFERENCES dbo.DeskQuotes(TenantId,HotelId,Id),
          CHECK((ActionName='Limit' AND QuoteId IS NULL AND MaxHours IS NOT NULL)
             OR (ActionName IN ('Tentative','Extend','Confirmed','Released') AND QuoteId IS NOT NULL))
        );
        CREATE INDEX IX_TentativeHistory ON dbo.TentativeEvents(TenantId,HotelId,QuoteId,Id);
        CREATE UNIQUE INDEX UX_TentativeStart ON dbo.TentativeEvents(TenantId,HotelId,QuoteId)
          WHERE ActionName='Tentative';
        """);
    protected override void Down(MigrationBuilder builder) =>
        builder.Sql("IF EXISTS(SELECT 1 FROM dbo.TentativeEvents) THROW 51000,'Archive tentative history before rollback.',1; DROP TABLE dbo.TentativeEvents;");
}
