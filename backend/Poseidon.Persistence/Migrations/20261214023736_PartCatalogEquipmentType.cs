using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PartCatalogEquipmentType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "EquipmentType",
                schema: "core",
                table: "PartCatalogItems",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(120)",
                oldMaxLength: 120,
                oldNullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EquipmentTypeId",
                schema: "core",
                table: "PartCatalogItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PartCatalogItems_EquipmentType",
                schema: "core",
                table: "PartCatalogItems",
                columns: new[] { "TenantId", "EquipmentTypeId" });

            migrationBuilder.AddForeignKey(
                name: "FK_PartCatalogItems_EquipmentType",
                schema: "core",
                table: "PartCatalogItems",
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
                name: "FK_PartCatalogItems_EquipmentType",
                schema: "core",
                table: "PartCatalogItems");

            migrationBuilder.DropIndex(
                name: "IX_PartCatalogItems_EquipmentType",
                schema: "core",
                table: "PartCatalogItems");

            migrationBuilder.DropColumn(
                name: "EquipmentTypeId",
                schema: "core",
                table: "PartCatalogItems");

            migrationBuilder.AlterColumn<string>(
                name: "EquipmentType",
                schema: "core",
                table: "PartCatalogItems",
                type: "character varying(120)",
                maxLength: 120,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(200)",
                oldMaxLength: 200,
                oldNullable: true);
        }
    }
}
