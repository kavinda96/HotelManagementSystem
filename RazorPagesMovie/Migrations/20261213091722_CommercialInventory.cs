using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RazorPagesMovie.Migrations
{
    /// <inheritdoc />
    public partial class CommercialInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Holds",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Token = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RoomId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ReleasedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReservationId = table.Column<int>(type: "int", nullable: true),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Holds", x => x.Id);
                    table.CheckConstraint("CK_Holds_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Holds_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Revisions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReservationId = table.Column<int>(type: "int", nullable: false),
                    RecordedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Fields = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Snapshot = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Revisions", x => x.Id);
                    table.CheckConstraint("CK_Revisions_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Revisions_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Seasons",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RoomId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    USD = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    LKR = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IncludedTaxPercent = table.Column<decimal>(type: "decimal(6,3)", precision: 6, scale: 3, nullable: false),
                    Retired = table.Column<bool>(type: "bit", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Seasons", x => x.Id);
                    table.CheckConstraint("CK_Seasons_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Seasons_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Holds_TenantId_HotelId_RoomId_Start_End",
                table: "Holds",
                columns: new[] { "TenantId", "HotelId", "RoomId", "Start", "End" });

            migrationBuilder.CreateIndex(
                name: "IX_Holds_Token_RoomId",
                table: "Holds",
                columns: new[] { "Token", "RoomId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Revisions_TenantId_HotelId_ReservationId_Id",
                table: "Revisions",
                columns: new[] { "TenantId", "HotelId", "ReservationId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Seasons_TenantId_HotelId_RoomId_Start_End",
                table: "Seasons",
                columns: new[] { "TenantId", "HotelId", "RoomId", "Start", "End" });
            foreach (var table in new[] { "Holds", "Seasons", "Revisions" })
                migrationBuilder.Sql($"""
                    ALTER TABLE dbo.[{table}] ADD PropertyLinkScope AS
                        CONVERT(binary(33), CASE WHEN TenantId IS NULL THEN 0x00
                            ELSE 0x01 + CONVERT(binary(16), TenantId) + CONVERT(binary(16), HotelId)
                        END) PERSISTED NOT NULL;
                    """);

            migrationBuilder.Sql("""
                ALTER TABLE dbo.Holds ADD CONSTRAINT CK_Hold_Dates CHECK ([Start] < [End]);
                ALTER TABLE dbo.Seasons ADD CONSTRAINT CK_Season_Valid CHECK ([Start] < [End] AND USD > 0 AND LKR > 0 AND IncludedTaxPercent BETWEEN 0 AND 100);
                ALTER TABLE dbo.Revisions ADD CONSTRAINT CK_Revision_JSON CHECK (ISJSON(Snapshot) = 1);
                """);
            migrationBuilder.Sql("""
                -- Property links require the Phase 5 composite keys.
                ALTER TABLE dbo.Holds ADD CONSTRAINT FK_Hold_Room FOREIGN KEY (PropertyLinkScope, RoomId)
                    REFERENCES dbo.Room(PropertyLinkScope, Id);
                ALTER TABLE dbo.Holds ADD CONSTRAINT FK_Hold_Stay FOREIGN KEY (PropertyLinkScope, ReservationId)
                    REFERENCES dbo.Reservations(PropertyLinkScope, Id);
                ALTER TABLE dbo.Seasons ADD CONSTRAINT FK_Season_Room FOREIGN KEY (PropertyLinkScope, RoomId)
                    REFERENCES dbo.Room(PropertyLinkScope, Id);
                ALTER TABLE dbo.Revisions ADD CONSTRAINT FK_Revision_Stay FOREIGN KEY (PropertyLinkScope, ReservationId)
                    REFERENCES dbo.Reservations(PropertyLinkScope, Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new System.NotSupportedException("Restore the verified backup to preserve commercial history.");
        }
    }
}
