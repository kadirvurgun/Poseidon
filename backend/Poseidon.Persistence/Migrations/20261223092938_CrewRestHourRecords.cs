using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CrewRestHourRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RestExceptions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PeriodEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Basis = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RestExceptions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewRestException_Values", "\"State\" IN ('REQUESTED','APPROVED','REJECTED') AND \"Basis\" IN ('SHIP_SAFETY','PERSONS_ON_BOARD','CARGO','ASSIST_OTHER_SHIP','PERSONS_IN_DISTRESS') AND \"Revision\">0 AND \"PeriodEnd\">\"PeriodStart\" AND \"PeriodEnd\"<=\"PeriodStart\"+interval '168 hours' AND ((\"State\"='REQUESTED' AND \"DecidedBy\" IS NULL AND \"DecidedAt\" IS NULL) OR (\"State\"<>'REQUESTED' AND \"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND \"DecidedBy\"<>\"RequestedBy\"))");
                    table.ForeignKey(
                        name: "FK_RestExceptions_Assignments_TenantId_AssignmentId_VesselId_P~",
                        columns: x => new { x.TenantId, x.AssignmentId, x.VesselId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id", "VesselId", "PersonId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RestSignatures",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    LedgerId = table.Column<Guid>(type: "uuid", nullable: false),
                    ContentRevision = table.Column<long>(type: "bigint", nullable: false),
                    Role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SignerPersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    SignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RestSignatures", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewRestSignature_Values", "\"Role\" IN ('SEAFARER','MASTER') AND \"ContentRevision\">0");
                    table.ForeignKey(
                        name: "FK_RestSignatures_DutyLedgers_TenantId_LedgerId_VesselId",
                        columns: x => new { x.TenantId, x.LedgerId, x.VesselId },
                        principalSchema: "crew",
                        principalTable: "DutyLedgers",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RestExceptions_TenantId_AssignmentId_VesselId_PersonId",
                schema: "crew",
                table: "RestExceptions",
                columns: new[] { "TenantId", "AssignmentId", "VesselId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_RestExceptions_TenantId_PersonId_PeriodStart",
                schema: "crew",
                table: "RestExceptions",
                columns: new[] { "TenantId", "PersonId", "PeriodStart" });

            migrationBuilder.CreateIndex(
                name: "IX_RestExceptions_TenantId_VesselId_PeriodStart",
                schema: "crew",
                table: "RestExceptions",
                columns: new[] { "TenantId", "VesselId", "PeriodStart" });

            migrationBuilder.CreateIndex(
                name: "IX_RestSignatures_TenantId_LedgerId_ContentRevision_Role",
                schema: "crew",
                table: "RestSignatures",
                columns: new[] { "TenantId", "LedgerId", "ContentRevision", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RestSignatures_TenantId_LedgerId_VesselId",
                schema: "crew",
                table: "RestSignatures",
                columns: new[] { "TenantId", "LedgerId", "VesselId" });
            // NP-04: signatures are append-only, exceptions are never deleted (the audited SaveChanges path refuses the same).
            migrationBuilder.Sql("""
                CREATE TRIGGER "RestSignatures_Immutable" BEFORE UPDATE OR DELETE ON crew."RestSignatures" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RestSignatures_NoTruncate" BEFORE TRUNCATE ON crew."RestSignatures" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RestExceptions_NoDelete" BEFORE DELETE OR TRUNCATE ON crew."RestExceptions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
            // NP-04: an exception under MLC A2.3.14 is decided by another PERSON: the decider needs an active approved link, the requesting account an approved link,
            // and neither the requester's person nor the seafarer may be the decider's person. Same codes as the API.
            migrationBuilder.Sql("""
                CREATE FUNCTION crew.rest_exception_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    -- A request starts undecided; a decision is made once and is then final.
                    IF TG_OP = 'INSERT' THEN
                        IF NEW."State" <> 'REQUESTED' OR NEW."DecidedBy" IS NOT NULL OR NEW."DecidedAt" IS NOT NULL OR NEW."DecisionReason" IS NOT NULL THEN RAISE EXCEPTION 'invalid_transition'; END IF;
                        RETURN NEW;
                    END IF;
                    IF OLD."State" <> 'REQUESTED' THEN RAISE EXCEPTION 'invalid_transition'; END IF;
                    IF NEW."DecidedBy" IS NULL THEN
                        IF NEW."State" <> 'REQUESTED' THEN RAISE EXCEPTION 'invalid_transition'; END IF;
                        RETURN NEW;
                    END IF;
                    IF NEW."DecidedBy" = NEW."RequestedBy" THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."DecidedBy" AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."RequestedBy" AND p."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'writer_person_link_required'; END IF;
                    IF EXISTS (SELECT 1 FROM hr."PersonAccounts" d WHERE d."TenantId" = NEW."TenantId" AND d."AccountId" = NEW."DecidedBy" AND d."ApprovedBy" IS NOT NULL AND
                        (d."PersonId" = NEW."PersonId" OR EXISTS (SELECT 1 FROM hr."PersonAccounts" w WHERE w."TenantId" = d."TenantId" AND w."PersonId" = d."PersonId" AND w."AccountId" = NEW."RequestedBy" AND w."ApprovedBy" IS NOT NULL))) THEN
                        RAISE EXCEPTION 'separation_of_duties'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "RestExceptions_Authority" BEFORE INSERT OR UPDATE ON crew."RestExceptions" FOR EACH ROW EXECUTE FUNCTION crew.rest_exception_authority();
                """);
            // NP-04: the seafarer signs only the own record and the master never the own record, also below the application.
            migrationBuilder.Sql("""
                CREATE FUNCTION crew.rest_signature_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE subject uuid;
                BEGIN
                    SELECT l."PersonId" INTO subject FROM crew."DutyLedgers" l WHERE l."TenantId" = NEW."TenantId" AND l."Id" = NEW."LedgerId";
                    IF subject IS NULL THEN RAISE EXCEPTION 'resource_not_found'; END IF;
                    IF (NEW."Role" = 'SEAFARER') <> (NEW."SignerPersonId" = subject) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ActorId" AND p."PersonId" = NEW."SignerPersonId"
                        AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "RestSignatures_Authority" BEFORE INSERT ON crew."RestSignatures" FOR EACH ROW EXECUTE FUNCTION crew.rest_signature_authority();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Signatures and exception decisions are attributed records about seafarers' hours; going back would drop them. Stop first.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM crew."RestSignatures") OR EXISTS (SELECT 1 FROM crew."RestExceptions")
                THEN RAISE EXCEPTION 'rest_record_rollback_refused: rest signatures or exceptions exist; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                DROP FUNCTION IF EXISTS crew.rest_exception_authority() CASCADE;
                DROP FUNCTION IF EXISTS crew.rest_signature_authority() CASCADE;
                """);
            migrationBuilder.DropTable(
                name: "RestExceptions",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "RestSignatures",
                schema: "crew");
        }
    }
}
