using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReportScheduledDelivery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EmailDelivery",
                schema: "config",
                table: "ReportSchedules",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ReportRunDeliveries",
                schema: "config",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RunId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FailureCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReportRunDeliveries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ReportRunDelivery_State", "\"Revision\">0 AND \"State\" IN ('PENDING','SENT','FAILED','NOT_CONFIGURED') AND \"Attempts\" BETWEEN 0 AND 3 AND (\"State\"='PENDING')=(\"CompletedAt\" IS NULL) AND (\"State\"='PENDING')=(\"NextAttemptAt\" IS NOT NULL) AND (\"State\"<>'FAILED' OR \"FailureCode\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ReportRunDeliveries_ReportRuns_TenantId_RunId",
                        columns: x => new { x.TenantId, x.RunId },
                        principalSchema: "config",
                        principalTable: "ReportRuns",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReportRunDeliveries_TenantId_RunId",
                schema: "config",
                table: "ReportRunDeliveries",
                columns: new[] { "TenantId", "RunId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReportRunDeliveries_TenantId_State_NextAttemptAt",
                schema: "config",
                table: "ReportRunDeliveries",
                columns: new[] { "TenantId", "State", "NextAttemptAt" });
            // NP-10: a finished delivery (SENT, FAILED, NOT_CONFIGURED) is never reopened or moved to another run or owner; each change is one revision.
            // Removal stays possible for the retention of old runs (audited in the application).
            migrationBuilder.Sql("""
                CREATE FUNCTION config.guard_report_run_delivery() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF OLD."State"<>'PENDING' OR OLD."RunId"<>NEW."RunId" OR OLD."OwnerId"<>NEW."OwnerId" OR OLD."TenantId"<>NEW."TenantId" OR NEW."Revision"<>OLD."Revision"+1
                  THEN RAISE EXCEPTION 'A finished report delivery is immutable' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER report_run_delivery_guard BEFORE UPDATE ON config."ReportRunDeliveries" FOR EACH ROW EXECUTE FUNCTION config.guard_report_run_delivery();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP FUNCTION config.guard_report_run_delivery() CASCADE;""");
            migrationBuilder.DropTable(
                name: "ReportRunDeliveries",
                schema: "config");

            migrationBuilder.DropColumn(
                name: "EmailDelivery",
                schema: "config",
                table: "ReportSchedules");
        }
    }
}
