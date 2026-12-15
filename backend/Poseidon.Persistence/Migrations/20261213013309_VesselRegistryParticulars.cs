using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VesselRegistryParticulars : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BollardPullTonnes",
                schema: "core",
                table: "Vessels",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BuildYear",
                schema: "core",
                table: "Vessels",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CallSign",
                schema: "core",
                table: "Vessels",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Deadweight",
                schema: "core",
                table: "Vessels",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "GrossTonnage",
                schema: "core",
                table: "Vessels",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImoNumber",
                schema: "core",
                table: "Vessels",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Mmsi",
                schema: "core",
                table: "Vessels",
                type: "character varying(9)",
                maxLength: 9,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NetTonnage",
                schema: "core",
                table: "Vessels",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PortOfRegistry",
                schema: "core",
                table: "Vessels",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vessels_TenantId_ImoNumber",
                schema: "core",
                table: "Vessels",
                columns: new[] { "TenantId", "ImoNumber" },
                unique: true,
                filter: "\"ImoNumber\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_BollardPull",
                schema: "core",
                table: "Vessels",
                sql: "\"BollardPullTonnes\" IS NULL OR (\"BollardPullTonnes\" > 0 AND \"Kind\" = 'Tug')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_BuildYear",
                schema: "core",
                table: "Vessels",
                sql: "\"BuildYear\" IS NULL OR \"BuildYear\" >= 1850");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_CallSign",
                schema: "core",
                table: "Vessels",
                sql: "\"CallSign\" IS NULL OR \"CallSign\" ~ '^[A-Z0-9]{2,12}$'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_ImoNumber",
                schema: "core",
                table: "Vessels",
                sql: "\"ImoNumber\" IS NULL OR \"ImoNumber\" ~ '^[0-9]{7}$'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_Mmsi",
                schema: "core",
                table: "Vessels",
                sql: "\"Mmsi\" IS NULL OR \"Mmsi\" ~ '^[0-9]{9}$'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Vessels_Tonnage",
                schema: "core",
                table: "Vessels",
                sql: "(\"GrossTonnage\" IS NULL OR \"GrossTonnage\" > 0) AND (\"NetTonnage\" IS NULL OR \"NetTonnage\" > 0) AND (\"Deadweight\" IS NULL OR \"Deadweight\" > 0) AND (\"NetTonnage\" IS NULL OR \"GrossTonnage\" IS NULL OR \"NetTonnage\" <= \"GrossTonnage\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Vessels_TenantId_ImoNumber",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_BollardPull",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_BuildYear",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_CallSign",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_ImoNumber",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_Mmsi",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Vessels_Tonnage",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "BollardPullTonnes",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "BuildYear",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "CallSign",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "Deadweight",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "GrossTonnage",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "ImoNumber",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "Mmsi",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "NetTonnage",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "PortOfRegistry",
                schema: "core",
                table: "Vessels");
        }
    }
}
