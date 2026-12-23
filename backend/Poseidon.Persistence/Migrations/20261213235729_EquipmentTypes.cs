using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EquipmentTypes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EquipmentTypeId",
                schema: "technical",
                table: "Assets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EquipmentTypes",
                schema: "core",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, defaultValue: "Active"),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EquipmentTypes", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_EquipmentTypes_Inactive", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                    table.CheckConstraint("CK_EquipmentTypes_Revision", "\"Revision\" >= 1");
                    table.CheckConstraint("CK_EquipmentTypes_Status", "\"Status\" IN ('Active', 'Inactive')");
                    table.CheckConstraint("CK_EquipmentTypes_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200");
                    table.ForeignKey(
                        name: "FK_EquipmentTypes_Tenant",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_EquipmentType",
                schema: "technical",
                table: "Assets",
                columns: new[] { "TenantId", "EquipmentTypeId" });

            migrationBuilder.CreateIndex(
                name: "IX_EquipmentTypes_Code",
                schema: "core",
                table: "EquipmentTypes",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Assets_EquipmentType",
                schema: "technical",
                table: "Assets",
                columns: new[] { "TenantId", "EquipmentTypeId" },
                principalSchema: "core",
                principalTable: "EquipmentTypes",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Assets_EquipmentType",
                schema: "technical",
                table: "Assets");

            migrationBuilder.DropTable(
                name: "EquipmentTypes",
                schema: "core");

            migrationBuilder.DropIndex(
                name: "IX_Assets_EquipmentType",
                schema: "technical",
                table: "Assets");

            migrationBuilder.DropColumn(
                name: "EquipmentTypeId",
                schema: "technical",
                table: "Assets");
        }
    }
}
