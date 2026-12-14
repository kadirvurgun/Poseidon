using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    // PTW (50.01 Rev3 N19-N39): permits, their events, isolation points and gas readings; the two PTW company rule kinds.
    public partial class PermitToWork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.CreateTable(
                name: "WorkPermits",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermitNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    SubmittedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RiskAssessmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    RiskRevision = table.Column<long>(type: "bigint", nullable: true),
                    EverActive = table.Column<bool>(type: "boolean", nullable: false),
                    HandbackJson = table.Column<string>(type: "text", nullable: true),
                    HandbackBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkPermits", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_WorkPermits_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_WorkPermit_State", "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED','CANCELLED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\" IN ('DRAFT','CANCELLED') OR \"SubmittedBy\" IS NOT NULL) AND (\"State\" NOT IN ('ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED') OR \"ApprovedBy\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL AND \"ApprovedBy\"<>\"SubmittedBy\") AND (\"State\" NOT IN ('HANDBACK_PENDING','CLOSED') OR \"HandbackJson\" IS NOT NULL AND \"HandbackBy\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedBy\" IS NULL AND \"SubmittedBy\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_WorkPermits_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkPermitEvents",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkPermitEvents", x => new { x.TenantId, x.PermitId, x.Revision });
                    table.CheckConstraint("CK_WorkPermitEvent_Values", "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED','CANCELLED') AND \"Action\" IN ('CREATE','EDIT','SUBMIT','RETURN','REJECT','APPROVE','ACTIVATE','SUSPEND','RESUME','HANDBACK','CLOSE','CANCEL','ISOLATION_ADD','ISOLATION_APPLY','ISOLATION_VERIFY','ISOLATION_REMOVE','GAS_RECORD') AND (\"Action\" NOT IN ('RETURN','REJECT','APPROVE','SUSPEND','RESUME','CLOSE','CANCEL') OR \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WorkPermitEvent_Head",
                        columns: x => new { x.TenantId, x.VesselId, x.PermitId },
                        principalSchema: "hse",
                        principalTable: "WorkPermits",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkPermitGasReadings",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermitId = table.Column<Guid>(type: "uuid", nullable: false),
                    MeasuredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    O2 = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    Lel = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    H2s = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    Co = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: true),
                    Device = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CalibrationDueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: true),
                    Result = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkPermitGasReadings", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkPermitGasReading_Values", "\"Result\" IN ('WITHIN','OUTSIDE','INCOMPLETE','NO_LIMITS','CALIBRATION_EXPIRED','CALIBRATION_UNKNOWN') AND (\"O2\" IS NOT NULL OR \"Lel\" IS NOT NULL OR \"H2s\" IS NOT NULL OR \"Co\" IS NOT NULL) AND (\"O2\" IS NULL OR \"O2\" BETWEEN 0 AND 100) AND (\"Lel\" IS NULL OR \"Lel\" BETWEEN 0 AND 100) AND (\"H2s\" IS NULL OR \"H2s\">=0) AND (\"Co\" IS NULL OR \"Co\">=0) AND ((\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_WorkPermitGasReading_Head",
                        columns: x => new { x.TenantId, x.VesselId, x.PermitId },
                        principalSchema: "hse",
                        principalTable: "WorkPermits",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkPermitIsolations",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PermitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Method = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AddedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    AppliedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    AppliedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RemovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RemovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkPermitIsolations", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WorkPermitIsolation_State", "\"State\" IN ('PLANNED','APPLIED','VERIFIED','REMOVED') AND (\"State\"='PLANNED' OR \"AppliedBy\" IS NOT NULL AND \"AppliedAt\" IS NOT NULL) AND (\"VerifiedBy\" IS NULL OR \"VerifiedBy\"<>\"AppliedBy\") AND (\"State\"<>'VERIFIED' OR \"VerifiedBy\" IS NOT NULL) AND (\"State\"<>'REMOVED' OR \"RemovedBy\" IS NOT NULL AND \"RemovedAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WorkPermitIsolation_Head",
                        columns: x => new { x.TenantId, x.VesselId, x.PermitId },
                        principalSchema: "hse",
                        principalTable: "WorkPermits",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermitEvents_TenantId_VesselId_PermitId",
                schema: "hse",
                table: "WorkPermitEvents",
                columns: new[] { "TenantId", "VesselId", "PermitId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermitGasReadings_TenantId_PermitId_MeasuredAt",
                schema: "hse",
                table: "WorkPermitGasReadings",
                columns: new[] { "TenantId", "PermitId", "MeasuredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermitGasReadings_TenantId_VesselId_PermitId",
                schema: "hse",
                table: "WorkPermitGasReadings",
                columns: new[] { "TenantId", "VesselId", "PermitId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermitIsolations_TenantId_PermitId",
                schema: "hse",
                table: "WorkPermitIsolations",
                columns: new[] { "TenantId", "PermitId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermitIsolations_TenantId_VesselId_PermitId",
                schema: "hse",
                table: "WorkPermitIsolations",
                columns: new[] { "TenantId", "VesselId", "PermitId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermits_TenantId_PermitNo",
                schema: "hse",
                table: "WorkPermits",
                columns: new[] { "TenantId", "PermitNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermits_TenantId_VesselId_RiskAssessmentId",
                schema: "hse",
                table: "WorkPermits",
                columns: new[] { "TenantId", "VesselId", "RiskAssessmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WorkPermits_TenantId_VesselId_State_SavedAt",
                schema: "hse",
                table: "WorkPermits",
                columns: new[] { "TenantId", "VesselId", "State", "SavedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WorkPermitEvents",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "WorkPermitGasReadings",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "WorkPermitIsolations",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "WorkPermits",
                schema: "hse");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Company rules of the PTW kinds are records of the company: going back keeps their rows; the earlier list holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" + "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" + ") NOT VALID;");
        }
    }
}
