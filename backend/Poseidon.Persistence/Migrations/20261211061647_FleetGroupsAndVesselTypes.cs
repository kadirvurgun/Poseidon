using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FleetGroupsAndVesselTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FleetGroupId",
                schema: "core",
                table: "Vessels",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VesselTypeId",
                schema: "core",
                table: "Vessels",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FleetGroups",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Active"),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FleetGroups", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FleetGroups_Retirement", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_FleetGroups_Status", "\"Status\" IN ('Active', 'Retired')");
                    table.CheckConstraint("CK_FleetGroups_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 120");
                    table.ForeignKey(
                        name: "FK_FleetGroups_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VesselTypes",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Active"),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VesselTypes", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_VesselTypes_Kind", x => new { x.TenantId, x.Id, x.Kind });
                    table.CheckConstraint("CK_VesselTypes_Kind", "\"Kind\" IN ('Ship', 'Tug')");
                    table.CheckConstraint("CK_VesselTypes_Retirement", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_VesselTypes_Status", "\"Status\" IN ('Active', 'Retired')");
                    table.CheckConstraint("CK_VesselTypes_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 120");
                    table.ForeignKey(
                        name: "FK_VesselTypes_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Vessels_FleetGroup",
                schema: "core",
                table: "Vessels",
                columns: new[] { "TenantId", "FleetGroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_Vessels_VesselType",
                schema: "core",
                table: "Vessels",
                columns: new[] { "TenantId", "VesselTypeId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_FleetGroups_Code",
                schema: "core",
                table: "FleetGroups",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VesselTypes_Code",
                schema: "core",
                table: "VesselTypes",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Vessels_FleetGroup",
                schema: "core",
                table: "Vessels",
                columns: new[] { "TenantId", "FleetGroupId" },
                principalSchema: "core",
                principalTable: "FleetGroups",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Vessels_VesselType",
                schema: "core",
                table: "Vessels",
                columns: new[] { "TenantId", "VesselTypeId", "Kind" },
                principalSchema: "core",
                principalTable: "VesselTypes",
                principalColumns: new[] { "TenantId", "Id", "Kind" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Vessels_FleetGroup",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropForeignKey(
                name: "FK_Vessels_VesselType",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropTable(
                name: "FleetGroups",
                schema: "core");

            migrationBuilder.DropTable(
                name: "VesselTypes",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "IX_Vessels_FleetGroup",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropIndex(
                name: "IX_Vessels_VesselType",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "FleetGroupId",
                schema: "core",
                table: "Vessels");

            migrationBuilder.DropColumn(
                name: "VesselTypeId",
                schema: "core",
                table: "Vessels");
        }
    }
}
