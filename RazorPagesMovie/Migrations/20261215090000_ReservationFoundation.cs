using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

// SQL-owned append-only records. No change to the tracked EF model.
// Original revision JSON remains the detailed accepted contract.
[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261215090000_ReservationFoundation")]
public sealed class ReservationFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE UNIQUE INDEX UX_D1_Reservations ON dbo.Reservations(TenantId,HotelId,Id);
            CREATE UNIQUE INDEX UX_D1_Room ON dbo.Room(TenantId,HotelId,Id);
            CREATE UNIQUE INDEX UX_D1_AccommodationTypes ON dbo.AccommodationTypes(TenantId,HotelId,Id);
            CREATE UNIQUE INDEX UX_D1_InventoryProducts ON dbo.InventoryProducts(TenantId,HotelId,Id);
            CREATE UNIQUE INDEX UX_D1_RatePlans ON dbo.RatePlans(TenantId,HotelId,Id);
            CREATE UNIQUE INDEX UX_D1_Revisions ON dbo.Revisions(TenantId,HotelId,ReservationId,Id);

            CREATE TABLE dbo.CommercialBookings (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, BookingId uniqueidentifier NOT NULL DEFAULT NEWID(),
                Origin varchar(12) NOT NULL CHECK (Origin IN ('Legacy','Desk')),
                PRIMARY KEY(TenantId,HotelId,ReservationId),
                UNIQUE(TenantId,HotelId,BookingId),
                FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.Reservations(TenantId,HotelId,Id)
            );
            INSERT dbo.CommercialBookings(TenantId,HotelId,ReservationId,Origin)
                SELECT TenantId,HotelId,Id,'Legacy' FROM dbo.Reservations
                WHERE TenantId IS NOT NULL AND HotelId IS NOT NULL;

            CREATE TABLE dbo.CommercialVersions (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, RevisionId bigint NOT NULL,
                PartySize int NOT NULL CHECK (PartySize >= 0),
                Currency nvarchar(12) NULL,
                AllocationEvidence varchar(16) NOT NULL CHECK (AllocationEvidence IN ('Unknown','SingleLine')),
                PRIMARY KEY(TenantId,HotelId,ReservationId,RevisionId),
                FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.CommercialBookings(TenantId,HotelId,ReservationId),
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId) REFERENCES dbo.Revisions(TenantId,HotelId,ReservationId,Id)
            );
            CREATE TABLE dbo.ReservationLines (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, LineId uniqueidentifier NOT NULL,
                ExternalReference nvarchar(128) NULL,
                PRIMARY KEY(TenantId,HotelId,ReservationId,LineId),
                FOREIGN KEY(TenantId,HotelId,ReservationId) REFERENCES dbo.CommercialBookings(TenantId,HotelId,ReservationId)
            );
            CREATE TABLE dbo.ReservationLineVersions (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, RevisionId bigint NOT NULL, LineId uniqueidentifier NOT NULL,
                Arrival date NOT NULL, Departure date NOT NULL, CHECK (Arrival < Departure),
                BookedTypeId uniqueidentifier NULL, BookedTypeKey nvarchar(450) NULL,
                ProductId uniqueidentifier NULL, PlanId uniqueidentifier NULL, PlanVersion int NULL,
                CHECK (ProductId IS NULL OR (BookedTypeId IS NULL AND BookedTypeKey IS NULL)),
                CHECK ((PlanId IS NULL AND PlanVersion IS NULL) OR (PlanId IS NOT NULL AND PlanVersion IS NOT NULL AND PlanVersion > 0)),
                PRIMARY KEY(TenantId,HotelId,ReservationId,RevisionId,LineId),
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId) REFERENCES dbo.CommercialVersions,
                FOREIGN KEY(TenantId,HotelId,ReservationId,LineId) REFERENCES dbo.ReservationLines,
                FOREIGN KEY(TenantId,HotelId,BookedTypeId) REFERENCES dbo.AccommodationTypes(TenantId,HotelId,Id),
                FOREIGN KEY(TenantId,HotelId,ProductId) REFERENCES dbo.InventoryProducts(TenantId,HotelId,Id),
                FOREIGN KEY(TenantId,HotelId,PlanId) REFERENCES dbo.RatePlans(TenantId,HotelId,Id)
            );
            CREATE TABLE dbo.ReservationLineAssignments (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, RevisionId bigint NOT NULL, LineId uniqueidentifier NOT NULL,
                RoomId int NOT NULL,
                PRIMARY KEY(TenantId,HotelId,ReservationId,RevisionId,LineId,RoomId),
                UNIQUE(TenantId,HotelId,ReservationId,RevisionId,RoomId),
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId,LineId) REFERENCES dbo.ReservationLineVersions,
                FOREIGN KEY(TenantId,HotelId,RoomId) REFERENCES dbo.Room(TenantId,HotelId,Id)
            );
            CREATE TABLE dbo.ReservationLineNights (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, RevisionId bigint NOT NULL, LineId uniqueidentifier NOT NULL,
                ServiceDate date NOT NULL, Gross decimal(19,2) NOT NULL, IncludedTax decimal(19,2) NOT NULL,
                Supplement decimal(19,2) NOT NULL,
                PRIMARY KEY(TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate),
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId,LineId) REFERENCES dbo.ReservationLineVersions
            );
            CREATE TABLE dbo.ReservationPartySlots (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, RevisionId bigint NOT NULL, Slot int NOT NULL CHECK (Slot > 0),
                Kind varchar(10) NOT NULL CHECK (Kind IN ('Unknown','Adult','Child','Infant')),
                AgeYears int NULL CHECK (AgeYears >= 0),
                PRIMARY KEY(TenantId,HotelId,ReservationId,RevisionId,Slot),
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId) REFERENCES dbo.CommercialVersions
            );
            CREATE TABLE dbo.ReservationGuestNights (
                TenantId uniqueidentifier NOT NULL, HotelId uniqueidentifier NOT NULL,
                ReservationId int NOT NULL, RevisionId bigint NOT NULL, LineId uniqueidentifier NOT NULL,
                ServiceDate date NOT NULL, Slot int NOT NULL,
                PRIMARY KEY(TenantId,HotelId,ReservationId,RevisionId,Slot,ServiceDate),
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId,Slot) REFERENCES dbo.ReservationPartySlots,
                FOREIGN KEY(TenantId,HotelId,ReservationId,RevisionId,LineId,ServiceDate) REFERENCES dbo.ReservationLineNights
            );
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the verified backup to preserve accepted commercial history.");
}
