using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CumulativeCrewAuthors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Same rules as CrewWorkRestPolicy.Independent and CompetencePoolEndpoints.Authored. The existing history is enough; no row changes.
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.guard_duty_ledger_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('RETURN','VERIFY') AND EXISTS (
                    SELECT 1 FROM crew."DutyLedgerRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."LedgerId"=NEW."LedgerId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REOPEN'))
                  THEN RAISE EXCEPTION 'Duty ledger reviewer prepared this record' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE OR REPLACE FUNCTION crew.guard_competence_definition_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('RETURN','PUBLISH') AND EXISTS (
                    SELECT 1 FROM crew."CompetenceDefinitionRevisions" r
                    LEFT JOIN crew."CompetenceDefinitionRevisions" b ON b."TenantId"=r."TenantId" AND b."DefinitionId"=r."DefinitionId" AND b."Revision"=r."Revision"-1
                    WHERE r."TenantId"=NEW."TenantId" AND r."DefinitionId"=NEW."DefinitionId" AND r."ActorId"=NEW."ActorId" AND (
                      r."Action" IN ('SAVE','SUBMIT','REVISE') AND r."Revision">COALESCE((SELECT max(p."Revision") FROM crew."CompetenceDefinitionRevisions" p
                        WHERE p."TenantId"=NEW."TenantId" AND p."DefinitionId"=NEW."DefinitionId" AND p."Action"='PUBLISH'),0)
                      OR r."Action"='SAVE' AND (r."Title" IS DISTINCT FROM b."Title" OR r."Statement" IS DISTINCT FROM b."Statement"
                        OR r."Family" IS DISTINCT FROM b."Family" AND r."Family" IS NOT DISTINCT FROM NEW."Family"
                        OR r."Critical" IS DISTINCT FROM b."Critical" AND r."Critical" IS NOT DISTINCT FROM NEW."Critical"
                        OR r."VesselTypeScope" IS DISTINCT FROM b."VesselTypeScope" AND r."VesselTypeScope" IS NOT DISTINCT FROM NEW."VesselTypeScope"
                        OR r."EvidenceType" IS DISTINCT FROM b."EvidenceType" AND r."EvidenceType" IS NOT DISTINCT FROM NEW."EvidenceType"
                        OR r."SourceReference" IS DISTINCT FROM b."SourceReference" AND r."SourceReference" IS NOT DISTINCT FROM NEW."SourceReference"
                        OR r."RegulatoryReference" IS DISTINCT FROM b."RegulatoryReference" AND r."RegulatoryReference" IS NOT DISTINCT FROM NEW."RegulatoryReference"
                        OR r."ValidityMonths" IS DISTINCT FROM b."ValidityMonths" AND r."ValidityMonths" IS NOT DISTINCT FROM NEW."ValidityMonths"
                        OR r."Scale" IS DISTINCT FROM b."Scale" AND r."Scale" IS NOT DISTINCT FROM NEW."Scale")))
                  THEN RAISE EXCEPTION 'Competence definition reviewer prepared this revision' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE OR REPLACE FUNCTION crew.guard_duty_ledger_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('RETURN','VERIFY') AND EXISTS (
                    SELECT 1 FROM crew."DutyLedgerRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."LedgerId"=NEW."LedgerId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REOPEN')
                      AND r."Revision">COALESCE((SELECT max(p."Revision") FROM crew."DutyLedgerRevisions" p
                        WHERE p."TenantId"=NEW."TenantId" AND p."LedgerId"=NEW."LedgerId" AND p."Action"='VERIFY'),0))
                  THEN RAISE EXCEPTION 'Duty ledger reviewer prepared this record' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE OR REPLACE FUNCTION crew.guard_competence_definition_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('RETURN','PUBLISH') AND EXISTS (
                    SELECT 1 FROM crew."CompetenceDefinitionRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."DefinitionId"=NEW."DefinitionId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REVISE')
                      AND r."Revision">COALESCE((SELECT max(p."Revision") FROM crew."CompetenceDefinitionRevisions" p
                        WHERE p."TenantId"=NEW."TenantId" AND p."DefinitionId"=NEW."DefinitionId" AND p."Action"='PUBLISH'),0))
                  THEN RAISE EXCEPTION 'Competence definition reviewer prepared this revision' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                """);
        }
    }
}
