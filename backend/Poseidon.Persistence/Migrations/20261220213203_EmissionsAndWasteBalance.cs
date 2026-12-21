using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmissionsAndWasteBalance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "env");

            migrationBuilder.CreateTable(
                name: "EmissionFactorSets",
                schema: "env",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmissionFactorSets", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_EmissionFactorSet_State", "\"Revision\" > 0 AND \"Number\" > 0 AND \"Kind\" IN ('FUEL_FACTORS','CII_REFERENCE','CII_REDUCTION','EU_ETS','FUELEU') AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" <> 'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL OR \"ApprovedBy\" <> \"CreatedBy\")");
                });

            migrationBuilder.CreateTable(
                name: "EmissionReports",
                schema: "env",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    StartAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    VerifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmissionReports", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_EmissionReports_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_EmissionReport_State", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','SUBMITTED','VERIFIED','RETURNED','WITHDRAWN') AND (\"StartAt\" IS NULL OR \"EndAt\" IS NULL OR \"EndAt\" > \"StartAt\") AND (\"State\" NOT IN ('SUBMITTED','VERIFIED') OR \"StartAt\" IS NOT NULL AND \"EndAt\" IS NOT NULL) AND (\"State\" = 'VERIFIED') = (\"VerifiedBy\" IS NOT NULL AND \"VerifiedAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_EmissionReports_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmissionFactorSetRevisions",
                schema: "env",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SetId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_EmissionFactorSetRevisions", x => new { x.TenantId, x.SetId, x.Revision });
                    table.CheckConstraint("CK_EmissionFactorSetRevision", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Action\" IN ('CREATE','SAVE','APPROVE','WITHDRAW','SUPERSEDE') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('APPROVE','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10)");
                    table.ForeignKey(
                        name: "FK_EmissionFactorSetRevisions_Set",
                        columns: x => new { x.TenantId, x.SetId },
                        principalSchema: "env",
                        principalTable: "EmissionFactorSets",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmissionReportRevisions",
                schema: "env",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReportId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_EmissionReportRevisions", x => new { x.TenantId, x.ReportId, x.Revision });
                    table.CheckConstraint("CK_EmissionReportRevision", "\"Revision\" > 0 AND \"State\" IN ('DRAFT','SUBMITTED','VERIFIED','RETURNED','WITHDRAWN') AND \"Action\" IN ('CREATE','SAVE','SUBMIT','RECALL','VERIFY','RETURN','REOPEN','WITHDRAW') AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','REOPEN','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10)");
                    table.ForeignKey(
                        name: "FK_EmissionReportRevisions_Report",
                        columns: x => new { x.TenantId, x.VesselId, x.ReportId },
                        principalSchema: "env",
                        principalTable: "EmissionReports",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmissionFactorSets_OneApproved",
                schema: "env",
                table: "EmissionFactorSets",
                columns: new[] { "TenantId", "Kind" },
                unique: true,
                filter: "\"State\" = 'APPROVED'");

            migrationBuilder.CreateIndex(
                name: "IX_EmissionFactorSets_TenantId_Kind_Number",
                schema: "env",
                table: "EmissionFactorSets",
                columns: new[] { "TenantId", "Kind", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmissionReportRevisions_TenantId_VesselId_ReportId",
                schema: "env",
                table: "EmissionReportRevisions",
                columns: new[] { "TenantId", "VesselId", "ReportId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmissionReports_TenantId_VesselId_SavedAt",
                schema: "env",
                table: "EmissionReports",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_EmissionReports_TenantId_VesselId_StartAt",
                schema: "env",
                table: "EmissionReports",
                columns: new[] { "TenantId", "VesselId", "StartAt" });

            // NP-05: the history cannot be changed, heads are never deleted, and nobody approves a factor set or decides about a fuel report that the same person wrote.
            migrationBuilder.Sql("""
                CREATE FUNCTION env.emission_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE writers uuid[];
                BEGIN
                    -- NP-05 QA: the decider is compared as a PERSON through approved account-person links (ended links count); the decider needs an active one.
                    IF TG_TABLE_NAME = 'EmissionFactorSetRevisions' AND NEW."Action" = 'APPROVE' THEN
                        SELECT array_agg(DISTINCT v."ActorId") INTO writers FROM env."EmissionFactorSetRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."SetId" = NEW."SetId" AND v."Action" IN ('CREATE','SAVE');
                    ELSIF TG_TABLE_NAME = 'EmissionReportRevisions' AND NEW."Action" IN ('VERIFY','RETURN','REOPEN') THEN
                        SELECT array_agg(DISTINCT v."ActorId") INTO writers FROM env."EmissionReportRevisions" v WHERE v."TenantId" = NEW."TenantId" AND v."ReportId" = NEW."ReportId" AND v."Action" IN ('CREATE','SAVE','SUBMIT','RECALL');
                    ELSE
                        RETURN NEW;
                    END IF;
                    writers := coalesce(writers, ARRAY[]::uuid[]);
                    IF NEW."ActorId" = ANY (writers) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ActorId" AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    IF EXISTS (SELECT 1 FROM unnest(writers) w WHERE NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = w AND p."ApprovedBy" IS NOT NULL)) THEN
                        RAISE EXCEPTION 'writer_person_link_required'; END IF;
                    IF EXISTS (SELECT 1 FROM hr."PersonAccounts" d JOIN hr."PersonAccounts" w ON w."TenantId" = d."TenantId" AND w."PersonId" = d."PersonId"
                        WHERE d."TenantId" = NEW."TenantId" AND d."AccountId" = NEW."ActorId" AND d."ApprovedBy" IS NOT NULL AND w."ApprovedBy" IS NOT NULL AND w."AccountId" = ANY (writers)) THEN
                        RAISE EXCEPTION 'separation_of_duties'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER emission_set_authority BEFORE INSERT ON env."EmissionFactorSetRevisions" FOR EACH ROW EXECUTE FUNCTION env.emission_authority();
                CREATE TRIGGER emission_report_authority BEFORE INSERT ON env."EmissionReportRevisions" FOR EACH ROW EXECUTE FUNCTION env.emission_authority();
                CREATE TRIGGER immutable_emission_set BEFORE UPDATE OR DELETE OR TRUNCATE ON env."EmissionFactorSetRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER immutable_emission_report BEFORE UPDATE OR DELETE OR TRUNCATE ON env."EmissionReportRevisions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_emission_set BEFORE DELETE OR TRUNCATE ON env."EmissionFactorSets" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER kept_emission_report BEFORE DELETE OR TRUNCATE ON env."EmissionReports" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Going back refuses while an approved set or a submitted fuel report exists: their history cannot be rebuilt.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM env."EmissionFactorSets" WHERE "State" <> 'DRAFT') OR EXISTS (SELECT 1 FROM env."EmissionReports" WHERE "State" NOT IN ('DRAFT','WITHDRAWN')) THEN RAISE EXCEPTION 'emission_rollback_refused'; END IF;
                END $$;
                DROP TRIGGER kept_emission_report ON env."EmissionReports"; DROP TRIGGER kept_emission_set ON env."EmissionFactorSets";
                DROP TRIGGER immutable_emission_report ON env."EmissionReportRevisions"; DROP TRIGGER immutable_emission_set ON env."EmissionFactorSetRevisions";
                DROP TRIGGER emission_report_authority ON env."EmissionReportRevisions"; DROP TRIGGER emission_set_authority ON env."EmissionFactorSetRevisions"; DROP FUNCTION env.emission_authority();
                """);
            migrationBuilder.DropTable(
                name: "EmissionFactorSetRevisions",
                schema: "env");

            migrationBuilder.DropTable(
                name: "EmissionReportRevisions",
                schema: "env");

            migrationBuilder.DropTable(
                name: "EmissionFactorSets",
                schema: "env");

            migrationBuilder.DropTable(
                name: "EmissionReports",
                schema: "env");
        }
    }
}
