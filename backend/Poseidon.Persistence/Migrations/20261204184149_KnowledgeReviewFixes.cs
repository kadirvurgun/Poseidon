using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class KnowledgeReviewFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ValueMeasurement_State",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LearningCardStep_Action",
                schema: "hse",
                table: "LearningCardSteps");

            migrationBuilder.DropIndex(
                name: "IX_CargoReviews_TenantId_ObservationId",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.AddColumn<string>(
                name: "ReplaceReason",
                schema: "governance",
                table: "ValueMeasurements",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Replaces",
                schema: "governance",
                table: "ValueMeasurements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "FollowUpDue",
                schema: "hse",
                table: "LearningCardSteps",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ValueMeasurements_TenantId_Replaces",
                schema: "governance",
                table: "ValueMeasurements",
                columns: new[] { "TenantId", "Replaces" });

            migrationBuilder.CreateIndex(
                name: "UX_ValueMeasurement_Baseline",
                schema: "governance",
                table: "ValueMeasurements",
                columns: new[] { "TenantId", "Measure", "Mode" },
                unique: true,
                filter: "\"State\" = 'CONFIRMED' AND \"Phase\" = 'BASELINE'");

            migrationBuilder.CreateIndex(
                name: "UX_ValueMeasurement_Confirmed",
                schema: "governance",
                table: "ValueMeasurements",
                columns: new[] { "TenantId", "Measure", "Mode", "Phase", "PeriodStart" },
                unique: true,
                filter: "\"State\" = 'CONFIRMED'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ValueMeasurement_State",
                schema: "governance",
                table: "ValueMeasurements",
                sql: "\"Measure\" IN ('TASK_SUCCESS','EVIDENCE_SEARCH_TIME','DUPLICATE_ENTRY','EVIDENCE_COMPLETENESS','READINESS_ACCURACY','OFFLINE_SUCCESS','AI_CORRECTION','ADOPTION') AND \"Mode\" IN ('SHIP','TUG') AND \"Phase\" IN ('BASELINE','CURRENT') AND \"State\" IN ('RECORDED','CONFIRMED','REJECTED','REPLACED') AND \"PeriodEnd\">\"PeriodStart\" AND \"Sample\">=0 AND (\"Value\" IS NULL OR \"Value\">=0 AND \"Sample\">0) AND char_length(\"Reference\")>0 AND (\"State\"='RECORDED')=(\"ReviewedBy\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewedAt\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewReason\" IS NULL) AND (\"ReviewedBy\" IS NULL OR \"ReviewedBy\"<>\"ActorId\") AND (\"State\" NOT IN ('CONFIRMED','REPLACED') OR \"Value\" IS NOT NULL) AND (\"Replaces\" IS NULL)=(\"ReplaceReason\" IS NULL) AND \"Replaces\" IS DISTINCT FROM \"Id\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LearningCardStep_Action",
                schema: "hse",
                table: "LearningCardSteps",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','APPROVED','PUBLISHED','WITHDRAWN') AND \"Action\" IN ('SAVE','SUBMIT','APPROVE_CONTENT','APPROVE_PRIVACY','RETURN','PUBLISH','WITHDRAW','PLAN_FOLLOW_UP','VERIFY_FOLLOW_UP') AND (\"Action\"='SAVE')=(\"ContentJson\" IS NOT NULL) AND (\"Action\" IN ('SAVE','SUBMIT') OR \"Reason\" IS NOT NULL) AND (\"Action\"='PLAN_FOLLOW_UP')=(\"FollowUpDue\" IS NOT NULL) AND (\"Action\"='VERIFY_FOLLOW_UP')=(\"Result\" IS NOT NULL) AND (\"Result\" IS NULL OR \"Result\" IN ('EFFECTIVE','NOT_EFFECTIVE','INCONCLUSIVE'))");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_ObservationId",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "ObservationId" },
                filter: "\"ObservationId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_ValueMeasurement_Replaces",
                schema: "governance",
                table: "ValueMeasurements",
                columns: new[] { "TenantId", "Replaces" },
                principalSchema: "governance",
                principalTable: "ValueMeasurements",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                -- A review also names the right version of the rule, and an acceptance can be taken back but never given a second time.
                CREATE OR REPLACE FUNCTION cargo.guard_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF cargo.wrote_case(NEW."TenantId",NEW."CaseId",NEW."ActorId") OR NEW."ObservationId" IS NOT NULL AND EXISTS (
                    SELECT 1 FROM cargo."CargoObservations" o WHERE o."TenantId"=NEW."TenantId" AND o."CaseId"=NEW."CaseId" AND o."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'The reviewing account wrote this cargo declaration or observed for it' USING ERRCODE='23514'; END IF;
                  IF NEW."RuleId" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM config."CompanyRules" r WHERE r."TenantId"=NEW."TenantId" AND r."Id"=NEW."RuleId" AND r."Revision"=NEW."RuleRevision" AND r."Kind"='CARGO_RULE_SET' AND r."State"='APPROVED')
                  THEN RAISE EXCEPTION 'The cargo rule set is not approved' USING ERRCODE='23514'; END IF;
                  IF NEW."Result" IN ('PASS','NOT_APPLICABLE') AND NOT EXISTS (SELECT 1 FROM cargo."CargoObservations" o WHERE o."TenantId"=NEW."TenantId" AND o."CaseId"=NEW."CaseId" AND o."Id"=NEW."ObservationId"
                    AND (NEW."Result"='PASS' AND o."Outcome" IN ('PASS','CORRECT') OR NEW."Result"='NOT_APPLICABLE' AND o."Outcome"='NOT_APPLICABLE'))
                  THEN RAISE EXCEPTION 'The observation does not report this result' USING ERRCODE='23514'; END IF;
                  IF NEW."ObservationId" IS NOT NULL AND EXISTS (SELECT 1 FROM cargo."CargoReviews" r WHERE r."TenantId"=NEW."TenantId" AND r."ObservationId"=NEW."ObservationId") AND (NEW."Result" IN ('PASS','NOT_APPLICABLE') OR
                    (SELECT r."Result" FROM cargo."CargoReviews" r WHERE r."TenantId"=NEW."TenantId" AND r."ObservationId"=NEW."ObservationId" ORDER BY r."Revision" DESC LIMIT 1) NOT IN ('PASS','NOT_APPLICABLE'))
                  THEN RAISE EXCEPTION 'A reviewed observation can only lose its acceptance' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                -- A confirmed value changes only when another measurement that names it takes its place.
                CREATE OR REPLACE FUNCTION governance.guard_value_measurement() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' THEN RAISE EXCEPTION 'A recorded measurement is immutable' USING ERRCODE='55000'; END IF;
                  IF TG_OP='UPDATE' AND NOT (
                       OLD."State"='RECORDED' AND NEW."State" IN ('CONFIRMED','REJECTED') AND (to_jsonb(NEW)-'State'-'ReviewedBy'-'ReviewedAt'-'ReviewReason') IS NOT DISTINCT FROM (to_jsonb(OLD)-'State'-'ReviewedBy'-'ReviewedAt'-'ReviewReason')
                    OR OLD."State"='CONFIRMED' AND NEW."State"='REPLACED' AND (to_jsonb(NEW)-'State') IS NOT DISTINCT FROM (to_jsonb(OLD)-'State')
                       AND EXISTS (SELECT 1 FROM governance."ValueMeasurements" n WHERE n."TenantId"=NEW."TenantId" AND n."Replaces"=NEW."Id" AND n."State"='RECORDED'))
                  THEN RAISE EXCEPTION 'A recorded measurement is immutable' USING ERRCODE='55000'; END IF;
                  IF TG_OP='INSERT' AND NOT EXISTS (SELECT 1 FROM config."CompanyRules" c WHERE c."TenantId"=NEW."TenantId" AND c."Id"=NEW."RuleId" AND c."Revision"=NEW."RuleRevision" AND c."Kind"='CUSTOMER_VALUE_METHOD' AND c."State"='APPROVED')
                  THEN RAISE EXCEPTION 'A measurement needs the approved method' USING ERRCODE='23514'; END IF;
                  IF TG_OP='INSERT' AND (NEW."State"<>'RECORDED' OR NEW."Replaces" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM governance."ValueMeasurements" o WHERE o."TenantId"=NEW."TenantId" AND o."Id"=NEW."Replaces" AND o."State"='CONFIRMED'
                       AND o."Measure"=NEW."Measure" AND o."Mode"=NEW."Mode" AND o."Phase"=NEW."Phase" AND (NEW."Phase"='BASELINE' OR o."PeriodStart"=NEW."PeriodStart")))
                  THEN RAISE EXCEPTION 'A measurement starts unreviewed and replaces only the confirmed value of the same place' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER value_measurement_truncate BEFORE TRUNCATE ON governance."ValueMeasurements" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ValueMeasurement_Replaces",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropIndex(
                name: "IX_ValueMeasurements_TenantId_Replaces",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropIndex(
                name: "UX_ValueMeasurement_Baseline",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropIndex(
                name: "UX_ValueMeasurement_Confirmed",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ValueMeasurement_State",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_LearningCardStep_Action",
                schema: "hse",
                table: "LearningCardSteps");

            migrationBuilder.DropIndex(
                name: "IX_CargoReviews_TenantId_ObservationId",
                schema: "cargo",
                table: "CargoReviews");

            migrationBuilder.DropColumn(
                name: "ReplaceReason",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropColumn(
                name: "Replaces",
                schema: "governance",
                table: "ValueMeasurements");

            migrationBuilder.DropColumn(
                name: "FollowUpDue",
                schema: "hse",
                table: "LearningCardSteps");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ValueMeasurement_State",
                schema: "governance",
                table: "ValueMeasurements",
                sql: "\"Measure\" IN ('TASK_SUCCESS','EVIDENCE_SEARCH_TIME','DUPLICATE_ENTRY','EVIDENCE_COMPLETENESS','READINESS_ACCURACY','OFFLINE_SUCCESS','AI_CORRECTION','ADOPTION') AND \"Mode\" IN ('SHIP','TUG') AND \"Phase\" IN ('BASELINE','CURRENT') AND \"State\" IN ('RECORDED','CONFIRMED','REJECTED') AND \"PeriodEnd\">\"PeriodStart\" AND \"Sample\">=0 AND (\"Value\" IS NULL OR \"Value\">=0 AND \"Sample\">0) AND char_length(\"Reference\")>0 AND (\"State\"='RECORDED')=(\"ReviewedBy\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewedAt\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewReason\" IS NULL) AND (\"ReviewedBy\" IS NULL OR \"ReviewedBy\"<>\"ActorId\") AND (\"State\"<>'CONFIRMED' OR \"Value\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_LearningCardStep_Action",
                schema: "hse",
                table: "LearningCardSteps",
                sql: "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','APPROVED','PUBLISHED','WITHDRAWN') AND \"Action\" IN ('SAVE','SUBMIT','APPROVE_CONTENT','APPROVE_PRIVACY','RETURN','PUBLISH','WITHDRAW','PLAN_FOLLOW_UP','VERIFY_FOLLOW_UP') AND (\"Action\"='SAVE')=(\"ContentJson\" IS NOT NULL) AND (\"Action\" IN ('SAVE','SUBMIT') OR \"Reason\" IS NOT NULL) AND (\"Action\"='VERIFY_FOLLOW_UP')=(\"Result\" IS NOT NULL) AND (\"Result\" IS NULL OR \"Result\" IN ('EFFECTIVE','NOT_EFFECTIVE','INCONCLUSIVE'))");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_ObservationId",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "ObservationId" },
                unique: true,
                filter: "\"ObservationId\" IS NOT NULL");

            migrationBuilder.Sql("""
                DROP TRIGGER value_measurement_truncate ON governance."ValueMeasurements";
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
                CREATE OR REPLACE FUNCTION governance.guard_value_measurement() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' OR TG_OP='UPDATE' AND (OLD."State"<>'RECORDED' OR
                     (to_jsonb(NEW)-'State'-'ReviewedBy'-'ReviewedAt'-'ReviewReason') IS DISTINCT FROM (to_jsonb(OLD)-'State'-'ReviewedBy'-'ReviewedAt'-'ReviewReason'))
                  THEN RAISE EXCEPTION 'A recorded measurement is immutable' USING ERRCODE='55000'; END IF;
                  IF TG_OP='INSERT' AND NOT EXISTS (SELECT 1 FROM config."CompanyRules" c WHERE c."TenantId"=NEW."TenantId" AND c."Id"=NEW."RuleId" AND c."Revision"=NEW."RuleRevision" AND c."Kind"='CUSTOMER_VALUE_METHOD' AND c."State"='APPROVED')
                  THEN RAISE EXCEPTION 'A measurement needs the approved method' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
        }
    }
}
