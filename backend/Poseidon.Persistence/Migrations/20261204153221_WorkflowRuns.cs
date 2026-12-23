using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkflowRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Publications",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionRevision = table.Column<long>(type: "bigint", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    EndedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Publications", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowPublication_State", "\"DefinitionRevision\">0 AND \"VersionNo\">0 AND length(\"Reason\")>=10 AND (\"EndedAt\" IS NULL)=(\"EndedBy\" IS NULL) AND \"SubjectType\" IN ('RISK_ASSESSMENT','RISK_TEMPLATE','MANAGEMENT_OF_CHANGE','TOWAGE_PLAN','TUG_DAILY_LOG','DECK_LOG','ENGINE_LOG','MAINTENANCE_POSTPONEMENT','SERVICE_REPORT','DEFECT_CLOSURE','CERTIFICATE_RENEWAL','CYBER_CONTROL','LEAVE_REQUEST','LEAVE_CANCELLATION','EMPLOYMENT_CONTRACT','EMPLOYMENT_TRANSFER','EMPLOYMENT_EXIT','SHIFT_ROSTER','PARAMETER_CHANGE','CONNECTOR_DEFINITION','MAPPING_DEFINITION')");
                    table.ForeignKey(
                        name: "FK_Publications_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkflowPublication_Definition",
                        columns: x => new { x.TenantId, x.DefinitionId, x.DefinitionRevision },
                        principalSchema: "workflow",
                        principalTable: "DefinitionRevisions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Settings",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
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
                    table.PrimaryKey("PK_Settings", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowSetting_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','RETIRED') AND (\"Kind\"='CALENDAR' AND \"SubjectType\"='' OR \"Kind\"='APPROVERS' AND \"SubjectType\" IN ('RISK_ASSESSMENT','RISK_TEMPLATE','MANAGEMENT_OF_CHANGE','TOWAGE_PLAN','TUG_DAILY_LOG','DECK_LOG','ENGINE_LOG','MAINTENANCE_POSTPONEMENT','SERVICE_REPORT','DEFECT_CLOSURE','CERTIFICATE_RENEWAL','CYBER_CONTROL','LEAVE_REQUEST','LEAVE_CANCELLATION','EMPLOYMENT_CONTRACT','EMPLOYMENT_TRANSFER','EMPLOYMENT_EXIT','SHIFT_ROSTER','PARAMETER_CHANGE','CONNECTOR_DEFINITION','MAPPING_DEFINITION')) AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedRevision\" IS NULL)=(\"ApprovedVersionNo\" IS NULL) AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL) AND (\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"ApprovedVersionNo\"=\"VersionNo\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_Settings_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettingRevisions",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettingId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_SettingRevisions", x => new { x.TenantId, x.SettingId, x.Revision });
                    table.CheckConstraint("CK_WorkflowSettingRevision_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','RETIRED') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','APPROVE','RETURN','REJECT','REVISE','RETIRE','SYNTHETIC_INCOMPLETE_DRAFT')");
                    table.ForeignKey(
                        name: "FK_WorkflowSettingRevision_Head",
                        columns: x => new { x.TenantId, x.SettingId },
                        principalSchema: "workflow",
                        principalTable: "Settings",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Instances",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublicationId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionRevision = table.Column<long>(type: "bigint", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    CalendarId = table.Column<Guid>(type: "uuid", nullable: false),
                    CalendarRevision = table.Column<long>(type: "bigint", nullable: false),
                    ApproversId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApproversRevision = table.Column<long>(type: "bigint", nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Cycle = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FactsJson = table.Column<string>(type: "text", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    TraceJson = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    BlockCode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    StartedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Instances", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowInstance_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('RUNNING','BLOCKED','APPROVED','REJECTED','RETURNED','CANCELLED') AND (\"State\"='BLOCKED')=(\"BlockCode\" IS NOT NULL) AND (\"BlockCode\" IS NULL OR \"BlockCode\" IN ('SOURCE_CHANGED','DECIDED_EARLY','APPROVER_UNAVAILABLE','DUE_UNRESOLVED','CONDITION_UNRESOLVED','SEPARATION_OF_DUTIES')) AND (\"State\" IN ('RUNNING','BLOCKED'))=(\"EndedAt\" IS NULL) AND \"SubjectType\" IN ('RISK_ASSESSMENT','RISK_TEMPLATE','MANAGEMENT_OF_CHANGE','TOWAGE_PLAN','TUG_DAILY_LOG','DECK_LOG','ENGINE_LOG','MAINTENANCE_POSTPONEMENT','SERVICE_REPORT','DEFECT_CLOSURE','CERTIFICATE_RENEWAL','CYBER_CONTROL','LEAVE_REQUEST','LEAVE_CANCELLATION','EMPLOYMENT_CONTRACT','EMPLOYMENT_TRANSFER','EMPLOYMENT_EXIT','SHIFT_ROSTER','PARAMETER_CHANGE','CONNECTOR_DEFINITION','MAPPING_DEFINITION')");
                    table.ForeignKey(
                        name: "FK_Instances_Publications_TenantId_PublicationId",
                        columns: x => new { x.TenantId, x.PublicationId },
                        principalSchema: "workflow",
                        principalTable: "Publications",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Instances_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkflowInstance_Approvers",
                        columns: x => new { x.TenantId, x.ApproversId, x.ApproversRevision },
                        principalSchema: "workflow",
                        principalTable: "SettingRevisions",
                        principalColumns: new[] { "TenantId", "SettingId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkflowInstance_Calendar",
                        columns: x => new { x.TenantId, x.CalendarId, x.CalendarRevision },
                        principalSchema: "workflow",
                        principalTable: "SettingRevisions",
                        principalColumns: new[] { "TenantId", "SettingId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkflowInstance_Definition",
                        columns: x => new { x.TenantId, x.DefinitionId, x.DefinitionRevision },
                        principalSchema: "workflow",
                        principalTable: "DefinitionRevisions",
                        principalColumns: new[] { "TenantId", "DefinitionId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettingDecisions",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SettingId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_SettingDecisions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowSettingDecision_Independent", "\"Decision\" IN ('APPROVE','RETURN','REJECT') AND length(\"Reason\")>=10 AND \"ActorId\"<>\"SubmittedBy\" AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))");
                    table.ForeignKey(
                        name: "FK_WorkflowSettingDecision_Submission",
                        columns: x => new { x.TenantId, x.SettingId, x.Revision },
                        principalSchema: "workflow",
                        principalTable: "SettingRevisions",
                        principalColumns: new[] { "TenantId", "SettingId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InstanceEvents",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Ordinal = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    NodeId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                    At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InstanceEvents", x => new { x.TenantId, x.InstanceId, x.Revision, x.Ordinal });
                    table.CheckConstraint("CK_WorkflowInstanceEvent_Kind", "\"Revision\">0 AND \"Ordinal\">=0 AND \"Kind\" IN ('STARTED','TASK_ASSIGNED','VOTED','MODULE_DECISION','TASK_REASSIGNED','BLOCKED','UNBLOCKED','FINISHED','CANCELLED')");
                    table.ForeignKey(
                        name: "FK_InstanceEvents_Instances_TenantId_InstanceId",
                        columns: x => new { x.TenantId, x.InstanceId },
                        principalSchema: "workflow",
                        principalTable: "Instances",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Tasks",
                schema: "workflow",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    NodeId = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Step = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AssigneeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReplacesId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    OpenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RemindAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EscalateAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EscalationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tasks", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkflowTask_State", "\"State\" IN ('OPEN','DONE','REASSIGNED','CLOSED') AND (\"State\"='DONE')=(\"Outcome\" IS NOT NULL) AND (\"Outcome\" IS NULL)=(\"DecidedBy\" IS NULL) AND (\"Outcome\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('APPROVE','REJECT','RETURN')) AND (\"Step\" IS NOT NULL OR \"DecidedBy\" IS NULL OR \"DecidedBy\"=\"AssigneeId\") AND (\"EscalateAt\" IS NULL)=(\"EscalationId\" IS NULL) AND \"DueAt\">\"OpenedAt\"");
                    table.ForeignKey(
                        name: "FK_Tasks_Instances_TenantId_InstanceId",
                        columns: x => new { x.TenantId, x.InstanceId },
                        principalSchema: "workflow",
                        principalTable: "Instances",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_ApproversId_ApproversRevision",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "ApproversId", "ApproversRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_CalendarId_CalendarRevision",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "CalendarId", "CalendarRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_DefinitionId_DefinitionRevision",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "DefinitionId", "DefinitionRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_PublicationId",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "PublicationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_State_SavedAt",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "State", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_SubjectType_SubjectId",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "SubjectType", "SubjectId" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Instances_TenantId_VesselId",
                schema: "workflow",
                table: "Instances",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_Publications_TenantId_CompanyId_SubjectType",
                schema: "workflow",
                table: "Publications",
                columns: new[] { "TenantId", "CompanyId", "SubjectType" },
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Publications_TenantId_DefinitionId_DefinitionRevision",
                schema: "workflow",
                table: "Publications",
                columns: new[] { "TenantId", "DefinitionId", "DefinitionRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_SettingDecisions_TenantId_SettingId_Revision",
                schema: "workflow",
                table: "SettingDecisions",
                columns: new[] { "TenantId", "SettingId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Settings_TenantId_CompanyId_Kind_SubjectType",
                schema: "workflow",
                table: "Settings",
                columns: new[] { "TenantId", "CompanyId", "Kind", "SubjectType" },
                unique: true,
                filter: "\"State\" <> 'RETIRED'");

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_TenantId_AssigneeId_State",
                schema: "workflow",
                table: "Tasks",
                columns: new[] { "TenantId", "AssigneeId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_TenantId_InstanceId_NodeId_AssigneeId",
                schema: "workflow",
                table: "Tasks",
                columns: new[] { "TenantId", "InstanceId", "NodeId", "AssigneeId" },
                unique: true,
                filter: "\"State\" = 'OPEN'");

            migrationBuilder.CreateIndex(
                name: "IX_WorkflowTask_OneVote",
                schema: "workflow",
                table: "Tasks",
                columns: new[] { "TenantId", "InstanceId", "DecidedBy" },
                unique: true,
                filter: "\"State\" = 'DONE' AND \"Step\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InstanceEvents",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "SettingDecisions",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "Tasks",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "Instances",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "Publications",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "SettingRevisions",
                schema: "workflow");

            migrationBuilder.DropTable(
                name: "Settings",
                schema: "workflow");
        }
    }
}
