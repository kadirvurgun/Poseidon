using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompanyRulesAndSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Voyage_Values",
                schema: "ship",
                table: "Voyages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VoyageRevision_Values",
                schema: "ship",
                table: "VoyageRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MocRevision_State",
                schema: "hse",
                table: "MocRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MocRecord_State",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagementReview_State",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagementReviewEvent_State",
                schema: "governance",
                table: "ManagementReviewEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArrivalDecision_Values",
                schema: "ship",
                table: "ArrivalDecisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArrivalAssessment_Values",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.AddColumn<long>(
                name: "ClosedRevision",
                schema: "ship",
                table: "Voyages",
                type: "bigint",
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "State",
                schema: "hse",
                table: "MocRevisions",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AlterColumn<string>(
                name: "State",
                schema: "hse",
                table: "MocRecords",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16);

            migrationBuilder.AddColumn<Guid>(
                name: "ImpactId",
                schema: "hse",
                table: "MocRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RollbackFrom",
                schema: "hse",
                table: "MocRecords",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RollbackImpactId",
                schema: "hse",
                table: "MocRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CycleNo",
                schema: "governance",
                table: "ManagementReviews",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "IndependenceRuleId",
                schema: "governance",
                table: "ManagementReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "MandateRuleId",
                schema: "governance",
                table: "ManagementReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReviewRuleId",
                schema: "governance",
                table: "ManagementReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConditionsJson",
                schema: "ship",
                table: "ArrivalDecisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnswersJson",
                schema: "ship",
                table: "ArrivalAssessments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleId",
                schema: "ship",
                table: "ArrivalAssessments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RuleRevision",
                schema: "ship",
                table: "ArrivalAssessments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ValidUntil",
                schema: "ship",
                table: "ArrivalAssessments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CompanyRules",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EndedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompanyRules", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CompanyRule_State", "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_CompanyRules_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagementReviewSteps",
                schema: "governance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CycleNo = table.Column<int>(type: "integer", nullable: false),
                    Target = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ItemKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ItemRevision = table.Column<long>(type: "bigint", nullable: false),
                    CommitmentKey = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Evidence = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagementReviewSteps", x => new { x.TenantId, x.ReviewId, x.Revision });
                    table.CheckConstraint("CK_ManagementReviewStep_Kind", "\"CycleNo\">0 AND \"Target\" IN ('PLAN','MINUTES','DECISION','COMMITMENT','REVIEW') AND \"Action\" IN ('SUBMIT','REVIEW','ACCEPT','DECLINE','COMPLETE','VERIFY','EVALUATE','CLOSE','REOPEN','CANCEL') AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('APPROVED','RETURNED','REJECTED','DEFERRED','INCONCLUSIVE','VALID','INVALID','EFFECTIVE','NOT_EFFECTIVE','CAPACITY','WRONG_OWNER','SCOPE_CONFLICT','NEW_EVIDENCE','SOURCE_INVALIDATED','DECISION_REWORK','CORRECTION_REQUIRED','SOURCE_CHANGED','INEFFECTIVE')) AND (\"Target\" IN ('DECISION','COMMITMENT'))=(\"ItemKey\"<>'') AND (\"Target\"='COMMITMENT')=(\"CommitmentKey\"<>'') AND (\"Target\"='REVIEW')=(\"ItemRevision\"=0) AND \"ItemRevision\">=0 AND (\"Action\"='COMPLETE')=(\"Evidence\" IS NOT NULL) AND (\"Action\" IN ('REVIEW','VERIFY','EVALUATE','DECLINE','REOPEN'))=(\"Outcome\" IS NOT NULL) AND (\"Target\" IN ('PLAN','MINUTES','DECISION'))=(\"ContentHash\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ManagementReviewStep_Event",
                        columns: x => new { x.TenantId, x.ReviewId, x.Revision },
                        principalSchema: "governance",
                        principalTable: "ManagementReviewEvents",
                        principalColumns: new[] { "TenantId", "ReviewId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MocSteps",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    MocId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DetailJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MocSteps", x => new { x.TenantId, x.MocId, x.Revision });
                    table.CheckConstraint("CK_MocStep_Action", "\"Action\" IN ('APPLY','FACT','SUBMIT_VERIFICATION','ROLLBACK_REQUEST','ROLLBACK_RECORD','ROLLBACK_WITHDRAW','VERIFY_PASS','VERIFY_FAIL','VERIFY_INCONCLUSIVE','ROLLBACK_PASS','ROLLBACK_FAIL','ROLLBACK_INCONCLUSIVE','CLOSE','ROLLBACK_APPROVE','ROLLBACK_REJECT')");
                    table.ForeignKey(
                        name: "FK_MocStep_Revision",
                        columns: x => new { x.TenantId, x.MocId, x.Revision },
                        principalSchema: "hse",
                        principalTable: "MocRevisions",
                        principalColumns: new[] { "TenantId", "MocId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MocStep_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MocImpactAssessments",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    MocId = table.Column<Guid>(type: "uuid", nullable: false),
                    Purpose = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: false),
                    AnswersJson = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MocImpactAssessments", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_MocImpactAssessment_State", "\"Purpose\" IN ('CHANGE','ROLLBACK') AND \"State\" IN ('COMPLETE','INCOMPLETE') AND \"RuleRevision\">0");
                    table.ForeignKey(
                        name: "FK_MocImpactAssessment_Rule",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MocImpactAssessment_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VoyageClosures",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: false),
                    AnswersJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoyageClosures", x => new { x.TenantId, x.VoyageId, x.Revision });
                    table.CheckConstraint("CK_VoyageClosure_Values", "\"RuleRevision\">0");
                    table.ForeignKey(
                        name: "FK_VoyageClosures_CompanyRules_TenantId_RuleId",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VoyageClosures_VoyageRevisions_TenantId_VoyageId_Revision",
                        columns: x => new { x.TenantId, x.VoyageId, x.Revision },
                        principalSchema: "ship",
                        principalTable: "VoyageRevisions",
                        principalColumns: new[] { "TenantId", "VoyageId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_VoyageClosures_Voyages_TenantId_VoyageId_VesselId",
                        columns: x => new { x.TenantId, x.VoyageId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "Voyages",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Voyage_Values",
                schema: "ship",
                table: "Voyages",
                sql: "\"State\" IN ('DRAFT','PLANNED','CANCELLED','CLOSED') AND \"Revision\">0 AND length(btrim(\"Code\"))>0 AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedArrivalAt\">\"PlannedDepartureAt\") AND (\"ActualArrivalAt\" IS NULL OR \"ActualDepartureAt\" IS NULL OR \"ActualArrivalAt\">=\"ActualDepartureAt\") AND (\"State\"='CLOSED')=(\"ClosedRevision\" IS NOT NULL) AND (\"ClosedRevision\" IS NULL OR \"ClosedRevision\"<=\"Revision\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VoyageRevision_Values",
                schema: "ship",
                table: "VoyageRevisions",
                sql: "\"State\" IN ('DRAFT','PLANNED','CANCELLED','CLOSED') AND \"Revision\">0 AND \"Action\" IN ('SAVE','PLAN','REVISE','CANCEL','DEPARTURE','ARRIVAL','CLOSE') AND (\"Action\" NOT IN ('REVISE','CANCEL','CLOSE') OR \"Reason\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MocRevision_State",
                schema: "hse",
                table: "MocRevisions",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED','IMPLEMENTING','VERIFYING','VERIFIED','CLOSED','ROLLBACK_PENDING','ROLLBACK_AUTHORIZED','ROLLBACK_REPORTED','ROLLED_BACK') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','REVIEW','RETURN','REJECT','APPROVE','CANCEL','REVISE','SYNTHETIC_INCOMPLETE_DRAFT','IMPACT','APPLY','FACT','SUBMIT_VERIFICATION','ROLLBACK_REQUEST','ROLLBACK_RECORD','ROLLBACK_WITHDRAW','VERIFY_PASS','VERIFY_FAIL','VERIFY_INCONCLUSIVE','ROLLBACK_PASS','ROLLBACK_FAIL','ROLLBACK_INCONCLUSIVE','CLOSE','ROLLBACK_APPROVE','ROLLBACK_REJECT')");

            migrationBuilder.CreateIndex(
                name: "IX_MocRecords_TenantId_ImpactId",
                schema: "hse",
                table: "MocRecords",
                columns: new[] { "TenantId", "ImpactId" });

            migrationBuilder.CreateIndex(
                name: "IX_MocRecords_TenantId_RollbackImpactId",
                schema: "hse",
                table: "MocRecords",
                columns: new[] { "TenantId", "RollbackImpactId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_MocRecord_State",
                schema: "hse",
                table: "MocRecords",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED','IMPLEMENTING','VERIFYING','VERIFIED','CLOSED','ROLLBACK_PENDING','ROLLBACK_AUTHORIZED','ROLLBACK_REPORTED','ROLLED_BACK') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL AND \"SubmittedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND (\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND \"RiskRevision\" IS NOT NULL) AND (\"State\" NOT IN ('IMPLEMENTING','VERIFYING','VERIFIED','CLOSED','ROLLBACK_PENDING','ROLLBACK_AUTHORIZED','ROLLBACK_REPORTED','ROLLED_BACK') OR \"ApprovedRevision\"<\"Revision\" AND \"ApprovedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND (\"State\" NOT LIKE 'ROLL%' OR \"RollbackFrom\" IS NOT NULL) AND (\"RollbackFrom\" IS NULL OR \"RollbackFrom\" IN ('IMPLEMENTING','VERIFYING','VERIFIED','CLOSED')) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_ManagementReviews_TenantId_IndependenceRuleId",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "IndependenceRuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagementReviews_TenantId_MandateRuleId",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "MandateRuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_ManagementReviews_TenantId_ReviewRuleId",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "ReviewRuleId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagementReview_State",
                schema: "governance",
                table: "ManagementReviews",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','PLANNED','IN_PROGRESS','RECORD_REVIEW','APPROVED','FOLLOW_UP','CLOSED','CANCELLED') AND \"Kind\" IN ('PERIODIC','EXTRAORDINARY') AND \"PeriodTo\">=\"PeriodFrom\" AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND \"CycleNo\">0 AND (\"ReviewRuleId\" IS NULL)=(\"MandateRuleId\" IS NULL) AND (\"ReviewRuleId\" IS NULL)=(\"IndependenceRuleId\" IS NULL) AND (\"State\" NOT IN ('PLANNED','RECORD_REVIEW','APPROVED','FOLLOW_UP','CLOSED') OR \"ReviewRuleId\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagementReviewEvent_State",
                schema: "governance",
                table: "ManagementReviewEvents",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','PLANNED','IN_PROGRESS','RECORD_REVIEW','APPROVED','FOLLOW_UP','CLOSED','CANCELLED') AND \"ReasonCode\" IN ('CREATE','PLAN_SAVE','MINUTES_SAVE','DECISION_SAVE','FACT','FACT_CORRECTION','CANCEL','STEP','SYNTHETIC_INCOMPLETE_DRAFT')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArrivalDecision_Values",
                schema: "ship",
                table: "ArrivalDecisions",
                sql: "\"Decision\" IN ('RELEASE','HOLD','DENY') AND \"Duty\" IN ('Master') AND \"Sequence\">0 AND char_length(\"Reason\")>=10 AND length(\"AssessmentHash\")=64 AND (\"Decision\"='RELEASE')=(\"ConditionsJson\" IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_ArrivalAssessments_TenantId_RuleId",
                schema: "ship",
                table: "ArrivalAssessments",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArrivalAssessment_Values",
                schema: "ship",
                table: "ArrivalAssessments",
                sql: "\"State\" IN ('BLOCKED','REVIEW_REQUIRED','READY') AND \"Mode\" IN ('CURRENT','FORECAST') AND \"Sequence\">0 AND \"VoyageRevision\">0 AND length(\"Hash\")=64 AND (\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL) AND (\"RuleId\" IS NULL)=(\"AnswersJson\" IS NULL) AND (\"RuleId\" IS NULL)=(\"ValidUntil\" IS NULL) AND (\"State\"<>'READY' OR \"RuleId\" IS NOT NULL) AND (\"ValidUntil\" IS NULL OR \"ValidUntil\">\"RecordedAt\")");

            migrationBuilder.CreateIndex(
                name: "IX_CompanyRules_TenantId_Kind_Revision",
                schema: "config",
                table: "CompanyRules",
                columns: new[] { "TenantId", "Kind", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CompanyRules_TenantId_Kind_State",
                schema: "config",
                table: "CompanyRules",
                columns: new[] { "TenantId", "Kind", "State" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_MocImpactAssessments_TenantId_MocId_RecordedAt",
                schema: "hse",
                table: "MocImpactAssessments",
                columns: new[] { "TenantId", "MocId", "RecordedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MocImpactAssessments_TenantId_RuleId",
                schema: "hse",
                table: "MocImpactAssessments",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_MocImpactAssessments_TenantId_VesselId",
                schema: "hse",
                table: "MocImpactAssessments",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_MocSteps_TenantId_VesselId",
                schema: "hse",
                table: "MocSteps",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_VoyageClosures_TenantId_RuleId",
                schema: "ship",
                table: "VoyageClosures",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_VoyageClosures_TenantId_VoyageId_VesselId",
                schema: "ship",
                table: "VoyageClosures",
                columns: new[] { "TenantId", "VoyageId", "VesselId" });

            migrationBuilder.AddForeignKey(
                name: "FK_ArrivalAssessments_CompanyRules_TenantId_RuleId",
                schema: "ship",
                table: "ArrivalAssessments",
                columns: new[] { "TenantId", "RuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ManagementReview_IndependenceRule",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "IndependenceRuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ManagementReview_MandateRule",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "MandateRuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ManagementReview_ReviewRule",
                schema: "governance",
                table: "ManagementReviews",
                columns: new[] { "TenantId", "ReviewRuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MocRecord_Impact",
                schema: "hse",
                table: "MocRecords",
                columns: new[] { "TenantId", "ImpactId" },
                principalSchema: "hse",
                principalTable: "MocImpactAssessments",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_MocRecord_RollbackImpact",
                schema: "hse",
                table: "MocRecords",
                columns: new[] { "TenantId", "RollbackImpactId" },
                principalSchema: "hse",
                principalTable: "MocImpactAssessments",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Histories are append-only, and nobody decides on what they wrote, submitted or implemented. The application checks the same rules first.
            migrationBuilder.Sql("""
                CREATE FUNCTION config.guard_company_rule() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' OR OLD."Kind"<>NEW."Kind" OR OLD."Revision"<>NEW."Revision" OR OLD."Id"<>NEW."Id" OR OLD."TenantId"<>NEW."TenantId" OR OLD."State" IN ('SUPERSEDED','WITHDRAWN') OR
                     (OLD."State"<>'DRAFT' OR NEW."State"<>'DRAFT') AND (OLD."ContentJson"<>NEW."ContentJson" OR OLD."Hash"<>NEW."Hash" OR OLD."AuthorsJson"<>NEW."AuthorsJson") OR
                     OLD."State"='APPROVED' AND (NEW."State" NOT IN ('SUPERSEDED','WITHDRAWN') OR OLD."ApprovedBy" IS DISTINCT FROM NEW."ApprovedBy")
                  THEN RAISE EXCEPTION 'Approved company rules are immutable' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER company_rule_guard BEFORE UPDATE OR DELETE ON config."CompanyRules" FOR EACH ROW EXECUTE FUNCTION config.guard_company_rule();

                CREATE FUNCTION config.reject_step_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Recorded steps are immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER moc_impact_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."MocImpactAssessments" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE TRIGGER moc_step_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."MocSteps" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE TRIGGER voyage_closure_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."VoyageClosures" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE TRIGGER management_review_step_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON governance."ManagementReviewSteps" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();

                CREATE FUNCTION hse.guard_moc_impact() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT 1 FROM hse."MocRecords" r WHERE r."TenantId"=NEW."TenantId" AND r."Id"=NEW."MocId" AND r."VesselId"=NEW."VesselId") OR
                     NOT EXISTS (SELECT 1 FROM config."CompanyRules" c WHERE c."TenantId"=NEW."TenantId" AND c."Id"=NEW."RuleId" AND c."Revision"=NEW."RuleRevision" AND c."Kind"='MOC_IMPACT_METHOD' AND c."State"='APPROVED')
                  THEN RAISE EXCEPTION 'An impact assessment needs its change and the approved method' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER moc_impact_guard BEFORE INSERT ON hse."MocImpactAssessments" FOR EACH ROW EXECUTE FUNCTION hse.guard_moc_impact();
                CREATE FUNCTION hse.guard_moc_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" NOT IN ('APPLY','FACT','SUBMIT_VERIFICATION','ROLLBACK_REQUEST','ROLLBACK_RECORD','ROLLBACK_WITHDRAW') AND (
                     EXISTS (SELECT 1 FROM hse."MocSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."MocId"=NEW."MocId" AND s."ActorId"=NEW."ActorId" AND
                       s."Action" IN ('APPLY','FACT','SUBMIT_VERIFICATION','ROLLBACK_REQUEST','ROLLBACK_RECORD','ROLLBACK_WITHDRAW')) OR
                     EXISTS (SELECT 1 FROM hse."MocRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."MocId"=NEW."MocId" AND r."ActorId"=NEW."ActorId" AND r."ReasonCode" IN ('CREATE','EDIT','SUBMIT','REVISE','IMPACT')))
                  THEN RAISE EXCEPTION 'The preparer or implementer of a change cannot verify or decide it' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER moc_step_guard BEFORE INSERT ON hse."MocSteps" FOR EACH ROW EXECUTE FUNCTION hse.guard_moc_step();

                CREATE FUNCTION ship.guard_voyage_closure() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM ship."VoyageRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."VoyageId"=NEW."VoyageId" AND r."ActorId"=NEW."ActorId" AND r."Action"<>'CLOSE') OR
                     NOT EXISTS (SELECT 1 FROM ship."VoyageRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."VoyageId"=NEW."VoyageId" AND r."Revision"=NEW."Revision" AND r."Action"='CLOSE' AND r."ActualArrivalAt" IS NOT NULL) OR
                     NOT EXISTS (SELECT 1 FROM config."CompanyRules" c WHERE c."TenantId"=NEW."TenantId" AND c."Id"=NEW."RuleId" AND c."Revision"=NEW."RuleRevision" AND c."Kind"='VOYAGE_CLOSURE_RULE' AND c."State"='APPROVED')
                  THEN RAISE EXCEPTION 'A voyage is closed after its arrival, under the approved rule, by a person who wrote none of it' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER voyage_closure_guard BEFORE INSERT ON ship."VoyageClosures" FOR EACH ROW EXECUTE FUNCTION ship.guard_voyage_closure();
                CREATE FUNCTION ship.guard_arrival_release() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Decision"='RELEASE' AND (
                     EXISTS (SELECT 1 FROM ship."ArrivalAssessments" a WHERE a."TenantId"=NEW."TenantId" AND a."VoyageId"=NEW."VoyageId" AND a."ActorId"=NEW."ActorId") OR
                     NOT EXISTS (SELECT 1 FROM ship."ArrivalAssessments" a WHERE a."TenantId"=NEW."TenantId" AND a."Id"=NEW."AssessmentId" AND a."Mode"='CURRENT' AND a."State"<>'BLOCKED' AND a."RuleId" IS NOT NULL AND a."ValidUntil">NEW."RecordedAt"))
                  THEN RAISE EXCEPTION 'An arrival release needs a current assessment recorded by another person' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER arrival_release_guard BEFORE INSERT ON ship."ArrivalDecisions" FOR EACH ROW EXECUTE FUNCTION ship.guard_arrival_release();

                CREATE FUNCTION governance.guard_review_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action"='REVIEW' AND (
                     EXISTS (SELECT 1 FROM governance."ManagementReviewItems" i WHERE i."TenantId"=NEW."TenantId" AND i."ReviewId"=NEW."ReviewId" AND i."Kind"=NEW."Target" AND i."ItemKey"=NEW."ItemKey" AND i."ActorId"=NEW."ActorId") OR
                     EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"=NEW."Target" AND s."ItemKey"=NEW."ItemKey" AND s."Action"='SUBMIT' AND s."ActorId"=NEW."ActorId")) OR
                     NEW."Action" IN ('VERIFY','EVALUATE') AND EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"='COMMITMENT' AND s."ItemKey"=NEW."ItemKey" AND
                       s."ItemRevision"=NEW."ItemRevision" AND s."CommitmentKey"=NEW."CommitmentKey" AND s."Action" IN ('ACCEPT','COMPLETE') AND s."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'Nobody decides on their own text or work' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER management_review_step_guard BEFORE INSERT ON governance."ManagementReviewSteps" FOR EACH ROW EXECUTE FUNCTION governance.guard_review_step();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION config.guard_company_rule() CASCADE; DROP FUNCTION config.reject_step_mutation() CASCADE; DROP FUNCTION hse.guard_moc_impact() CASCADE; DROP FUNCTION hse.guard_moc_step() CASCADE;
                DROP FUNCTION ship.guard_voyage_closure() CASCADE; DROP FUNCTION ship.guard_arrival_release() CASCADE; DROP FUNCTION governance.guard_review_step() CASCADE;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_ArrivalAssessments_CompanyRules_TenantId_RuleId",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.DropForeignKey(
                name: "FK_ManagementReview_IndependenceRule",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropForeignKey(
                name: "FK_ManagementReview_MandateRule",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropForeignKey(
                name: "FK_ManagementReview_ReviewRule",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropForeignKey(
                name: "FK_MocRecord_Impact",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_MocRecord_RollbackImpact",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropTable(
                name: "ManagementReviewSteps",
                schema: "governance");

            migrationBuilder.DropTable(
                name: "MocImpactAssessments",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "MocSteps",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "VoyageClosures",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "CompanyRules",
                schema: "config");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Voyage_Values",
                schema: "ship",
                table: "Voyages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VoyageRevision_Values",
                schema: "ship",
                table: "VoyageRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MocRevision_State",
                schema: "hse",
                table: "MocRevisions");

            migrationBuilder.DropIndex(
                name: "IX_MocRecords_TenantId_ImpactId",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropIndex(
                name: "IX_MocRecords_TenantId_RollbackImpactId",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MocRecord_State",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropIndex(
                name: "IX_ManagementReviews_TenantId_IndependenceRuleId",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropIndex(
                name: "IX_ManagementReviews_TenantId_MandateRuleId",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropIndex(
                name: "IX_ManagementReviews_TenantId_ReviewRuleId",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagementReview_State",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManagementReviewEvent_State",
                schema: "governance",
                table: "ManagementReviewEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArrivalDecision_Values",
                schema: "ship",
                table: "ArrivalDecisions");

            migrationBuilder.DropIndex(
                name: "IX_ArrivalAssessments_TenantId_RuleId",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ArrivalAssessment_Values",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.DropColumn(
                name: "ClosedRevision",
                schema: "ship",
                table: "Voyages");

            migrationBuilder.DropColumn(
                name: "ImpactId",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropColumn(
                name: "RollbackFrom",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropColumn(
                name: "RollbackImpactId",
                schema: "hse",
                table: "MocRecords");

            migrationBuilder.DropColumn(
                name: "CycleNo",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropColumn(
                name: "IndependenceRuleId",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropColumn(
                name: "MandateRuleId",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropColumn(
                name: "ReviewRuleId",
                schema: "governance",
                table: "ManagementReviews");

            migrationBuilder.DropColumn(
                name: "ConditionsJson",
                schema: "ship",
                table: "ArrivalDecisions");

            migrationBuilder.DropColumn(
                name: "AnswersJson",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.DropColumn(
                name: "RuleId",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.DropColumn(
                name: "RuleRevision",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.DropColumn(
                name: "ValidUntil",
                schema: "ship",
                table: "ArrivalAssessments");

            migrationBuilder.AlterColumn<string>(
                name: "State",
                schema: "hse",
                table: "MocRevisions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(24)",
                oldMaxLength: 24);

            migrationBuilder.AlterColumn<string>(
                name: "State",
                schema: "hse",
                table: "MocRecords",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(24)",
                oldMaxLength: 24);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Voyage_Values",
                schema: "ship",
                table: "Voyages",
                sql: "\"State\" IN ('DRAFT','PLANNED','CANCELLED') AND \"Revision\">0 AND length(btrim(\"Code\"))>0 AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedArrivalAt\">\"PlannedDepartureAt\") AND (\"ActualArrivalAt\" IS NULL OR \"ActualDepartureAt\" IS NULL OR \"ActualArrivalAt\">=\"ActualDepartureAt\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VoyageRevision_Values",
                schema: "ship",
                table: "VoyageRevisions",
                sql: "\"State\" IN ('DRAFT','PLANNED','CANCELLED') AND \"Revision\">0 AND \"Action\" IN ('SAVE','PLAN','REVISE','CANCEL','DEPARTURE','ARRIVAL') AND (\"Action\" NOT IN ('REVISE','CANCEL') OR \"Reason\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MocRevision_State",
                schema: "hse",
                table: "MocRevisions",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED') AND \"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','REVIEW','RETURN','REJECT','APPROVE','CANCEL','REVISE','SYNTHETIC_INCOMPLETE_DRAFT')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MocRecord_State",
                schema: "hse",
                table: "MocRecords",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL AND \"SubmittedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND (\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND \"RiskRevision\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagementReview_State",
                schema: "governance",
                table: "ManagementReviews",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_PROGRESS','CANCELLED') AND \"Kind\" IN ('PERIODIC','EXTRAORDINARY') AND \"PeriodTo\">=\"PeriodFrom\" AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManagementReviewEvent_State",
                schema: "governance",
                table: "ManagementReviewEvents",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_PROGRESS','CANCELLED') AND \"ReasonCode\" IN ('CREATE','PLAN_SAVE','MINUTES_SAVE','DECISION_SAVE','FACT','FACT_CORRECTION','CANCEL','SYNTHETIC_INCOMPLETE_DRAFT')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArrivalDecision_Values",
                schema: "ship",
                table: "ArrivalDecisions",
                sql: "\"Decision\" IN ('HOLD','DENY') AND \"Duty\" IN ('Master') AND \"Sequence\">0 AND char_length(\"Reason\")>=10 AND length(\"AssessmentHash\")=64");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ArrivalAssessment_Values",
                schema: "ship",
                table: "ArrivalAssessments",
                sql: "\"State\" IN ('BLOCKED','REVIEW_REQUIRED') AND \"Mode\" IN ('CURRENT','FORECAST') AND \"Sequence\">0 AND \"VoyageRevision\">0 AND length(\"Hash\")=64");
        }
    }
}
