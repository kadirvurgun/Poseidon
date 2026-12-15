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
            // In-principle states and recorded evidence are qualification history; the earlier schema would lose or refuse them. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM core."RegulatoryQualificationEvents" WHERE "State" = 'IN_PRINCIPLE' OR "EvidenceJson" IS NOT NULL)
                THEN RAISE EXCEPTION 'regulatory_lifecycle_rollback_refused: in-principle states or recorded evidence exist; the earlier schema would lose or refuse them' USING ERRCODE = '55000'; END IF; END $$;
                """);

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
