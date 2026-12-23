using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CrewPlanning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CompetenceDefinitions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    PublishedRevision = table.Column<long>(type: "bigint", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetenceDefinitions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CompetenceDefinition_State", "\"State\" IN ('DRAFT','IN_REVIEW','PUBLISHED','RETIRED') AND \"Revision\">0 AND (\"State\"<>'PUBLISHED' OR \"PublishedRevision\"=\"Revision\")");
                    table.ForeignKey(
                        name: "FK_CompetenceDefinitions_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DutyLedgers",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    CoverageStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CoverageEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DutyLedgers", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_DutyLedgers_TenantId_Id_VesselId", x => new { x.TenantId, x.Id, x.VesselId });
                    table.CheckConstraint("CK_CrewDutyLedger_Values", "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','VERIFIED','WITHDRAWN') AND \"Revision\">0 AND \"CoverageEnd\">\"CoverageStart\" AND \"CoverageEnd\"<=\"CoverageStart\"+interval '744 hours'");
                    table.ForeignKey(
                        name: "FK_DutyLedgers_Assignments_TenantId_AssignmentId_VesselId_Pers~",
                        columns: x => new { x.TenantId, x.AssignmentId, x.VesselId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id", "VesselId", "PersonId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmergencyDuties",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Scenario = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DutyCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Duty = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    AssemblyPoint = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PrimaryAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    SubstituteAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequirementId = table.Column<Guid>(type: "uuid", nullable: true),
                    VacancyReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmergencyDuties", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewEmergencyDuty_Values", "\"Status\" IN ('ACTIVE','RETIRED') AND \"Revision\">0 AND (\"PrimaryAssignmentId\" IS NULL OR \"PrimaryAssignmentId\" IS DISTINCT FROM \"SubstituteAssignmentId\")");
                    table.ForeignKey(
                        name: "FK_EmergencyDuties_Assignments_TenantId_PrimaryAssignmentId",
                        columns: x => new { x.TenantId, x.PrimaryAssignmentId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyDuties_Assignments_TenantId_SubstituteAssignmentId",
                        columns: x => new { x.TenantId, x.SubstituteAssignmentId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyDuties_CompetenceRequirements_TenantId_Requirement~",
                        columns: x => new { x.TenantId, x.RequirementId, x.VesselId },
                        principalSchema: "crew",
                        principalTable: "CompetenceRequirements",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmergencyDuties_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RotationPlans",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    CurrentAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    OutgoingAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    PositionId = table.Column<Guid>(type: "uuid", nullable: true),
                    PlanningReason = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PlannedReliefOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ProposedFrom = table.Column<DateOnly>(type: "date", nullable: true),
                    ProposedTo = table.Column<DateOnly>(type: "date", nullable: true),
                    TravelLeadDays = table.Column<int>(type: "integer", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StateReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PreparedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RotationPlans", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_CrewRotationPlan_Values", "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','REJECTED','CANCELLED') AND \"PlanningReason\" IN ('INITIAL_JOIN','RELIEF','TRANSFER') AND \"Revision\">0 AND (\"ProposedTo\" IS NULL OR \"ProposedFrom\" IS NULL OR \"ProposedTo\">\"ProposedFrom\") AND (\"TravelLeadDays\" IS NULL OR \"TravelLeadDays\" BETWEEN 0 AND 365)");
                    table.ForeignKey(
                        name: "FK_RotationPlans_Assignments_TenantId_CurrentAssignmentId",
                        columns: x => new { x.TenantId, x.CurrentAssignmentId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RotationPlans_Assignments_TenantId_OutgoingAssignmentId",
                        columns: x => new { x.TenantId, x.OutgoingAssignmentId },
                        principalSchema: "crew",
                        principalTable: "Assignments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RotationPlans_Persons_TenantId_PersonId",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RotationPlans_Positions_TenantId_PositionId_VesselId",
                        columns: x => new { x.TenantId, x.PositionId, x.VesselId },
                        principalSchema: "crew",
                        principalTable: "Positions",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RotationPlans_Vessels_TenantId_VesselId",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CompetenceDefinitionRevisions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Family = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Statement = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Critical = table.Column<bool>(type: "boolean", nullable: true),
                    VesselTypeScope = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EvidenceType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SourceReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    RegulatoryReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ValidityMonths = table.Column<int>(type: "integer", nullable: true),
                    Scale = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CompetenceDefinitionRevisions", x => new { x.TenantId, x.DefinitionId, x.Revision });
                    table.CheckConstraint("CK_CompetenceDefinitionRevision_Values", "\"State\" IN ('DRAFT','IN_REVIEW','PUBLISHED','RETIRED') AND \"Revision\">0 AND length(btrim(\"Title\"))>=3 AND \"Action\" IN ('SAVE','SUBMIT','RETURN','PUBLISH','REVISE','RETIRE') AND (\"ValidityMonths\" IS NULL OR \"ValidityMonths\" BETWEEN 1 AND 240) AND (\"EvidenceType\" IS NULL OR \"EvidenceType\" IN ('OBSERVED_TASK','SIMULATOR','DRILL','ORAL','WRITTEN','DOCUMENT_REVIEW'))");
                    table.ForeignKey(
                        name: "FK_CompetenceDefinitionRevisions_CompetenceDefinitions_TenantI~",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "crew",
                        principalTable: "CompetenceDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DutyLedgerRevisions",
                schema: "crew",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    LedgerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CoverageStart = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CoverageEnd = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SegmentsJson = table.Column<string>(type: "text", nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DutyLedgerRevisions", x => new { x.TenantId, x.LedgerId, x.Revision });
                    table.CheckConstraint("CK_CrewDutyLedgerRevision_Values", "\"State\" IN ('DRAFT','SUBMITTED','RETURNED','VERIFIED','WITHDRAWN') AND \"Revision\">0 AND \"CoverageEnd\">\"CoverageStart\" AND \"Origin\" IN ('MANUAL') AND \"Action\" IN ('SAVE','SUBMIT','RETURN','VERIFY','REOPEN','WITHDRAW')");
                    table.ForeignKey(
                        name: "FK_DutyLedgerRevisions_DutyLedgers_TenantId_LedgerId_VesselId",
                        columns: x => new { x.TenantId, x.LedgerId, x.VesselId },
                        principalSchema: "crew",
                        principalTable: "DutyLedgers",
                        principalColumns: new[] { "TenantId", "Id", "VesselId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CompetenceDefinitions_TenantId_Code",
                schema: "crew",
                table: "CompetenceDefinitions",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DutyLedgerRevisions_TenantId_LedgerId_VesselId",
                schema: "crew",
                table: "DutyLedgerRevisions",
                columns: new[] { "TenantId", "LedgerId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_DutyLedgers_TenantId_AssignmentId_VesselId_PersonId",
                schema: "crew",
                table: "DutyLedgers",
                columns: new[] { "TenantId", "AssignmentId", "VesselId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_DutyLedgers_TenantId_PersonId_CoverageStart",
                schema: "crew",
                table: "DutyLedgers",
                columns: new[] { "TenantId", "PersonId", "CoverageStart" });

            migrationBuilder.CreateIndex(
                name: "IX_DutyLedgers_TenantId_VesselId_CoverageStart",
                schema: "crew",
                table: "DutyLedgers",
                columns: new[] { "TenantId", "VesselId", "CoverageStart" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyDuties_TenantId_PrimaryAssignmentId",
                schema: "crew",
                table: "EmergencyDuties",
                columns: new[] { "TenantId", "PrimaryAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyDuties_TenantId_RequirementId_VesselId",
                schema: "crew",
                table: "EmergencyDuties",
                columns: new[] { "TenantId", "RequirementId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyDuties_TenantId_SubstituteAssignmentId",
                schema: "crew",
                table: "EmergencyDuties",
                columns: new[] { "TenantId", "SubstituteAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyDuties_TenantId_VesselId_Scenario_DutyCode",
                schema: "crew",
                table: "EmergencyDuties",
                columns: new[] { "TenantId", "VesselId", "Scenario", "DutyCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlans_TenantId_CurrentAssignmentId",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "CurrentAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlans_TenantId_OutgoingAssignmentId",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "OutgoingAssignmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlans_TenantId_PersonId",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "PersonId" });

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlans_TenantId_PositionId_VesselId",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "PositionId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_RotationPlans_TenantId_VesselId_ProposedFrom",
                schema: "crew",
                table: "RotationPlans",
                columns: new[] { "TenantId", "VesselId", "ProposedFrom" });

            // Append-only history and separation of duties, enforced below the application (same rule as the API).
            migrationBuilder.Sql("""
                CREATE TRIGGER competence_definition_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON crew."CompetenceDefinitionRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION crew.reject_revision_mutation();
                CREATE TRIGGER duty_ledger_revision_immutable BEFORE UPDATE OR DELETE OR TRUNCATE ON crew."DutyLedgerRevisions"
                FOR EACH STATEMENT EXECUTE FUNCTION crew.reject_revision_mutation();
                CREATE FUNCTION crew.guard_competence_definition_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('RETURN','PUBLISH') AND EXISTS (
                    SELECT 1 FROM crew."CompetenceDefinitionRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."DefinitionId"=NEW."DefinitionId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REVISE')
                      AND r."Revision">COALESCE((SELECT max(p."Revision") FROM crew."CompetenceDefinitionRevisions" p
                        WHERE p."TenantId"=NEW."TenantId" AND p."DefinitionId"=NEW."DefinitionId" AND p."Action"='PUBLISH'),0))
                  THEN RAISE EXCEPTION 'Competence definition reviewer prepared this revision' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER competence_definition_review_guard BEFORE INSERT ON crew."CompetenceDefinitionRevisions"
                FOR EACH ROW EXECUTE FUNCTION crew.guard_competence_definition_review();
                CREATE FUNCTION crew.guard_duty_ledger_review() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                  IF NEW."Action" IN ('RETURN','VERIFY') AND EXISTS (
                    SELECT 1 FROM crew."DutyLedgerRevisions" r
                    WHERE r."TenantId"=NEW."TenantId" AND r."LedgerId"=NEW."LedgerId" AND r."ActorId"=NEW."ActorId" AND r."Action" IN ('SAVE','SUBMIT','REOPEN')
                      AND r."Revision">COALESCE((SELECT max(p."Revision") FROM crew."DutyLedgerRevisions" p
                        WHERE p."TenantId"=NEW."TenantId" AND p."LedgerId"=NEW."LedgerId" AND p."Action"='VERIFY'),0))
                  THEN RAISE EXCEPTION 'Duty ledger reviewer prepared this record' USING ERRCODE='23514'; END IF;
                  RETURN NEW;
                END; $$;
                CREATE TRIGGER duty_ledger_review_guard BEFORE INSERT ON crew."DutyLedgerRevisions"
                FOR EACH ROW EXECUTE FUNCTION crew.guard_duty_ledger_review();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CompetenceDefinitionRevisions",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "DutyLedgerRevisions",
                schema: "crew");

            migrationBuilder.Sql("DROP FUNCTION crew.guard_competence_definition_review(); DROP FUNCTION crew.guard_duty_ledger_review();");

            migrationBuilder.DropTable(
                name: "EmergencyDuties",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "RotationPlans",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "CompetenceDefinitions",
                schema: "crew");

            migrationBuilder.DropTable(
                name: "DutyLedgers",
                schema: "crew");
        }
    }
}
