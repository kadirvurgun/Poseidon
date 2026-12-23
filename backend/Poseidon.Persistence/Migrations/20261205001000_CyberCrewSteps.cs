using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    // Open steps of cyber cases and readiness, rotation plans with history, and the joined list of company rule kinds.
    public partial class CyberCrewSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewRotationPlan_Values",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberRevision_Values",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberIncident_Values",
                schema: "cyber",
                table: "CyberIncidents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberContainment_Values",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovalValidUntil",
                schema: "crew",
                table: "RotationPlans",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ApprovedRevision",
                schema: "crew",
                table: "RotationPlans",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssignmentId",
                schema: "crew",
                table: "RotationPlans",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnswersJson",
                schema: "cyber",
                table: "CyberRevisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DetailJson",
                schema: "cyber",
                table: "CyberRevisions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleId",
                schema: "cyber",
                table: "CyberRevisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RuleRevision",
                schema: "cyber",
                table: "CyberRevisions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SeverityRuleId",
                schema: "cyber",
                table: "CyberIncidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SeverityRuleRevision",
                schema: "cyber",
                table: "CyberIncidents",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnswersJson",
                schema: "cyber",
                table: "CyberContainments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "CaseRevision",
                schema: "cyber",
                table: "CyberContainments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectNote",
                schema: "cyber",
                table: "CyberContainments",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EffectState",
                schema: "cyber",
                table: "CyberContainments",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "NOT_OBSERVED");

            migrationBuilder.AddColumn<string>(
                name: "EndReason",
                schema: "cyber",
                table: "CyberContainments",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndedAt",
                schema: "cyber",
                table: "CyberContainments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EndedBy",
                schema: "cyber",
                table: "CyberContainments",
                type: "uuid",
                nullable: true);

            // Proposals that exist already wait for the person on board like every new one on a system that is not clearly IT.
            migrationBuilder.AddColumn<bool>(
                name: "NeedsOt",
                schema: "cyber",
                table: "CyberContainments",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "OtAnswersJson",
                schema: "cyber",
                table: "CyberContainments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "OtAuthorizedAt",
                schema: "cyber",
                table: "CyberContainments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OtAuthorizedBy",
                schema: "cyber",
                table: "CyberContainments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OtReason",
                schema: "cyber",
                table: "CyberContainments",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OtRuleId",
                schema: "cyber",
                table: "CyberContainments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OtRuleRevision",
                schema: "cyber",
                table: "CyberContainments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PerformedAt",
                schema: "cyber",
                table: "CyberContainments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PerformedBy",
                schema: "cyber",
                table: "CyberContainments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PerformedRecordedAt",
                schema: "cyber",
                table: "CyberContainments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleId",
                schema: "cyber",
                table: "CyberContainments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "RuleRevision",
                schema: "cyber",
                table: "CyberContainments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ValidUntil",
                schema: "cyber",
                table: "CyberContainments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CyberRestoreTests",
                schema: "cyber",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VerifyReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CyberRestoreTests", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CyberRestoreTest_Values", "\"State\" IN ('RECORDED','VERIFIED','RETURNED') AND \"Revision\">0 AND \"RecordedAt\">=\"CompletedAt\" AND num_nonnulls(\"VerifiedBy\",\"VerifiedAt\",\"VerifyReason\")=CASE WHEN \"State\"='RECORDED' THEN 0 ELSE 3 END AND \"VerifiedBy\" IS DISTINCT FROM \"ActorId\" AND (\"VerifyReason\" IS NULL OR char_length(\"VerifyReason\")>=10)");
                    table.ForeignKey(
                        name: "FK_CyberRestoreTests_CyberAssets_TenantId_AssetId",
                        columns: x => new { x.TenantId, x.AssetId },
                        principalSchema: "cyber",
                        principalTable: "CyberAssets",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CyberRestoreTests_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RotationPlanRevisions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CurrentAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    OutgoingAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    PositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PlanningReason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PlannedReliefOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ProposedFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ProposedTo = table.Column<DateOnly>(type: "date", nullable: true),
                    TravelLeadDays = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PreparedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: true),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: true),
                    AnswersJson = table.Column<string>(type: "text", nullable: true),
                    SourcesJson = table.Column<string>(type: "text", nullable: true),
                    AssignmentId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RotationPlanRevisions", x => new { x.TenantId, x.PlanId, x.Revision });
                    table.CheckConstraint("CK_CrewRotationPlanRevision_Values", "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','CANCELLED','APPROVED','APPLIED') AND \"Action\" IN ('SAVE','SUBMIT','RETURN','REJECT','CANCEL','REVISE','APPROVE','APPLY') AND \"PlanningReason\" IN ('INITIAL_JOIN','RELIEF','TRANSFER') AND \"Revision\">0 AND num_nonnulls(\"RuleId\",\"RuleRevision\",\"AnswersJson\",\"SourcesJson\")=CASE WHEN \"Action\"='APPROVE' THEN 4 ELSE 0 END AND (\"AssignmentId\" IS NOT NULL)=(\"Action\"='APPLY')");
                    table.ForeignKey(
                        name: "FK_RotationPlanRevisions_CompanyRules_TenantId_RuleId",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RotationPlanRevisions_RotationPlans_TenantId_PlanId",
                        columns: x => new { x.TenantId, x.PlanId },
                        principalSchema: "crew",
                        principalTable: "RotationPlans",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlans_TenantId_AssignmentId_VesselId_PersonId",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "AssignmentId", "VesselId", "PersonId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CrewRotationPlan_Values",
                schema: "crew",
                table: "RotationPlans",
                sql: "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','CANCELLED','APPROVED','APPLIED') AND \"PlanningReason\" IN ('INITIAL_JOIN','RELIEF','TRANSFER') AND \"Revision\">0 AND (\"ProposedTo\" IS NULL OR \"ProposedFrom\" IS NULL OR \"ProposedTo\">\"ProposedFrom\") AND (\"TravelLeadDays\" IS NULL OR \"TravelLeadDays\" BETWEEN 0 AND 365) AND num_nonnulls(\"ApprovedRevision\",\"ApprovalValidUntil\")=CASE WHEN \"State\" IN ('APPROVED','APPLIED') THEN 2 ELSE 0 END AND (\"AssignmentId\" IS NOT NULL)=(\"State\"='APPLIED')");

            migrationBuilder.CreateIndex(
                name: "IX_CyberRevisions_TenantId_RuleId",
                schema: "cyber",
                table: "CyberRevisions",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CyberRevision_Values",
                schema: "cyber",
                table: "CyberRevisions",
                sql: "\"Kind\" IN ('ASSET','CONTROL','INCIDENT') AND \"State\" IN ('DECLARED','RETIRED','DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','REPORTED','TRIAGED','CONTAINMENT_COORDINATION','RECOVERY_REVIEW','MONITORING','CLOSURE_REVIEW','CLOSED') AND \"Action\" IN ('SAVE','RETIRE','RESTORE','SUBMIT','REVISE','APPROVE','RETURN','REJECT','CORRECT','PROPOSE_CONTAINMENT','RECORD_RESTORATION','REQUEST_CLOSURE','TRIAGE','NO_CONTAINMENT','ACCEPT_RESTORATION','CLOSE','REOPEN') AND \"Revision\">0 AND (\"VesselId\" IS NOT NULL OR \"Kind\"='ASSET') AND (\"Action\" IN ('SAVE','SUBMIT','PROPOSE_CONTAINMENT') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\")>=10) AND (\"Action\"='APPROVE')=(\"State\"='APPROVED') AND (\"Kind\"='INCIDENT' OR num_nonnulls(\"RuleId\",\"RuleRevision\",\"AnswersJson\",\"DetailJson\")=0) AND (\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL) AND (\"RuleId\" IS NOT NULL OR NOT (\"Action\" IN ('NO_CONTAINMENT','RECORD_RESTORATION','ACCEPT_RESTORATION','REQUEST_CLOSURE','CLOSE'))) AND (\"Kind\"<>'INCIDENT' OR (\"Action\"='CLOSE')=(\"State\"='CLOSED'))");

            migrationBuilder.CreateIndex(
                name: "IX_CyberIncidents_TenantId_SeverityRuleId",
                schema: "cyber",
                table: "CyberIncidents",
                columns: new[] { "TenantId", "SeverityRuleId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CyberIncident_Values",
                schema: "cyber",
                table: "CyberIncidents",
                sql: "\"State\" IN ('REPORTED','TRIAGED','CONTAINMENT_COORDINATION','RECOVERY_REVIEW','MONITORING','CLOSURE_REVIEW','CLOSED') AND \"Severity\" IN ('UNASSESSED','LOW','MEDIUM','HIGH','CRITICAL') AND (\"Severity\"='UNASSESSED')=(\"SeverityRuleId\" IS NULL) AND (\"SeverityRuleId\" IS NULL)=(\"SeverityRuleRevision\" IS NULL) AND \"SafetyImpact\" IN ('UNKNOWN','NONE_IDENTIFIED','POTENTIAL','ACTUAL') AND \"PrivacyImpact\" IN ('UNKNOWN','POSSIBLE','CONFIRMED','NONE_IDENTIFIED') AND \"Revision\">0 AND length(btrim(\"CaseNo\"))>0 AND (\"State\"<>'REPORTED' OR \"SafetyImpact\"='UNKNOWN' AND \"PrivacyImpact\"='UNKNOWN' AND \"Severity\"='UNASSESSED') AND (\"State\" NOT IN ('CLOSURE_REVIEW','CLOSED') OR \"Severity\"<>'UNASSESSED' AND \"SafetyImpact\"<>'UNKNOWN' AND \"PrivacyImpact\" IN ('CONFIRMED','NONE_IDENTIFIED'))");

            migrationBuilder.CreateIndex(
                name: "IX_CyberContainments_TenantId_OtRuleId",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "OtRuleId" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberContainments_TenantId_RuleId",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_CyberContainment_Values",
                schema: "cyber",
                table: "CyberContainments",
                sql: "\"State\" IN ('SUBMITTED','RETURNED','REJECTED','AUTHORIZED','CARRIED_OUT','VERIFIED','NOT_EFFECTIVE','CANCELLED') AND \"TargetKind\" IN ('ACCOUNT_REQUEST','GRANT_REQUEST','AI_KILL_REQUEST','MANUAL_OT_TASK') AND \"Effect\" IN ('RESTRICT_ACCESS','REVOKE_ACCESS','DISABLE_AI_ROUTE','ISOLATE_MANUALLY','RESTORE_MANUALLY') AND \"Revision\">0 AND char_length(\"Rationale\")>=10 AND num_nonnulls(\"DecidedBy\",\"DecidedAt\",\"DecisionReason\")=CASE WHEN \"State\"='SUBMITTED' THEN 0 ELSE 3 END AND \"DecidedBy\" IS DISTINCT FROM \"ProposedBy\" AND (\"DecisionReason\" IS NULL OR char_length(\"DecisionReason\")>=10) AND num_nonnulls(\"RuleId\",\"RuleRevision\",\"AnswersJson\",\"ValidUntil\")=CASE WHEN \"State\" IN ('SUBMITTED','RETURNED','REJECTED') THEN 0 ELSE 4 END AND num_nonnulls(\"OtAuthorizedBy\",\"OtAuthorizedAt\",\"OtReason\",\"OtRuleId\",\"OtRuleRevision\",\"OtAnswersJson\") IN (0,6) AND (\"RuleId\" IS NULL OR NOT \"NeedsOt\" OR \"OtAuthorizedBy\" IS NOT NULL) AND (\"NeedsOt\" OR \"TargetKind\"<>'MANUAL_OT_TASK' AND \"Effect\" NOT IN ('ISOLATE_MANUALLY','RESTORE_MANUALLY') AND \"AssetId\" IS NOT NULL) AND (\"OtAuthorizedBy\" IS NULL OR \"OtAuthorizedBy\"<>\"ProposedBy\" AND (\"RuleId\" IS NULL OR \"OtAuthorizedBy\" IS DISTINCT FROM \"DecidedBy\") AND char_length(\"OtReason\")>=10) AND num_nonnulls(\"PerformedBy\",\"PerformedAt\",\"PerformedRecordedAt\",\"EffectNote\")=CASE WHEN \"State\" IN ('CARRIED_OUT','VERIFIED','NOT_EFFECTIVE') THEN 4 ELSE 0 END AND \"EffectState\" IN ('OBSERVED','NOT_OBSERVED','UNKNOWN') AND (\"PerformedBy\" IS NOT NULL OR \"EffectState\"='NOT_OBSERVED') AND (\"PerformedAt\" IS NULL OR \"PerformedAt\">\"DecidedAt\"-interval '1 minute' AND \"PerformedAt\"<=\"ValidUntil\") AND num_nonnulls(\"EndedBy\",\"EndedAt\",\"EndReason\")=CASE WHEN \"State\" IN ('VERIFIED','NOT_EFFECTIVE','CANCELLED') THEN 3 ELSE 0 END AND (\"State\" NOT IN ('VERIFIED','NOT_EFFECTIVE') OR \"EndedBy\"<>\"PerformedBy\" AND \"EndedBy\"<>\"ProposedBy\") AND (\"State\"<>'VERIFIED' OR \"EffectState\"='OBSERVED')");

            // Going back and up again keeps the rules of kinds that came later. SystemAdministratorSelfApproval checks the complete list at the end.
            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" +
                "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST','CYBER_SEVERITY_SCALE','CYBER_RESPONSE_METHOD','CYBER_CLOSURE_RULE','CYBER_REQUIRED_CONTROLS','CREW_HANDOVER_RULE','REQUIRED_CERTIFICATES','REQUIRED_EVIDENCE') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" +
                ") NOT VALID;");

            migrationBuilder.CreateIndex(
                name: "IX_CyberRestoreTests_TenantId_AssetId",
                schema: "cyber",
                table: "CyberRestoreTests",
                columns: new[] { "TenantId", "AssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberRestoreTests_TenantId_VesselId_AssetId_CompletedAt",
                schema: "cyber",
                table: "CyberRestoreTests",
                columns: new[] { "TenantId", "VesselId", "AssetId", "CompletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlanRevisions_TenantId_RuleId",
                schema: "crew",
                table: "RotationPlanRevisions",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.AddForeignKey(
                name: "FK_CyberContainment_OtRule",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "OtRuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CyberContainment_Rule",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "RuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CyberIncident_SeverityRule",
                schema: "cyber",
                table: "CyberIncidents",
                columns: new[] { "TenantId", "SeverityRuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CyberRevision_Rule",
                schema: "cyber",
                table: "CyberRevisions",
                columns: new[] { "TenantId", "RuleId" },
                principalSchema: "config",
                principalTable: "CompanyRules",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_CrewRotationPlan_Applied",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "AssignmentId", "VesselId", "PersonId" },
                principalSchema: "crew",
                principalTable: "Assignments",
                principalColumns: new[] { "TenantId", "Id", "VesselId", "PersonId" },
                onDelete: ReferentialAction.Restrict);
            // Plans that exist already get their present state as the first step of their history. An earlier preparer stays excluded from decisions.
            migrationBuilder.Sql("""
                INSERT INTO crew."RotationPlanRevisions" ("TenantId","PlanId","Revision","VesselId","Action","State","CurrentAssignmentId","OutgoingAssignmentId","PositionId","PlanningReason","PlannedReliefOn","ProposedFrom","ProposedTo","TravelLeadDays","Notes","Reason","PreparedBy","ActorId","SavedAt")
                SELECT "TenantId","Id","Revision","VesselId",CASE "State" WHEN 'SUBMITTED' THEN 'SUBMIT' WHEN 'RETURNED' THEN 'RETURN' WHEN 'REJECTED' THEN 'REJECT' WHEN 'CANCELLED' THEN 'CANCEL' ELSE 'SAVE' END,"State",
                  "CurrentAssignmentId","OutgoingAssignmentId","PositionId","PlanningReason","PlannedReliefOn","ProposedFrom","ProposedTo","TravelLeadDays","Notes","StateReason","PreparedBy","ActorId","SavedAt" FROM crew."RotationPlans";
                CREATE FUNCTION crew.reject_rotation_history_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Rotation plan history is immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER rotation_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON crew."RotationPlanRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION crew.reject_rotation_history_mutation();
                CREATE FUNCTION crew.guard_rotation_decision() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('APPROVE','RETURN','REJECT') AND EXISTS (
                    SELECT 1 FROM crew."RotationPlanRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."PlanId"=NEW."PlanId" AND
                      (r."PreparedBy"=NEW."ActorId" OR r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REVISE')))
                  THEN RAISE EXCEPTION 'The deciding account prepared this plan' USING ERRCODE='23514'; END IF;
                  IF NEW."Action"='SAVE' AND NEW."PreparedBy"<>NEW."ActorId" THEN RAISE EXCEPTION 'The account that saves a plan prepared it' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER rotation_decision_guard BEFORE INSERT ON crew."RotationPlanRevisions"
                FOR EACH ROW EXECUTE FUNCTION crew.guard_rotation_decision();
                CREATE FUNCTION crew.guard_rotation_plan() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='INSERT' THEN
                    IF NEW."Revision"<>1 OR NEW."State"<>'DRAFT' THEN RAISE EXCEPTION 'A rotation plan starts as a draft' USING ERRCODE='55000'; END IF;
                    RETURN NEW;
                  END IF;
                  IF NEW."Revision"<>OLD."Revision"+1 OR NEW."State"='APPLIED' AND (NEW."ApprovedRevision",NEW."ApprovalValidUntil") IS DISTINCT FROM (OLD."ApprovedRevision",OLD."ApprovalValidUntil") OR NEW."State"='APPROVED' AND NEW."ApprovedRevision"<>NEW."Revision"
                  THEN RAISE EXCEPTION 'A rotation plan changes only together with its history' USING ERRCODE='55000'; END IF;
                  IF OLD."State" IN ('REJECTED','CANCELLED','APPLIED') OR NEW."State"='APPROVED' AND OLD."State"<>'SUBMITTED' OR NEW."State"='APPLIED' AND OLD."State"<>'APPROVED' OR
                    OLD."State" IN ('SUBMITTED','APPROVED') AND (NEW."PersonId",NEW."CurrentAssignmentId",NEW."OutgoingAssignmentId",NEW."PositionId",NEW."PlanningReason",NEW."PlannedReliefOn",NEW."ProposedFrom",NEW."ProposedTo",NEW."TravelLeadDays",NEW."Notes")
                      IS DISTINCT FROM (OLD."PersonId",OLD."CurrentAssignmentId",OLD."OutgoingAssignmentId",OLD."PositionId",OLD."PlanningReason",OLD."PlannedReliefOn",OLD."ProposedFrom",OLD."ProposedTo",OLD."TravelLeadDays",OLD."Notes")
                  THEN RAISE EXCEPTION 'This state of a rotation plan does not allow the change' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER rotation_plan_guard BEFORE INSERT OR UPDATE ON crew."RotationPlans" FOR EACH ROW EXECUTE FUNCTION crew.guard_rotation_plan();
                CREATE FUNCTION crew.check_rotation_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT 1 FROM crew."RotationPlanRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."PlanId"=NEW."Id" AND r."Revision"=NEW."Revision" AND r."State"=NEW."State" AND r."PreparedBy"=NEW."PreparedBy" AND r."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'A rotation plan changes only together with its history' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END; $$;
                CREATE CONSTRAINT TRIGGER rotation_step_recorded AFTER INSERT OR UPDATE ON crew."RotationPlans" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION crew.check_rotation_step();
                """);
            migrationBuilder.Sql(GuardDecision("'APPROVE','RETURN','REJECT','TRIAGE','NO_CONTAINMENT','ACCEPT_RESTORATION','CLOSE','REOPEN'", "'SAVE','SUBMIT','REVISE','CORRECT','PROPOSE_CONTAINMENT','RECORD_RESTORATION','REQUEST_CLOSURE'", """
                 OR NEW."Kind"='INCIDENT' AND NEW."Action" IN ('TRIAGE','NO_CONTAINMENT','ACCEPT_RESTORATION','RETURN','CLOSE','REOPEN') AND EXISTS (
                    SELECT 1 FROM cyber."CyberContainments" c WHERE c."TenantId"=NEW."TenantId" AND c."IncidentId"=NEW."RecordId" AND c."PerformedBy"=NEW."ActorId")
                """));
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION cyber.guard_containment() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE judge uuid;
                BEGIN
                  IF TG_OP<>'UPDATE' THEN RAISE EXCEPTION 'A containment proposal is never removed' USING ERRCODE='55000'; END IF;
                  IF NEW."Revision"<>OLD."Revision"+1 OR (NEW."TenantId",NEW."Id",NEW."VesselId",NEW."IncidentId",NEW."AssetId",NEW."TargetKind",NEW."Effect",NEW."Rationale",NEW."NeedsOt",NEW."ProposedBy",NEW."ProposedAt",NEW."CaseRevision")
                    IS DISTINCT FROM (OLD."TenantId",OLD."Id",OLD."VesselId",OLD."IncidentId",OLD."AssetId",OLD."TargetKind",OLD."Effect",OLD."Rationale",OLD."NeedsOt",OLD."ProposedBy",OLD."ProposedAt",OLD."CaseRevision")
                    OR NOT ((OLD."State",NEW."State") IN (('SUBMITTED','SUBMITTED'),('SUBMITTED','AUTHORIZED'),('SUBMITTED','RETURNED'),('SUBMITTED','REJECTED'),('AUTHORIZED','CARRIED_OUT'),('AUTHORIZED','CANCELLED'),('CARRIED_OUT','VERIFIED'),('CARRIED_OUT','NOT_EFFECTIVE')))
                    OR (OLD."OtAuthorizedBy" IS NOT NULL OR NEW."State"<>'SUBMITTED') AND (NEW."OtAuthorizedBy",NEW."OtAuthorizedAt",NEW."OtReason",NEW."OtRuleId",NEW."OtRuleRevision",NEW."OtAnswersJson")
                      IS DISTINCT FROM (OLD."OtAuthorizedBy",OLD."OtAuthorizedAt",OLD."OtReason",OLD."OtRuleId",OLD."OtRuleRevision",OLD."OtAnswersJson")
                    OR OLD."State"<>'SUBMITTED' AND (NEW."DecidedBy",NEW."DecidedAt",NEW."DecisionReason",NEW."RuleId",NEW."RuleRevision",NEW."AnswersJson",NEW."ValidUntil")
                      IS DISTINCT FROM (OLD."DecidedBy",OLD."DecidedAt",OLD."DecisionReason",OLD."RuleId",OLD."RuleRevision",OLD."AnswersJson",OLD."ValidUntil")
                    OR OLD."State"='CARRIED_OUT' AND (NEW."PerformedBy",NEW."PerformedAt",NEW."PerformedRecordedAt",NEW."EffectState",NEW."EffectNote")
                      IS DISTINCT FROM (OLD."PerformedBy",OLD."PerformedAt",OLD."PerformedRecordedAt",OLD."EffectState",OLD."EffectNote")
                  THEN RAISE EXCEPTION 'A containment proposal is decided once per step and never edited' USING ERRCODE='55000'; END IF;
                  judge := CASE WHEN NEW."State"='SUBMITTED' THEN NEW."OtAuthorizedBy" WHEN OLD."State"='SUBMITTED' THEN NEW."DecidedBy" WHEN NEW."State" IN ('VERIFIED','NOT_EFFECTIVE') THEN NEW."EndedBy" END;
                  IF judge IS NOT NULL AND (EXISTS (SELECT 1 FROM cyber."CyberRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."Kind"='INCIDENT' AND r."RecordId"=NEW."IncidentId" AND r."ActorId"=judge AND
                      r."Action" IN ('SAVE','CORRECT','PROPOSE_CONTAINMENT','RECORD_RESTORATION','REQUEST_CLOSURE')) OR
                    EXISTS (SELECT 1 FROM cyber."CyberContainments" c WHERE c."TenantId"=NEW."TenantId" AND c."IncidentId"=NEW."IncidentId" AND c."PerformedBy"=judge))
                  THEN RAISE EXCEPTION 'The deciding account prepared this case' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE FUNCTION cyber.guard_new_record() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Revision"<>1 OR NEW."State"<>TG_ARGV[0] OR to_jsonb(NEW)->>'OtAuthorizedBy' IS NOT NULL THEN RAISE EXCEPTION 'A cyber record starts with its first state' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cyber_incident_new BEFORE INSERT ON cyber."CyberIncidents" FOR EACH ROW EXECUTE FUNCTION cyber.guard_new_record('REPORTED');
                CREATE TRIGGER cyber_containment_new BEFORE INSERT ON cyber."CyberContainments" FOR EACH ROW EXECUTE FUNCTION cyber.guard_new_record('SUBMITTED');
                CREATE TRIGGER cyber_restore_test_new BEFORE INSERT ON cyber."CyberRestoreTests" FOR EACH ROW EXECUTE FUNCTION cyber.guard_new_record('RECORDED');
                CREATE FUNCTION cyber.guard_incident() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Revision"<>OLD."Revision"+1 THEN RAISE EXCEPTION 'A cyber case changes only together with its history' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cyber_incident_step_guard BEFORE UPDATE ON cyber."CyberIncidents" FOR EACH ROW EXECUTE FUNCTION cyber.guard_incident();
                CREATE FUNCTION cyber.check_incident_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT 1 FROM cyber."CyberRevisions" r WHERE r."TenantId"=NEW."TenantId" AND r."Kind"='INCIDENT' AND r."RecordId"=NEW."Id" AND r."Revision"=NEW."Revision" AND r."State"=NEW."State" AND
                    (NEW."State"='REPORTED' OR (r."DetailJson"::jsonb->>'severity',r."DetailJson"::jsonb->>'safetyImpact',r."DetailJson"::jsonb->>'privacyImpact') IS NOT DISTINCT FROM (NEW."Severity"::text,NEW."SafetyImpact"::text,NEW."PrivacyImpact"::text)))
                  THEN RAISE EXCEPTION 'A cyber case changes only together with its history' USING ERRCODE='23514'; END IF;
                  RETURN NULL;
                END; $$;
                CREATE CONSTRAINT TRIGGER cyber_incident_step_recorded AFTER INSERT OR UPDATE ON cyber."CyberIncidents" DEFERRABLE INITIALLY DEFERRED
                FOR EACH ROW EXECUTE FUNCTION cyber.check_incident_step();
                CREATE FUNCTION cyber.guard_restore_test() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP<>'UPDATE' OR OLD."State"<>'RECORDED' OR (NEW."TenantId",NEW."Id",NEW."VesselId",NEW."AssetId",NEW."CompletedAt",NEW."ContentJson",NEW."ActorId",NEW."RecordedAt")
                    IS DISTINCT FROM (OLD."TenantId",OLD."Id",OLD."VesselId",OLD."AssetId",OLD."CompletedAt",OLD."ContentJson",OLD."ActorId",OLD."RecordedAt")
                  THEN RAISE EXCEPTION 'A restore test is checked once and never edited' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cyber_restore_test_guard BEFORE UPDATE OR DELETE ON cyber."CyberRestoreTests"
                FOR EACH ROW EXECUTE FUNCTION cyber.guard_restore_test();
                CREATE TRIGGER cyber_restore_test_truncate BEFORE TRUNCATE ON cyber."CyberRestoreTests"
                FOR EACH STATEMENT EXECUTE FUNCTION cyber.reject_revision_mutation();
                """);
        }

        private static string GuardDecision(string decisions, string authors, string more) => $$"""
            CREATE OR REPLACE FUNCTION cyber.guard_decision() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
              IF NEW."Action" IN ({{decisions}}) AND EXISTS (
                SELECT 1 FROM cyber."CyberRevisions" r
                WHERE r."TenantId"=NEW."TenantId" AND r."Kind"=NEW."Kind" AND r."RecordId"=NEW."RecordId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ({{authors}})){{more}}
              THEN RAISE EXCEPTION 'The deciding account wrote this content' USING ERRCODE='23514'; END IF;
              RETURN NEW;
            END; $$;
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The older version has no place for the new states and their history. While such records exist nothing is taken back, not even a part.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM cyber."CyberIncidents" WHERE "Severity"<>'UNASSESSED' OR "State" NOT IN ('REPORTED','TRIAGED','CONTAINMENT_COORDINATION')) OR
                    EXISTS (SELECT 1 FROM cyber."CyberRevisions" WHERE "RuleId" IS NOT NULL OR "Action" IN ('NO_CONTAINMENT','RECORD_RESTORATION','ACCEPT_RESTORATION','REQUEST_CLOSURE','CLOSE','REOPEN') OR "State" IN ('RECOVERY_REVIEW','MONITORING','CLOSURE_REVIEW','CLOSED')) OR
                    EXISTS (SELECT 1 FROM cyber."CyberContainments" WHERE "OtAuthorizedBy" IS NOT NULL OR "State" NOT IN ('SUBMITTED','RETURNED','REJECTED')) OR
                    EXISTS (SELECT 1 FROM cyber."CyberRestoreTests") OR EXISTS (SELECT 1 FROM crew."RotationPlanRevisions" WHERE "Action" IN ('APPROVE','APPLY','REVISE'))
                  THEN RAISE EXCEPTION 'CyberCrewSteps cannot be taken back: cyber cases, measures, restore tests or rotation plans use its new steps. Nothing was changed.' USING ERRCODE='P0001'; END IF;
                END $$;
                """);
            migrationBuilder.Sql("""
                DROP TRIGGER cyber_incident_new ON cyber."CyberIncidents"; DROP TRIGGER cyber_containment_new ON cyber."CyberContainments"; DROP TRIGGER cyber_restore_test_new ON cyber."CyberRestoreTests"; DROP FUNCTION cyber.guard_new_record();
                DROP TRIGGER cyber_incident_step_guard ON cyber."CyberIncidents"; DROP FUNCTION cyber.guard_incident();
                DROP TRIGGER cyber_incident_step_recorded ON cyber."CyberIncidents"; DROP FUNCTION cyber.check_incident_step();
                DROP TRIGGER rotation_step_recorded ON crew."RotationPlans"; DROP TRIGGER rotation_plan_guard ON crew."RotationPlans"; DROP FUNCTION crew.check_rotation_step(); DROP FUNCTION crew.guard_rotation_plan();
                CREATE OR REPLACE FUNCTION cyber.guard_containment() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP<>'UPDATE' THEN RAISE EXCEPTION 'A containment proposal is never removed' USING ERRCODE='55000'; END IF;
                  IF OLD."State"<>'SUBMITTED' OR (NEW."TenantId",NEW."Id",NEW."VesselId",NEW."IncidentId",NEW."AssetId",NEW."TargetKind",NEW."Effect",NEW."Rationale",NEW."ProposedBy",NEW."ProposedAt")
                    IS DISTINCT FROM (OLD."TenantId",OLD."Id",OLD."VesselId",OLD."IncidentId",OLD."AssetId",OLD."TargetKind",OLD."Effect",OLD."Rationale",OLD."ProposedBy",OLD."ProposedAt")
                  THEN RAISE EXCEPTION 'A containment proposal is decided once and never edited' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                """);
            migrationBuilder.Sql(GuardDecision("'APPROVE','RETURN','REJECT','TRIAGE'", "'SAVE','SUBMIT','REVISE','CORRECT'", ""));

            migrationBuilder.DropForeignKey(
                name: "FK_CyberContainment_OtRule",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropForeignKey(
                name: "FK_CyberContainment_Rule",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropForeignKey(
                name: "FK_CyberIncident_SeverityRule",
                schema: "cyber",
                table: "CyberIncidents");

            migrationBuilder.DropForeignKey(
                name: "FK_CyberRevision_Rule",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropForeignKey(
                name: "FK_CrewRotationPlan_Applied",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropTable(
                name: "CyberRestoreTests",
                schema: "cyber");

            migrationBuilder.Sql("DROP FUNCTION cyber.guard_restore_test();");

            migrationBuilder.DropTable(
                name: "RotationPlanRevisions",
                schema: "crew");

            migrationBuilder.Sql("DROP FUNCTION crew.guard_rotation_decision(); DROP FUNCTION crew.reject_rotation_history_mutation();");

            migrationBuilder.DropIndex(
                name: "IX_RotationPlans_TenantId_AssignmentId_VesselId_PersonId",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CrewRotationPlan_Values",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropIndex(
                name: "IX_CyberRevisions_TenantId_RuleId",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberRevision_Values",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropIndex(
                name: "IX_CyberIncidents_TenantId_SeverityRuleId",
                schema: "cyber",
                table: "CyberIncidents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberIncident_Values",
                schema: "cyber",
                table: "CyberIncidents");

            migrationBuilder.DropIndex(
                name: "IX_CyberContainments_TenantId_OtRuleId",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropIndex(
                name: "IX_CyberContainments_TenantId_RuleId",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CyberContainment_Values",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CompanyRule_State",
                schema: "config",
                table: "CompanyRules");

            migrationBuilder.DropColumn(
                name: "ApprovalValidUntil",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropColumn(
                name: "ApprovedRevision",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropColumn(
                name: "AssignmentId",
                schema: "crew",
                table: "RotationPlans");

            migrationBuilder.DropColumn(
                name: "AnswersJson",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropColumn(
                name: "DetailJson",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropColumn(
                name: "RuleId",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropColumn(
                name: "RuleRevision",
                schema: "cyber",
                table: "CyberRevisions");

            migrationBuilder.DropColumn(
                name: "SeverityRuleId",
                schema: "cyber",
                table: "CyberIncidents");

            migrationBuilder.DropColumn(
                name: "SeverityRuleRevision",
                schema: "cyber",
                table: "CyberIncidents");

            migrationBuilder.DropColumn(
                name: "AnswersJson",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "CaseRevision",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "EffectNote",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "EffectState",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "EndReason",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "EndedAt",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "EndedBy",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "NeedsOt",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "OtAnswersJson",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "OtAuthorizedAt",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "OtAuthorizedBy",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "OtReason",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "OtRuleId",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "OtRuleRevision",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "PerformedAt",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "PerformedBy",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "PerformedRecordedAt",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "RuleId",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "RuleRevision",
                schema: "cyber",
                table: "CyberContainments");

            migrationBuilder.DropColumn(
                name: "ValidUntil",
                schema: "cyber",
                table: "CyberContainments");

            // Records of every state stay when this step is taken back; the older lists then hold for new and changed rows only.
            migrationBuilder.Sql("ALTER TABLE crew.\"RotationPlans\" ADD CONSTRAINT \"CK_CrewRotationPlan_Values\" CHECK (" + "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','CANCELLED') AND \"PlanningReason\" IN ('INITIAL_JOIN','RELIEF','TRANSFER') AND \"Revision\">0 AND (\"ProposedTo\" IS NULL OR \"ProposedFrom\" IS NULL OR \"ProposedTo\">\"ProposedFrom\") AND (\"TravelLeadDays\" IS NULL OR \"TravelLeadDays\" BETWEEN 0 AND 365)" + ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE cyber.\"CyberRevisions\" ADD CONSTRAINT \"CK_CyberRevision_Values\" CHECK (" + "\"Kind\" IN ('ASSET','CONTROL','INCIDENT') AND \"State\" IN ('DECLARED','RETIRED','DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','REPORTED','TRIAGED','CONTAINMENT_COORDINATION') AND \"Action\" IN ('SAVE','RETIRE','RESTORE','SUBMIT','REVISE','APPROVE','RETURN','REJECT','CORRECT','TRIAGE','PROPOSE_CONTAINMENT') AND \"Revision\">0 AND (\"VesselId\" IS NOT NULL OR \"Kind\"='ASSET') AND (\"Action\" IN ('SAVE','SUBMIT','PROPOSE_CONTAINMENT') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\")>=10) AND (\"Action\"='APPROVE')=(\"State\"='APPROVED')" + ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE cyber.\"CyberIncidents\" ADD CONSTRAINT \"CK_CyberIncident_Values\" CHECK (" + "\"State\" IN ('REPORTED','TRIAGED','CONTAINMENT_COORDINATION') AND \"Severity\"='UNASSESSED' AND \"SafetyImpact\" IN ('UNKNOWN','NONE_IDENTIFIED','POTENTIAL','ACTUAL') AND \"PrivacyImpact\" IN ('UNKNOWN','POSSIBLE','CONFIRMED','NONE_IDENTIFIED') AND \"Revision\">0 AND length(btrim(\"CaseNo\"))>0 AND (\"State\"<>'REPORTED' OR \"SafetyImpact\"='UNKNOWN' AND \"PrivacyImpact\"='UNKNOWN')" + ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE cyber.\"CyberContainments\" ADD CONSTRAINT \"CK_CyberContainment_Values\" CHECK (" + "\"State\" IN ('SUBMITTED','RETURNED','REJECTED') AND \"TargetKind\" IN ('ACCOUNT_REQUEST','GRANT_REQUEST','AI_KILL_REQUEST','MANUAL_OT_TASK') AND \"Effect\" IN ('RESTRICT_ACCESS','REVOKE_ACCESS','DISABLE_AI_ROUTE','ISOLATE_MANUALLY','RESTORE_MANUALLY') AND \"Revision\">0 AND char_length(\"Rationale\")>=10 AND num_nonnulls(\"DecidedBy\",\"DecidedAt\",\"DecisionReason\")=CASE WHEN \"State\"='SUBMITTED' THEN 0 ELSE 3 END AND \"DecidedBy\" IS DISTINCT FROM \"ProposedBy\" AND (\"DecisionReason\" IS NULL OR char_length(\"DecisionReason\")>=10)" + ") NOT VALID;");

            migrationBuilder.Sql("ALTER TABLE config.\"CompanyRules\" ADD CONSTRAINT \"CK_CompanyRule_State\" CHECK (" + "\"Revision\">0 AND \"Kind\" IN ('MOC_IMPACT_METHOD','ARRIVAL_CHECKLIST','VOYAGE_CLOSURE_RULE','GOVERNANCE_REVIEW_POLICY','GOVERNANCE_MANDATE_POLICY','GOVERNANCE_INDEPENDENCE_POLICY','CARGO_RULE_SET','SAFETY_CULTURE_METHOD','CUSTOMER_VALUE_METHOD','COPILOT_USE_RULE','CONFIDENTIAL_REPORTING_RULE','PORT_LIST','SUPPLIER_LIST') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)" + ") NOT VALID;");
        }
    }
}
