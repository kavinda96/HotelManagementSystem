using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RazorPagesMovie.Data;

namespace RazorPagesMovie.Migrations;

// SQL Server-only constraints. EF alternate keys would make the nullable ownership
// fields required and immutable during the legacy backfill.
[DbContext(typeof(RazorPagesMovieContext))]
[Migration("20261213010000_EnforcePropertyLinks")]
public sealed class EnforcePropertyLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A nullable composite FK would skip validation for unscoped children.
        // Encode legacy scope separately from every possible pair of GUIDs.
        foreach (var table in new[] { "Room", "Reservations", "RoomReservationcs",
                     "ReservationNotes", "BillingTransactions", "ThirdPartyHandlers" })
        {
            migrationBuilder.Sql($"""
                ALTER TABLE dbo.[{table}] ADD PropertyLinkScope AS
                    CONVERT(binary(33), CASE WHEN TenantId IS NULL THEN 0x00
                        ELSE 0x01 + CONVERT(binary(16), TenantId) + CONVERT(binary(16), HotelId)
                    END) PERSISTED NOT NULL;
                """);
        }

        // Widen the parent key without rewriting or truncating legacy bigint invoices.
        migrationBuilder.Sql("""
            ALTER TABLE dbo.Reservations ADD LedgerReservationId AS CONVERT(bigint, Id) PERSISTED NOT NULL;
            """);
        migrationBuilder.Sql("""
            ALTER TABLE dbo.Room ADD CONSTRAINT AK_Room_Scope UNIQUE (PropertyLinkScope, Id);
            ALTER TABLE dbo.Reservations ADD CONSTRAINT AK_Reservations_Scope UNIQUE (PropertyLinkScope, Id);
            ALTER TABLE dbo.Reservations ADD CONSTRAINT AK_Reservations_Ledger UNIQUE (PropertyLinkScope, LedgerReservationId);
            ALTER TABLE dbo.ThirdPartyHandlers ADD CONSTRAINT AK_Handlers_Scope UNIQUE (PropertyLinkScope, Id);

            ALTER TABLE dbo.RoomReservationcs WITH CHECK ADD CONSTRAINT FK_Assignment_PropertyRoom
                FOREIGN KEY (PropertyLinkScope, RoomId) REFERENCES dbo.Room (PropertyLinkScope, Id);
            ALTER TABLE dbo.RoomReservationcs WITH CHECK ADD CONSTRAINT FK_Assignment_PropertyStay
                FOREIGN KEY (PropertyLinkScope, ResevationId) REFERENCES dbo.Reservations (PropertyLinkScope, Id);
            ALTER TABLE dbo.ReservationNotes WITH CHECK ADD CONSTRAINT FK_Note_PropertyStay
                FOREIGN KEY (PropertyLinkScope, ReservationId) REFERENCES dbo.Reservations (PropertyLinkScope, Id);
            ALTER TABLE dbo.BillingTransactions WITH CHECK ADD CONSTRAINT FK_Ledger_PropertyStay
                FOREIGN KEY (PropertyLinkScope, InvoiceNo) REFERENCES dbo.Reservations (PropertyLinkScope, LedgerReservationId);
            ALTER TABLE dbo.Reservations WITH CHECK ADD CONSTRAINT FK_Stay_PropertyHandler
                FOREIGN KEY (PropertyLinkScope, ThirdPartyHandlerId) REFERENCES dbo.ThirdPartyHandlers (PropertyLinkScope, Id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new System.NotSupportedException("Removing property isolation requires a reviewed recovery plan.");
}
