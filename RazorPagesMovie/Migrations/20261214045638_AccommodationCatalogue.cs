using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RazorPagesMovie.Migrations
{
    /// <inheritdoc />
    public partial class AccommodationCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AccommodationTypes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LegacyKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ActiveFrom = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ActiveUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Adults = table.Column<int>(type: "int", nullable: false),
                    Children = table.Column<int>(type: "int", nullable: false),
                    Layout = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Amenities = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Accessibility = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Retired = table.Column<bool>(type: "bit", nullable: false),
                    Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccommodationTypes", x => x.Id);
                    table.CheckConstraint("CK_AccommodationTypes_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_AccommodationTypes_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AccommodationUnits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TypeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoomId = table.Column<int>(type: "int", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Adults = table.Column<int>(type: "int", nullable: true),
                    Children = table.Column<int>(type: "int", nullable: true),
                    Layout = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Amenities = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Accessibility = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Retired = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccommodationUnits", x => x.Id);
                    table.CheckConstraint("CK_AccommodationUnits_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_AccommodationUnits_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CatalogueChanges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Digest = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Actor = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RecordedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Mapped = table.Column<int>(type: "int", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogueChanges", x => x.Id);
                    table.CheckConstraint("CK_CatalogueChanges_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_CatalogueChanges_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PhysicalBeds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UnitId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhysicalBeds", x => x.Id);
                    table.CheckConstraint("CK_PhysicalBeds_PropertyScope", "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PhysicalBeds_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccommodationTypes_TenantId_HotelId_Code",
                table: "AccommodationTypes",
                columns: new[] { "TenantId", "HotelId", "Code" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AccommodationTypes_TenantId_HotelId_LegacyKey",
                table: "AccommodationTypes",
                columns: new[] { "TenantId", "HotelId", "LegacyKey" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AccommodationUnits_TenantId_HotelId_Number",
                table: "AccommodationUnits",
                columns: new[] { "TenantId", "HotelId", "Number" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AccommodationUnits_TenantId_HotelId_RoomId",
                table: "AccommodationUnits",
                columns: new[] { "TenantId", "HotelId", "RoomId" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogueChanges_TenantId_HotelId_RequestId",
                table: "CatalogueChanges",
                columns: new[] { "TenantId", "HotelId", "RequestId" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalBeds_TenantId_HotelId_UnitId_Position",
                table: "PhysicalBeds",
                columns: new[] { "TenantId", "HotelId", "UnitId", "Position" },
                unique: true,
                filter: "[TenantId] IS NOT NULL AND [HotelId] IS NOT NULL");

            foreach (var table in new[] { "AccommodationTypes", "AccommodationUnits", "PhysicalBeds", "CatalogueChanges" })
                migrationBuilder.Sql($"""
                    ALTER TABLE dbo.[{table}] ADD CONSTRAINT CK_{table}_Owned CHECK (TenantId IS NOT NULL AND HotelId IS NOT NULL);
                    ALTER TABLE dbo.[{table}] ADD PropertyLinkScope AS
                        CONVERT(binary(33), 0x01 + CONVERT(binary(16), TenantId) + CONVERT(binary(16), HotelId)) PERSISTED NOT NULL;
                    """);
            migrationBuilder.Sql("""
                ALTER TABLE dbo.AccommodationTypes ADD CONSTRAINT AK_Type_Scope UNIQUE (PropertyLinkScope, Id);
                ALTER TABLE dbo.AccommodationUnits ADD CONSTRAINT AK_Unit_Scope UNIQUE (PropertyLinkScope, Id);
                ALTER TABLE dbo.AccommodationUnits ADD CONSTRAINT FK_Unit_Type FOREIGN KEY (PropertyLinkScope, TypeId)
                    REFERENCES dbo.AccommodationTypes(PropertyLinkScope, Id);
                ALTER TABLE dbo.AccommodationUnits ADD CONSTRAINT FK_Unit_Room FOREIGN KEY (PropertyLinkScope, RoomId)
                    REFERENCES dbo.Room(PropertyLinkScope, Id);
                ALTER TABLE dbo.PhysicalBeds ADD CONSTRAINT FK_Bed_Unit FOREIGN KEY (PropertyLinkScope, UnitId)
                    REFERENCES dbo.AccommodationUnits(PropertyLinkScope, Id);
                ALTER TABLE dbo.AccommodationTypes ADD CONSTRAINT CK_Type_Limits CHECK (Adults BETWEEN 1 AND 999 AND Children BETWEEN 0 AND 999 AND ActiveFrom < ActiveUntil);
                ALTER TABLE dbo.AccommodationUnits ADD CONSTRAINT CK_Unit_Limits CHECK (Adults BETWEEN 1 AND 999 AND Children BETWEEN 0 AND 999);
                ALTER TABLE dbo.PhysicalBeds ADD CONSTRAINT CK_Bed_Position CHECK (Position BETWEEN 1 AND 100);
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Use a verified backup to preserve catalogue history.");
    }
}
