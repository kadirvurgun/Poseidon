using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VesselRegistryStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "core",
                table: "Vessels",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StatusChangedAt",
                schema: "core",
                table: "Vessels",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StatusReason",
                schema: "core",
                table: "Vessels",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_Retirement",
                schema: "core",
                table: "Vessels",
                sql: "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_Status",
                schema: "core",
                table: "Vessels",
                sql: "\"Status\" IN ('Active', 'Retired')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_Retirement",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_Status",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "StatusChangedAt",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "StatusReason",
                schema: "core",
                table: "Vessels");
        }
    }
}
