using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261220090000_StaffControl")]
public sealed class StaffControl : Migration
{
    protected override void Up(MigrationBuilder b)
    {
        b.Sql("""
        CREATE TABLE dbo.StaffControl(
          HotelId uniqueidentifier PRIMARY KEY, TenantId uniqueidentifier NOT NULL,
          Revision bigint NOT NULL, Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1),
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        CREATE TABLE dbo.StaffHistory(
          Id bigint IDENTITY PRIMARY KEY, TenantId uniqueidentifier NOT NULL,HotelId uniqueidentifier NOT NULL,
          AtUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),Actor nvarchar(450) NOT NULL,
          EventName nvarchar(100) NOT NULL,Subject nvarchar(450) NOT NULL,Reason nvarchar(250) NOT NULL,
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        CREATE INDEX IX_StaffHistory ON dbo.StaffHistory(TenantId,HotelId,Id);
        CREATE TABLE dbo.StaffSessions(
          Id uniqueidentifier PRIMARY KEY,TenantId uniqueidentifier NOT NULL,HotelId uniqueidentifier NOT NULL,
          UserId nvarchar(450) NOT NULL,Started datetime2 NOT NULL,Seen datetime2 NOT NULL,Revoked bit NOT NULL,
          FOREIGN KEY(UserId,TenantId,HotelId) REFERENCES dbo.HotelMemberships(UserId,TenantId,HotelId));
        CREATE INDEX IX_StaffSessions ON dbo.StaffSessions(TenantId,HotelId,Seen);
        """);
        b.Sql("""
        CREATE TRIGGER dbo.StaffHistoryImmutable ON dbo.StaffHistory INSTEAD OF UPDATE, DELETE
        AS THROW 51000,'Staff history is immutable.',1;
        """);
    }
    protected override void Down(MigrationBuilder b)=>b.Sql("""
        IF EXISTS(SELECT 1 FROM dbo.StaffControl) OR EXISTS(SELECT 1 FROM dbo.StaffHistory)
            THROW 51000,'Preserve staff permissions and history.',1;
        DROP TABLE dbo.StaffSessions, dbo.StaffHistory, dbo.StaffControl;
        """);
}
