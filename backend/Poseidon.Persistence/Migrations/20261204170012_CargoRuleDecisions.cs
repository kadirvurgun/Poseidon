using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CargoRuleDecisions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.DropIndex(
                name: "IX_CargoReviews_TenantId_CaseId_VersionNo",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CargoReview_Values",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CargoObservation_Values",
                schema: "cargo",
                table: "CargoObservations");

            migrationBuilder.AddColumn<string>(
                name: "AnswersJson",
                schema: "cargo",
                table: "CargoReviews",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleId",
                schema: "cargo",
                table: "CargoReviews",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RuleRevision",
                schema: "cargo",
                table: "CargoReviews",
                type: "bigint",
                nullable: true);

            // Company rules are kept when going back and forth, also kinds this step does not know. Wave8CompanyRuleKinds checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_CaseId_VersionNo",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "CaseId", "VersionNo" },
                filter: "\"ObservationId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_RuleId",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CargoReview_Values",
                schema: "cargo",
                table: "CargoReviews",
                sql: "(\"ObservationId\" IS NULL AND \"Result\" IN ('VERIFIED','REJECTED','INCONCLUSIVE') OR \"ObservationId\" IS NOT NULL AND \"Result\" IN ('UNKNOWN','FAIL','PASS','NOT_APPLICABLE')) AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Reason\")>=10 AND (\"Result\" IN ('VERIFIED','PASS','NOT_APPLICABLE'))=(\"RuleId\" IS NOT NULL) AND (\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL) AND (\"RuleId\" IS NULL)=(\"AnswersJson\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CargoObservation_Values",
                schema: "cargo",
                table: "CargoObservations",
                sql: "(\"Kind\"='SEGREGATION' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS','NOT_APPLICABLE') OR \"Kind\"='MARKING' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','INCORRECT','CORRECT','NOT_APPLICABLE') OR \"Kind\"='COMPATIBILITY' AND \"Outcome\" IN ('UNKNOWN','REVIEW','FAIL','PASS','NOT_APPLICABLE') OR \"Kind\"='EVIDENCE_COMPLETENESS' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS','NOT_APPLICABLE') OR \"Kind\"='CREW_COMPETENCE' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS','NOT_APPLICABLE') OR \"Kind\"='EQUIPMENT' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS','NOT_APPLICABLE') OR \"Kind\"='BULK_CONDITION' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS','NOT_APPLICABLE') OR \"Kind\"='GRAIN_PLAN' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS','NOT_APPLICABLE')) AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Description\")>=10 AND \"Supersedes\" IS DISTINCT FROM \"Id\"");

            migrationBuilder.AddForeignKey(
                name: "FK_CargoReview_Rule",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "RuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // A positive decision needs the company rule set in force, and it can only accept what the observation itself reported.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION cargo.guard_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF cargo.wrote_case(NEW."TenantId",NEW."CaseId",NEW."ActorId") OR NEW."ObservationId" IS NOT NULL AND EXISTS (
                    SELECT 1 FROM cargo."CargoObservations" o WHERE o."TenantId"=NEW."TenantId" AND o."CaseId"=NEW."CaseId" AND o."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'The reviewing account wrote this cargo declaration or observed for it' USING ERRCODE='23514'; END IF;
                  IF NEW."RuleId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM config."CompanyRules" r WHERE r."TenantId"=NEW."TenantId" AND r."Id"=NEW."RuleId" AND r."Kind"='CARGO_RULE_SET' AND r."State"='APPROVED')
                  THEN RAISE EXCEPTION 'The cargo rule set is not approved' USING ERRCODE='23514'; END IF;
                  IF NEW."Result" IN ('PASS','NOT_APPLICABLE') AND NOT EXISTS (SELECT 1 FROM cargo."CargoObservations" o WHERE o."TenantId"=NEW."TenantId" AND o."CaseId"=NEW."CaseId" AND o."Id"=NEW."ObservationId"
                    AND (NEW."Result"='PASS' AND o."Outcome" IN ('PASS','CORRECT') OR NEW."Result"='NOT_APPLICABLE' AND o."Outcome"='NOT_APPLICABLE'))
                  THEN RAISE EXCEPTION 'The observation does not report this result' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION cargo.guard_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF cargo.wrote_case(NEW."TenantId",NEW."CaseId",NEW."ActorId") OR NEW."ObservationId" IS NOT NULL AND EXISTS (
                    SELECT 1 FROM cargo."CargoObservations" o WHERE o."TenantId"=NEW."TenantId" AND o."CaseId"=NEW."CaseId" AND o."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'The reviewing account wrote this cargo declaration or observed for it' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_CargoReview_Rule",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.DropIndex(
                name: "IX_CargoReviews_TenantId_CaseId_VersionNo",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropIndex(
                name: "IX_CargoReviews_TenantId_RuleId",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CargoReview_Values",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CargoObservation_Values",
                schema: "cargo",
                table: "CargoObservations");

            migrationBuilder.DropColumn(
                name: "AnswersJson",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropColumn(
                name: "RuleId",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropColumn(
                name: "RuleRevision",
                schema: "cargo",
                table: "CargoReviews");

            // Company rules are kept when going back and forth, also kinds this step does not know. Wave8CompanyRuleKinds checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_CaseId_VersionNo",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "CaseId", "VersionNo" },
                unique: true,
                filter: "\"ObservationId\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CargoReview_Values",
                schema: "cargo",
                table: "CargoReviews",
                sql: "(\"ObservationId\" IS NULL AND \"Result\" IN ('REJECTED','INCONCLUSIVE') OR \"ObservationId\" IS NOT NULL AND \"Result\" IN ('UNKNOWN','FAIL')) AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Reason\")>=10");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CargoObservation_Values",
                schema: "cargo",
                table: "CargoObservations",
                sql: "(\"Kind\"='SEGREGATION' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS') OR \"Kind\"='MARKING' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','INCORRECT','CORRECT') OR \"Kind\"='COMPATIBILITY' AND \"Outcome\" IN ('UNKNOWN','REVIEW','FAIL','PASS') OR \"Kind\"='EVIDENCE_COMPLETENESS' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='CREW_COMPETENCE' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='EQUIPMENT' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='BULK_CONDITION' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='GRAIN_PLAN' AND \"Outcome\" IN ('UNKNOWN')) AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Description\")>=10 AND \"Supersedes\" IS DISTINCT FROM \"Id\"");
        }
    }
}
