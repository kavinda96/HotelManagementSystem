using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;
namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261225090000_DirectRequests")]
public sealed class DirectRequests : Migration
{
    protected override void Up(MigrationBuilder b)
    {
        b.Sql("""
        CREATE TABLE dbo.DirectPolicies(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1),
          PRIMARY KEY(TenantId,HotelId), FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        CREATE TABLE dbo.BookingRequests(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Ref char(24) NOT NULL, SecretHash char(64) NOT NULL, Created datetime2 NOT NULL,
          Deadline datetime2 NOT NULL, Status varchar(32) NOT NULL, Revision int NOT NULL,
          Stay int NULL, GuestHash char(64) NULL, Document nvarchar(max) NOT NULL CHECK(ISJSON(Document)=1),
          PRIMARY KEY(TenantId,HotelId,Ref), UNIQUE(TenantId,HotelId,SecretHash),
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id),
          FOREIGN KEY(TenantId,HotelId,Stay) REFERENCES dbo.Reservations(TenantId,HotelId,Id));
        CREATE UNIQUE INDEX UX_RequestStay ON dbo.BookingRequests(TenantId,HotelId,Stay) WHERE Stay IS NOT NULL;
        CREATE INDEX IX_RequestDeadline ON dbo.BookingRequests(Status,Deadline) INCLUDE(TenantId,HotelId,Ref);
        CREATE INDEX IX_RequestGuest ON dbo.BookingRequests(TenantId,HotelId,GuestHash,Created);
        CREATE INDEX IX_RequestList ON dbo.BookingRequests(TenantId,HotelId,Created DESC);
        CREATE TABLE dbo.DirectEvents(
          Id bigint IDENTITY PRIMARY KEY,TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Ref char(24) NOT NULL, AtUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),Actor nvarchar(450) NOT NULL,
          ActionName nvarchar(60) NOT NULL, Detail nvarchar(max) NOT NULL, MailId uniqueidentifier NULL,
          FOREIGN KEY(TenantId,HotelId,Ref) REFERENCES dbo.BookingRequests(TenantId,HotelId,Ref));
        CREATE INDEX IX_DirectHistory ON dbo.DirectEvents(TenantId,HotelId,Ref,Id);
        CREATE TABLE dbo.DirectSites(
          PrincipalName sysname PRIMARY KEY, DomainName varchar(253) NOT NULL UNIQUE,
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, Enabled bit NOT NULL DEFAULT 0,
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        CREATE TABLE dbo.DirectCommands(
          Ticket uniqueidentifier PRIMARY KEY,TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Entered datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),Payload nvarchar(4000) NOT NULL,
          Result nvarchar(max) NULL,
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id));
        CREATE INDEX IX_DirectCommands ON dbo.DirectCommands(TenantId,HotelId,Entered);
        CREATE INDEX IX_DirectPending ON dbo.DirectCommands(Entered) WHERE Result IS NULL;
        CREATE ROLE KeeperBookingApi;
        """);
        b.Sql("""
        CREATE PROCEDURE dbo.PublicBooking @Domain varchar(253), @Ticket uniqueidentifier, @Body nvarchar(max)=NULL
        AS
        BEGIN
          SET NOCOUNT ON;
          DECLARE @T uniqueidentifier,@H uniqueidentifier;
          SELECT @T=TenantId,@H=HotelId FROM dbo.DirectSites
            WHERE PrincipalName=USER_NAME() AND DomainName=@Domain AND Enabled=1;
          IF @H IS NULL THROW 51000,'Unavailable',1;
          IF @Body IS NOT NULL
          BEGIN
            IF ISJSON(@Body)<>1 OR DATALENGTH(@Body)>8000 THROW 51000,'Invalid',1;
            BEGIN TRANSACTION;
            IF (SELECT COUNT(*) FROM dbo.DirectCommands WITH(UPDLOCK,HOLDLOCK)
                WHERE TenantId=@T AND HotelId=@H AND Entered>DATEADD(minute,-1,SYSUTCDATETIME()))>=120
            BEGIN ROLLBACK; THROW 51000,'Busy',1; END;
            INSERT dbo.DirectCommands(TenantId,HotelId,Ticket,Payload) VALUES(@T,@H,@Ticket,@Body);
            COMMIT;
          END
          SELECT Result FROM dbo.DirectCommands WHERE Ticket=@Ticket AND TenantId=@T AND HotelId=@H;
        END
        """);
        b.Sql("GRANT EXECUTE ON dbo.PublicBooking TO KeeperBookingApi;");
    }
    protected override void Down(MigrationBuilder b)=>throw new NotSupportedException("Restore a matched pre-upgrade backup.");
}
