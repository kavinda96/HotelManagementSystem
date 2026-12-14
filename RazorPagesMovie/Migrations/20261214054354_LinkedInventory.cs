using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RazorPagesMovie.Migrations
{
    /// <inheritdoc />
    public partial class LinkedInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InventoryBlocks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoomId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReleasedUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReleasedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryBlocks", x => x.Id);
                    table.CheckConstraint("CK_InventoryBlocks_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_InventoryBlocks_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InventoryProducts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    BedId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    USD = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    LKR = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Retired = table.Column<bool>(type: "bit", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryProducts", x => x.Id);
                    table.CheckConstraint("CK_InventoryProducts_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_InventoryProducts_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LinkedClaims",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReservationId = table.Column<int>(type: "int", nullable: true),
                    HoldToken = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LinkedClaims", x => x.Id);
                    table.CheckConstraint("CK_LinkedClaims_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_LinkedClaims_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProductUnits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductUnits", x => x.Id);
                    table.CheckConstraint("CK_ProductUnits_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ProductUnits_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryBlocks_TenantId_HotelId_RoomId_Start_End",
                table: "InventoryBlocks",
                columns: new[] { "TenantId", "HotelId", "RoomId", "Start", "End" });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryProducts_TenantId_HotelId_Name",
                table: "InventoryProducts",
                columns: new[] { "TenantId", "HotelId", "Name" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LinkedClaims_TenantId_HotelId_HoldToken",
                table: "LinkedClaims",
                columns: new[] { "TenantId", "HotelId", "HoldToken" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL AND [HoldToken] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_LinkedClaims_TenantId_HotelId_ReservationId",
                table: "LinkedClaims",
                columns: new[] { "TenantId", "HotelId", "ReservationId" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL AND [ReservationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProductUnits_TenantId_HotelId_ProductId_UnitId",
                table: "ProductUnits",
                columns: new[] { "TenantId", "HotelId", "ProductId", "UnitId" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            foreach (var table in new[] { "InventoryBlocks", "InventoryProducts", "LinkedClaims", "ProductUnits" })
                migrationBuilder.Sql($"""
                    ALTER TABLE dbo.[{table}] ADD CONSTRAINT CK_{table}_Owned CHECK (TenantId IS NOT NULL AND HotelId IS NOT NULL);
                    ALTER TABLE dbo.[{table}] ADD PropertyLinkScope AS
                        CONVERT(binary(33), 0x01 + CONVERT(binary(16), TenantId) + CONVERT(binary(16), HotelId)) PERSISTED NOT NULL;
                    """);
            migrationBuilder.Sql("""
                ALTER TABLE dbo.InventoryProducts ADD CONSTRAINT AK_Product_Scope UNIQUE (PropertyLinkScope, Id);
                ALTER TABLE dbo.PhysicalBeds ADD CONSTRAINT AK_PhysicalBed_Scope UNIQUE (PropertyLinkScope, Id);
                ALTER TABLE dbo.InventoryProducts ADD CONSTRAINT FK_Offer_Bed FOREIGN KEY (PropertyLinkScope, BedId)
                    REFERENCES dbo.PhysicalBeds(PropertyLinkScope, Id);
                ALTER TABLE dbo.ProductUnits ADD CONSTRAINT FK_Member_Product FOREIGN KEY (PropertyLinkScope, ProductId)
                    REFERENCES dbo.InventoryProducts(PropertyLinkScope, Id);
                ALTER TABLE dbo.ProductUnits ADD CONSTRAINT FK_Member_Unit FOREIGN KEY (PropertyLinkScope, UnitId)
                    REFERENCES dbo.AccommodationUnits(PropertyLinkScope, Id);
                ALTER TABLE dbo.LinkedClaims ADD CONSTRAINT FK_Link_Product FOREIGN KEY (PropertyLinkScope, ProductId)
                    REFERENCES dbo.InventoryProducts(PropertyLinkScope, Id);
                ALTER TABLE dbo.LinkedClaims ADD CONSTRAINT FK_Link_Stay FOREIGN KEY (PropertyLinkScope, ReservationId)
                    REFERENCES dbo.Reservations(PropertyLinkScope, Id);
                ALTER TABLE dbo.InventoryBlocks ADD CONSTRAINT FK_Block_Room FOREIGN KEY (PropertyLinkScope, RoomId)
                    REFERENCES dbo.Room(PropertyLinkScope, Id);
                ALTER TABLE dbo.InventoryBlocks ADD CONSTRAINT CK_Block_Interval CHECK ([Start] < [End]);
                ALTER TABLE dbo.LinkedClaims ADD CONSTRAINT CK_Link_Target CHECK
                    ((ReservationId IS NULL AND HoldToken IS NOT NULL) OR (ReservationId IS NOT NULL AND HoldToken IS NULL));
                ALTER TABLE dbo.InventoryProducts ADD CONSTRAINT CK_Offer_Rates CHECK
                    ((BedId IS NULL AND USD IS NULL AND LKR IS NULL) OR
                     (BedId IS NOT NULL AND USD IS NOT NULL AND LKR IS NOT NULL AND USD > 0 AND LKR > 0));
                CREATE UNIQUE INDEX UX_PublishedBed ON dbo.InventoryProducts(TenantId,HotelId,BedId) WHERE BedId IS NOT NULL AND Retired = 0;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore a verified backup to retain linked booking history.");
    }
}
