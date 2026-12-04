using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrPlacementChecklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets");

            migrationBuilder.CreateTable(
                name: "Checklists",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    Process = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    RuleSetId = table.Column<Guid>(type: "uuid", nullable: false),
                    Steps = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Checklists", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrChecklist", "\"Process\" IN ('Exit','Transfer','Placement')");
                    table.ForeignKey(
                        name: "FK_Checklists_Employments_TenantId_EmploymentId_PersonId_Legal~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Checklists_RuleSets_TenantId_RuleSetId_LegalEntityId",
                        columns: x => new { x.TenantId, x.RuleSetId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "RuleSets",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Placements",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PositionTitle = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    DepartmentRole = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ManagerEmploymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    SourceRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Placements", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrPlacement", "\"State\" IN ('Draft','InReview','Approved','Cancelled') AND \"DepartmentRole\" IN ('Member','Head') AND length(btrim(\"PositionTitle\")) > 0 AND (\"ManagerEmploymentId\" IS NULL OR \"ManagerEmploymentId\" <> \"EmploymentId\") AND (\"EffectiveTo\" IS NULL OR \"State\" = 'Approved')");
                    table.CheckConstraint("CK_HrPlacement_Approval", "cardinality(\"Authors\") > 0 AND (\"SubmittedBy\" IS NULL) = (\"SubmittedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\"))) AND (\"State\" = 'Approved') = (\"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('InReview','Approved') OR \"SubmittedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Placements_Departments_TenantId_DepartmentId_LegalEntityId",
                        columns: x => new { x.TenantId, x.DepartmentId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Departments",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Placements_Employments_TenantId_EmploymentId_PersonId_Legal~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Placements_Employments_TenantId_ManagerEmploymentId",
                        columns: x => new { x.TenantId, x.ManagerEmploymentId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance','RuleSet','ShiftClosing','ShiftCase','AccountLink','Placement') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets",
                sql: "\"Kind\" IN ('LeaveEntitlement','WorkTime','TransitionChecklist') AND \"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"RevisionNo\" > 0 AND (\"EffectiveTo\" IS NULL) = (\"State\" <> 'Retired')");

            migrationBuilder.CreateIndex(
                name: "IX_Checklists_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "Checklists",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Checklists_TenantId_Process_SubjectId",
                schema: "hr",
                table: "Checklists",
                columns: new[] { "TenantId", "Process", "SubjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Checklists_TenantId_RuleSetId_LegalEntityId",
                schema: "hr",
                table: "Checklists",
                columns: new[] { "TenantId", "RuleSetId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_HrPlacement_Last",
                schema: "hr",
                table: "Placements",
                columns: new[] { "TenantId", "EmploymentId" },
                unique: true,
                filter: "\"State\" = 'Approved' AND \"EffectiveTo\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HrPlacement_Open",
                schema: "hr",
                table: "Placements",
                columns: new[] { "TenantId", "EmploymentId" },
                unique: true,
                filter: "\"State\" IN ('Draft','InReview')");

            migrationBuilder.CreateIndex(
                name: "IX_Placements_TenantId_DepartmentId_LegalEntityId",
                schema: "hr",
                table: "Placements",
                columns: new[] { "TenantId", "DepartmentId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Placements_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "Placements",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Placements_TenantId_LegalEntityId_State",
                schema: "hr",
                table: "Placements",
                columns: new[] { "TenantId", "LegalEntityId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_Placements_TenantId_ManagerEmploymentId",
                schema: "hr",
                table: "Placements",
                columns: new[] { "TenantId", "ManagerEmploymentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Checklists",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "Placements",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance','RuleSet','ShiftClosing','ShiftCase','AccountLink') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets",
                sql: "\"Kind\" IN ('LeaveEntitlement','WorkTime') AND \"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"RevisionNo\" > 0 AND (\"EffectiveTo\" IS NULL) = (\"State\" <> 'Retired')");
        }
    }
}
