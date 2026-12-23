using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class SafetyCultureMeasures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LearningCards",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Lesson = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Change = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ContentReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PrivacyReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FollowUpText = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    FollowUpDue = table.Column<DateOnly>(type: "date", nullable: true),
                    FollowUpPlannedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    FollowUpResult = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    FollowUpVerifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningCards", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_LearningCard_FollowUp", "(\"FollowUpText\" IS NULL)=(\"FollowUpDue\" IS NULL) AND (\"FollowUpText\" IS NULL)=(\"FollowUpPlannedBy\" IS NULL) AND (\"FollowUpText\" IS NULL OR \"PublishedBy\" IS NOT NULL) AND (\"FollowUpResult\" IS NULL)=(\"FollowUpVerifiedBy\" IS NULL) AND (\"FollowUpResult\" IS NULL OR \"FollowUpText\" IS NOT NULL AND \"FollowUpResult\" IN ('EFFECTIVE','NOT_EFFECTIVE','INCONCLUSIVE') AND \"FollowUpVerifiedBy\"<>\"FollowUpPlannedBy\" AND \"FollowUpVerifiedBy\"<>\"PublishedBy\")");
                    table.CheckConstraint("CK_LearningCard_People", "(\"ContentReviewedBy\" IS NULL OR position(\"ContentReviewedBy\"::text in \"AuthorsJson\")=0) AND (\"PrivacyReviewedBy\" IS NULL OR position(\"PrivacyReviewedBy\"::text in \"AuthorsJson\")=0) AND (\"PublishedBy\" IS NULL OR position(\"PublishedBy\"::text in \"AuthorsJson\")=0) AND (\"FollowUpVerifiedBy\" IS NULL OR position(\"FollowUpVerifiedBy\"::text in \"AuthorsJson\")=0) AND (\"ContentReviewedBy\" IS NULL OR \"PrivacyReviewedBy\" IS NULL OR \"ContentReviewedBy\"<>\"PrivacyReviewedBy\")");
                    table.CheckConstraint("CK_LearningCard_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','APPROVED','PUBLISHED','WITHDRAWN') AND char_length(\"Title\")>=3 AND char_length(\"Lesson\")>=10 AND (\"State\" NOT IN ('APPROVED','PUBLISHED') OR \"ContentReviewedBy\" IS NOT NULL AND \"PrivacyReviewedBy\" IS NOT NULL) AND (\"State\"<>'PUBLISHED' OR \"PublishedBy\" IS NOT NULL) AND (\"PublishedBy\" IS NULL)=(\"PublishedAt\" IS NULL) AND (\"PublishedBy\" IS NULL OR \"State\" IN ('PUBLISHED','WITHDRAWN'))");
                    table.ForeignKey(
                        name: "FK_LearningCards_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SafetyCultureSnapshots",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Submissions = table.Column<int>(type: "integer", nullable: true),
                    Published = table.Column<int>(type: "integer", nullable: true),
                    FollowUpPercent = table.Column<decimal>(type: "numeric(5,1)", precision: 5, scale: 1, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SafetyCultureSnapshots", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SafetyCultureSnapshot_Values", "\"PeriodEnd\">\"PeriodStart\" AND \"State\" IN ('AVAILABLE','UNAVAILABLE') AND (\"State\"='AVAILABLE')=(\"Submissions\" IS NOT NULL) AND (\"Submissions\" IS NULL)=(\"Published\" IS NULL) AND (\"Submissions\" IS NULL)=(\"FollowUpPercent\" IS NULL) AND (\"FollowUpPercent\" IS NULL OR \"FollowUpPercent\" BETWEEN 0 AND 100) AND (\"Submissions\" IS NULL OR \"Submissions\">=10) AND (\"Published\" IS NULL OR \"Published\">=0)");
                    table.ForeignKey(
                        name: "FK_SafetyCultureSnapshot_Rule",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SafetyCultureSnapshots_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LearningCardSteps",
                schema: "hse",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CardId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningCardSteps", x => new { x.TenantId, x.CardId, x.Revision });
                    table.CheckConstraint("CK_LearningCardStep_Action", "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','RETURNED','APPROVED','PUBLISHED','WITHDRAWN') AND \"Action\" IN ('SAVE','SUBMIT','APPROVE_CONTENT','APPROVE_PRIVACY','RETURN','PUBLISH','WITHDRAW','PLAN_FOLLOW_UP','VERIFY_FOLLOW_UP') AND (\"Action\"='SAVE')=(\"ContentJson\" IS NOT NULL) AND (\"Action\" IN ('SAVE','SUBMIT') OR \"Reason\" IS NOT NULL) AND (\"Action\"='VERIFY_FOLLOW_UP')=(\"Result\" IS NOT NULL) AND (\"Result\" IS NULL OR \"Result\" IN ('EFFECTIVE','NOT_EFFECTIVE','INCONCLUSIVE'))");
                    table.ForeignKey(
                        name: "FK_LearningCardStep_Card",
                        columns: x => new { x.TenantId, x.CardId },
                        principalSchema: "hse",
                        principalTable: "LearningCards",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LearningCards_TenantId_State_PublishedAt",
                schema: "hse",
                table: "LearningCards",
                columns: new[] { "TenantId", "State", "PublishedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SafetyCultureSnapshots_TenantId_PeriodStart",
                schema: "hse",
                table: "SafetyCultureSnapshots",
                columns: new[] { "TenantId", "PeriodStart" },
                unique: true,
                filter: "\"State\" = 'AVAILABLE'");

            migrationBuilder.CreateIndex(
                name: "IX_SafetyCultureSnapshots_TenantId_RuleId",
                schema: "hse",
                table: "SafetyCultureSnapshots",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.Sql("""
                CREATE TRIGGER learning_card_step_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."LearningCardSteps" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                CREATE TRIGGER safety_culture_snapshot_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON hse."SafetyCultureSnapshots" FOR EACH STATEMENT EXECUTE FUNCTION config.reject_step_mutation();
                -- A reviewer, publisher or verifier of a card never wrote one of its versions, also not an earlier one that was returned.
                CREATE FUNCTION hse.guard_learning_step() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('APPROVE_CONTENT','APPROVE_PRIVACY','RETURN','PUBLISH','VERIFY_FOLLOW_UP') AND EXISTS (
                     SELECT 1 FROM hse."LearningCardSteps" s WHERE s."TenantId"=NEW."TenantId" AND s."CardId"=NEW."CardId" AND s."ActorId"=NEW."ActorId" AND s."Action" IN ('SAVE','SUBMIT'))
                  THEN RAISE EXCEPTION 'The author of a learning card cannot decide it' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER learning_step_guard BEFORE INSERT ON hse."LearningCardSteps" FOR EACH ROW EXECUTE FUNCTION hse.guard_learning_step();
                -- The method must be the approved one, and two published periods never overlap.
                CREATE FUNCTION hse.guard_culture_snapshot() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NOT EXISTS (SELECT 1 FROM config."CompanyRules" c WHERE c."TenantId"=NEW."TenantId" AND c."Id"=NEW."RuleId" AND c."Revision"=NEW."RuleRevision" AND c."Kind"='SAFETY_CULTURE_METHOD' AND c."State"='APPROVED')
                  THEN RAISE EXCEPTION 'The measures need the approved method' USING ERRCODE='23514'; END IF;
                  IF NEW."State"='AVAILABLE' AND EXISTS (SELECT 1 FROM hse."SafetyCultureSnapshots" s WHERE s."TenantId"=NEW."TenantId" AND s."State"='AVAILABLE' AND s."PeriodStart"<NEW."PeriodEnd" AND s."PeriodEnd">NEW."PeriodStart")
                  THEN RAISE EXCEPTION 'Published periods cannot overlap' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER culture_snapshot_guard BEFORE INSERT ON hse."SafetyCultureSnapshots" FOR EACH ROW EXECUTE FUNCTION hse.guard_culture_snapshot();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LearningCardSteps",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "SafetyCultureSnapshots",
                schema: "hse");

            migrationBuilder.DropTable(
                name: "LearningCards",
                schema: "hse");

            migrationBuilder.Sql("""
                DROP FUNCTION hse.guard_learning_step(); DROP FUNCTION hse.guard_culture_snapshot();
                """);
        }
    }
}
