using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    // UX-OPS-REMOVE: one immutable row per cancelled operational record. No existing table is changed. Down refuses while a cancellation exists:
    // without it the record would silently count as open again and its reason would be lost.
    public partial class RecordCancellations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RecordCancellations",
                schema: "operations",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Module = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordRevision = table.Column<long>(type: "bigint", nullable: false),
                    RecordVersion = table.Column<long>(type: "bigint", nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    CancelledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecordCancellations", x => new { x.TenantId, x.Module, x.RecordId });
                    table.CheckConstraint("CK_RecordCancellation_Values", "\"Module\" IN ('WorkOrder','Defect','Noon','Deck','Engine','WatchHandover','Port','Fuel','Downtime') AND \"RecordRevision\">0 AND \"RecordVersion\">0 AND length(btrim(\"Reason\"))>=3");
                    table.ForeignKey(
                        name: "FK_RecordCancellations_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RecordCancellations_TenantId_VesselId_Module",
                schema: "operations",
                table: "RecordCancellations",
                columns: new[] { "TenantId", "VesselId", "Module" });

            migrationBuilder.Sql("""
                CREATE TRIGGER "RecordCancellations_Immutable" BEFORE UPDATE OR DELETE ON operations."RecordCancellations" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "RecordCancellations_NoTruncate" BEFORE TRUNCATE ON operations."RecordCancellations" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM operations."RecordCancellations") THEN
                        RAISE EXCEPTION 'record_cancellations_rollback_refused: cancelled operational records exist' USING ERRCODE = '55000';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "RecordCancellations",
                schema: "operations");
        }
    }
}
