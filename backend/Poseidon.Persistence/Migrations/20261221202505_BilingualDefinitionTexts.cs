using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class BilingualDefinitionTexts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NotesEn",
                schema: "core",
                table: "TrainingTypes",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "core",
                table: "PartCatalogItems",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NotesEn",
                schema: "core",
                table: "PartCatalogItems",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "hr",
                table: "LeaveTypes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DescriptionEn",
                schema: "core",
                table: "FleetGroups",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DescriptionEn",
                schema: "core",
                table: "EquipmentTypes",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NameEn",
                schema: "hr",
                table: "ContractTypes",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NotesEn",
                schema: "core",
                table: "TrainingTypes");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "core",
                table: "PartCatalogItems");

            migrationBuilder.DropColumn(
                name: "NotesEn",
                schema: "core",
                table: "PartCatalogItems");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "hr",
                table: "LeaveTypes");

            migrationBuilder.DropColumn(
                name: "DescriptionEn",
                schema: "core",
                table: "FleetGroups");

            migrationBuilder.DropColumn(
                name: "DescriptionEn",
                schema: "core",
                table: "EquipmentTypes");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "hr",
                table: "ContractTypes");
        }
    }
}
