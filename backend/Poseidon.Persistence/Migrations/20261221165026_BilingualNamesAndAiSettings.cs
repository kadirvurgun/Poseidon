using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BilingualNamesAndAiSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "core",
                table: "VesselTypes",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "core",
                table: "TrainingTypes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "core",
                table: "FleetGroups",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "core",
                table: "EquipmentTypes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TenantAiSettings",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TranslationEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAiSettings", x => x.TenantId);
                    table.ForeignKey(
                        name: "FK_TenantAiSettings_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantAiSettings",
                schema: "core");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "core",
                table: "VesselTypes");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "core",
                table: "TrainingTypes");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "core",
                table: "FleetGroups");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "core",
                table: "EquipmentTypes");
        }
    }
}
