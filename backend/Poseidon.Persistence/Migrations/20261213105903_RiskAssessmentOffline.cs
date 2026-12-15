using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RiskAssessmentOffline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows");

            migrationBuilder.CreateTable(
                name: "RiskAssessmentEnrollments",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    KeyId = table.Column<Guid>(type: "uuid", nullable: false),
                    Challenge = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PublicKey = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    PolicyVersion = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    PolicyDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorityDigest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SourceVersion = table.Column<string>(type: "character varying(192)", maxLength: 192, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RetainUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskAssessmentEnrollments", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_RiskAssessmentOfflineEnrollment_Scope", x => new { x.TenantId, x.Id, x.ActorId, x.VesselId });
                    table.CheckConstraint("CK_RiskAssessmentOfflineEnrollment_State", "\"ExpiresAt\" > \"CreatedAt\" AND \"RetainUntil\" >= \"ExpiresAt\"");
                    table.ForeignKey(
                        name: "FK_RiskAssessmentOffline_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RiskAssessmentLifecycle",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskAssessmentLifecycle", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RiskAssessmentOfflineLifecycle_Action", "\"Action\" IN ('Enrolled','Renewed','KeyEnrolled','Revoked','KeyLost','CleanupAllowed')");
                    table.ForeignKey(
                        name: "FK_RiskAssessmentOfflineLifecycle_Enrollment",
                        columns: x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId },
                        principalSchema: "offline",
                        principalTable: "RiskAssessmentEnrollments",
                        principalColumns: new[] { "TenantId", "Id", "ActorId", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RiskAssessmentOutcomes",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommandId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Operation = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    ParentCommandId = table.Column<Guid>(type: "uuid", nullable: true),
                    Digest = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Result = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    BaseVersion = table.Column<long>(type: "bigint", nullable: false),
                    ServerVersion = table.Column<long>(type: "bigint", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    OutcomeJson = table.Column<string>(type: "text", nullable: false),
                    ProtectedContext = table.Column<string>(type: "text", nullable: false),
                    CapturedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskAssessmentOutcomes", x => new { x.TenantId, x.ActorId, x.CommandId });
                    table.UniqueConstraint("AK_RiskAssessmentOfflineOutcome_ParentScope", x => new { x.TenantId, x.ActorId, x.CommandId, x.EnrollmentId });
                    table.CheckConstraint("CK_RiskAssessmentOfflineOutcome_State", "\"ServerVersion\" > 0 AND \"Revision\" > 0 AND \"Result\" IN ('Committed','MaterialConflict','ServerRetained') AND \"Operation\" IN ('risk-assessment.draft.create.v1','risk-assessment.draft.edit.v1') AND (\"Result\" <> 'ServerRetained' OR \"ParentCommandId\" IS NOT NULL) AND (\"BaseVersion\" > 0 OR \"Operation\" = 'risk-assessment.draft.create.v1') AND (\"Operation\" <> 'risk-assessment.draft.create.v1' OR \"Result\" = 'Committed' AND \"BaseVersion\" = 0 AND \"ParentCommandId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_RiskAssessmentOfflineOutcome_Assessment",
                        columns: x => new { x.TenantId, x.VesselId, x.AssessmentId },
                        principalSchema: "hse",
                        principalTable: "RiskAssessments",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RiskAssessmentOfflineOutcome_Enrollment",
                        columns: x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId },
                        principalSchema: "offline",
                        principalTable: "RiskAssessmentEnrollments",
                        principalColumns: new[] { "TenantId", "Id", "ActorId", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RiskAssessmentOfflineOutcome_Parent",
                        columns: x => new { x.TenantId, x.ActorId, x.ParentCommandId, x.EnrollmentId },
                        principalSchema: "offline",
                        principalTable: "RiskAssessmentOutcomes",
                        principalColumns: new[] { "TenantId", "ActorId", "CommandId", "EnrollmentId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows",
                sql: "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug','PermitToWork','RiskAssessment')");

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentEnrollments_TenantId_VesselId",
                schema: "offline",
                table: "RiskAssessmentEnrollments",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOfflineEnrollment_Owner",
                schema: "offline",
                table: "RiskAssessmentEnrollments",
                columns: new[] { "TenantId", "ActorId", "VesselId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOfflineLifecycle_Scope",
                schema: "offline",
                table: "RiskAssessmentLifecycle",
                columns: new[] { "TenantId", "EnrollmentId", "ActorId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOfflineOutcome_Conflicts",
                schema: "offline",
                table: "RiskAssessmentOutcomes",
                columns: new[] { "TenantId", "ActorId", "VesselId", "Result", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOfflineOutcome_ParentScope",
                schema: "offline",
                table: "RiskAssessmentOutcomes",
                columns: new[] { "TenantId", "ActorId", "ParentCommandId", "EnrollmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOfflineOutcome_Scope",
                schema: "offline",
                table: "RiskAssessmentOutcomes",
                columns: new[] { "TenantId", "EnrollmentId", "ActorId", "VesselId", "AssessmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskAssessmentOutcomes_TenantId_VesselId_AssessmentId",
                schema: "offline",
                table: "RiskAssessmentOutcomes",
                columns: new[] { "TenantId", "VesselId", "AssessmentId" });

            migrationBuilder.CreateIndex(
                name: "UX_RiskAssessmentOfflineOutcome_Resolution",
                schema: "offline",
                table: "RiskAssessmentOutcomes",
                columns: new[] { "TenantId", "ActorId", "ParentCommandId" },
                unique: true,
                filter: "\"ParentCommandId\" IS NOT NULL");

            // OFF-06: offline risk assessment receipts and lifecycle are immutable lineage; enrollments are never deleted.
            migrationBuilder.Sql("""
                CREATE TRIGGER "RiskAssessmentLifecycle_Immutable" BEFORE UPDATE OR DELETE ON offline."RiskAssessmentLifecycle" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RiskAssessmentLifecycle_NoTruncate" BEFORE TRUNCATE ON offline."RiskAssessmentLifecycle" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RiskAssessmentOutcomes_Immutable" BEFORE UPDATE OR DELETE ON offline."RiskAssessmentOutcomes" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RiskAssessmentOutcomes_NoTruncate" BEFORE TRUNCATE ON offline."RiskAssessmentOutcomes" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RiskAssessmentEnrollment_NoDelete" BEFORE DELETE OR TRUNCATE ON offline."RiskAssessmentEnrollments" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Offline risk assessment receipts, lifecycle and lease windows are immutable attributed lineage; going back would drop them or violate the restored module CHECK. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM offline."RiskAssessmentOutcomes") OR EXISTS (SELECT 1 FROM offline."RiskAssessmentLifecycle") OR EXISTS (SELECT 1 FROM offline."RiskAssessmentEnrollments") OR EXISTS (SELECT 1 FROM offline."LeaseWindows" WHERE "Module" = 'RiskAssessment')
                THEN RAISE EXCEPTION 'risk_assessment_offline_rollback_refused: offline risk assessment lineage exists; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                """);

            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "RiskAssessmentLifecycle_Immutable" ON offline."RiskAssessmentLifecycle";
                DROP TRIGGER IF EXISTS "RiskAssessmentLifecycle_NoTruncate" ON offline."RiskAssessmentLifecycle";
                DROP TRIGGER IF EXISTS "RiskAssessmentOutcomes_Immutable" ON offline."RiskAssessmentOutcomes";
                DROP TRIGGER IF EXISTS "RiskAssessmentOutcomes_NoTruncate" ON offline."RiskAssessmentOutcomes";
                DROP TRIGGER IF EXISTS "RiskAssessmentEnrollment_NoDelete" ON offline."RiskAssessmentEnrollments";
                """);

            migrationBuilder.DropTable(
                name: "RiskAssessmentLifecycle",
                schema: "offline");

            migrationBuilder.DropTable(
                name: "RiskAssessmentOutcomes",
                schema: "offline");

            migrationBuilder.DropTable(
                name: "RiskAssessmentEnrollments",
                schema: "offline");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows",
                sql: "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug','PermitToWork')");
        }
    }
}
