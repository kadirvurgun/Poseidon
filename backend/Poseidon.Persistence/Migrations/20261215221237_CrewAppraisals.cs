using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CrewAppraisals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                    table.CheckConstraint("CK_CrewAppraisal_Acknowledgement", "(\"Acknowledgement\" IS NULL OR \"Acknowledgement\" IN ('SELF','PAPER','REFUSED')) AND (\"State\" IN ('ACKNOWLEDGED','CLOSED')) = (\"Acknowledgement\" IS NOT NULL) AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedBy\" IS NULL) AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedAt\" IS NULL) AND (\"AcknowledgedBy\" IS NULL OR \"AcknowledgedBy\" <> \"AppraiserId\") AND (\"Acknowledgement\" IS NOT NULL AND \"Acknowledgement\" IN ('PAPER','REFUSED')) = (\"Witness\" IS NOT NULL AND \"SignedOn\" IS NOT NULL)");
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
                        name: "FK_CrewAppraisals_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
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
                    table.CheckConstraint("CK_CrewAppraisalRevision", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','SHARED','ACKNOWLEDGED','CLOSED','WITHDRAWN') AND \"Action\" IN ('CREATE','SAVE','SHARE','ACKNOWLEDGE','RECORD_PAPER','RETURN','CLOSE','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10) AND (\"Action\" IN ('ACKNOWLEDGE','RECORD_PAPER')) = (\"Acknowledgement\" IS NOT NULL)");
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

            migrationBuilder.Sql("""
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
            // Going back refuses before anything changes while appraisals or decided templates exist: their history cannot be rebuilt.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM hr."CrewAppraisals") OR EXISTS (SELECT 1 FROM hr."AppraisalTemplates" WHERE "State" <> 'DRAFT') THEN RAISE EXCEPTION 'crew_appraisal_rollback_refused'; END IF;
                END $$;
                """);

            migrationBuilder.Sql("""
                DROP TRIGGER kept_crew_appraisal ON hr."CrewAppraisals"; DROP TRIGGER kept_appraisal_template ON hr."AppraisalTemplates"; DROP TRIGGER immutable_crew_appraisal_training ON hr."CrewAppraisalTrainings";
                DROP TRIGGER immutable_crew_appraisal ON hr."CrewAppraisalRevisions"; DROP TRIGGER immutable_appraisal_template ON hr."AppraisalTemplateRevisions";
                DROP TRIGGER crew_appraisal_change ON hr."CrewAppraisals"; DROP TRIGGER appraisal_template_change ON hr."AppraisalTemplates"; DROP TRIGGER appraisal_template_authority ON hr."AppraisalTemplateRevisions";
                DROP FUNCTION hr.crew_appraisal_change(); DROP FUNCTION hr.appraisal_template_change(); DROP FUNCTION hr.appraisal_template_authority();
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
                name: "CrewAppraisals",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "AppraisalTemplates",
                schema: "hr");
        }
    }
}
