using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PermitToWorkOffline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows");

            migrationBuilder.AddColumn<bool>(
                name: "CapturedOffline",
                schema: "hse",
                table: "WorkPermitIsolations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CapturedOffline",
                schema: "hse",
                table: "WorkPermitGasReadings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PermitToWorkEnrollments",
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
                    table.PrimaryKey("PK_PermitToWorkEnrollments", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PermitToWorkOfflineEnrollment_Scope", x => new { x.TenantId, x.Id, x.ActorId, x.VesselId });
                    table.CheckConstraint("CK_PermitToWorkOfflineEnrollment_State", "\"ExpiresAt\" > \"CreatedAt\" AND \"RetainUntil\" >= \"ExpiresAt\"");
                    table.ForeignKey(
                        name: "FK_PermitToWorkOffline_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PermitToWorkLifecycle",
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
                    table.PrimaryKey("PK_PermitToWorkLifecycle", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PermitToWorkOfflineLifecycle_Action", "\"Action\" IN ('Enrolled','Renewed','KeyEnrolled','Revoked','KeyLost','CleanupAllowed')");
                    table.ForeignKey(
                        name: "FK_PermitToWorkOfflineLifecycle_Enrollment",
                        columns: x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId },
                        principalSchema: "offline",
                        principalTable: "PermitToWorkEnrollments",
                        principalColumns: new[] { "TenantId", "Id", "ActorId", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PermitToWorkOutcomes",
                schema: "offline",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CommandId = table.Column<Guid>(type: "uuid", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermitId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_PermitToWorkOutcomes", x => new { x.TenantId, x.ActorId, x.CommandId });
                    table.UniqueConstraint("AK_PermitToWorkOfflineOutcome_ParentScope", x => new { x.TenantId, x.ActorId, x.CommandId, x.EnrollmentId });
                    table.CheckConstraint("CK_PermitToWorkOfflineOutcome_State", "\"ServerVersion\" > 0 AND \"Revision\" > 0 AND \"Result\" IN ('Committed','MaterialConflict','ServerRetained') AND \"Operation\" IN ('permit-to-work.draft.create.v1','permit-to-work.draft.edit.v1','permit-to-work.gas.capture.v1','permit-to-work.isolation.capture.v1') AND (\"Result\" <> 'ServerRetained' OR \"ParentCommandId\" IS NOT NULL) AND (\"BaseVersion\" > 0 OR \"Operation\" = 'permit-to-work.draft.create.v1') AND (\"Operation\" <> 'permit-to-work.draft.create.v1' OR \"Result\" = 'Committed' AND \"BaseVersion\" = 0 AND \"ParentCommandId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_PermitToWorkOfflineOutcome_Enrollment",
                        columns: x => new { x.TenantId, x.EnrollmentId, x.ActorId, x.VesselId },
                        principalSchema: "offline",
                        principalTable: "PermitToWorkEnrollments",
                        principalColumns: new[] { "TenantId", "Id", "ActorId", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PermitToWorkOfflineOutcome_Parent",
                        columns: x => new { x.TenantId, x.ActorId, x.ParentCommandId, x.EnrollmentId },
                        principalSchema: "offline",
                        principalTable: "PermitToWorkOutcomes",
                        principalColumns: new[] { "TenantId", "ActorId", "CommandId", "EnrollmentId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PermitToWorkOfflineOutcome_Permit",
                        columns: x => new { x.TenantId, x.VesselId, x.PermitId },
                        principalSchema: "hse",
                        principalTable: "WorkPermits",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows",
                sql: "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug','PermitToWork')");

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkEnrollments_TenantId_VesselId",
                schema: "offline",
                table: "PermitToWorkEnrollments",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOfflineEnrollment_Owner",
                schema: "offline",
                table: "PermitToWorkEnrollments",
                columns: new[] { "TenantId", "ActorId", "VesselId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOfflineLifecycle_Scope",
                schema: "offline",
                table: "PermitToWorkLifecycle",
                columns: new[] { "TenantId", "EnrollmentId", "ActorId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOfflineOutcome_Conflicts",
                schema: "offline",
                table: "PermitToWorkOutcomes",
                columns: new[] { "TenantId", "ActorId", "VesselId", "Result", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOfflineOutcome_ParentScope",
                schema: "offline",
                table: "PermitToWorkOutcomes",
                columns: new[] { "TenantId", "ActorId", "ParentCommandId", "EnrollmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOfflineOutcome_Scope",
                schema: "offline",
                table: "PermitToWorkOutcomes",
                columns: new[] { "TenantId", "EnrollmentId", "ActorId", "VesselId", "PermitId" });

            migrationBuilder.CreateIndex(
                name: "IX_PermitToWorkOutcomes_TenantId_VesselId_PermitId",
                schema: "offline",
                table: "PermitToWorkOutcomes",
                columns: new[] { "TenantId", "VesselId", "PermitId" });

            migrationBuilder.CreateIndex(
                name: "UX_PermitToWorkOfflineOutcome_Resolution",
                schema: "offline",
                table: "PermitToWorkOutcomes",
                columns: new[] { "TenantId", "ActorId", "ParentCommandId" },
                unique: true,
                filter: "\"ParentCommandId\" IS NOT NULL");

            // OFF-05: offline permit-to-work receipts and lifecycle are immutable lineage; enrollments are never deleted.
            migrationBuilder.Sql("""
                CREATE TRIGGER "PermitToWorkLifecycle_Immutable" BEFORE UPDATE OR DELETE ON offline."PermitToWorkLifecycle" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PermitToWorkLifecycle_NoTruncate" BEFORE TRUNCATE ON offline."PermitToWorkLifecycle" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PermitToWorkOutcomes_Immutable" BEFORE UPDATE OR DELETE ON offline."PermitToWorkOutcomes" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PermitToWorkOutcomes_NoTruncate" BEFORE TRUNCATE ON offline."PermitToWorkOutcomes" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PermitToWorkEnrollment_NoDelete" BEFORE DELETE OR TRUNCATE ON offline."PermitToWorkEnrollments" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Offline permit receipts, lifecycle and lease windows are immutable attributed lineage; going back would drop them or violate the restored module CHECK. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM offline."PermitToWorkOutcomes") OR EXISTS (SELECT 1 FROM offline."PermitToWorkLifecycle") OR EXISTS (SELECT 1 FROM offline."PermitToWorkEnrollments") OR EXISTS (SELECT 1 FROM offline."LeaseWindows" WHERE "Module" = 'PermitToWork')
                THEN RAISE EXCEPTION 'permit_to_work_offline_rollback_refused: offline permit lineage exists; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                """);

            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS "PermitToWorkLifecycle_Immutable" ON offline."PermitToWorkLifecycle";
                DROP TRIGGER IF EXISTS "PermitToWorkLifecycle_NoTruncate" ON offline."PermitToWorkLifecycle";
                DROP TRIGGER IF EXISTS "PermitToWorkOutcomes_Immutable" ON offline."PermitToWorkOutcomes";
                DROP TRIGGER IF EXISTS "PermitToWorkOutcomes_NoTruncate" ON offline."PermitToWorkOutcomes";
                DROP TRIGGER IF EXISTS "PermitToWorkEnrollment_NoDelete" ON offline."PermitToWorkEnrollments";
                """);

            migrationBuilder.DropTable(
                name: "PermitToWorkLifecycle",
                schema: "offline");

            migrationBuilder.DropTable(
                name: "PermitToWorkOutcomes",
                schema: "offline");

            migrationBuilder.DropTable(
                name: "PermitToWorkEnrollments",
                schema: "offline");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows");

            migrationBuilder.DropColumn(
                name: "CapturedOffline",
                schema: "hse",
                table: "WorkPermitIsolations");

            migrationBuilder.DropColumn(
                name: "CapturedOffline",
                schema: "hse",
                table: "WorkPermitGasReadings");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OfflineLeaseWindow_Module",
                schema: "offline",
                table: "LeaseWindows",
                sql: "\"Module\" IN ('Crew','Daily','WorkOrder','SafetyEvent','CertRenewal','Tug')");
        }
    }
}
