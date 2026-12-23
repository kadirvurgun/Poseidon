using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CargoRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cargo");

            migrationBuilder.CreateTable(
                name: "CargoCases",
                schema: "cargo",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    Form = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PriorState = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    RetractionCause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    VersionNo = table.Column<long>(type: "bigint", nullable: false),
                    ContentRevision = table.Column<long>(type: "bigint", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CargoCases", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_CargoCases_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.CheckConstraint("CK_CargoCase_Values", "\"State\" IN ('DRAFT','SUBMITTED','CLOSED','RETRACTION_REQUESTED','RETRACTED') AND \"Form\" IN ('UNKNOWN','PACKAGED','SOLID_BULK','LIQUID_BULK','GAS_BULK','OTHER') AND \"Revision\">0 AND \"ContentRevision\">0 AND \"ContentRevision\"<=\"Revision\" AND \"VersionNo\">=0 AND (\"State\" NOT IN ('SUBMITTED','CLOSED') OR \"VersionNo\">0) AND (\"State\"='RETRACTION_REQUESTED')=(\"PriorState\" IS NOT NULL) AND (\"PriorState\" IS NULL OR \"PriorState\" IN ('DRAFT','SUBMITTED')) AND (\"State\" IN ('RETRACTION_REQUESTED','RETRACTED'))=(\"RetractionCause\" IS NOT NULL) AND (\"RetractionCause\" IS NULL OR \"RetractionCause\" IN ('DUPLICATE','WRONG_VESSEL','NOT_OCCURRED','ERRONEOUS_SOURCE')) AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND length(btrim(\"Name\"))>0");
                    table.ForeignKey(
                        name: "FK_CargoCases_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CargoCaseRevisions",
                schema: "cargo",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Cause = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: true),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CargoCaseRevisions", x => new { x.TenantId, x.CaseId, x.Revision });
                    table.CheckConstraint("CK_CargoCaseRevision_Values", "\"State\" IN ('DRAFT','SUBMITTED','CLOSED','RETRACTION_REQUESTED','RETRACTED') AND \"Action\" IN ('SAVE','SUBMIT','CORRECT','CLOSE','REOPEN','REQUEST_RETRACTION','ACCEPT_RETRACTION','REJECT_RETRACTION','REVIEW_CLASSIFICATION','OBSERVE','REVIEW_OBSERVATION') AND \"Revision\">0 AND \"VersionNo\">=0 AND (\"Action\"='SAVE')=(\"ContentJson\" IS NOT NULL) AND (\"Action\"='REQUEST_RETRACTION')=(\"Cause\" IS NOT NULL) AND (\"Cause\" IS NULL OR \"Cause\" IN ('DUPLICATE','WRONG_VESSEL','NOT_OCCURRED','ERRONEOUS_SOURCE')) AND (\"Action\" IN ('SAVE','SUBMIT','OBSERVE','REVIEW_OBSERVATION','REVIEW_CLASSIFICATION') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\")>=10) AND (\"Action\"='ACCEPT_RETRACTION')=(\"State\"='RETRACTED')");
                    table.ForeignKey(
                        name: "FK_CargoCaseRevisions_CargoCases_TenantId_CaseId_VesselId",
                        columns: x => new { x.TenantId, x.CaseId, x.VesselId },
                        principalSchema: "cargo",
                        principalTable: "CargoCases",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CargoObservations",
                schema: "cargo",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<long>(type: "bigint", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Supersedes = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CargoObservations", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_CargoObservations_TenantId_CaseId_Id", x => new { x.TenantId, x.CaseId, x.Id });
                    table.CheckConstraint("CK_CargoObservation_Values", "(\"Kind\"='SEGREGATION' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','FAIL','PASS') OR \"Kind\"='MARKING' AND \"Outcome\" IN ('UNKNOWN','ATTENTION','INCORRECT','CORRECT') OR \"Kind\"='COMPATIBILITY' AND \"Outcome\" IN ('UNKNOWN','REVIEW','FAIL','PASS') OR \"Kind\"='EVIDENCE_COMPLETENESS' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='CREW_COMPETENCE' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='EQUIPMENT' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='BULK_CONDITION' AND \"Outcome\" IN ('UNKNOWN') OR \"Kind\"='GRAIN_PLAN' AND \"Outcome\" IN ('UNKNOWN')) AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Description\")>=10 AND \"Supersedes\" IS DISTINCT FROM \"Id\"");
                    table.ForeignKey(
                        name: "FK_CargoObservations_CargoCases_TenantId_CaseId_VesselId",
                        columns: x => new { x.TenantId, x.CaseId, x.VesselId },
                        principalSchema: "cargo",
                        principalTable: "CargoCases",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CargoObservations_CargoObservations_TenantId_CaseId_Superse~",
                        columns: x => new { x.TenantId, x.CaseId, x.Supersedes },
                        principalSchema: "cargo",
                        principalTable: "CargoObservations",
                        principalColumns: new[] { "TenantId", "CaseId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CargoReviews",
                schema: "cargo",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<long>(type: "bigint", nullable: false),
                    ObservationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Result = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CargoReviews", x => new { x.TenantId, x.CaseId, x.Revision });
                    table.CheckConstraint("CK_CargoReview_Values", "(\"ObservationId\" IS NULL AND \"Result\" IN ('REJECTED','INCONCLUSIVE') OR \"ObservationId\" IS NOT NULL AND \"Result\" IN ('UNKNOWN','FAIL')) AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Reason\")>=10");
                    table.ForeignKey(
                        name: "FK_CargoReviews_CargoCases_TenantId_CaseId_VesselId",
                        columns: x => new { x.TenantId, x.CaseId, x.VesselId },
                        principalSchema: "cargo",
                        principalTable: "CargoCases",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CargoReviews_CargoObservations_TenantId_CaseId_ObservationId",
                        columns: x => new { x.TenantId, x.CaseId, x.ObservationId },
                        principalSchema: "cargo",
                        principalTable: "CargoObservations",
                        principalColumns: new[] { "TenantId", "CaseId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CargoCaseRevisions_TenantId_CaseId_VesselId",
                schema: "cargo",
                table: "CargoCaseRevisions",
                columns: new[] { "TenantId", "CaseId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_CargoCases_TenantId_VesselId_Code",
                schema: "cargo",
                table: "CargoCases",
                columns: new[] { "TenantId", "VesselId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CargoObservations_TenantId_CaseId_Supersedes",
                schema: "cargo",
                table: "CargoObservations",
                columns: new[] { "TenantId", "CaseId", "Supersedes" });

            migrationBuilder.CreateIndex(
                name: "IX_CargoObservations_TenantId_CaseId_VesselId",
                schema: "cargo",
                table: "CargoObservations",
                columns: new[] { "TenantId", "CaseId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_CargoObservations_TenantId_Supersedes",
                schema: "cargo",
                table: "CargoObservations",
                columns: new[] { "TenantId", "Supersedes" },
                unique: true,
                filter: "\"Supersedes\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_CaseId_ObservationId",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "CaseId", "ObservationId" });

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_CaseId_VersionNo",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "CaseId", "VersionNo" },
                unique: true,
                filter: "\"ObservationId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_CaseId_VesselId",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "CaseId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_CargoReviews_TenantId_ObservationId",
                schema: "cargo",
                table: "CargoReviews",
                columns: new[] { "TenantId", "ObservationId" },
                unique: true,
                filter: "\"ObservationId\" IS NOT NULL");

            // SCREENS-CARGO: history is immutable, and nobody decides about a file they wrote, submitted, corrected or asked to retract,
            // nor about an observation in a file they observed for. The whole history counts, also after a correction or a refused request.
            migrationBuilder.Sql("""
                CREATE FUNCTION cargo.reject_history_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Cargo declaration history is immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER cargo_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON cargo."CargoCaseRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION cargo.reject_history_mutation();
                CREATE TRIGGER cargo_observation_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON cargo."CargoObservations"
                FOR EACH STATEMENT EXECUTE FUNCTION cargo.reject_history_mutation();
                CREATE TRIGGER cargo_review_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON cargo."CargoReviews"
                FOR EACH STATEMENT EXECUTE FUNCTION cargo.reject_history_mutation();
                CREATE FUNCTION cargo.wrote_case(tenant uuid, file uuid, actor uuid) RETURNS boolean LANGUAGE sql STABLE AS $$
                  SELECT EXISTS (SELECT 1 FROM cargo."CargoCaseRevisions" r WHERE r."TenantId"=tenant AND r."CaseId"=file AND r."ActorId"=actor
                    AND r."Action" IN ('SAVE','SUBMIT','CORRECT','REQUEST_RETRACTION')) $$;
                CREATE FUNCTION cargo.guard_retraction() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('ACCEPT_RETRACTION','REJECT_RETRACTION') AND cargo.wrote_case(NEW."TenantId",NEW."CaseId",NEW."ActorId")
                  THEN RAISE EXCEPTION 'The deciding account wrote this cargo declaration' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cargo_retraction_guard BEFORE INSERT ON cargo."CargoCaseRevisions"
                FOR EACH ROW EXECUTE FUNCTION cargo.guard_retraction();
                CREATE FUNCTION cargo.guard_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF cargo.wrote_case(NEW."TenantId",NEW."CaseId",NEW."ActorId") OR NEW."ObservationId" IS NOT NULL AND EXISTS (
                    SELECT 1 FROM cargo."CargoObservations" o WHERE o."TenantId"=NEW."TenantId" AND o."CaseId"=NEW."CaseId" AND o."ActorId"=NEW."ActorId")
                  THEN RAISE EXCEPTION 'The reviewing account wrote this cargo declaration or observed for it' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cargo_review_guard BEFORE INSERT ON cargo."CargoReviews"
                FOR EACH ROW EXECUTE FUNCTION cargo.guard_review();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CargoCaseRevisions",
                schema: "cargo");

            migrationBuilder.DropTable(
                name: "CargoReviews",
                schema: "cargo");

            migrationBuilder.DropTable(
                name: "CargoObservations",
                schema: "cargo");

            migrationBuilder.DropTable(
                name: "CargoCases",
                schema: "cargo");

            migrationBuilder.Sql("DROP FUNCTION cargo.guard_review(); DROP FUNCTION cargo.guard_retraction(); DROP FUNCTION cargo.wrote_case(uuid,uuid,uuid); DROP FUNCTION cargo.reject_history_mutation();");
        }
    }
}
