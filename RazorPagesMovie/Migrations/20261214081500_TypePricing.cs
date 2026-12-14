using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RazorPagesMovie.Migrations
{
    /// <inheritdoc />
    public partial class TypePricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Keep historical published bed amounts intact. New offers inherit a type price.
            migrationBuilder.Sql("""
                ALTER TABLE dbo.InventoryProducts DROP CONSTRAINT CK_Offer_Rates;
                ALTER TABLE dbo.InventoryProducts WITH CHECK ADD CONSTRAINT CK_Offer_Rates CHECK
                  ((USD IS NULL AND LKR IS NULL) OR
                   (BedId IS NOT NULL AND USD IS NOT NULL AND LKR IS NOT NULL AND USD > 0 AND LKR > 0));
                """);
            migrationBuilder.CreateTable(
                name: "TypeRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Rules = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublishedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TypeRates", x => x.Id);
                    table.CheckConstraint("CK_TypeRates_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_TypeRates_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TypeRates_TenantId_HotelId_Code_Version",
                table: "TypeRates",
                columns: new[] { "TenantId", "HotelId", "Code", "Version" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateTable(
                name: "UnitRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Rules = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PublishedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UnitRecords", x => x.Id);
                    table.CheckConstraint("CK_UnitRecords_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_UnitRecords_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UnitRecords_TenantId_HotelId_Code_Version",
                table: "UnitRecords",
                columns: new[] { "TenantId", "HotelId", "Code", "Version" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Recover the pre-upgrade backup to retain historical rates and operations.");
        }
    }
}
