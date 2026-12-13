using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Rad015RegulatoryLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RegulatoryQualificationEvents",
                schema: "core",
                table: "RegulatoryQualificationEvents");

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                schema: "core",
                table: "RegulatoryQualificationEvents",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegulatoryQualificationEvents",
                schema: "core",
                table: "RegulatoryQualificationEvents",
                sql: "\"Revision\" > 0 AND \"State\" IN ('DRAFT','IN_REVIEW','IN_PRINCIPLE','ADOPTED','AWAITING','FUTURE_EFFECTIVE','IN_FORCE','SUPERSEDED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RegulatoryQualificationEvents",
                schema: "core",
                table: "RegulatoryQualificationEvents");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                schema: "core",
                table: "RegulatoryQualificationEvents");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegulatoryQualificationEvents",
                schema: "core",
                table: "RegulatoryQualificationEvents",
                sql: "\"Revision\" > 0 AND \"State\" IN ('DRAFT','IN_REVIEW','ADOPTED','AWAITING','FUTURE_EFFECTIVE','IN_FORCE','SUPERSEDED')");
        }
    }
}
