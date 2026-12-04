using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkflowDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "workflow");

            migrationBuilder.CreateTable(
                name: "Definitions",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedRevision = table.Column<long>(type: "bigint", nullable: true),
                    ApprovedVersionNo = table.Column<int>(type: "integer", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Definitions1", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowDefinition_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','RETIRED') AND \"SubjectType\" IN ('RISK_ASSESSMENT','RISK_TEMPLATE','MANAGEMENT_OF_CHANGE','TOWAGE_PLAN','TUG_DAILY_LOG','DECK_LOG','ENGINE_LOG','MAINTENANCE_POSTPONEMENT','SERVICE_REPORT','DEFECT_CLOSURE','CERTIFICATE_RENEWAL','CYBER_CONTROL','LEAVE_REQUEST','LEAVE_CANCELLATION','EMPLOYMENT_CONTRACT','EMPLOYMENT_TRANSFER','EMPLOYMENT_EXIT','SHIFT_ROSTER','PARAMETER_CHANGE','CONNECTOR_DEFINITION','MAPPING_DEFINITION') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedRevision\" IS NULL)=(\"ApprovedVersionNo\" IS NULL) AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL) AND (\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"ApprovedVersionNo\"=\"VersionNo\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Definitions_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DefinitionRevisions",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DefinitionRevisions1", x => new { x.TenantId, x.DefinitionId, x.Revision });
                    table.CheckConstraint("CK_WorkflowDefinitionRevision_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','RETIRED') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','APPROVE','RETURN','REJECT','REVISE','RETIRE','SYNTHETIC_INCOMPLETE_DRAFT')");
                    table.ForeignKey(
                        name: "FK_WorkflowDefinitionRevision_Head",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "workflow",
                        principalTable: "Definitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DefinitionDecisions",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DefinitionDecisions1", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowDefinitionDecision_Independent", "\"Decision\" IN ('APPROVE','RETURN','REJECT') AND length(\"Reason\")>=10 AND \"ActorId\"<>\"SubmittedBy\" AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))");
                    table.ForeignKey(
                        name: "FK_WorkflowDefinitionDecision_Submission",
                        columns: x => new { x.TenantId, x.DefinitionId, x.Revision },
                        principalSchema: "workflow",
                        principalTable: "DefinitionRevisions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DefinitionDecisions_TenantId_DefinitionId_Revision1",
                schema: "workflow",
                table: "DefinitionDecisions",
                columns: new[] { "TenantId", "DefinitionId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Definitions_TenantId_CompanyId_Code",
                schema: "workflow",
                table: "Definitions",
                columns: new[] { "TenantId", "CompanyId", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Definitions_Companies_TenantId_CompanyId",
                schema: "integration",
                table: "Definitions");

            migrationBuilder.DropTable(
                name: "DefinitionDecisions",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "DefinitionRevisions",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "Definitions",
                schema: "workflow");
        }
    }
}
