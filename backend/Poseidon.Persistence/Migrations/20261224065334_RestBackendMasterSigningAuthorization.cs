using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <summary>REST-BACKEND-20261224 (NP-04, MLC A2.3.12): authorization of the master to sign monthly rest records on behalf of the master, and the
    /// signature reference to it. Database guards: no self-authorization, the grant is immutable except one revocation and never deleted, and a signature
    /// on behalf of the master is valid only inside the window and names the granting appointment. Down refuses while such rows exist.</summary>
    public partial class RestBackendMasterSigningAuthorization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DelegationId",
                schema: "crew",
                table: "RestSignatures",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RestSigningAuthorizations",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    DelegatePersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    DelegateAssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    DelegatePositionCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    GrantorActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantorPersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantorAuthorityId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantorAuthorityRoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrantorAuthorityHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ValidFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ValidTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    GrantedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RestSigningAuthorizations", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_RestSigningAuthorizations_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.CheckConstraint("CK_CrewRestSigningAuthorization_Values", "\"Revision\">0 AND \"ValidTo\">\"ValidFrom\" AND \"ValidTo\"<=\"ValidFrom\"+interval '184 days' AND \"DelegatePersonId\"<>\"GrantorPersonId\" AND \"GrantorAuthorityHash\" ~ '^[0-9A-Fa-f]{64}$' AND length(btrim(\"Reason\"))>=5 AND (\"RevokedAt\" IS NULL)=(\"RevokedBy\" IS NULL) AND (\"RevokedAt\" IS NULL)=(\"RevokeReason\" IS NULL) AND (\"RevokedBy\" IS NULL OR \"RevokedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_CrewRestSigningAuthorization_Assignment",
                        columns: x => new { x.TenantId, x.DelegateAssignmentId, x.VesselId, x.DelegatePersonId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id", "VesselId", "PersonId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RestSignatures_TenantId_DelegationId_VesselId",
                schema: "crew",
                table: "RestSignatures",
                columns: new[] { "TenantId", "DelegationId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_RestSigningAuthorizations_TenantId_DelegateAssignmentId_Ves~",
                schema: "crew",
                table: "RestSigningAuthorizations",
                columns: new[] { "TenantId", "DelegateAssignmentId", "VesselId", "DelegatePersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_RestSigningAuthorizations_TenantId_VesselId_DelegatePersonI~",
                schema: "crew",
                table: "RestSigningAuthorizations",
                columns: new[] { "TenantId", "VesselId", "DelegatePersonId", "ValidFrom" });

            migrationBuilder.AddForeignKey(
                name: "FK_CrewRestSignature_Delegation",
                schema: "crew",
                table: "RestSignatures",
                columns: new[] { "TenantId", "DelegationId", "VesselId" },
                principalSchema: "crew",
                principalTable: "RestSigningAuthorizations",
                principalColumns: new[] { "TenantId", "Id", "VesselId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.rest_signing_authorization_guard() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN RAISE EXCEPTION 'rest_signing_authorization_is_kept' USING ERRCODE = '55000'; END IF;
                    IF TG_OP = 'INSERT' THEN
                        -- The grantor acts through an approved link to exactly the named person, and never names a person linked to the own account (no self-authorization).
                        IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."GrantorActorId" AND p."PersonId" = NEW."GrantorPersonId"
                            AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                        IF NEW."DelegatePersonId" = NEW."GrantorPersonId" OR EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."GrantorActorId"
                            AND p."PersonId" = NEW."DelegatePersonId") THEN RAISE EXCEPTION 'self_authorization'; END IF;
                        IF NEW."RevokedAt" IS NOT NULL OR NEW."Revision" <> 1 THEN RAISE EXCEPTION 'invalid_transition'; END IF;
                        RETURN NEW;
                    END IF;
                    -- Update: only one revocation; the grant itself never changes.
                    IF OLD."RevokedAt" IS NOT NULL OR NEW."RevokedAt" IS NULL OR NEW."Revision" <> OLD."Revision" + 1
                       OR (NEW."TenantId", NEW."Id", NEW."VesselId", NEW."DelegatePersonId", NEW."DelegateAssignmentId", NEW."DelegatePositionCode", NEW."GrantorActorId", NEW."GrantorPersonId",
                           NEW."GrantorAuthorityId", NEW."GrantorAuthorityRoleId", NEW."GrantorAuthorityHash", NEW."Reason", NEW."ValidFrom", NEW."ValidTo", NEW."GrantedAt")
                          IS DISTINCT FROM (OLD."TenantId", OLD."Id", OLD."VesselId", OLD."DelegatePersonId", OLD."DelegateAssignmentId", OLD."DelegatePositionCode", OLD."GrantorActorId", OLD."GrantorPersonId",
                           OLD."GrantorAuthorityId", OLD."GrantorAuthorityRoleId", OLD."GrantorAuthorityHash", OLD."Reason", OLD."ValidFrom", OLD."ValidTo", OLD."GrantedAt")
                    THEN RAISE EXCEPTION 'invalid_transition'; END IF;
                    -- The delegate never revokes (nor ends) the own authorization.
                    IF EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."RevokedBy" AND p."PersonId" = NEW."DelegatePersonId")
                    THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "TR_RestSigningAuthorizations_Guard" BEFORE INSERT OR UPDATE OR DELETE ON crew."RestSigningAuthorizations"
                    FOR EACH ROW EXECUTE FUNCTION crew.rest_signing_authorization_guard();
                """);
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.rest_signature_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE subject uuid; d crew."RestSigningAuthorizations"%ROWTYPE;
                BEGIN
                    SELECT l."PersonId" INTO subject FROM crew."DutyLedgers" l WHERE l."TenantId" = NEW."TenantId" AND l."Id" = NEW."LedgerId";
                    IF subject IS NULL THEN RAISE EXCEPTION 'resource_not_found'; END IF;
                    IF (NEW."Role" = 'SEAFARER') <> (NEW."SignerPersonId" = subject) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ActorId" AND p."PersonId" = NEW."SignerPersonId"
                        AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    -- NP-04: a master signature names the Master appointment it was given under; a seafarer signature names none.
                    IF NEW."Role" = 'MASTER' AND (NEW."AuthorityId" IS NULL OR NEW."AuthorityRoleId" IS NULL OR NEW."AuthorityHash" IS NULL OR NEW."AuthorityHash" !~ '^[0-9A-Fa-f]{64}$')
                       OR NEW."Role" <> 'MASTER' AND (NEW."AuthorityId" IS NOT NULL OR NEW."AuthorityRoleId" IS NOT NULL OR NEW."AuthorityHash" IS NOT NULL OR NEW."DelegationId" IS NOT NULL) THEN RAISE EXCEPTION 'master_appointment_required'; END IF;
                    -- REST-BACKEND-20261224 (MLC A2.3.12): a signature on behalf of the master is the delegate's own, inside the authorization window, not revoked
                    -- before it, and names exactly the appointment of the master who granted it. The grantor never signs under the own authorization.
                    IF NEW."DelegationId" IS NOT NULL THEN
                        SELECT * INTO d FROM crew."RestSigningAuthorizations" a WHERE a."TenantId" = NEW."TenantId" AND a."Id" = NEW."DelegationId" AND a."VesselId" = NEW."VesselId";
                        IF NOT FOUND OR d."DelegatePersonId" <> NEW."SignerPersonId" OR d."GrantorPersonId" = NEW."SignerPersonId" OR d."GrantorActorId" = NEW."ActorId" OR d."GrantorPersonId" = subject
                           OR NEW."SignedAt" < d."ValidFrom" OR NEW."SignedAt" >= d."ValidTo" OR (d."RevokedAt" IS NOT NULL AND d."RevokedAt" <= NEW."SignedAt")
                           OR NEW."AuthorityId" <> d."GrantorAuthorityId" OR NEW."AuthorityRoleId" <> d."GrantorAuthorityRoleId" OR NEW."AuthorityHash" <> d."GrantorAuthorityHash"
                        THEN RAISE EXCEPTION 'master_appointment_required'; END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Authorizations and the signatures given under them are attributed records: going back would drop them. Stop first.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM crew."RestSigningAuthorizations") OR EXISTS (SELECT 1 FROM crew."RestSignatures" WHERE "DelegationId" IS NOT NULL)
                  THEN RAISE EXCEPTION 'rest_signing_authorization_rollback_refused: authorizations exist' USING ERRCODE='55000'; END IF;
                END $$;
                """);
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.rest_signature_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE subject uuid;
                BEGIN
                    SELECT l."PersonId" INTO subject FROM crew."DutyLedgers" l WHERE l."TenantId" = NEW."TenantId" AND l."Id" = NEW."LedgerId";
                    IF subject IS NULL THEN RAISE EXCEPTION 'resource_not_found'; END IF;
                    IF (NEW."Role" = 'SEAFARER') <> (NEW."SignerPersonId" = subject) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ActorId" AND p."PersonId" = NEW."SignerPersonId"
                        AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    -- NP-04: a master signature names the Master appointment it was given under; a seafarer signature names none.
                    IF NEW."Role" = 'MASTER' AND (NEW."AuthorityId" IS NULL OR NEW."AuthorityRoleId" IS NULL OR NEW."AuthorityHash" IS NULL OR NEW."AuthorityHash" !~ '^[0-9A-Fa-f]{64}$')
                       OR NEW."Role" <> 'MASTER' AND (NEW."AuthorityId" IS NOT NULL OR NEW."AuthorityRoleId" IS NOT NULL OR NEW."AuthorityHash" IS NOT NULL) THEN RAISE EXCEPTION 'master_appointment_required'; END IF;
                    RETURN NEW;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_CrewRestSignature_Delegation",
                schema: "crew",
                table: "RestSignatures");

            migrationBuilder.DropTable(
                name: "RestSigningAuthorizations",
                schema: "crew");

            migrationBuilder.DropIndex(
                name: "IX_RestSignatures_TenantId_DelegationId_VesselId",
                schema: "crew",
                table: "RestSignatures");

            migrationBuilder.DropColumn(
                name: "DelegationId",
                schema: "crew",
                table: "RestSignatures");

            migrationBuilder.Sql("DROP FUNCTION IF EXISTS crew.rest_signing_authorization_guard();");
        }
    }
}
