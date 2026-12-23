using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WorkOrderCompletionRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkOrderOfflineOutcome_State",
                schema: "offline",
                table: "WorkOrderOutcomes");

            migrationBuilder.AddColumn<string>(
                name: "Operation",
                schema: "offline",
                table: "WorkOrderOutcomes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "work-order.execution-evidence.v1");

            migrationBuilder.CreateTable(
                name: "WorkOrderCompletionRequests",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommandId = table.Column<Guid>(type: "uuid", nullable: false),
                    PredecessorCommandId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ExecutionRevision = table.Column<long>(type: "bigint", nullable: false),
                    ExecutionState = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    EvidenceHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Evaluation = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    CapturedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkOrderCompletionRequests", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkOrderCompletionRequest_State", "\"State\" = 'PENDING_REVIEW' AND \"Provenance\" = 'OfflineCapturedUnverified' AND \"ExecutionRevision\" > 0 AND \"ExecutionState\" = 'IN_PROGRESS' AND \"Evaluation\" IN ('NO_EVIDENCE_RECORDED','REQUIRED_EVIDENCE_MISSING','REQUIRED_EVIDENCE_POLICY_UNCONFIGURED','EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW')");
                    table.ForeignKey(
                        name: "FK_WorkOrderCompletionRequest_Enrollment",
                        columns: x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId, x.WorkOrderId },
                        principalSchema: "offline",
                        principalTable: "WorkOrderEnrollments",
                        principalColumns: new[] { "TenantId", "Id", "ActorId", "VesselId", "WorkOrderId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrderCompletionRequest_Execution",
                        columns: x => new { x.TenantId, x.VesselId, x.WorkOrderId },
                        principalSchema: "technical",
                        principalTable: "WorkOrderExecutions",
                        principalColumns: new[] { "TenantId", "VesselId", "WorkOrderId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkOrderCompletionRequest_Outcome",
                        columns: x => new { x.TenantId, x.ActorId, x.CommandId },
                        principalSchema: "offline",
                        principalTable: "WorkOrderOutcomes",
                        principalColumns: new[] { "TenantId", "ActorId", "CommandId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkOrderOfflineOutcome_State",
                schema: "offline",
                table: "WorkOrderOutcomes",
                sql: "\"BaseVersion\" > 0 AND \"ServerVersion\" > 0 AND \"Revision\" > 0 AND \"Result\" IN ('Committed','MaterialConflict','ServerRetained','CompletionRequested') AND (\"Result\" <> 'ServerRetained' OR \"ParentCommandId\" IS NOT NULL) AND \"Operation\" IN ('work-order.execution-evidence.v1','work-order.completion-request.v1') AND (\"Result\" <> 'Committed' OR \"Operation\" = 'work-order.execution-evidence.v1') AND (\"Result\" <> 'CompletionRequested' OR \"Operation\" = 'work-order.completion-request.v1')");

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderCompletionRequest_Enrollment",
                schema: "offline",
                table: "WorkOrderCompletionRequests",
                columns: new[] { "TenantId", "EnrollmentId", "ActorId", "VesselId", "WorkOrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkOrderCompletionRequest_WorkOrder",
                schema: "offline",
                table: "WorkOrderCompletionRequests",
                columns: new[] { "TenantId", "VesselId", "WorkOrderId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_WorkOrderCompletionRequest_Command",
                schema: "offline",
                table: "WorkOrderCompletionRequests",
                columns: new[] { "TenantId", "ActorId", "CommandId" },
                unique: true);

            // OFF-07: completion requests are immutable attributed lineage (pending review; never a completion state).
            migrationBuilder.Sql("""
                CREATE TRIGGER "WorkOrderCompletionRequests_Immutable" BEFORE UPDATE OR DELETE ON offline."WorkOrderCompletionRequests" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "WorkOrderCompletionRequests_NoTruncate" BEFORE TRUNCATE ON offline."WorkOrderCompletionRequests" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        // OFF-07 QA #5: completion requests and completion-request outcomes are immutable attributed lineage (pending review).
        // Going back would drop them or violate the restored outcome CHECK, so the rollback stops before anything changes while
        // any such lineage exists (same guard pattern as tug_job_closure_rollback_refused). An empty database can go back.
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM offline."WorkOrderCompletionRequests")
                    OR EXISTS (SELECT 1 FROM offline."WorkOrderOutcomes" WHERE "Operation" <> 'work-order.execution-evidence.v1' OR "Result" = 'CompletionRequested')
                THEN RAISE EXCEPTION 'work_order_completion_request_rollback_refused: completion request lineage exists; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                """);
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "WorkOrderCompletionRequests_Immutable" ON offline."WorkOrderCompletionRequests";
                DROP TRIGGER IF EXISTS "WorkOrderCompletionRequests_NoTruncate" ON offline."WorkOrderCompletionRequests";
                """);

            migrationBuilder.DropTable(
                name: "WorkOrderCompletionRequests",
                schema: "offline");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WorkOrderOfflineOutcome_State",
                schema: "offline",
                table: "WorkOrderOutcomes");

            migrationBuilder.DropColumn(
                name: "Operation",
                schema: "offline",
                table: "WorkOrderOutcomes");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WorkOrderOfflineOutcome_State",
                schema: "offline",
                table: "WorkOrderOutcomes",
                sql: "\"BaseVersion\" > 0 AND \"ServerVersion\" > 0 AND \"Revision\" > 0 AND \"Result\" IN ('Committed','MaterialConflict','ServerRetained') AND (\"Result\" <> 'ServerRetained' OR \"ParentCommandId\" IS NOT NULL)");
        }
    }
}
