using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RazorPagesMovie.Migrations
{
    /// <inheritdoc />
    public partial class AddPropertyOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "ThirdPartyHandlers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "ThirdPartyHandlers",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "SysPara",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "SysPara",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "RoomReservationcs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "RoomReservationcs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "Room",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Room",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Reservations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "ReservationNotes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "ReservationNotes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "Food",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Food",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "ExchangeRate",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "ExchangeRate",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "BillingTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "BillingTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HotelId",
                table: "Beverage",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "Beverage",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Tenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Hotels",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Hotels", x => x.Id);
                    table.UniqueConstraint("AK_Hotels_TenantId_Id", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_Hotels_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "HotelMemberships",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HotelId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HotelMemberships", x => new { x.UserId, x.TenantId, x.HotelId });
                    table.ForeignKey(
                        name: "FK_HotelMemberships_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_HotelMemberships_Hotels_TenantId_HotelId",
                        columns: x => new { x.TenantId, x.HotelId },
                        principalTable: "Hotels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ThirdPartyHandlers_TenantId_HotelId",
                table: "ThirdPartyHandlers",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ThirdPartyHandlers_PropertyScope",
                table: "ThirdPartyHandlers",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_SysPara_TenantId_HotelId",
                table: "SysPara",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SysPara_PropertyScope",
                table: "SysPara",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_RoomReservationcs_TenantId_HotelId",
                table: "RoomReservationcs",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoomReservationcs_PropertyScope",
                table: "RoomReservationcs",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Room_TenantId_HotelId",
                table: "Room",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Room_PropertyScope",
                table: "Room",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Reservations_TenantId_HotelId",
                table: "Reservations",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Reservations_PropertyScope",
                table: "Reservations",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationNotes_TenantId_HotelId",
                table: "ReservationNotes",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReservationNotes_PropertyScope",
                table: "ReservationNotes",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Food_TenantId_HotelId",
                table: "Food",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Food_PropertyScope",
                table: "Food",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRate_TenantId_HotelId",
                table: "ExchangeRate",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExchangeRate_PropertyScope",
                table: "ExchangeRate",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_BillingTransactions_TenantId_HotelId",
                table: "BillingTransactions",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BillingTransactions_PropertyScope",
                table: "BillingTransactions",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Beverage_TenantId_HotelId",
                table: "Beverage",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Beverage_PropertyScope",
                table: "Beverage",
                sql: "([TenantId] IS NULL AND [HotelId] IS NULL) OR ([TenantId] IS NOT NULL AND [HotelId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_HotelMemberships_TenantId_HotelId",
                table: "HotelMemberships",
                columns: new[] { "TenantId", "HotelId" });

            migrationBuilder.CreateIndex(
                name: "IX_Hotels_TenantId_Code",
                table: "Hotels",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_Code",
                table: "Tenants",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Beverage_Hotels_TenantId_HotelId",
                table: "Beverage",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BillingTransactions_Hotels_TenantId_HotelId",
                table: "BillingTransactions",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ExchangeRate_Hotels_TenantId_HotelId",
                table: "ExchangeRate",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Food_Hotels_TenantId_HotelId",
                table: "Food",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ReservationNotes_Hotels_TenantId_HotelId",
                table: "ReservationNotes",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Reservations_Hotels_TenantId_HotelId",
                table: "Reservations",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Room_Hotels_TenantId_HotelId",
                table: "Room",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RoomReservationcs_Hotels_TenantId_HotelId",
                table: "RoomReservationcs",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SysPara_Hotels_TenantId_HotelId",
                table: "SysPara",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ThirdPartyHandlers_Hotels_TenantId_HotelId",
                table: "ThirdPartyHandlers",
                columns: new[] { "TenantId", "HotelId" },
                principalTable: "Hotels",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Removing property ownership could discard membership and scope data. Use a reviewed recovery plan.");
        }
    }
}
