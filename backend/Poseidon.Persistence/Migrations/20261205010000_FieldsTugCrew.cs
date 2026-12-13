using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FieldsTugCrew : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TugJob_State",
                schema: "tug",
                table: "Jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TugJobRevision_State",
                schema: "tug",
                table: "JobRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewCompetenceRequirement_Values",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewCompetenceRecord_Values",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                schema: "tug",
                table: "Jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ActorId",
                schema: "tug",
                table: "JobRevisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompanyStandardReference",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveFrom",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveTo",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Owner",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegulatoryReference",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RenewalRule",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequiredLevel",
                schema: "crew",
                table: "CompetenceRequirements",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssessmentMethod",
                schema: "crew",
                table: "CompetenceRecords",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CurrentLevel",
                schema: "crew",
                table: "CompetenceRecords",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DevelopmentAction",
                schema: "crew",
                table: "CompetenceRecords",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EvidenceId",
                schema: "crew",
                table: "CompetenceRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceKind",
                schema: "crew",
                table: "CompetenceRecords",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "EvidenceRevision",
                schema: "crew",
                table: "CompetenceRecords",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                schema: "crew",
                table: "CompetenceRecords",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ObjectiveEvidence",
                schema: "crew",
                table: "CompetenceRecords",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvaluationCriteria",
                schema: "crew",
                table: "CompetenceDefinitionRevisions",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Knowledge",
                schema: "crew",
                table: "CompetenceDefinitionRevisions",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DecisionReason",
                schema: "tug",
                table: "AssignmentProposals",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DistanceNm",
                schema: "tug",
                table: "AssignmentProposals",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EtaMinutes",
                schema: "tug",
                table: "AssignmentProposals",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EtaSource",
                schema: "tug",
                table: "AssignmentProposals",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerRole",
                schema: "tug",
                table: "AssignmentProposals",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "JobClosures",
                schema: "tug",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    JobRevision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: false),
                    AnswersJson = table.Column<string>(type: "text", nullable: false),
                    ExecutionsJson = table.Column<string>(type: "text", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobClosures", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_TugJobClosure_State", "\"Sequence\" > 0 AND \"JobRevision\" > 0 AND \"RuleRevision\" > 0 AND \"Action\" IN ('REQUEST', 'CLOSE', 'RETURN', 'WITHDRAW') AND (\"Action\" = 'REQUEST') = (\"Outcome\" IS NOT NULL) AND (\"Action\" = 'REQUEST') = (\"Note\" IS NOT NULL) AND (\"Action\" <> 'REQUEST') = (\"Reason\" IS NOT NULL) AND (\"Outcome\" IS NULL OR \"Outcome\" IN ('COMPLETED', 'ABORTED')) AND \"ActorId\" <> '00000000-0000-0000-0000-000000000000'::uuid AND (\"Action\" NOT IN ('CLOSE', 'RETURN') OR position(\"ActorId\"::text in \"AuthorsJson\") = 0)");
                    table.ForeignKey(
                        name: "FK_JobClosures_CompanyRules_TenantId_RuleId",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_JobClosures_JobRevisions_TenantId_VesselId_JobId_JobRevision",
                        columns: x => new { x.TenantId, x.VesselId, x.JobId, x.JobRevision },
                        principalSchema: "tug",
                        principalTable: "JobRevisions",
                        principalColumns: new[] { "TenantId", "VesselId", "JobId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TugJob_State",
                schema: "tug",
                table: "Jobs",
                sql: "\"Status\" IN ('Draft', 'Submitted', 'Cancelled', 'Closed') AND (\"Status\" = 'Closed') = (\"ClosedAt\" IS NOT NULL) AND (\"Status\" <> 'Submitted' OR \"SubmittedAt\" IS NOT NULL) AND (\"Status\" <> 'Cancelled' OR \"CancelledAt\" IS NOT NULL AND \"CancelReason\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TugJobRevision_State",
                schema: "tug",
                table: "JobRevisions",
                sql: "\"JobState\" IN ('Draft', 'Submitted', 'Cancelled', 'Closed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CrewCompetenceRequirement_Values",
                schema: "crew",
                table: "CompetenceRequirements",
                sql: "\"RequirementType\" IN ('CERTIFICATE','ENDORSEMENT','MEDICAL','TRAINING','COMPETENCE','FAMILIARIZATION') AND \"Status\" IN ('ACTIVE','RETIRED') AND (\"ValidityMonths\" IS NULL OR \"ValidityMonths\" BETWEEN 1 AND 240) AND \"Revision\">0 AND (\"EffectiveFrom\" IS NULL OR \"EffectiveTo\" IS NULL OR \"EffectiveTo\">=\"EffectiveFrom\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CrewCompetenceRecord_Values",
                schema: "crew",
                table: "CompetenceRecords",
                sql: "\"Kind\" IN ('TRAINING_COMPLETION','FAMILIARIZATION','COMPETENCE_ASSESSMENT') AND \"Revision\">0 AND (\"ValidUntil\" IS NULL OR \"CompletedOn\" IS NULL OR \"ValidUntil\">=\"CompletedOn\") AND (\"AssessmentMethod\" IS NULL OR \"AssessmentMethod\" IN ('OBSERVED_TASK','SIMULATOR','DRILL','ORAL','WRITTEN','DOCUMENT_REVIEW')) AND (\"EvidenceKind\" IS NULL AND \"EvidenceId\" IS NULL AND \"EvidenceRevision\" IS NULL OR \"EvidenceKind\" IS NOT NULL AND \"EvidenceKind\" IN ('EVIDENCE','CONTROLLED_DOCUMENT') AND \"EvidenceId\" IS NOT NULL AND \"EvidenceRevision\" IS NOT NULL AND \"EvidenceRevision\">0)");

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','TUG_JOB_CLOSURE_RULE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_AssignmentProposals_TenantId_VesselId_OwnerRole",
                schema: "tug",
                table: "AssignmentProposals",
                columns: new[] { "TenantId", "VesselId", "OwnerRole" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_TugAssignmentProposal_Transit",
                schema: "tug",
                table: "AssignmentProposals",
                sql: "(\"DistanceNm\" IS NULL OR \"DistanceNm\" >= 0) AND (\"EtaMinutes\" IS NULL OR \"EtaMinutes\" BETWEEN 0 AND 43200) AND (\"DistanceNm\" IS NULL AND \"EtaMinutes\" IS NULL) = (\"EtaSource\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_JobClosures_TenantId_RuleId",
                schema: "tug",
                table: "JobClosures",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_JobClosures_TenantId_VesselId_JobId_JobRevision",
                schema: "tug",
                table: "JobClosures",
                columns: new[] { "TenantId", "VesselId", "JobId", "JobRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_JobClosures_TenantId_VesselId_JobId_Sequence",
                schema: "tug",
                table: "JobClosures",
                columns: new[] { "TenantId", "VesselId", "JobId", "Sequence" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AssignmentProposals_Owners_TenantId_VesselId_OwnerRole",
                schema: "tug",
                table: "AssignmentProposals",
                columns: new[] { "TenantId", "VesselId", "OwnerRole" },
                principalSchema: "tug",
                principalTable: "Owners",
                principalColumns: new[] { "TenantId", "VesselId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Closing a tug job: the steps are history, the order of the steps holds in the database, and a closed job never changes.
            // Signing off a competence record: nobody who saved any version of the record.
            migrationBuilder.Sql("""
                CREATE TRIGGER tug_job_closure_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON tug."JobClosures" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE FUNCTION tug.guard_job_closure() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE last_sequence bigint; last_action text; last_actor uuid;
                BEGIN
                  SELECT c."Sequence", c."Action", c."ActorId" INTO last_sequence, last_action, last_actor FROM tug."JobClosures" c
                    WHERE c."TenantId"=NEW."TenantId" AND c."VesselId"=NEW."VesselId" AND c."JobId"=NEW."JobId" ORDER BY c."Sequence" DESC LIMIT 1;
                  IF NEW."Sequence"<>COALESCE(last_sequence,0)+1 OR (NEW."Action"='REQUEST')=(COALESCE(last_action,'')='REQUEST') OR COALESCE(last_action,'')='CLOSE' OR
                     NOT EXISTS (SELECT 1 FROM tug."Jobs" j WHERE j."TenantId"=NEW."TenantId" AND j."VesselId"=NEW."VesselId" AND j."Id"=NEW."JobId" AND j."Status"='Submitted' AND j."Revision"=NEW."JobRevision")
                  THEN RAISE EXCEPTION 'Closing steps follow one another on the current version of a submitted job' USING ERRCODE='55000'; END IF;
                  IF NEW."Action"='WITHDRAW' AND NEW."ActorId"<>last_actor THEN RAISE EXCEPTION 'Only the person who asked takes the request back' USING ERRCODE='42501'; END IF;
                  IF NEW."Action" IN ('CLOSE','RETURN') AND (
                     EXISTS (SELECT 1 FROM tug."JobRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."VesselId"=NEW."VesselId" AND r."JobId"=NEW."JobId" AND r."ActorId"=NEW."ActorId") OR
                     EXISTS (SELECT 1 FROM core."CommandReceipts" r WHERE r."TenantId"=NEW."TenantId" AND r."ResourceId"=NEW."JobId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('TugSave','TugSubmit','TugCancel')) OR
                     EXISTS (SELECT 1 FROM tug."JobClosures" c WHERE c."TenantId"=NEW."TenantId" AND c."VesselId"=NEW."VesselId" AND c."JobId"=NEW."JobId" AND c."Action"='REQUEST' AND c."ActorId"=NEW."ActorId") OR
                     EXISTS (SELECT 1 FROM tug."TowageExecutions" e WHERE e."TenantId"=NEW."TenantId" AND e."VesselId"=NEW."VesselId" AND e."JobId"=NEW."JobId" AND (e."StartedBy"=NEW."ActorId" OR e."EndedBy"=NEW."ActorId")))
                  THEN RAISE EXCEPTION 'A person who worked on the job does not decide about closing it' USING ERRCODE='42501'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER tug_job_closure_guard BEFORE INSERT ON tug."JobClosures" FOR EACH ROW EXECUTE FUNCTION tug.guard_job_closure();
                CREATE FUNCTION tug.guard_closed_job() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' THEN
                    IF OLD."Status"='Closed' THEN RAISE EXCEPTION 'A closed job is immutable' USING ERRCODE='55000'; END IF;
                    RETURN OLD;
                  END IF;
                  IF TG_OP='INSERT' THEN
                    IF NEW."Status"='Closed' THEN RAISE EXCEPTION 'A job is closed only by its closing step' USING ERRCODE='55000'; END IF;
                    RETURN NEW;
                  END IF;
                  IF OLD."Status"='Closed' THEN RAISE EXCEPTION 'A closed job is immutable' USING ERRCODE='55000'; END IF;
                  IF NEW."Status"='Closed' AND (OLD."Status"<>'Submitted' OR NEW."Revision"<>OLD."Revision"+1 OR
                     COALESCE((SELECT c."Action" FROM tug."JobClosures" c WHERE c."TenantId"=OLD."TenantId" AND c."VesselId"=OLD."VesselId" AND c."JobId"=OLD."Id" AND c."JobRevision"=OLD."Revision"
                       ORDER BY c."Sequence" DESC LIMIT 1),'')<>'CLOSE')
                  THEN RAISE EXCEPTION 'A job is closed only by its closing step' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER tug_closed_job_guard BEFORE INSERT OR UPDATE OR DELETE ON tug."Jobs" FOR EACH ROW EXECUTE FUNCTION tug.guard_closed_job();

                CREATE TRIGGER competence_sign_off_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON crew."CompetenceSignOffs" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE FUNCTION crew.guard_sign_off() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM crew."CompetenceRecords" r WHERE r."TenantId"=NEW."TenantId" AND r."Id"=NEW."RecordId" AND r."ActorId"=NEW."ActorId") OR
                     EXISTS (SELECT 1 FROM core."CommandReceipts" c WHERE c."TenantId"=NEW."TenantId" AND c."ResourceId"=NEW."RecordId" AND c."ActorId"=NEW."ActorId" AND c."Action"='CrewCompetenceRecordSave')
                  THEN RAISE EXCEPTION 'A person who saved the record does not sign it off' USING ERRCODE='42501'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER competence_sign_off_guard BEFORE INSERT ON crew."CompetenceSignOffs" FOR EACH ROW EXECUTE FUNCTION crew.guard_sign_off();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Closed jobs and closing steps are history: going back would lose them and a later Up would refuse the closed jobs. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM tug."JobClosures") OR EXISTS (SELECT 1 FROM tug."Jobs" WHERE "Status" = 'Closed')
                THEN RAISE EXCEPTION 'tug_job_closure_rollback_refused: closing steps or closed tug jobs exist; archive them under a controlled design before going back' USING ERRCODE = '55000'; END IF; END $$;
                """);
            migrationBuilder.Sql("""
                DROP FUNCTION tug.guard_job_closure() CASCADE; DROP FUNCTION tug.guard_closed_job() CASCADE;
                DROP TRIGGER tug_job_closure_immutable ON tug."JobClosures";
                DROP TRIGGER competence_sign_off_immutable ON crew."CompetenceSignOffs"; DROP FUNCTION crew.guard_sign_off() CASCADE;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_AssignmentProposals_Owners_TenantId_VesselId_OwnerRole",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropTable(
                name: "JobClosures",
                schema: "tug");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TugJob_State",
                schema: "tug",
                table: "Jobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TugJobRevision_State",
                schema: "tug",
                table: "JobRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewCompetenceRequirement_Values",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewCompetenceRecord_Values",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.DropIndex(
                name: "IX_AssignmentProposals_TenantId_VesselId_OwnerRole",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TugAssignmentProposal_Transit",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                schema: "tug",
                table: "Jobs");

            migrationBuilder.DropColumn(
                name: "ActorId",
                schema: "tug",
                table: "JobRevisions");

            migrationBuilder.DropColumn(
                name: "CompanyStandardReference",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "EffectiveFrom",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "EffectiveTo",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "Notes",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "Owner",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "RegulatoryReference",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "RenewalRule",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "RequiredLevel",
                schema: "crew",
                table: "CompetenceRequirements");

            migrationBuilder.DropColumn(
                name: "AssessmentMethod",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "CurrentLevel",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "DevelopmentAction",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "EvidenceId",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "EvidenceKind",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "EvidenceRevision",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "Notes",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "ObjectiveEvidence",
                schema: "crew",
                table: "CompetenceRecords");

            migrationBuilder.DropColumn(
                name: "EvaluationCriteria",
                schema: "crew",
                table: "CompetenceDefinitionRevisions");

            migrationBuilder.DropColumn(
                name: "Knowledge",
                schema: "crew",
                table: "CompetenceDefinitionRevisions");

            migrationBuilder.DropColumn(
                name: "DecisionReason",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropColumn(
                name: "DistanceNm",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropColumn(
                name: "EtaMinutes",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropColumn(
                name: "EtaSource",
                schema: "tug",
                table: "AssignmentProposals");

            migrationBuilder.DropColumn(
                name: "OwnerRole",
                schema: "tug",
                table: "AssignmentProposals");

            // Closed jobs and rules of every kind are records of the company: going back keeps their rows. The older lists then hold for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE tug.\"Jobs\" ADD CONSTRAINT \"CK_TugJob_State\" CHECK (" +
                "\"Status\" IN ('Draft', 'Submitted', 'Cancelled') AND (\"Status\" <> 'Submitted' OR \"SubmittedAt\" IS NOT NULL) AND (\"Status\" <> 'Cancelled' OR \"CancelledAt\" IS NOT NULL AND \"CancelReason\" IS NOT NULL)" +
                ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE tug.\"JobRevisions\" ADD CONSTRAINT \"CK_TugJobRevision_State\" CHECK (" +
                "\"JobState\" IN ('Draft', 'Submitted', 'Cancelled')" +
                ") NOT VALID;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CrewCompetenceRequirement_Values",
                schema: "crew",
                table: "CompetenceRequirements",
                sql: "\"RequirementType\" IN ('CERTIFICATE','ENDORSEMENT','MEDICAL','TRAINING','COMPETENCE','FAMILIARIZATION') AND \"Status\" IN ('ACTIVE','RETIRED') AND (\"ValidityMonths\" IS NULL OR \"ValidityMonths\" BETWEEN 1 AND 240) AND \"Revision\">0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CrewCompetenceRecord_Values",
                schema: "crew",
                table: "CompetenceRecords",
                sql: "\"Kind\" IN ('TRAINING_COMPLETION','FAMILIARIZATION','COMPETENCE_ASSESSMENT') AND \"Revision\">0 AND (\"ValidUntil\" IS NULL OR \"CompletedOn\" IS NULL OR \"ValidUntil\">=\"CompletedOn\")");

            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");
        }
    }
}
