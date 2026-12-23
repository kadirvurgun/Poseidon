using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class VoyageRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Voyages",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FromPort = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ToPort = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PlannedDepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PlannedArrivalAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActualDepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActualArrivalAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Voyages", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Voyages_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.CheckConstraint("CK_Voyage_Values", "\"State\" IN ('DRAFT','PLANNED','CANCELLED') AND \"Revision\">0 AND length(btrim(\"Code\"))>0 AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedArrivalAt\">\"PlannedDepartureAt\") AND (\"ActualArrivalAt\" IS NULL OR \"ActualDepartureAt\" IS NULL OR \"ActualArrivalAt\">=\"ActualDepartureAt\")");
                    table.ForeignKey(
                        name: "FK_Voyages_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WatchHandovers",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Department = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    WatchStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WatchEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    AcceptedRevision = table.Column<long>(type: "bigint", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WatchHandovers", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_WatchHandovers_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.CheckConstraint("CK_WatchHandover_Values", "\"State\" IN ('DRAFT','OFFERED','RETURNED','ACCEPTED') AND \"Department\" IN ('DECK','ENGINE') AND \"Revision\">0 AND (\"WatchEnd\" IS NULL OR \"WatchStart\" IS NULL OR \"WatchEnd\">\"WatchStart\") AND (\"State\"<>'ACCEPTED' OR \"AcceptedRevision\" IS NOT DISTINCT FROM \"Revision\")");
                    table.ForeignKey(
                        name: "FK_WatchHandovers_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VoyageRevisions",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FromPort = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ToPort = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PlannedDepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PlannedArrivalAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActualDepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActualArrivalAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VoyageRevisions", x => new { x.TenantId, x.VoyageId, x.Revision });
                    table.CheckConstraint("CK_VoyageRevision_Values", "\"State\" IN ('DRAFT','PLANNED','CANCELLED') AND \"Revision\">0 AND \"Action\" IN ('SAVE','PLAN','REVISE','CANCEL','DEPARTURE','ARRIVAL') AND (\"Action\" NOT IN ('REVISE','CANCEL') OR \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_VoyageRevisions_Voyages_TenantId_VoyageId_VesselId",
                        columns: x => new { x.TenantId, x.VoyageId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "Voyages",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WatchHandoverRevisions",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    HandoverId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Department = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    WatchStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    WatchEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    OutgoingAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    IncomingAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    NavigationState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Traffic = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Visibility = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Machinery = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    OpenOperations = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StandingOrders = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    StandingOrdersAcknowledged = table.Column<bool>(type: "boolean", nullable: false),
                    TakenOverAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WatchHandoverRevisions", x => new { x.TenantId, x.HandoverId, x.Revision });
                    table.CheckConstraint("CK_WatchHandoverRevision_Values", "\"State\" IN ('DRAFT','OFFERED','RETURNED','ACCEPTED') AND \"Department\" IN ('DECK','ENGINE') AND \"Revision\">0 AND \"Action\" IN ('SAVE','OFFER','ACCEPT','RETURN','CORRECT') AND (\"NavigationState\" IS NULL OR \"NavigationState\" IN ('UNDERWAY','AT_ANCHOR','MOORED','PILOTAGE','RESTRICTED','OTHER')) AND (\"WatchEnd\" IS NULL OR \"WatchStart\" IS NULL OR \"WatchEnd\">\"WatchStart\") AND (\"IncomingAssignmentId\" IS NULL OR \"IncomingAssignmentId\" IS DISTINCT FROM \"OutgoingAssignmentId\") AND (\"Action\"='ACCEPT')=(\"State\"='ACCEPTED') AND (\"Action\"='ACCEPT')=\"StandingOrdersAcknowledged\" AND (\"TakenOverAt\" IS NULL OR \"Action\"='ACCEPT') AND (\"Action\" NOT IN ('RETURN','CORRECT') OR \"Reason\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_WatchHandoverRevisions_Assignments_TenantId_IncomingAssignm~",
                        columns: x => new { x.TenantId, x.IncomingAssignmentId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WatchHandoverRevisions_Assignments_TenantId_OutgoingAssignm~",
                        columns: x => new { x.TenantId, x.OutgoingAssignmentId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WatchHandoverRevisions_WatchHandovers_TenantId_HandoverId_V~",
                        columns: x => new { x.TenantId, x.HandoverId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "WatchHandovers",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ArrivalAssessments",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageRevision = table.Column<long>(type: "bigint", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    Mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ItemsJson = table.Column<string>(type: "text", nullable: false),
                    Hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArrivalAssessments", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ArrivalAssessments_TenantId_Id_VoyageId_VesselId", x => new { x.TenantId, x.Id, x.VoyageId, x.VesselId });
                    table.CheckConstraint("CK_ArrivalAssessment_Values", "\"State\" IN ('BLOCKED','REVIEW_REQUIRED') AND \"Mode\" IN ('CURRENT','FORECAST') AND \"Sequence\">0 AND \"VoyageRevision\">0 AND length(\"Hash\")=64");
                    table.ForeignKey(
                        name: "FK_ArrivalAssessments_VoyageRevisions_TenantId_VoyageId_Voyage~",
                        columns: x => new { x.TenantId, x.VoyageId, x.VoyageRevision },
                        principalSchema: "ship",
                        principalTable: "VoyageRevisions",
                        principalColumns: new[] { "TenantId", "VoyageId", "Revision" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ArrivalAssessments_Voyages_TenantId_VoyageId_VesselId",
                        columns: x => new { x.TenantId, x.VoyageId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "Voyages",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ArrivalDecisions",
                schema: "ship",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    VoyageId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssessmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    Decision = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AssessmentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorityId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Duty = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AuthorityHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArrivalDecisions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ArrivalDecision_Values", "\"Decision\" IN ('HOLD','DENY') AND \"Duty\" IN ('Master') AND \"Sequence\">0 AND char_length(\"Reason\")>=10 AND length(\"AssessmentHash\")=64");
                    table.ForeignKey(
                        name: "FK_ArrivalDecisions_ArrivalAssessments_TenantId_AssessmentId_V~",
                        columns: x => new { x.TenantId, x.AssessmentId, x.VoyageId, x.VesselId },
                        principalSchema: "ship",
                        principalTable: "ArrivalAssessments",
                        principalColumns: new[] { "TenantId", "Id", "VoyageId", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArrivalAssessments_TenantId_VoyageId_Sequence",
                schema: "ship",
                table: "ArrivalAssessments",
                columns: new[] { "TenantId", "VoyageId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ArrivalAssessments_TenantId_VoyageId_VesselId",
                schema: "ship",
                table: "ArrivalAssessments",
                columns: new[] { "TenantId", "VoyageId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_ArrivalAssessments_TenantId_VoyageId_VoyageRevision",
                schema: "ship",
                table: "ArrivalAssessments",
                columns: new[] { "TenantId", "VoyageId", "VoyageRevision" });

            migrationBuilder.CreateIndex(
                name: "IX_ArrivalDecisions_TenantId_AssessmentId_VoyageId_VesselId",
                schema: "ship",
                table: "ArrivalDecisions",
                columns: new[] { "TenantId", "AssessmentId", "VoyageId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_ArrivalDecisions_TenantId_VoyageId_Sequence",
                schema: "ship",
                table: "ArrivalDecisions",
                columns: new[] { "TenantId", "VoyageId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoyageRevisions_TenantId_VoyageId_VesselId",
                schema: "ship",
                table: "VoyageRevisions",
                columns: new[] { "TenantId", "VoyageId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_Voyages_TenantId_VesselId_Code",
                schema: "ship",
                table: "Voyages",
                columns: new[] { "TenantId", "VesselId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Voyages_TenantId_VesselId_SavedAt",
                schema: "ship",
                table: "Voyages",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHandoverRevisions_TenantId_HandoverId_VesselId",
                schema: "ship",
                table: "WatchHandoverRevisions",
                columns: new[] { "TenantId", "HandoverId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHandoverRevisions_TenantId_IncomingAssignmentId",
                schema: "ship",
                table: "WatchHandoverRevisions",
                columns: new[] { "TenantId", "IncomingAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHandoverRevisions_TenantId_OutgoingAssignmentId",
                schema: "ship",
                table: "WatchHandoverRevisions",
                columns: new[] { "TenantId", "OutgoingAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_WatchHandovers_TenantId_VesselId_SavedAt",
                schema: "ship",
                table: "WatchHandovers",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            // Every step is append-only, and the officer who prepared a handover can never sign for the relieving officer (60.01 paragraph:311-322).
            migrationBuilder.Sql("""
                CREATE FUNCTION ship.reject_voyage_record_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Voyage record history is immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER watch_handover_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."WatchHandoverRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_voyage_record_mutation();
                CREATE TRIGGER voyage_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."VoyageRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_voyage_record_mutation();
                CREATE TRIGGER arrival_assessment_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."ArrivalAssessments"
                FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_voyage_record_mutation();
                CREATE TRIGGER arrival_decision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON ship."ArrivalDecisions"
                FOR EACH STATEMENT EXECUTE FUNCTION ship.reject_voyage_record_mutation();
                CREATE FUNCTION ship.guard_watch_handover_signature() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('ACCEPT','RETURN') AND EXISTS (
                    SELECT 1 FROM ship."WatchHandoverRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."HandoverId"=NEW."HandoverId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','OFFER','CORRECT')
                      AND r."Revision" > COALESCE((SELECT max(a."Revision") FROM ship."WatchHandoverRevisions" a
                        WHERE a."TenantId"=NEW."TenantId" AND a."HandoverId"=NEW."HandoverId" AND a."Action"='ACCEPT'), 0))
                  THEN RAISE EXCEPTION 'Relieving officer prepared this handover' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER watch_handover_signature_guard BEFORE INSERT ON ship."WatchHandoverRevisions"
                FOR EACH ROW EXECUTE FUNCTION ship.guard_watch_handover_signature();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArrivalDecisions",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "WatchHandoverRevisions",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "ArrivalAssessments",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "WatchHandovers",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "VoyageRevisions",
                schema: "ship");

            migrationBuilder.DropTable(
                name: "Voyages",
                schema: "ship");

            migrationBuilder.Sql("DROP FUNCTION ship.guard_watch_handover_signature(); DROP FUNCTION ship.reject_voyage_record_mutation();");
        }
    }
}
