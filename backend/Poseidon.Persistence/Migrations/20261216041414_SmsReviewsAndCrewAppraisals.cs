using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SmsReviewsAndCrewAppraisals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.CreateTable(
                name: "AppraisalTemplates",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppraisalTemplates", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_AppraisalTemplate", "\"Revision\" > 0 AND \"VersionNo\" > 0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','SUPERSEDED','WITHDRAWN') AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL OR \"ApprovedBy\" <> \"CreatedBy\")");
                    table.ForeignKey(
                        name: "FK_AppraisalTemplates_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SmsReviews",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Edition = table.Column<int>(type: "integer", nullable: false),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReviewedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsReviews", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_SmsReviews_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_SmsReview_State", "\"Revision\" > 0 AND \"Edition\" > 0 AND \"State\" IN ('DRAFT','SUBMITTED','ACKNOWLEDGED','RETURNED','WITHDRAWN') AND (\"PeriodFrom\" IS NULL OR \"PeriodTo\" IS NULL OR \"PeriodTo\" >= \"PeriodFrom\") AND (\"State\" IN ('DRAFT','WITHDRAWN') OR \"PeriodFrom\" IS NOT NULL AND \"PeriodTo\" IS NOT NULL) AND (\"State\" NOT IN ('SUBMITTED','ACKNOWLEDGED') OR \"ReviewedOn\" IS NOT NULL) AND (\"State\" NOT IN ('RETURNED','WITHDRAWN') OR \"ReviewedOn\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SmsReviews_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AppraisalTemplateRevisions",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppraisalTemplateRevisions", x => new { x.TenantId, x.TemplateId, x.Revision });
                    table.CheckConstraint("CK_AppraisalTemplateRevision", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Action\" IN ('CREATE','SAVE','SUBMIT','RETURN','APPROVE','SUPERSEDE','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','APPROVE','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10)");
                    table.ForeignKey(
                        name: "FK_AppraisalTemplateRevisions_AppraisalTemplates_TenantId_Temp~",
                        columns: x => new { x.TenantId, x.TemplateId },
                        principalSchema: "hr",
                        principalTable: "AppraisalTemplates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CrewAppraisals",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: false),
                    Rank = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AppraiserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Acknowledgement = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    AcknowledgedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    AcknowledgedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Comment = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Witness = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    WitnessPersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    SignedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReviewerId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CrewAppraisals", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_CrewAppraisals_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_CrewAppraisal_Acknowledgement", "(\"Acknowledgement\" IS NULL OR \"Acknowledgement\" IN ('SELF','PAPER','REFUSED')) AND (\"State\" IN ('ACKNOWLEDGED','CLOSED')) = (\"Acknowledgement\" IS NOT NULL) AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedBy\" IS NULL) AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedAt\" IS NULL) AND (\"AcknowledgedBy\" IS NULL OR \"AcknowledgedBy\" <> \"AppraiserId\") AND (\"Acknowledgement\" IS NOT NULL AND \"Acknowledgement\" IN ('PAPER','REFUSED')) = (\"Witness\" IS NOT NULL AND \"SignedOn\" IS NOT NULL) AND (\"WitnessPersonId\" IS NULL OR \"Witness\" IS NOT NULL AND \"WitnessPersonId\" <> \"PersonId\")");
                    table.CheckConstraint("CK_CrewAppraisal_Review", "(\"State\" = 'CLOSED') = (\"ReviewerId\" IS NOT NULL AND \"ClosedAt\" IS NOT NULL) AND (\"ReviewerId\" IS NULL OR \"ReviewerId\" <> \"AppraiserId\" AND \"ReviewerId\" <> \"AcknowledgedBy\")");
                    table.CheckConstraint("CK_CrewAppraisal_State", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','SHARED','ACKNOWLEDGED','CLOSED','WITHDRAWN') AND \"Reason\" IN ('END_OF_CONTRACT','PERIODIC','PROMOTION') AND \"PeriodTo\" >= \"PeriodFrom\"");
                    table.ForeignKey(
                        name: "FK_CrewAppraisals_AppraisalTemplates_TenantId_TemplateId",
                        columns: x => new { x.TenantId, x.TemplateId },
                        principalSchema: "hr",
                        principalTable: "AppraisalTemplates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CrewAppraisals_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CrewAppraisals_Persons_TenantId_WitnessPersonId",
                        columns: x => new { x.TenantId, x.WitnessPersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CrewAppraisals_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SmsReviewActions",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ReportedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsReviewActions", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_SmsReviewActions_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_SmsReviewAction_State", "\"Revision\" > 0 AND \"State\" IN ('AWAITING','RETURNED','DECLINED','ACCEPTED','COMPLETION_REPORTED','CLOSED','WITHDRAWN') AND (\"State\" NOT IN ('ACCEPTED','COMPLETION_REPORTED','CLOSED') OR \"OwnerId\" IS NOT NULL AND \"DueOn\" IS NOT NULL) AND (\"State\" NOT IN ('COMPLETION_REPORTED','CLOSED') OR \"ReportedBy\" IS NOT NULL) AND (\"State\" = 'CLOSED') = (\"VerifiedBy\" IS NOT NULL) AND (\"VerifiedBy\" IS NULL OR \"VerifiedBy\" <> \"OwnerId\" AND \"VerifiedBy\" <> \"ReportedBy\")");
                    table.ForeignKey(
                        name: "FK_SmsReviewActions_Review",
                        columns: x => new { x.TenantId, x.VesselId, x.ReviewId },
                        principalSchema: "hse",
                        principalTable: "SmsReviews",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SmsReviewRevisions",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Edition = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsReviewRevisions", x => new { x.TenantId, x.ReviewId, x.Revision });
                    table.CheckConstraint("CK_SmsReviewRevision", "\"Revision\" > 0 AND \"Edition\" > 0 AND \"State\" IN ('DRAFT','SUBMITTED','ACKNOWLEDGED','RETURNED','WITHDRAWN') AND \"Action\" IN ('CREATE','SAVE','SUBMIT','ACKNOWLEDGE','RETURN','REVISE','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','REVISE','WITHDRAW') OR char_length(\"Reason\") >= 10 AND \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_SmsReviewRevisions_Review",
                        columns: x => new { x.TenantId, x.VesselId, x.ReviewId },
                        principalSchema: "hse",
                        principalTable: "SmsReviews",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CrewAppraisalRevisions",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AppraisalId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Acknowledgement = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Comment = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CrewAppraisalRevisions", x => new { x.TenantId, x.AppraisalId, x.Revision });
                    table.CheckConstraint("CK_CrewAppraisalRevision", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','SHARED','ACKNOWLEDGED','CLOSED','WITHDRAWN') AND \"Action\" IN ('CREATE','SAVE','SHARE','ACKNOWLEDGE','RECORD_PAPER','RETURN','CLOSE','WITHDRAW','REASSIGN','DISCARD','ADDENDUM') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','WITHDRAW','REASSIGN','DISCARD') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10) AND (\"Action\" IN ('ACKNOWLEDGE','RECORD_PAPER','ADDENDUM')) = (\"Acknowledgement\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_CrewAppraisalRevisions_Appraisal",
                        columns: x => new { x.TenantId, x.VesselId, x.AppraisalId },
                        principalSchema: "hr",
                        principalTable: "CrewAppraisals",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CrewAppraisalTrainings",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    AppraisalId = table.Column<Guid>(type: "uuid", nullable: false),
                    NeedId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CrewAppraisalTrainings", x => new { x.TenantId, x.AppraisalId, x.NeedId });
                    table.ForeignKey(
                        name: "FK_CrewAppraisalTrainings_Appraisal",
                        columns: x => new { x.TenantId, x.VesselId, x.AppraisalId },
                        principalSchema: "hr",
                        principalTable: "CrewAppraisals",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CrewAppraisalTrainings_TrainingPlanItems_TenantId_ItemId",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "hr",
                        principalTable: "TrainingPlanItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SmsReviewActionSteps",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: true),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    EvidenceKind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    EvidenceRevision = table.Column<long>(type: "bigint", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsReviewActionSteps", x => new { x.TenantId, x.ActionId, x.Revision });
                    table.CheckConstraint("CK_SmsReviewActionStep", "\"Revision\" > 0 AND \"State\" IN ('AWAITING','RETURNED','DECLINED','ACCEPTED','COMPLETION_REPORTED','CLOSED','WITHDRAWN') AND \"Action\" IN ('OPEN','REOPEN','ACCEPT','RETURN','DECLINE','REASSIGN','REPORT','VERIFY','REJECT','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'OPEN') AND (\"Action\" IN ('OPEN','REOPEN','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10) AND (\"Action\" = 'REPORT') = (\"DocumentId\" IS NOT NULL OR \"EvidenceId\" IS NOT NULL) AND (\"EvidenceId\" IS NULL) = (\"EvidenceKind\" IS NULL) AND (\"EvidenceId\" IS NULL) = (\"EvidenceRevision\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SmsReviewActionSteps_Action",
                        columns: x => new { x.TenantId, x.VesselId, x.ActionId },
                        principalSchema: "hse",
                        principalTable: "SmsReviewActions",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            // Unchecked: a later step (TugWeather) added more kinds and checks the complete list, so going back and up again keeps its rows.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','SMS_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_AppraisalTemplates_OneApproved",
                schema: "hr",
                table: "AppraisalTemplates",
                columns: new[] { "TenantId", "Code" },
                unique: true,
                filter: "\"State\" = 'APPROVED'");

            migrationBuilder.CreateIndex(
                name: "IX_AppraisalTemplates_TenantId_Code_VersionNo",
                schema: "hr",
                table: "AppraisalTemplates",
                columns: new[] { "TenantId", "Code", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisalRevisions_TenantId_VesselId_AppraisalId",
                schema: "hr",
                table: "CrewAppraisalRevisions",
                columns: new[] { "TenantId", "VesselId", "AppraisalId" });

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisals_TenantId_AppraiserId",
                schema: "hr",
                table: "CrewAppraisals",
                columns: new[] { "TenantId", "AppraiserId" });

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisals_TenantId_PersonId",
                schema: "hr",
                table: "CrewAppraisals",
                columns: new[] { "TenantId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisals_TenantId_TemplateId",
                schema: "hr",
                table: "CrewAppraisals",
                columns: new[] { "TenantId", "TemplateId" });

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisals_TenantId_VesselId_SavedAt",
                schema: "hr",
                table: "CrewAppraisals",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisals_TenantId_WitnessPersonId",
                schema: "hr",
                table: "CrewAppraisals",
                columns: new[] { "TenantId", "WitnessPersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisalTrainings_TenantId_ItemId",
                schema: "hr",
                table: "CrewAppraisalTrainings",
                columns: new[] { "TenantId", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CrewAppraisalTrainings_TenantId_VesselId_AppraisalId",
                schema: "hr",
                table: "CrewAppraisalTrainings",
                columns: new[] { "TenantId", "VesselId", "AppraisalId" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviewActions_TenantId_VesselId_ReviewId",
                schema: "hse",
                table: "SmsReviewActions",
                columns: new[] { "TenantId", "VesselId", "ReviewId" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviewActions_TenantId_VesselId_State_DueOn",
                schema: "hse",
                table: "SmsReviewActions",
                columns: new[] { "TenantId", "VesselId", "State", "DueOn" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviewActionSteps_TenantId_VesselId_ActionId",
                schema: "hse",
                table: "SmsReviewActionSteps",
                columns: new[] { "TenantId", "VesselId", "ActionId" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviewRevisions_TenantId_VesselId_ReviewId",
                schema: "hse",
                table: "SmsReviewRevisions",
                columns: new[] { "TenantId", "VesselId", "ReviewId" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviews_OnePerPeriod",
                schema: "hse",
                table: "SmsReviews",
                columns: new[] { "TenantId", "VesselId", "PeriodFrom", "PeriodTo" },
                unique: true,
                filter: "\"State\" IN ('SUBMITTED','ACKNOWLEDGED','RETURNED') OR \"Edition\" > 1");

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviews_TenantId_VesselId_ReviewedOn",
                schema: "hse",
                table: "SmsReviews",
                columns: new[] { "TenantId", "VesselId", "ReviewedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_SmsReviews_TenantId_VesselId_SavedAt",
                schema: "hse",
                table: "SmsReviews",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            migrationBuilder.Sql("""
                -- Reviews of the Master (ISM Code 5.1.5). The history cannot be changed, nobody answers the own review, and a head follows its newest revision.
                CREATE FUNCTION hse.sms_review_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."Action" IN ('ACKNOWLEDGE','RETURN') AND EXISTS (SELECT 1 FROM hse."SmsReviewRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."ReviewId" = NEW."ReviewId"
                        AND v."ActorId" = NEW."ActorId" AND v."Action" IN ('CREATE','SAVE','SUBMIT','REVISE')) THEN
                        RAISE EXCEPTION 'The writer of a review does not answer it.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE FUNCTION hse.sms_review_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND OLD."ContentJson" <> NEW."ContentJson" AND OLD."State" <> 'DRAFT' THEN
                        RAISE EXCEPTION 'A submitted review is closed.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (SELECT 1 FROM hse."SmsReviews" r WHERE r."TenantId" = NEW."TenantId" AND r."Id" = NEW."Id" AND r."Revision" = NEW."Revision") AND NOT EXISTS (SELECT 1 FROM hse."SmsReviewRevisions" v
                        WHERE v."TenantId" = NEW."TenantId" AND v."ReviewId" = NEW."Id" AND v."Revision" = NEW."Revision" AND v."Edition" = NEW."Edition" AND v."State" = NEW."State" AND v."Hash" = NEW."Hash" AND v."ContentJson" = NEW."ContentJson") THEN
                        RAISE EXCEPTION 'A review changes only with its revision.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE FUNCTION hse.sms_review_step_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."Action" = 'VERIFY' AND EXISTS (SELECT 1 FROM hse."SmsReviewActionSteps" s WHERE s."TenantId" = NEW."TenantId" AND s."ActionId" = NEW."ActionId" AND s."ActorId" = NEW."ActorId" AND s."Action" IN ('ACCEPT','REASSIGN')) THEN
                        RAISE EXCEPTION 'Who accepted a recommendation does not close it.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE FUNCTION hse.sms_review_action_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM hse."SmsReviewActions" r WHERE r."TenantId" = NEW."TenantId" AND r."Id" = NEW."Id" AND r."Revision" = NEW."Revision") AND NOT EXISTS (SELECT 1 FROM hse."SmsReviewActionSteps" s
                        WHERE s."TenantId" = NEW."TenantId" AND s."ActionId" = NEW."Id" AND s."Revision" = NEW."Revision" AND s."State" = NEW."State" AND s."OwnerId" IS NOT DISTINCT FROM NEW."OwnerId" AND s."DueOn" IS NOT DISTINCT FROM NEW."DueOn"
                            AND (NEW."State" <> 'CLOSED' OR s."Action" = 'VERIFY' AND s."ActorId" = NEW."VerifiedBy")) THEN
                        RAISE EXCEPTION 'An answer to a recommendation changes only with its step.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE TRIGGER sms_review_authority BEFORE INSERT ON hse."SmsReviewRevisions" FOR EACH ROW EXECUTE FUNCTION hse.sms_review_authority();
                CREATE CONSTRAINT TRIGGER sms_review_change AFTER INSERT OR UPDATE ON hse."SmsReviews" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hse.sms_review_change();
                CREATE TRIGGER sms_review_step_authority BEFORE INSERT ON hse."SmsReviewActionSteps" FOR EACH ROW EXECUTE FUNCTION hse.sms_review_step_authority();
                CREATE CONSTRAINT TRIGGER sms_review_action_change AFTER INSERT OR UPDATE ON hse."SmsReviewActions" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hse.sms_review_action_change();
                CREATE TRIGGER immutable_sms_review BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."SmsReviewRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER immutable_sms_review_step BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."SmsReviewActionSteps" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_sms_review BEFORE DELETE OR TRUNCATE ON hse."SmsReviews" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_sms_review_action BEFORE DELETE OR TRUNCATE ON hse."SmsReviewActions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                -- Crew appraisals. The history cannot be changed, approved and shared words stay as they were, and nobody approves the own template.
                CREATE FUNCTION hr.appraisal_template_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF NEW."Action" = 'APPROVE' AND EXISTS (SELECT 1 FROM hr."AppraisalTemplateRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."TemplateId" = NEW."TemplateId"
                        AND v."ActorId" = NEW."ActorId" AND v."Action" IN ('CREATE','SAVE','SUBMIT')) THEN
                        RAISE EXCEPTION 'The author of a template does not approve it.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE FUNCTION hr.appraisal_template_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND OLD."ContentJson" <> NEW."ContentJson" AND OLD."State" <> 'DRAFT' THEN
                        RAISE EXCEPTION 'A submitted template is closed.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (SELECT 1 FROM hr."AppraisalTemplates" r WHERE r."TenantId" = NEW."TenantId" AND r."Id" = NEW."Id" AND r."Revision" = NEW."Revision") AND NOT EXISTS (SELECT 1 FROM hr."AppraisalTemplateRevisions" v
                        WHERE v."TenantId" = NEW."TenantId" AND v."TemplateId" = NEW."Id" AND v."Revision" = NEW."Revision" AND v."State" = NEW."State" AND v."Hash" = NEW."Hash" AND v."ContentJson" = NEW."ContentJson"
                            AND (NEW."State" <> 'APPROVED' OR v."Action" = 'APPROVE' AND v."ActorId" = NEW."ApprovedBy")) THEN
                        RAISE EXCEPTION 'A template changes only with its revision.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE FUNCTION hr.crew_appraisal_change() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'UPDATE' AND OLD."ContentJson" <> NEW."ContentJson" AND OLD."State" <> 'DRAFT' THEN
                        RAISE EXCEPTION 'A shared appraisal is closed.' USING ERRCODE = '23514';
                    END IF;
                    IF TG_OP = 'UPDATE' AND OLD."AppraiserId" <> NEW."AppraiserId" AND NOT EXISTS (SELECT 1 FROM hr."CrewAppraisalRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."AppraisalId" = NEW."Id" AND v."Revision" = NEW."Revision" AND v."Action" = 'REASSIGN') THEN
                        RAISE EXCEPTION 'The appraiser changes only with a reassignment.' USING ERRCODE = '23514';
                    END IF;
                    IF NEW."SignedOn" < (SELECT max((v."SavedAt" AT TIME ZONE 'UTC')::date) - 1 FROM hr."CrewAppraisalRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."AppraisalId" = NEW."Id" AND v."Action" = 'SHARE') THEN
                        RAISE EXCEPTION 'A paper is not older than the appraisal it answers.' USING ERRCODE = '23514';
                    END IF;
                    IF TG_OP = 'INSERT' AND NOT EXISTS (SELECT 1 FROM hr."AppraisalTemplates" t WHERE t."TenantId" = NEW."TenantId" AND t."Id" = NEW."TemplateId" AND t."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'An appraisal starts from an approved template.' USING ERRCODE = '23514';
                    END IF;
                    IF EXISTS (SELECT 1 FROM hr."CrewAppraisals" r WHERE r."TenantId" = NEW."TenantId" AND r."Id" = NEW."Id" AND r."Revision" = NEW."Revision") AND NOT EXISTS (SELECT 1 FROM hr."CrewAppraisalRevisions" v
                        WHERE v."TenantId" = NEW."TenantId" AND v."AppraisalId" = NEW."Id" AND v."Revision" = NEW."Revision" AND v."State" = NEW."State" AND v."Hash" = NEW."Hash" AND v."ContentJson" = NEW."ContentJson"
                            AND (v."Action" NOT IN ('CREATE','SAVE','SHARE','WITHDRAW') OR v."ActorId" = NEW."AppraiserId") AND (v."Action" NOT IN ('ACKNOWLEDGE','RECORD_PAPER') OR v."ActorId" = NEW."AcknowledgedBy") AND (v."Action" <> 'CLOSE' OR v."ActorId" = NEW."ReviewerId")) THEN
                        RAISE EXCEPTION 'An appraisal changes only with its revision.' USING ERRCODE = '23514';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE TRIGGER appraisal_template_authority BEFORE INSERT ON hr."AppraisalTemplateRevisions" FOR EACH ROW EXECUTE FUNCTION hr.appraisal_template_authority();
                CREATE CONSTRAINT TRIGGER appraisal_template_change AFTER INSERT OR UPDATE ON hr."AppraisalTemplates" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hr.appraisal_template_change();
                CREATE CONSTRAINT TRIGGER crew_appraisal_change AFTER INSERT OR UPDATE ON hr."CrewAppraisals" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hr.crew_appraisal_change();
                CREATE TRIGGER immutable_appraisal_template BEFORE UPDATE OR DELETE OR TRUNCATE ON hr."AppraisalTemplateRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER immutable_crew_appraisal BEFORE UPDATE OR DELETE OR TRUNCATE ON hr."CrewAppraisalRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER immutable_crew_appraisal_training BEFORE UPDATE OR DELETE OR TRUNCATE ON hr."CrewAppraisalTrainings" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_appraisal_template BEFORE DELETE OR TRUNCATE ON hr."AppraisalTemplates" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_crew_appraisal BEFORE DELETE OR TRUNCATE ON hr."CrewAppraisals" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back refuses before anything changes while reviews or appraisals exist: their history cannot be rebuilt.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM hse."SmsReviews") THEN RAISE EXCEPTION 'sms_review_rollback_refused'; END IF;
                END $$;
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM hr."CrewAppraisals") OR EXISTS (SELECT 1 FROM hr."AppraisalTemplates" WHERE "State" <> 'DRAFT') THEN RAISE EXCEPTION 'crew_appraisal_rollback_refused'; END IF;
                END $$;
                """);

            migrationBuilder.Sql("""
                DROP TRIGGER kept_crew_appraisal ON hr."CrewAppraisals"; DROP TRIGGER kept_appraisal_template ON hr."AppraisalTemplates"; DROP TRIGGER immutable_crew_appraisal_training ON hr."CrewAppraisalTrainings";
                DROP TRIGGER immutable_crew_appraisal ON hr."CrewAppraisalRevisions"; DROP TRIGGER immutable_appraisal_template ON hr."AppraisalTemplateRevisions";
                DROP TRIGGER crew_appraisal_change ON hr."CrewAppraisals"; DROP TRIGGER appraisal_template_change ON hr."AppraisalTemplates"; DROP TRIGGER appraisal_template_authority ON hr."AppraisalTemplateRevisions";
                DROP FUNCTION hr.crew_appraisal_change(); DROP FUNCTION hr.appraisal_template_change(); DROP FUNCTION hr.appraisal_template_authority();
                DROP TRIGGER sms_review_step_authority ON hse."SmsReviewActionSteps"; DROP FUNCTION hse.sms_review_step_authority();
                DROP TRIGGER kept_sms_review_action ON hse."SmsReviewActions"; DROP TRIGGER kept_sms_review ON hse."SmsReviews"; DROP TRIGGER immutable_sms_review_step ON hse."SmsReviewActionSteps"; DROP TRIGGER immutable_sms_review ON hse."SmsReviewRevisions";
                DROP TRIGGER sms_review_action_change ON hse."SmsReviewActions"; DROP TRIGGER sms_review_change ON hse."SmsReviews"; DROP TRIGGER sms_review_authority ON hse."SmsReviewRevisions";
                DROP FUNCTION hse.sms_review_action_change(); DROP FUNCTION hse.sms_review_change(); DROP FUNCTION hse.sms_review_authority();
                """);

            migrationBuilder.DropTable(
                name: "AppraisalTemplateRevisions",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "CrewAppraisalRevisions",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "CrewAppraisalTrainings",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "SmsReviewActionSteps",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SmsReviewRevisions",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "CrewAppraisals",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "SmsReviewActions",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "AppraisalTemplates",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "SmsReviews",
                schema: "hse");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            // Rules of the new kind are records of the company: going back keeps their rows. The older list holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" +
                ") NOT VALID;");
        }
    }
}
