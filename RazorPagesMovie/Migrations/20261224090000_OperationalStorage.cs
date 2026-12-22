using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261224090000_OperationalStorage")]
public sealed class OperationalStorage : Migration
{
    protected override void Up(MigrationBuilder b)
    {
        foreach (var (table, field) in new[] { ("HotelEmailSettings","Mail"), ("CancellationPolicies","Terms") })
        {
            b.Sql($"""
                CREATE TABLE dbo.{table}(
                    TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                    Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1),
                    PRIMARY KEY(TenantId,HotelId),
                    FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
                INSERT dbo.{table}(TenantId,HotelId,Document)
                SELECT TenantId,HotelId,COALESCE(JSON_QUERY(Document,'$.{field}'),NCHAR(123)+NCHAR(125))
                FROM dbo.StaffControl;
                UPDATE dbo.StaffControl SET Document=JSON_MODIFY(Document,'$.{field}',NULL);
                """);
        }
        b.Sql("""
            CREATE TABLE dbo.AuditEvents(
                Id bigint IDENTITY PRIMARY KEY, TenantId uniqueidentifier NULL, HotelId uniqueidentifier NULL,
                AtUtc datetime2 NOT NULL, Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1));
            CREATE INDEX IX_AuditEvents_HotelDate ON dbo.AuditEvents(TenantId,HotelId,AtUtc,Id);
            CREATE TABLE dbo.EmailDeliveries(
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                EventKey char(64) NOT NULL, JobId uniqueidentifier NOT NULL,
                Updated datetime2 NOT NULL, State nvarchar(60) NOT NULL, Payload nvarchar(max) NOT NULL,
                PRIMARY KEY(TenantId,HotelId,EventKey), UNIQUE(TenantId,HotelId,JobId),
                FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
            CREATE INDEX IX_EmailDeliveries_Work ON dbo.EmailDeliveries(TenantId,HotelId,State,Updated);
            CREATE INDEX IX_EmailDeliveries_History ON dbo.EmailDeliveries(TenantId,HotelId,Updated DESC);
            """);
        b.Sql("""
            CREATE VIEW dbo.RoomReservations AS
            SELECT Id,TenantId,HotelId,RoomId,ResevationId AS ReservationId,
                   CheckInDate,CheckOutDate,Status,roomPrice AS RoomPrice
            FROM dbo.RoomReservationcs
            """);
    }

    protected override void Down(MigrationBuilder b) =>
        throw new NotSupportedException("Restore the pre-upgrade backup with the matching application and mail files.");
}
