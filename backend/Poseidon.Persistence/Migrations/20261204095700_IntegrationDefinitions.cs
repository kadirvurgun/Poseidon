using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationDefinitions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Definitions",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConnectorId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Pin = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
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
                    table.PrimaryKey("PK_Definitions", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Definitions_TenantId_CompanyId_Id", x => new { x.TenantId, x.CompanyId, x.Id });
                    table.CheckConstraint("CK_IntegrationDefinition_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','RETIRED') AND \"Kind\" IN ('CONNECTOR','MAPPING') AND (\"Kind\"='MAPPING')=(\"ConnectorId\" IS NOT NULL) AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedRevision\" IS NULL)=(\"ApprovedVersionNo\" IS NULL) AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL) AND (\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"ApprovedVersionNo\"=\"VersionNo\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Definitions_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IntegrationDefinition_Connector",
                        columns: x => new { x.TenantId, x.CompanyId, x.ConnectorId },
                        principalSchema: "integration",
                        principalTable: "Definitions",
                        principalColumns: new[] { "TenantId", "CompanyId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DefinitionRevisions",
                schema: "integration",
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
                    Pin = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DefinitionRevisions", x => new { x.TenantId, x.DefinitionId, x.Revision });
                    table.CheckConstraint("CK_IntegrationDefinitionRevision_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','RETIRED') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','APPROVE','RETURN','REJECT','REVISE','RETIRE','SYNTHETIC_INCOMPLETE_DRAFT')");
                    table.ForeignKey(
                        name: "FK_IntegrationDefinitionRevision_Head",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "integration",
                        principalTable: "Definitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DefinitionDecisions",
                schema: "integration",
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
                    table.PrimaryKey("PK_DefinitionDecisions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IntegrationDefinitionDecision_Independent", "\"Decision\" IN ('APPROVE','RETURN','REJECT') AND length(\"Reason\")>=10 AND \"ActorId\"<>\"SubmittedBy\" AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))");
                    table.ForeignKey(
                        name: "FK_IntegrationDefinitionDecision_Submission",
                        columns: x => new { x.TenantId, x.DefinitionId, x.Revision },
                        principalSchema: "integration",
                        principalTable: "DefinitionRevisions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DefinitionDecisions_TenantId_DefinitionId_Revision",
                schema: "integration",
                table: "DefinitionDecisions",
                columns: new[] { "TenantId", "DefinitionId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Definitions_TenantId_CompanyId_ConnectorId",
                schema: "integration",
                table: "Definitions",
                columns: new[] { "TenantId", "CompanyId", "ConnectorId" });

            migrationBuilder.CreateIndex(
                name: "IX_Definitions_TenantId_CompanyId_Kind_Code",
                schema: "integration",
                table: "Definitions",
                columns: new[] { "TenantId", "CompanyId", "Kind", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DefinitionDecisions",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "DefinitionRevisions",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "Definitions",
                schema: "integration");
        }
    }
}
