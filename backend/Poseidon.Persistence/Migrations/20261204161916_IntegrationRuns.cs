using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Activations",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectorId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConnectorRevision = table.Column<long>(type: "bigint", nullable: false),
                    ConnectorVersionNo = table.Column<int>(type: "integer", nullable: false),
                    MappingId = table.Column<Guid>(type: "uuid", nullable: true),
                    MappingRevision = table.Column<long>(type: "bigint", nullable: true),
                    MappingVersionNo = table.Column<int>(type: "integer", nullable: true),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IntervalSeconds = table.Column<int>(type: "integer", nullable: true),
                    NextRunAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ChangedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Activations", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IntegrationActivation_State", "\"State\" IN ('ACTIVE','PAUSED','ENDED') AND \"Category\" IN ('vessel','crew','certificate','equipment') AND \"ConnectorRevision\">0 AND length(\"Reason\")>=10 AND (\"State\"='ENDED')=(\"EndedAt\" IS NOT NULL) AND (\"MappingId\" IS NULL)=(\"MappingRevision\" IS NULL) AND (\"MappingId\" IS NULL)=(\"MappingVersionNo\" IS NULL) AND (\"NextRunAt\" IS NULL OR \"IntervalSeconds\" IS NOT NULL) AND (\"IntervalSeconds\" IS NULL OR \"IntervalSeconds\" BETWEEN 60 AND 86400)");
                    table.ForeignKey(
                        name: "FK_Activations_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Activations_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IntegrationActivation_Connector",
                        columns: x => new { x.TenantId, x.ConnectorId, x.ConnectorRevision },
                        principalSchema: "integration",
                        principalTable: "DefinitionRevisions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IntegrationActivation_Mapping",
                        columns: x => new { x.TenantId, x.MappingId, x.MappingRevision },
                        principalSchema: "integration",
                        principalTable: "DefinitionRevisions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Runs",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActivationId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Trigger = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DryRun = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    HttpStatus = table.Column<int>(type: "integer", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LastAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SourceHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    TotalRows = table.Column<int>(type: "integer", nullable: false),
                    MappedRows = table.Column<int>(type: "integer", nullable: false),
                    ResultsJson = table.Column<string>(type: "text", nullable: false),
                    StagedJson = table.Column<string>(type: "text", nullable: true),
                    ImportBatchId = table.Column<Guid>(type: "uuid", nullable: true),
                    RemoteKey = table.Column<Guid>(type: "uuid", nullable: false),
                    ReplayOfId = table.Column<Guid>(type: "uuid", nullable: true),
                    StartedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Runs", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IntegrationRun_State", "\"Revision\">0 AND \"State\" IN ('QUEUED','RUNNING','RETRY_WAIT','STAGED','PREPARED','UNKNOWN','CHECKED','UNCHANGED','ACCEPTED','REJECTED','RELEASED','DELIVERED','DEAD_LETTER','CANCELLED','CLOSED') AND \"Trigger\" IN ('MANUAL','SCHEDULE','FILE','REPLAY') AND (\"ErrorCode\" IS NULL OR \"ErrorCode\" IN ('ADDRESS_NOT_RESOLVED','ADDRESS_NOT_PUBLIC','CONNECTION_FAILED','TLS_FAILED','TIMEOUT','REDIRECT_REFUSED','ACCESS_REFUSED','REQUEST_REFUSED','SOURCE_UNAVAILABLE','ANSWER_TOO_LARGE','ANSWER_TYPE_INVALID','SECRET_UNAVAILABLE','NOT_CONFIGURED','ACTIVATOR_UNAVAILABLE','LEASE_LOST','RESULT_UNKNOWN','SOURCE_INVALID','SOURCE_EMPTY','SOURCE_TOO_LARGE','MAPPING_STOPPED','MAPPING_LIMIT_EXCEEDED','NO_USABLE_ROW','PROTECTED_STORAGE_UNAVAILABLE')) AND (\"State\" IN ('QUEUED','RUNNING','RETRY_WAIT','STAGED','PREPARED','UNKNOWN'))=(\"EndedAt\" IS NULL) AND \"Attempts\" BETWEEN 0 AND 4 AND \"TotalRows\">=\"MappedRows\" AND \"MappedRows\">=0 AND (\"State\"='ACCEPTED')=(\"ImportBatchId\" IS NOT NULL) AND (\"State\"='RUNNING')=(\"LeaseUntil\" IS NOT NULL) AND (\"State\" NOT IN ('STAGED','PREPARED') OR \"StagedJson\" IS NOT NULL) AND (\"State\" NOT IN ('ACCEPTED','REJECTED','CANCELLED','CLOSED','CHECKED','UNCHANGED') OR \"StagedJson\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewedAt\" IS NULL) AND (\"State\" NOT IN ('ACCEPTED','REJECTED','RELEASED','DELIVERED') OR \"ReviewedBy\" IS NOT NULL) AND (\"ReviewedBy\" IS NULL OR \"StartedBy\" IS NULL OR \"ReviewedBy\"<>\"StartedBy\")");
                    table.ForeignKey(
                        name: "FK_Runs_Activations_TenantId_ActivationId",
                        columns: x => new { x.TenantId, x.ActivationId },
                        principalSchema: "integration",
                        principalTable: "Activations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Runs_ImportBatches_TenantId_ImportBatchId",
                        columns: x => new { x.TenantId, x.ImportBatchId },
                        principalSchema: "integration",
                        principalTable: "ImportBatches",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Runs_Runs_TenantId_ReplayOfId",
                        columns: x => new { x.TenantId, x.ReplayOfId },
                        principalSchema: "integration",
                        principalTable: "Runs",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RunEvents",
                schema: "integration",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RunEvents", x => new { x.TenantId, x.RunId, x.Revision });
                    table.CheckConstraint("CK_IntegrationRunEvent_State", "\"Revision\">0 AND \"State\" IN ('QUEUED','RUNNING','RETRY_WAIT','STAGED','PREPARED','UNKNOWN','CHECKED','UNCHANGED','ACCEPTED','REJECTED','RELEASED','DELIVERED','DEAD_LETTER','CANCELLED','CLOSED')");
                    table.ForeignKey(
                        name: "FK_RunEvents_Runs_TenantId_RunId",
                        columns: x => new { x.TenantId, x.RunId },
                        principalSchema: "integration",
                        principalTable: "Runs",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Activations_TenantId_CompanyId",
                schema: "integration",
                table: "Activations",
                columns: new[] { "TenantId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_Activations_TenantId_ConnectorId_ConnectorRevision",
                schema: "integration",
                table: "Activations",
                columns: new[] { "TenantId", "ConnectorId", "ConnectorRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_Activations_TenantId_ConnectorId_VesselId_Category",
                schema: "integration",
                table: "Activations",
                columns: new[] { "TenantId", "ConnectorId", "VesselId", "Category" },
                unique: true,
                filter: "\"State\" <> 'ENDED'");

            migrationBuilder.CreateIndex(
                name: "IX_Activations_TenantId_MappingId_MappingRevision",
                schema: "integration",
                table: "Activations",
                columns: new[] { "TenantId", "MappingId", "MappingRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_Activations_TenantId_VesselId",
                schema: "integration",
                table: "Activations",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationRun_OneOpen",
                schema: "integration",
                table: "Runs",
                columns: new[] { "TenantId", "ActivationId" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Runs_TenantId_ActivationId_CreatedAt",
                schema: "integration",
                table: "Runs",
                columns: new[] { "TenantId", "ActivationId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Runs_TenantId_ImportBatchId",
                schema: "integration",
                table: "Runs",
                columns: new[] { "TenantId", "ImportBatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_Runs_TenantId_ReplayOfId",
                schema: "integration",
                table: "Runs",
                columns: new[] { "TenantId", "ReplayOfId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RunEvents",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "Runs",
                schema: "integration");

            migrationBuilder.DropTable(
                name: "Activations",
                schema: "integration");
        }
    }
}
