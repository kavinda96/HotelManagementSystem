using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261222090000_SourcePricing")]
public sealed class SourcePricing : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        CREATE TABLE dbo.SourceRules(
            TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
            Code varchar(40) NOT NULL, Label nvarchar(80) NOT NULL,
            Active bit NOT NULL, Manual bit NOT NULL, Adjustment decimal(7,2) NOT NULL,
            PartnerId int NULL, Profile nvarchar(max) NULL, UpdatedBy nvarchar(450) NOT NULL,
            PRIMARY KEY(TenantId,HotelId,Code));
        CREATE UNIQUE INDEX UX_SourcePartner ON dbo.SourceRules(TenantId,HotelId,PartnerId) WHERE PartnerId IS NOT NULL;
        CREATE TABLE dbo.ManualPricePolicy(
            TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, Enabled bit NOT NULL,
            IncludedTax decimal(6,3) NOT NULL CHECK(IncludedTax BETWEEN 0 AND 100), Actor nvarchar(450) NOT NULL,
            PRIMARY KEY(TenantId,HotelId));
        CREATE TABLE dbo.SalePrices(
            TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
            StayId int NOT NULL, SourceKey varchar(64) NOT NULL, ExternalRef nvarchar(80) NULL,
            RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), Actor nvarchar(450) NOT NULL,
            Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1),
            PRIMARY KEY(TenantId,HotelId,StayId));
        CREATE UNIQUE INDEX UX_SaleReference ON dbo.SalePrices(TenantId,HotelId,SourceKey,ExternalRef) WHERE ExternalRef IS NOT NULL;
        CREATE TABLE dbo.PriceAmendments(
            TenantId uniqueidentifier NOT NULL,HotelId uniqueidentifier NOT NULL,StayId int NOT NULL,
            RevisionId bigint NOT NULL,OldPrice decimal(19,2) NOT NULL,NewPrice decimal(19,2) NOT NULL,
            Reason nvarchar(250) NOT NULL,Actor nvarchar(450) NOT NULL,RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
            PRIMARY KEY(TenantId,HotelId,StayId,RevisionId),
            FOREIGN KEY(TenantId,HotelId,StayId) REFERENCES dbo.SalePrices(TenantId,HotelId,StayId));
        CREATE TABLE dbo.ChannelUpdates(
            TenantId uniqueidentifier NOT NULL,HotelId uniqueidentifier NOT NULL,
            Id bigint IDENTITY PRIMARY KEY,Label nvarchar(80) NOT NULL, EventName nvarchar(150) NOT NULL,
            CreatedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(), Assigned nvarchar(100) NULL,
            Notes nvarchar(300) NULL, CompletedUtc datetime2 NULL, CompletedBy nvarchar(450) NULL);
        CREATE INDEX IX_ChannelPending ON dbo.ChannelUpdates(TenantId,HotelId,CompletedUtc,Id);
        """);
    protected override void Down(MigrationBuilder builder) =>
        throw new NotSupportedException("Restore the verified backup to retain commercial history.");
}
