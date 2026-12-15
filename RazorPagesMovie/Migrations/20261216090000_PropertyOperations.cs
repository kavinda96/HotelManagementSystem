using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261216090000_PropertyOperations")]
public sealed class PropertyOperations : Migration
{
    protected override void Up(MigrationBuilder builder) => builder.Sql("""
        CREATE TABLE dbo.UnitCare(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          RoomId int NOT NULL, Id bigint IDENTITY PRIMARY KEY,
          State varchar(10) NOT NULL CHECK(State IN ('Dirty','Clean','Inspected')),
          ReservationId int NULL, Actor nvarchar(450) NOT NULL,
          RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
          FOREIGN KEY(TenantId,HotelId,RoomId) REFERENCES dbo.Room(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.Reservations(TenantId,HotelId,Id)
        );
        CREATE INDEX IX_UnitCare_Current ON dbo.UnitCare(TenantId,HotelId,RoomId,Id DESC) INCLUDE(State);
        CREATE UNIQUE INDEX UX_UnitCare_Exit ON dbo.UnitCare(TenantId,HotelId,ReservationId,RoomId)
            WHERE ReservationId IS NOT NULL;

        CREATE UNIQUE INDEX UX_AgreementHandler ON dbo.ThirdPartyHandlers(TenantId,HotelId,Id);
        CREATE TABLE dbo.TradeTerms(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, Id uniqueidentifier NOT NULL,
          HandlerId int NOT NULL, PlanId uniqueidentifier NOT NULL, Code nvarchar(40) NOT NULL,
          Starts date NOT NULL, Ends date NOT NULL, Commission decimal(5,2) NOT NULL,
          PublishedBy nvarchar(450) NOT NULL, PublishedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
          RetiredBy nvarchar(450) NULL, RetiredUtc datetime2 NULL,
          PRIMARY KEY(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,HandlerId) REFERENCES dbo.ThirdPartyHandlers(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,PlanId) REFERENCES dbo.RatePlans(TenantId,HotelId,Id),
          CHECK(Ends>Starts AND Commission BETWEEN 0 AND 100)
        );
        CREATE UNIQUE INDEX UX_TradeCode ON dbo.TradeTerms(TenantId,HotelId,HandlerId,Code) WHERE RetiredUtc IS NULL;
        CREATE TABLE dbo.MixedOrders(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, Id uniqueidentifier NOT NULL,
          Actor nvarchar(450) NOT NULL, Contract nvarchar(max) NOT NULL CHECK(ISJSON(Contract)=1),
          ExpiresUtc datetime2 NOT NULL, Released bit NOT NULL DEFAULT 0, Receipt nvarchar(2000) NULL,
          CommandHash varchar(64) NULL, PRIMARY KEY(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id)
        );
        CREATE TABLE dbo.GroupPicks(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL, QuoteId uniqueidentifier NOT NULL,
          BlockId uniqueidentifier NOT NULL, Label nvarchar(100) NOT NULL, CutoffUtc datetime2 NOT NULL,
          PRIMARY KEY(TenantId,HotelId,QuoteId),
          FOREIGN KEY(TenantId,HotelId,QuoteId) REFERENCES dbo.DeskQuotes(TenantId,HotelId,Id)
        );
        CREATE TABLE dbo.GuestCards(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          Id uniqueidentifier NOT NULL, FullName nvarchar(120) NOT NULL,
          Contact nvarchar(180) NOT NULL, Preferences nvarchar(500) NOT NULL,
          ContactConsent bit NOT NULL, Revision int NOT NULL, MergedInto uniqueidentifier NULL,
          PRIMARY KEY(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,MergedInto) REFERENCES dbo.GuestCards(TenantId,HotelId,Id),
          CHECK (MergedInto IS NULL OR MergedInto<>Id)
        );
        ALTER TABLE dbo.GuestCards ADD CONSTRAINT FK_GuestCards_Hotel
            FOREIGN KEY(TenantId,HotelId) REFERENCES dbo.Hotels(TenantId,Id);
        CREATE TABLE dbo.GuestRegistration(
          TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          ReservationId int NOT NULL, Slot int NOT NULL CHECK(Slot>0), GuestId uniqueidentifier NOT NULL,
          PRIMARY KEY(TenantId,HotelId,ReservationId,Slot),
          UNIQUE(TenantId,HotelId,ReservationId,GuestId),
          FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.Reservations(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,GuestId) REFERENCES dbo.GuestCards(TenantId,HotelId,Id)
        );
        CREATE TABLE dbo.GuestEvents(
          Id bigint IDENTITY PRIMARY KEY,TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
          GuestId uniqueidentifier NOT NULL, EventName varchar(30) NOT NULL,
          Actor nvarchar(450) NOT NULL, RecordedUtc datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
          ReservationId int NULL, Slot int NULL, TargetId uniqueidentifier NULL,
          FOREIGN KEY(TenantId,HotelId,GuestId) REFERENCES dbo.GuestCards(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,TargetId) REFERENCES dbo.GuestCards(TenantId,HotelId,Id),
          FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.Reservations(TenantId,HotelId,Id)
        );
        """);
    protected override void Down(MigrationBuilder builder) =>
        throw new NotSupportedException("Restore a reconciled backup to preserve guest and inspection history.");
}
