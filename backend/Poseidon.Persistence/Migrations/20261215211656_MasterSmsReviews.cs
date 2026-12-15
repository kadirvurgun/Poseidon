using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MasterSmsReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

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
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SmsReviewActionSteps", x => new { x.TenantId, x.ActionId, x.Revision });
                    table.CheckConstraint("CK_SmsReviewActionStep", "\"Revision\" > 0 AND \"State\" IN ('AWAITING','RETURNED','DECLINED','ACCEPTED','COMPLETION_REPORTED','CLOSED','WITHDRAWN') AND \"Action\" IN ('OPEN','REOPEN','ACCEPT','RETURN','DECLINE','REASSIGN','REPORT','VERIFY','REJECT','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'OPEN') AND (\"Action\" IN ('OPEN','REOPEN','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10) AND (\"DocumentId\" IS NULL OR \"Action\" = 'REPORT')");
                    table.ForeignKey(
                        name: "FK_SmsReviewActionSteps_Action",
                        columns: x => new { x.TenantId, x.VesselId, x.ActionId },
                        principalSchema: "hse",
                        principalTable: "SmsReviewActions",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules",
                sql: "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','SMS_REVIEW_INTERVAL') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)");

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
                CREATE CONSTRAINT TRIGGER sms_review_action_change AFTER INSERT OR UPDATE ON hse."SmsReviewActions" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION hse.sms_review_action_change();
                CREATE TRIGGER immutable_sms_review BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."SmsReviewRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER immutable_sms_review_step BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."SmsReviewActionSteps" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_sms_review BEFORE DELETE OR TRUNCATE ON hse."SmsReviews" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_sms_review_action BEFORE DELETE OR TRUNCATE ON hse."SmsReviewActions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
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
                """);

            migrationBuilder.Sql("""
                DROP TRIGGER kept_sms_review_action ON hse."SmsReviewActions"; DROP TRIGGER kept_sms_review ON hse."SmsReviews"; DROP TRIGGER immutable_sms_review_step ON hse."SmsReviewActionSteps"; DROP TRIGGER immutable_sms_review ON hse."SmsReviewRevisions";
                DROP TRIGGER sms_review_action_change ON hse."SmsReviewActions"; DROP TRIGGER sms_review_change ON hse."SmsReviews"; DROP TRIGGER sms_review_authority ON hse."SmsReviewRevisions";
                DROP FUNCTION hse.sms_review_action_change(); DROP FUNCTION hse.sms_review_change(); DROP FUNCTION hse.sms_review_authority();
                """);

            migrationBuilder.DropTable(
                name: "SmsReviewActionSteps",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SmsReviewRevisions",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SmsReviewActions",
                schema: "hse");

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
