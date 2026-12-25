using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportSchedulePauseMasterSignature : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReportSchedule_Shape",
                schema: "config",
                table: "ReportSchedules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.AddColumn<string>(
                name: "AuthorityHash",
                schema: "crew",
                table: "RestSignatures",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AuthorityId",
                schema: "crew",
                table: "RestSignatures",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AuthorityRoleId",
                schema: "crew",
                table: "RestSignatures",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsecutiveFailures",
                schema: "config",
                table: "ReportSchedules",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PausedAt",
                schema: "config",
                table: "ReportSchedules",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PausedReason",
                schema: "config",
                table: "ReportSchedules",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RetryAt",
                schema: "config",
                table: "ReportSchedules",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReportSchedule_Shape",
                schema: "config",
                table: "ReportSchedules",
                sql: "\"Revision\">0 AND \"Cadence\" IN ('DAILY','WEEKLY','MONTHLY') AND \"MinuteOfDay\" BETWEEN 0 AND 1439 AND (\"Cadence\"='WEEKLY')=(\"Weekday\" IS NOT NULL) AND (\"Weekday\" IS NULL OR \"Weekday\" BETWEEN 1 AND 7) AND (\"Cadence\"='MONTHLY')=(\"MonthDay\" IS NOT NULL) AND (\"MonthDay\" IS NULL OR \"MonthDay\" BETWEEN 1 AND 28) AND \"ConsecutiveFailures\">=0 AND (\"PausedReason\" IS NULL)=(\"PausedAt\" IS NULL) AND (\"PausedReason\" IS NULL OR (NOT \"Active\" AND \"PausedReason\" IN ('owner_unavailable','owner_permission_lost','owner_email_unverified','repeated_failures')))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules",
                sql: "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','SMS_REVIEW_INTERVAL','TUG_WEATHER_LIMITS','CREW_REST_RULE','REPORT_SCHEDULE_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)");

            // NP-04 (MLC A2.3.12): below the application too, a master signature carries its appointment reference. Rows signed earlier are kept as they are.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.rest_signature_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE subject uuid;
                BEGIN
                    SELECT l."PersonId" INTO subject FROM crew."DutyLedgers" l WHERE l."TenantId" = NEW."TenantId" AND l."Id" = NEW."LedgerId";
                    IF subject IS NULL THEN RAISE EXCEPTION 'resource_not_found'; END IF;
                    IF (NEW."Role" = 'SEAFARER') <> (NEW."SignerPersonId" = subject) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ActorId" AND p."PersonId" = NEW."SignerPersonId"
                        AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    -- NP-04: a master signature names the Master appointment it was given under; a seafarer signature names none.
                    IF NEW."Role" = 'MASTER' AND (NEW."AuthorityId" IS NULL OR NEW."AuthorityRoleId" IS NULL OR NEW."AuthorityHash" IS NULL OR NEW."AuthorityHash" !~ '^[0-9A-Fa-f]{64}$')
                       OR NEW."Role" <> 'MASTER' AND (NEW."AuthorityId" IS NOT NULL OR NEW."AuthorityRoleId" IS NOT NULL OR NEW."AuthorityHash" IS NOT NULL) THEN RAISE EXCEPTION 'master_appointment_required'; END IF;
                    RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The appointment a master signed under is part of the attributed record: going back would drop it. Stop first.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM crew."RestSignatures" WHERE "AuthorityId" IS NOT NULL) THEN RAISE EXCEPTION 'rest_signature_authority_rollback_refused: master signatures with appointments exist' USING ERRCODE='55000'; END IF;
                END $$;
                """);
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.rest_signature_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE subject uuid;
                BEGIN
                    SELECT l."PersonId" INTO subject FROM crew."DutyLedgers" l WHERE l."TenantId" = NEW."TenantId" AND l."Id" = NEW."LedgerId";
                    IF subject IS NULL THEN RAISE EXCEPTION 'resource_not_found'; END IF;
                    IF (NEW."Role" = 'SEAFARER') <> (NEW."SignerPersonId" = subject) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ActorId" AND p."PersonId" = NEW."SignerPersonId"
                        AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    RETURN NEW;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "CK_ReportSchedule_Shape",
                schema: "config",
                table: "ReportSchedules");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.DropColumn(
                name: "AuthorityHash",
                schema: "crew",
                table: "RestSignatures");

            migrationBuilder.DropColumn(
                name: "AuthorityId",
                schema: "crew",
                table: "RestSignatures");

            migrationBuilder.DropColumn(
                name: "AuthorityRoleId",
                schema: "crew",
                table: "RestSignatures");

            migrationBuilder.DropColumn(
                name: "ConsecutiveFailures",
                schema: "config",
                table: "ReportSchedules");

            migrationBuilder.DropColumn(
                name: "PausedAt",
                schema: "config",
                table: "ReportSchedules");

            migrationBuilder.DropColumn(
                name: "PausedReason",
                schema: "config",
                table: "ReportSchedules");

            migrationBuilder.DropColumn(
                name: "RetryAt",
                schema: "config",
                table: "ReportSchedules");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReportSchedule_Shape",
                schema: "config",
                table: "ReportSchedules",
                sql: "\"Revision\">0 AND \"Cadence\" IN ('DAILY','WEEKLY','MONTHLY') AND \"MinuteOfDay\" BETWEEN 0 AND 1439 AND (\"Cadence\"='WEEKLY')=(\"Weekday\" IS NOT NULL) AND (\"Weekday\" IS NULL OR \"Weekday\" BETWEEN 1 AND 7) AND (\"Cadence\"='MONTHLY')=(\"MonthDay\" IS NOT NULL) AND (\"MonthDay\" IS NULL OR \"MonthDay\" BETWEEN 1 AND 28)");

            // Company rules of the new kind are kept when going back: the older list holds for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" + "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE','DRILL_INTERVAL_RULE','TUG_JOB_CLOSURE_RULE','RECORD_BOOK_CODES','LOADLINE_METHODS','PTW_WORK_TYPES','PTW_GAS_LIMITS','IDEA_EVALUATION_METHOD','RISK_REVIEW_INTERVAL','CYBER_INVENTORY_RULE','SMS_REVIEW_INTERVAL','TUG_WEATHER_LIMITS','CREW_REST_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)" + ") NOT VALID;");
        }
    }
}
