using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261215120000_CommercialDesk")]
public sealed class CommercialDesk : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @drop nvarchar(max)=(SELECT 'ALTER TABLE dbo.CommercialVersions DROP CONSTRAINT '+QUOTENAME(name)
          FROM sys.check_constraints WHERE parent_object_id=OBJECT_ID('dbo.CommercialVersions') AND definition LIKE '%SingleLine%');
        EXEC sys.sp_executesql @drop;
        ALTER TABLE dbo.CommercialVersions ADD CONSTRAINT CK_AllocationEvidence
          CHECK(AllocationEvidence IN ('Unknown','SingleLine','Allocated'));
        CREATE TABLE dbo.DeskPolicies(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, TypeId uniqueidentifier NOT NULL,
          Version int NOT NULL CHECK(Version>0), Rules nvarchar(max) NOT NULL CHECK(ISJSON(Rules)=1),
          Actor nvarchar(450) NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
          PRIMARY KEY(TenantId,HotelId,TypeId,Version),
          FOREIGN KEY(TenantId,HotelId,TypeId) REFERENCES dbo.AccommodationTypes(TenantId,HotelId,Id));
        CREATE TABLE dbo.DeskQuotes(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, Id uniqueidentifier NOT NULL,
          Actor nvarchar(450) NOT NULL, CreatedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
          ExpiresUtc datetime2 NOT NULL, Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1),
          State varchar(12) NOT NULL CHECK(State IN ('Quoted','Held','Confirmed','Expired','Released')),
          HoldToken uniqueidentifier NULL, ReservationId int NULL, CommandHash varchar(64) NULL,
          PRIMARY KEY(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id),
          FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.CommercialBookings,
          CHECK((State='Confirmed' AND ReservationId IS NOT NULL AND CommandHash IS NOT NULL)
             OR (State<>'Confirmed' AND ReservationId IS NULL AND CommandHash IS NULL)));
        CREATE UNIQUE INDEX UX_DeskConfirmation ON dbo.DeskQuotes(TenantId,HotelId,ReservationId) WHERE ReservationId IS NOT NULL;
        CREATE UNIQUE INDEX UX_DeskToken ON dbo.DeskQuotes(TenantId,HotelId,HoldToken) WHERE HoldToken IS NOT NULL;
        CREATE INDEX IX_DeskExpiry ON dbo.DeskQuotes(TenantId,HotelId,State,ExpiresUtc);
        CREATE TABLE dbo.DeskDecisions(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, QuoteId uniqueidentifier NOT NULL,
          LineId uniqueidentifier NOT NULL, RuleCode varchar(40) NOT NULL, PolicyVersion int NOT NULL,
          Decision varchar(12) NOT NULL CHECK(Decision IN ('Requested','Approved','Rejected')),
          OriginalRule nvarchar(500) NOT NULL, RequestedValue nvarchar(300) NOT NULL,
          Reason nvarchar(400) NOT NULL CHECK(LEN(Reason)>0), Actor nvarchar(450) NOT NULL,
          RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), BusinessDate date NOT NULL,
          PRIMARY KEY(TenantId,HotelId,QuoteId,LineId,RuleCode,Decision),
          FOREIGN KEY(TenantId,HotelId,QuoteId) REFERENCES dbo.DeskQuotes);
        CREATE UNIQUE INDEX UX_DeskVerdict ON dbo.DeskDecisions(TenantId,HotelId,QuoteId,LineId,RuleCode) WHERE Decision<>'Requested';
        CREATE TABLE dbo.DeskClaims(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          RoomId int NOT NULL, ServiceDate date NOT NULL, QuoteId uniqueidentifier NOT NULL,
          LineId uniqueidentifier NOT NULL, Exact bit NOT NULL,
          PRIMARY KEY(TenantId,HotelId,RoomId,ServiceDate),
          FOREIGN KEY(TenantId,HotelId,RoomId) REFERENCES dbo.Room(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,QuoteId) REFERENCES dbo.DeskQuotes);
        CREATE INDEX IX_DeskClaims_Quote ON dbo.DeskClaims(TenantId,HotelId,QuoteId);
        """);
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the verified copy and reconcile commercial activity.");
}
