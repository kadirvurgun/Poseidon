using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    // PO UAT 05.12.2026 U-01: employee ideas, periodic risk reviews, unsafe act and condition categories and two company rule kinds.
    public partial class IdeasRiskReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SafetyEvent_State",
                schema: "hse",
                table: "SafetyEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.EnsureSchema(
                name: "ideas");

            migrationBuilder.CreateTable(
                name: "Ideas",
                schema: "ideas",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    BenefitJson = table.Column<string>(type: "text", nullable: false),
                    Anonymous = table.Column<bool>(type: "boolean", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ideas", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_IdeaRecord_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','ACCEPTED','REJECTED','DEFERRED','IMPLEMENTED','WITHDRAWN') AND length(\"Code\") BETWEEN 1 AND 32 AND (\"State\" IN ('DRAFT','WITHDRAWN') OR \"SubmittedAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_IdeaRecord_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Ideas_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RiskPeriodicReviews",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentRevision = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    IntervalDays = table.Column<int>(type: "integer", nullable: true),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: true),
                    NextDueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RiskPeriodicReviews", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_RiskPeriodicReview_Decision", "\"Decision\" IN ('CONFIRM','REVISE') AND length(\"Reason\")>=10 AND \"AssessmentRevision\">0 AND (\"Decision\"<>'CONFIRM' OR \"IntervalDays\">0 AND \"NextDueOn\" IS NOT NULL AND \"RuleId\" IS NOT NULL) AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))");
                    table.ForeignKey(
                        name: "FK_RiskPeriodicReview_Assessment",
                        columns: x => new { x.TenantId, x.VesselId, x.AssessmentId },
                        principalSchema: "hse",
                        principalTable: "RiskAssessments",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IdeaEvents",
                schema: "ideas",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdeaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    BenefitJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdeaEvents", x => new { x.TenantId, x.IdeaId, x.Revision });
                    table.CheckConstraint("CK_IdeaEvent_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','ACCEPTED','REJECTED','DEFERRED','IMPLEMENTED','WITHDRAWN') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','ACCEPT','REJECT','DEFER','BENEFIT','IMPLEMENT','WITHDRAW')");
                    table.ForeignKey(
                        name: "FK_IdeaEvent_Idea",
                        columns: x => new { x.TenantId, x.IdeaId },
                        principalSchema: "ideas",
                        principalTable: "Ideas",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IdeaEvaluations",
                schema: "ideas",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdeaId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ScoresJson = table.Column<string>(type: "text", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdeaEvaluations", x => new { x.TenantId, x.IdeaId, x.Revision });
                    table.CheckConstraint("CK_IdeaEvaluation_Independent", "\"Decision\" IN ('ACCEPT','REJECT','DEFER') AND length(\"Reason\")>=10 AND \"RuleRevision\">0 AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))");
                    table.ForeignKey(
                        name: "FK_IdeaEvaluation_Event",
                        columns: x => new { x.TenantId, x.IdeaId, x.Revision },
                        principalSchema: "ideas",
                        principalTable: "IdeaEvents",
                        principalColumns: new[] { "TenantId", "IdeaId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SafetyEvent_State",
                schema: "hse",
                table: "SafetyEvents",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','TRIAGED','INVESTIGATING','ACTION_TRACKING','CLOSED','WITHDRAWN') AND \"ReportingMode\" IN ('NAMED','CONFIDENTIAL') AND \"Origin\" IN ('ONLINE','OFFLINE') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"Category\" IS NULL OR \"Category\" IN ('NEAR_MISS','INCIDENT','ACCIDENT','AUDIT_FINDING','DEFECT','FATIGUE','ENVIRONMENTAL','CYBER','OBSERVATION','UNSAFE_ACT','UNSAFE_CONDITION')) AND (\"Severity\" IS NULL OR \"Severity\" IN ('UNASSESSED','LOW','MEDIUM','HIGH','CRITICAL')) AND (\"InvestigationRequired\" IS NULL OR \"InvestigationRequired\" IN ('YES','NO','UNKNOWN')) AND ((\"ReportingMode\"='NAMED') = (\"ReportedBy\" IS NOT NULL)) AND (\"State\"<>'CLOSED' OR \"ClosedBy\" IS NOT NULL AND length(\"ClosureReason\")>=10) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\"='DRAFT' AND \"Severity\" IS NULL AND \"SubmittedAt\" IS NULL)");

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_Ideas_TenantId_Code",
                schema: "ideas",
                table: "Ideas",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ideas_TenantId_CompanyId_State",
                schema: "ideas",
                table: "Ideas",
                columns: new[] { "TenantId", "CompanyId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_Ideas_TenantId_VesselId",
                schema: "ideas",
                table: "Ideas",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskPeriodicReviews_TenantId_AssessmentId_DecidedAt",
                schema: "hse",
                table: "RiskPeriodicReviews",
                columns: new[] { "TenantId", "AssessmentId", "DecidedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RiskPeriodicReviews_TenantId_VesselId_AssessmentId",
                schema: "hse",
                table: "RiskPeriodicReviews",
                columns: new[] { "TenantId", "VesselId", "AssessmentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdeaEvaluations",
                schema: "ideas");

            migrationBuilder.DropTable(
                name: "RiskPeriodicReviews",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "IdeaEvents",
                schema: "ideas");

            migrationBuilder.DropTable(
                name: "Ideas",
                schema: "ideas");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SafetyEvent_State",
                schema: "hse",
                table: "SafetyEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Rows of the new kinds and categories are records: going back keeps them; the list of the step before holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE hse.\"SafetyEvents\" ADD CONSTRAINT \"CK_SafetyEvent_State\" CHECK (" +
                "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','TRIAGED','INVESTIGATING','ACTION_TRACKING','CLOSED','WITHDRAWN') AND \"ReportingMode\" IN ('NAMED','CONFIDENTIAL') AND \"Origin\" IN ('ONLINE','OFFLINE') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"Category\" IS NULL OR \"Category\" IN ('NEAR_MISS','INCIDENT','ACCIDENT','AUDIT_FINDING','DEFECT','FATIGUE','ENVIRONMENTAL','CYBER','OBSERVATION')) AND (\"Severity\" IS NULL OR \"Severity\" IN ('UNASSESSED','LOW','MEDIUM','HIGH','CRITICAL')) AND (\"InvestigationRequired\" IS NULL OR \"InvestigationRequired\" IN ('YES','NO','UNKNOWN')) AND ((\"ReportingMode\"='NAMED') = (\"ReportedBy\" IS NOT NULL)) AND (\"State\"<>'CLOSED' OR \"ClosedBy\" IS NOT NULL AND length(\"ClosureReason\")>=10) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\"='DRAFT' AND \"Severity\" IS NULL AND \"SubmittedAt\" IS NULL)" +
                ") NOT VALID;");

            // Rows of the new kinds and categories are records: going back keeps them; the list of the step before holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }
    }
}
