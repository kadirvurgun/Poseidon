using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CyberRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "cyber");

            migrationBuilder.CreateTable(
                name: "CyberAssets",
                schema: "cyber",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    CompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    ItOt = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Criticality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    EquipmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CyberAssets", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CyberAsset_Values", "\"State\" IN ('DECLARED','RETIRED') AND \"Criticality\" IN ('UNKNOWN','LOW','MEDIUM','HIGH','CRITICAL') AND (\"ItOt\" IS NULL OR \"ItOt\" IN ('IT','OT','INTEGRATED')) AND \"Revision\">0 AND num_nonnulls(\"VesselId\",\"CompanyId\")=1 AND (\"EquipmentId\" IS NULL OR \"VesselId\" IS NOT NULL) AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND length(btrim(\"Name\"))>0");
                    table.ForeignKey(
                        name: "FK_CyberAssets_Assets_TenantId_VesselId_EquipmentId",
                        columns: x => new { x.TenantId, x.VesselId, x.EquipmentId },
                        principalSchema: "technical",
                        principalTable: "Assets",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CyberAssets_Companies_TenantId_CompanyId",
                        columns: x => new { x.TenantId, x.CompanyId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CyberAssets_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CyberControls",
                schema: "cyber",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReviewedRevision = table.Column<long>(type: "bigint", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CyberControls", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CyberControl_Values", "\"State\" IN ('DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','RETIRED') AND \"Revision\">0 AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND char_length(\"Title\")>=3 AND (\"State\"<>'APPROVED' OR \"ReviewedRevision\" IS NOT DISTINCT FROM \"Revision\") AND (\"ReviewedRevision\" IS NULL OR \"ReviewedRevision\"<=\"Revision\")");
                    table.ForeignKey(
                        name: "FK_CyberControls_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CyberIncidents",
                schema: "cyber",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    CaseNo = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SafetyEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    Severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SafetyImpact = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PrivacyImpact = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CyberIncidents", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_CyberIncidents_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.CheckConstraint("CK_CyberIncident_Values", "\"State\" IN ('REPORTED','TRIAGED','CONTAINMENT_COORDINATION') AND \"Severity\"='UNASSESSED' AND \"SafetyImpact\" IN ('UNKNOWN','NONE_IDENTIFIED','POTENTIAL','ACTUAL') AND \"PrivacyImpact\" IN ('UNKNOWN','POSSIBLE','CONFIRMED','NONE_IDENTIFIED') AND \"Revision\">0 AND length(btrim(\"CaseNo\"))>0 AND (\"State\"<>'REPORTED' OR \"SafetyImpact\"='UNKNOWN' AND \"PrivacyImpact\"='UNKNOWN')");
                    table.ForeignKey(
                        name: "FK_CyberIncidents_SafetyEvents_TenantId_VesselId_SafetyEventId",
                        columns: x => new { x.TenantId, x.VesselId, x.SafetyEventId },
                        principalSchema: "hse",
                        principalTable: "SafetyEvents",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CyberIncidents_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CyberRevisions",
                schema: "cyber",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Action = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    EvidenceJson = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CyberRevisions", x => new { x.TenantId, x.Kind, x.RecordId, x.Revision });
                    table.CheckConstraint("CK_CyberRevision_Values", "\"Kind\" IN ('ASSET','CONTROL','INCIDENT') AND \"State\" IN ('DECLARED','RETIRED','DRAFT','IN_REVIEW','RETURNED','APPROVED','REJECTED','REPORTED','TRIAGED','CONTAINMENT_COORDINATION') AND \"Action\" IN ('SAVE','RETIRE','RESTORE','SUBMIT','REVISE','APPROVE','RETURN','REJECT','CORRECT','TRIAGE','PROPOSE_CONTAINMENT') AND \"Revision\">0 AND (\"VesselId\" IS NOT NULL OR \"Kind\"='ASSET') AND (\"Action\" IN ('SAVE','SUBMIT','PROPOSE_CONTAINMENT') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\")>=10) AND (\"Action\"='APPROVE')=(\"State\"='APPROVED')");
                    table.ForeignKey(
                        name: "FK_CyberRevisions_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CyberContainments",
                schema: "cyber",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssetId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Effect = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Rationale = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    State = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ProposedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CyberContainments", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CyberContainment_Values", "\"State\" IN ('SUBMITTED','RETURNED','REJECTED') AND \"TargetKind\" IN ('ACCOUNT_REQUEST','GRANT_REQUEST','AI_KILL_REQUEST','MANUAL_OT_TASK') AND \"Effect\" IN ('RESTRICT_ACCESS','REVOKE_ACCESS','DISABLE_AI_ROUTE','ISOLATE_MANUALLY','RESTORE_MANUALLY') AND \"Revision\">0 AND char_length(\"Rationale\")>=10 AND num_nonnulls(\"DecidedBy\",\"DecidedAt\",\"DecisionReason\")=CASE WHEN \"State\"='SUBMITTED' THEN 0 ELSE 3 END AND \"DecidedBy\" IS DISTINCT FROM \"ProposedBy\" AND (\"DecisionReason\" IS NULL OR char_length(\"DecisionReason\")>=10)");
                    table.ForeignKey(
                        name: "FK_CyberContainments_CyberAssets_TenantId_AssetId",
                        columns: x => new { x.TenantId, x.AssetId },
                        principalSchema: "cyber",
                        principalTable: "CyberAssets",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CyberContainments_CyberIncidents_TenantId_IncidentId_Vessel~",
                        columns: x => new { x.TenantId, x.IncidentId, x.VesselId },
                        principalSchema: "cyber",
                        principalTable: "CyberIncidents",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CyberAssets_TenantId_CompanyId_Code",
                schema: "cyber",
                table: "CyberAssets",
                columns: new[] { "TenantId", "CompanyId", "Code" },
                unique: true,
                filter: "\"CompanyId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CyberAssets_TenantId_VesselId_Code",
                schema: "cyber",
                table: "CyberAssets",
                columns: new[] { "TenantId", "VesselId", "Code" },
                unique: true,
                filter: "\"VesselId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CyberAssets_TenantId_VesselId_EquipmentId",
                schema: "cyber",
                table: "CyberAssets",
                columns: new[] { "TenantId", "VesselId", "EquipmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberContainments_TenantId_AssetId",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "AssetId" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberContainments_TenantId_IncidentId_ProposedAt",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "IncidentId", "ProposedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberContainments_TenantId_IncidentId_VesselId",
                schema: "cyber",
                table: "CyberContainments",
                columns: new[] { "TenantId", "IncidentId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberControls_TenantId_VesselId_Code",
                schema: "cyber",
                table: "CyberControls",
                columns: new[] { "TenantId", "VesselId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CyberIncidents_TenantId_CaseNo",
                schema: "cyber",
                table: "CyberIncidents",
                columns: new[] { "TenantId", "CaseNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CyberIncidents_TenantId_SafetyEventId",
                schema: "cyber",
                table: "CyberIncidents",
                columns: new[] { "TenantId", "SafetyEventId" },
                unique: true,
                filter: "\"SafetyEventId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CyberIncidents_TenantId_VesselId_SafetyEventId",
                schema: "cyber",
                table: "CyberIncidents",
                columns: new[] { "TenantId", "VesselId", "SafetyEventId" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberIncidents_TenantId_VesselId_SavedAt",
                schema: "cyber",
                table: "CyberIncidents",
                columns: new[] { "TenantId", "VesselId", "SavedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CyberRevisions_TenantId_VesselId",
                schema: "cyber",
                table: "CyberRevisions",
                columns: new[] { "TenantId", "VesselId" });

            // Every step is append-only, and whoever wrote any version of a control or a case can never decide it (63.06 CYP-003).
            migrationBuilder.Sql("""
                CREATE FUNCTION cyber.reject_revision_mutation() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Cyber record history is immutable' USING ERRCODE='55000'; END; $$;
                CREATE TRIGGER cyber_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON cyber."CyberRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION cyber.reject_revision_mutation();
                CREATE FUNCTION cyber.guard_decision() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('APPROVE','RETURN','REJECT','TRIAGE') AND EXISTS (
                    SELECT 1 FROM cyber."CyberRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."Kind"=NEW."Kind" AND r."RecordId"=NEW."RecordId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REVISE','CORRECT'))
                  THEN RAISE EXCEPTION 'The deciding account wrote this content' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cyber_decision_guard BEFORE INSERT ON cyber."CyberRevisions"
                FOR EACH ROW EXECUTE FUNCTION cyber.guard_decision();
                CREATE FUNCTION cyber.guard_containment() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF TG_OP<>'UPDATE' THEN RAISE EXCEPTION 'A containment proposal is never removed' USING ERRCODE='55000'; END IF;
                  IF OLD."State"<>'SUBMITTED' OR (NEW."TenantId",NEW."Id",NEW."VesselId",NEW."IncidentId",NEW."AssetId",NEW."TargetKind",NEW."Effect",NEW."Rationale",NEW."ProposedBy",NEW."ProposedAt")
                    IS DISTINCT FROM (OLD."TenantId",OLD."Id",OLD."VesselId",OLD."IncidentId",OLD."AssetId",OLD."TargetKind",OLD."Effect",OLD."Rationale",OLD."ProposedBy",OLD."ProposedAt")
                  THEN RAISE EXCEPTION 'A containment proposal is decided once and never edited' USING ERRCODE='55000'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER cyber_containment_guard BEFORE UPDATE OR DELETE ON cyber."CyberContainments"
                FOR EACH ROW EXECUTE FUNCTION cyber.guard_containment();
                CREATE TRIGGER cyber_containment_truncate BEFORE TRUNCATE ON cyber."CyberContainments"
                FOR EACH STATEMENT EXECUTE FUNCTION cyber.reject_revision_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CyberContainments",
                schema: "cyber");

            migrationBuilder.DropTable(
                name: "CyberControls",
                schema: "cyber");

            migrationBuilder.DropTable(
                name: "CyberRevisions",
                schema: "cyber");

            migrationBuilder.DropTable(
                name: "CyberAssets",
                schema: "cyber");

            migrationBuilder.DropTable(
                name: "CyberIncidents",
                schema: "cyber");

            migrationBuilder.Sql("DROP FUNCTION cyber.guard_containment(); DROP FUNCTION cyber.guard_decision(); DROP FUNCTION cyber.reject_revision_mutation();");
        }
    }
}
