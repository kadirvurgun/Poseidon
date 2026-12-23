using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Wave7QaGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrPersonAccount",
                schema: "hr",
                table: "PersonAccounts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrPersonAccount",
                schema: "hr",
                table: "PersonAccounts",
                sql: "\"State\" IN ('Proposed','Active','Ended','Cancelled') AND cardinality(\"Authors\") > 0 AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" IN ('Active','Ended')) = (\"ApprovedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\")) AND \"ApprovedBy\" <> \"AccountId\"::text) AND (\"EndedBy\" IS NULL) = (\"EndedAt\" IS NULL) AND (\"State\" = 'Ended') = (\"EndedBy\" IS NOT NULL) AND (\"EndedBy\" IS NULL OR \"EndedBy\" <> \"AccountId\"::text)");

            // The votes, the events of a run and the events of an exchange are history for every writer, not only for the application.
            migrationBuilder.Sql("""
                CREATE TRIGGER workflow_event_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON workflow."InstanceEvents" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE TRIGGER integration_run_event_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON integration."RunEvents" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE FUNCTION workflow.guard_task() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' OR OLD."State"<>'OPEN' OR (OLD."TenantId",OLD."Id",OLD."InstanceId",OLD."NodeId",OLD."Step",OLD."AssigneeId") IS DISTINCT FROM (NEW."TenantId",NEW."Id",NEW."InstanceId",NEW."NodeId",NEW."Step",NEW."AssigneeId")
                  THEN RAISE EXCEPTION 'A given vote and an ended task are immutable' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER workflow_task_guard BEFORE UPDATE OR DELETE ON workflow."Tasks" FOR EACH ROW EXECUTE FUNCTION workflow.guard_task();
                CREATE TRIGGER workflow_task_truncate BEFORE TRUNCATE ON workflow."Tasks" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();

                CREATE OR REPLACE FUNCTION governance.guard_review_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action"='REVIEW' AND (
                     EXISTS (SELECT 1 FROM governance."ManagementReviewItems" i WHERE i."TenantId"=NEW."TenantId" AND i."ReviewId"=NEW."ReviewId" AND i."Kind"=NEW."Target" AND i."ItemKey"=NEW."ItemKey" AND i."ActorId"=NEW."ActorId") OR
                     EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"=NEW."Target" AND s."ItemKey"=NEW."ItemKey" AND s."Action"='SUBMIT' AND s."ActorId"=NEW."ActorId")) OR
                     NEW."Action" IN ('VERIFY','EVALUATE') AND EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"='COMMITMENT' AND s."ItemKey"=NEW."ItemKey" AND
                       s."ItemRevision"=NEW."ItemRevision" AND s."CommitmentKey"=NEW."CommitmentKey" AND s."Action" IN ('ACCEPT','COMPLETE') AND s."ActorId"=NEW."ActorId")
                     OR NEW."Action" IN ('CLOSE','CANCEL') AND NEW."Target"='COMMITMENT' AND EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"='COMMITMENT' AND s."ItemKey"=NEW."ItemKey" AND
                       s."ItemRevision"=NEW."ItemRevision" AND s."CommitmentKey"=NEW."CommitmentKey" AND s."Action" IN ('ACCEPT','COMPLETE') AND s."ActorId"=NEW."ActorId")
                     OR NEW."Action" IN ('VERIFY','EVALUATE','CLOSE','CANCEL') AND NEW."Target"='COMMITMENT' AND EXISTS (SELECT 1 FROM governance."ManagementReviewItems" i, jsonb_array_elements(i."ContentJson"::jsonb->'commitments') c
                       WHERE i."TenantId"=NEW."TenantId" AND i."ReviewId"=NEW."ReviewId" AND i."Kind"='DECISION' AND i."ItemKey"=NEW."ItemKey" AND i."ItemRevision"=NEW."ItemRevision" AND c->>'key'=NEW."CommitmentKey" AND c->>'ownerId'=NEW."ActorId"::text)
                     OR NEW."Action"='CLOSE' AND NEW."Target"='REVIEW' AND (
                       EXISTS (SELECT 1 FROM governance."ManagementReviewItems" i WHERE i."TenantId"=NEW."TenantId" AND i."ReviewId"=NEW."ReviewId" AND i."ActorId"=NEW."ActorId") OR
                       EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Action"='SUBMIT' AND s."ActorId"=NEW."ActorId"))
                     OR NEW."Action"='REVIEW' AND NEW."Target"='MINUTES' AND EXISTS (SELECT 1 FROM governance."ManagementReviewFacts" f WHERE f."TenantId"=NEW."TenantId" AND f."ReviewId"=NEW."ReviewId" AND f."Kind"='ATTENDANCE' AND f."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'Nobody decides on their own text or work' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER workflow_event_immutable ON workflow."InstanceEvents"; DROP TRIGGER integration_run_event_immutable ON integration."RunEvents"; DROP TRIGGER workflow_task_truncate ON workflow."Tasks";
                DROP FUNCTION workflow.guard_task() CASCADE;

                CREATE OR REPLACE FUNCTION governance.guard_review_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action"='REVIEW' AND (
                     EXISTS (SELECT 1 FROM governance."ManagementReviewItems" i WHERE i."TenantId"=NEW."TenantId" AND i."ReviewId"=NEW."ReviewId" AND i."Kind"=NEW."Target" AND i."ItemKey"=NEW."ItemKey" AND i."ActorId"=NEW."ActorId") OR
                     EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"=NEW."Target" AND s."ItemKey"=NEW."ItemKey" AND s."Action"='SUBMIT' AND s."ActorId"=NEW."ActorId")) OR
                     NEW."Action" IN ('VERIFY','EVALUATE') AND EXISTS (SELECT 1 FROM governance."ManagementReviewSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."ReviewId"=NEW."ReviewId" AND s."Target"='COMMITMENT' AND s."ItemKey"=NEW."ItemKey" AND
                       s."ItemRevision"=NEW."ItemRevision" AND s."CommitmentKey"=NEW."CommitmentKey" AND s."Action" IN ('ACCEPT','COMPLETE') AND s."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'Nobody decides on their own text or work' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrPersonAccount",
                schema: "hr",
                table: "PersonAccounts");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrPersonAccount",
                schema: "hr",
                table: "PersonAccounts",
                sql: "\"State\" IN ('Proposed','Active','Ended','Cancelled') AND cardinality(\"Authors\") > 0 AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" IN ('Active','Ended')) = (\"ApprovedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\")) AND \"ApprovedBy\" <> \"AccountId\"::text) AND (\"EndedBy\" IS NULL) = (\"EndedAt\" IS NULL) AND (\"State\" = 'Ended') = (\"EndedBy\" IS NOT NULL)");
        }
    }
}
