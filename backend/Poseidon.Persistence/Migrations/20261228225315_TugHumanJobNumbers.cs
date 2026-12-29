using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TugHumanJobNumbers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "JobNumberReassignments",
                schema: "tug",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    OldNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    NewNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    JobStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReassignedBy = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    CorrelationId = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ReassignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobNumberReassignments", x => new { x.TenantId, x.JobId });
                    table.ForeignKey(
                        name: "FK_JobNumberReassignments_Jobs_TenantId_JobId",
                        columns: x => new { x.TenantId, x.JobId },
                        principalSchema: "tug",
                        principalTable: "Jobs",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobNumberReassignments_TenantId_OldNumber",
                schema: "tug",
                table: "JobNumberReassignments",
                columns: new[] { "TenantId", "OldNumber" },
                unique: true);

            // UAT-QA-016: jobs that still carry a GUID number ("TUG-<32 hex>", seed "TUG-SYN-<32 hex>") get a short number in this one
            // controlled step. Every such job is renumbered whatever its state: drafts, submitted, cancelled and CLOSED jobs alike (the
            // closed-job guard is suspended for that reason); the state each job had is kept in JobStatus. Numbering scope is the TENANT
            // (as the runtime: TugJobs tenant query filter + unique (TenantId, JobNumber) index), per UTC year of the first saved
            // revision, ordered by that time and then by id. Synthetic seed jobs read "RMK-SYN-<vessel code>", or for a code longer than
            // 31 characters "RMK-SYN-<first 22 characters>-<first 9 hex digits of the vessel id>" (always 40 characters, so it meets
            // neither another cut code nor a short form; TugJobNumbers.Synthetic is the same rule). The immutability triggers are
            // suspended only for this statement block inside the migration transaction.
            // Explicit equivalent audit (raw SQL bypasses the audited SaveChanges path): every change is one append-only row in
            // tug."JobNumberReassignments" with the old and new number, the reason, the job state, the system actor "system:migration"
            // and this migration as correlation id. No business content, revision, actor or hash of the job changes.
            migrationBuilder.Sql("""
                ALTER TABLE tug."JobRevisions" DISABLE TRIGGER immutable_tug;
                ALTER TABLE tug."Jobs" DISABLE TRIGGER tug_context;
                ALTER TABLE tug."Jobs" DISABLE TRIGGER tug_closed_job_guard;
                WITH firsts AS (
                    SELECT j."TenantId", j."Id", j."VesselId", j."JobNumber" AS old, j."Status" AS status,
                        COALESCE((SELECT min(r."SavedAt") FROM tug."JobRevisions" r WHERE r."TenantId" = j."TenantId" AND r."JobId" = j."Id"), j."SavedAt") AS created
                    FROM tug."Jobs" j
                    WHERE j."JobNumber" LIKE 'TUG-%'),
                numbered AS (
                    SELECT f.*, EXTRACT(YEAR FROM f.created AT TIME ZONE 'UTC')::int AS yr,
                        ROW_NUMBER() OVER (PARTITION BY f."TenantId", EXTRACT(YEAR FROM f.created AT TIME ZONE 'UTC') ORDER BY f.created, f."Id") AS seq
                    FROM firsts f WHERE f.old NOT LIKE 'TUG-SYN-%')
                INSERT INTO tug."JobNumberReassignments" ("TenantId", "JobId", "OldNumber", "NewNumber", "Reason", "JobStatus", "ReassignedBy", "CorrelationId", "ReassignedAt")
                SELECT n."TenantId", n."Id", n.old, 'RMK-' || lpad(n.yr::text, 4, '0') || '-' || lpad(n.seq::text, 4, '0'), 'UAT-QA-016 short sequential job number',
                    n.status, 'system:migration', '20261228225315_TugHumanJobNumbers', now()
                FROM numbered n
                UNION ALL
                SELECT f."TenantId", f."Id", f.old,
                    CASE WHEN length(v."Code") <= 31 THEN 'RMK-SYN-' || v."Code"
                         ELSE 'RMK-SYN-' || left(v."Code", 22) || '-' || left(replace(v."Id"::text, '-', ''), 9) END,
                    'UAT-QA-016 synthetic seed job number', f.status, 'system:migration', '20261228225315_TugHumanJobNumbers', now()
                FROM firsts f JOIN core."Vessels" v ON v."TenantId" = f."TenantId" AND v."Id" = f."VesselId"
                WHERE f.old LIKE 'TUG-SYN-%';
                UPDATE tug."Jobs" j SET "JobNumber" = m."NewNumber"
                FROM tug."JobNumberReassignments" m WHERE m."TenantId" = j."TenantId" AND m."JobId" = j."Id";
                UPDATE tug."JobRevisions" r SET "JobNumber" = m."NewNumber"
                FROM tug."JobNumberReassignments" m WHERE m."TenantId" = r."TenantId" AND m."JobId" = r."JobId";
                ALTER TABLE tug."Jobs" ENABLE TRIGGER tug_closed_job_guard;
                ALTER TABLE tug."Jobs" ENABLE TRIGGER tug_context;
                ALTER TABLE tug."JobRevisions" ENABLE TRIGGER immutable_tug;
                CREATE TRIGGER immutable_tug BEFORE UPDATE OR DELETE OR TRUNCATE ON tug."JobNumberReassignments" FOR EACH STATEMENT EXECUTE FUNCTION tug.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TRIGGER IF EXISTS immutable_tug ON tug."JobNumberReassignments";
                ALTER TABLE tug."JobRevisions" DISABLE TRIGGER immutable_tug;
                ALTER TABLE tug."Jobs" DISABLE TRIGGER tug_context;
                ALTER TABLE tug."Jobs" DISABLE TRIGGER tug_closed_job_guard;
                UPDATE tug."Jobs" j SET "JobNumber" = m."OldNumber"
                FROM tug."JobNumberReassignments" m WHERE m."TenantId" = j."TenantId" AND m."JobId" = j."Id";
                UPDATE tug."JobRevisions" r SET "JobNumber" = m."OldNumber"
                FROM tug."JobNumberReassignments" m WHERE m."TenantId" = r."TenantId" AND m."JobId" = r."JobId";
                ALTER TABLE tug."Jobs" ENABLE TRIGGER tug_closed_job_guard;
                ALTER TABLE tug."Jobs" ENABLE TRIGGER tug_context;
                ALTER TABLE tug."JobRevisions" ENABLE TRIGGER immutable_tug;
                """);
            migrationBuilder.DropTable(
                name: "JobNumberReassignments",
                schema: "tug");
        }
    }
}
