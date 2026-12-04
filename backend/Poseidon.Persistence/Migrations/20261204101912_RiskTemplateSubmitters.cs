using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RiskTemplateSubmitters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // An edit after a returned review cleared the submitter. The append-only command receipts still name everyone who submitted
            // a template revision; add them to that revision's authors (hash and content do not change).
            migrationBuilder.Sql("""
                UPDATE hse."RiskTemplateRevisions" r SET "AuthorsJson" = s.authors
                FROM (
                  SELECT x."TenantId", x."TemplateId", x."Revision", jsonb_agg(DISTINCT a.id ORDER BY a.id)::text AS authors
                  FROM hse."RiskTemplateRevisions" x
                  CROSS JOIN LATERAL (
                    SELECT jsonb_array_elements_text(x."AuthorsJson"::jsonb) AS id
                    UNION
                    SELECT c."ActorId"::text FROM hse."RiskCommandReceipts" c
                    WHERE c."TenantId"=x."TenantId" AND c."ResourceId"=x."TemplateId" AND c."Revision"=x."Revision" AND c."Action"='RiskTemplateSubmit'
                  ) a
                  GROUP BY x."TenantId", x."TemplateId", x."Revision"
                ) s
                WHERE r."TenantId"=s."TenantId" AND r."TemplateId"=s."TemplateId" AND r."Revision"=s."Revision"
                  AND EXISTS (SELECT 1 FROM hse."RiskCommandReceipts" c WHERE c."TenantId"=r."TenantId" AND c."ResourceId"=r."TemplateId"
                    AND c."Revision"=r."Revision" AND c."Action"='RiskTemplateSubmit' AND NOT r."AuthorsJson"::jsonb ? c."ActorId"::text);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the added people did submit the revision, and who was added is not recorded separately.
        }
    }
}
