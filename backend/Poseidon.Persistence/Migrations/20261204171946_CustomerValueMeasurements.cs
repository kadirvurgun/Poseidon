using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerValueMeasurements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ValueMeasurements",
                schema: "governance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Measure = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Mode = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Phase = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PeriodStart = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RawJson = table.Column<string>(type: "text", nullable: false),
                    Value = table.Column<decimal>(type: "numeric(12,1)", precision: 12, scale: 1, nullable: true),
                    Sample = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Note = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    RuleId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleRevision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReviewReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ValueMeasurements", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ValueMeasurement_State", "\"Measure\" IN ('TASK_SUCCESS','EVIDENCE_SEARCH_TIME','DUPLICATE_ENTRY','EVIDENCE_COMPLETENESS','READINESS_ACCURACY','OFFLINE_SUCCESS','AI_CORRECTION','ADOPTION') AND \"Mode\" IN ('SHIP','TUG') AND \"Phase\" IN ('BASELINE','CURRENT') AND \"State\" IN ('RECORDED','CONFIRMED','REJECTED') AND \"PeriodEnd\">\"PeriodStart\" AND \"Sample\">=0 AND (\"Value\" IS NULL OR \"Value\">=0 AND \"Sample\">0) AND char_length(\"Reference\")>0 AND (\"State\"='RECORDED')=(\"ReviewedBy\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewedAt\" IS NULL) AND (\"ReviewedBy\" IS NULL)=(\"ReviewReason\" IS NULL) AND (\"ReviewedBy\" IS NULL OR \"ReviewedBy\"<>\"ActorId\") AND (\"State\"<>'CONFIRMED' OR \"Value\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ValueMeasurement_Rule",
                        columns: x => new { x.TenantId, x.RuleId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ValueMeasurements_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ValueMeasurements_TenantId_Measure_Mode_Phase_State_PeriodS~",
                schema: "governance",
                table: "ValueMeasurements",
                columns: new[] { "TenantId", "Measure", "Mode", "Phase", "State", "PeriodStart" });

            migrationBuilder.CreateIndex(
                name: "IX_ValueMeasurements_TenantId_RuleId",
                schema: "governance",
                table: "ValueMeasurements",
                columns: new[] { "TenantId", "RuleId" });

            migrationBuilder.Sql("""
                -- The raw numbers stay as recorded; one review by another person finishes a measurement. The method must be the approved one.
                CREATE FUNCTION governance.guard_value_measurement() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP='DELETE' OR TG_OP='UPDATE' AND (OLD."State"<>'RECORDED' OR
                     (to_jsonb(NEW)-'State'-'ReviewedBy'-'ReviewedAt'-'ReviewReason') IS DISTINCT FROM (to_jsonb(OLD)-'State'-'ReviewedBy'-'ReviewedAt'-'ReviewReason'))
                  THEN RAISE EXCEPTION 'A recorded measurement is immutable' USING ERRCODE='55000'; END IF;
                  IF TG_OP='INSERT' AND NOT EXISTS (SELECT 1 FROM config."CompanyRules" c WHERE c."TenantId"=NEW."TenantId" AND c."Id"=NEW."RuleId" AND c."Revision"=NEW."RuleRevision" AND c."Kind"='CUSTOMER_VALUE_METHOD' AND c."State"='APPROVED')
                  THEN RAISE EXCEPTION 'A measurement needs the approved method' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER value_measurement_guard BEFORE INSERT OR UPDATE OR DELETE ON governance."ValueMeasurements" FOR EACH ROW EXECUTE FUNCTION governance.guard_value_measurement();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ValueMeasurements",
                schema: "governance");

            migrationBuilder.Sql("""
                DROP FUNCTION governance.guard_value_measurement();
                """);
        }
    }
}
