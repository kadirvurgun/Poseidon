using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TechnicalFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DetailsJson",
                schema: "technical",
                table: "Assets",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MaintenanceJobRevisions",
                schema: "technical",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaintenanceJobRevisions", x => new { x.TenantId, x.VesselId, x.JobId, x.Revision });
                    table.CheckConstraint("CK_MaintenanceJobRevision_Decision", "\"Revision\" > 1 AND (\"Action\" = 'SAVE' AND \"State\" = 'DRAFT' AND \"ActorId\" = \"AuthorId\" AND \"Reason\" IS NULL OR \"Action\" = 'PUBLISH' AND \"State\" = 'PUBLISHED' AND \"ActorId\" <> \"AuthorId\" AND \"Reason\" IS NOT NULL OR \"Action\" = 'RETIRE' AND \"State\" = 'RETIRED' AND \"ActorId\" <> \"AuthorId\" AND \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MaintenanceJobRevisions_Jobs_TenantId_VesselId_JobId",
                        columns: x => new { x.TenantId, x.VesselId, x.JobId },
                        principalSchema: "technical",
                        principalTable: "Jobs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                CREATE TRIGGER immutable_technical BEFORE UPDATE OR DELETE OR TRUNCATE ON technical."MaintenanceJobRevisions" FOR EACH STATEMENT EXECUTE FUNCTION technical.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MaintenanceJobRevisions",
                schema: "technical");

            migrationBuilder.DropColumn(
                name: "DetailsJson",
                schema: "technical",
                table: "Assets");
        }
    }
}
