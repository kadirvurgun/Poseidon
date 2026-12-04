using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrLeaveEntitlement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrLeaveBalanceEntry",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.AddColumn<int>(
                name: "CreditedMinutes",
                schema: "hr",
                table: "LeaveBalanceEntries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LapsedMinutes",
                schema: "hr",
                table: "LeaveBalanceEntries",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodFrom",
                schema: "hr",
                table: "LeaveBalanceEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "PeriodTo",
                schema: "hr",
                table: "LeaveBalanceEntries",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RuleSetId",
                schema: "hr",
                table: "LeaveBalanceEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RuleSets",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNo = table.Column<int>(type: "integer", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Content = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RuleSets", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_RuleSets_TenantId_Id_LegalEntityId", x => new { x.TenantId, x.Id, x.LegalEntityId });
                    table.CheckConstraint("CK_HrRuleSet", "\"Kind\" IN ('LeaveEntitlement') AND \"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"RevisionNo\" > 0 AND (\"EffectiveTo\" IS NULL) = (\"State\" <> 'Retired')");
                    table.CheckConstraint("CK_HrRuleSet_Approval", "cardinality(\"Authors\") > 0 AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\"))) AND (\"State\" IN ('Active','Superseded','Retired')) = (\"ApprovedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_RuleSets_Companies_TenantId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LegalEntityId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance','RuleSet') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_TenantId_EmploymentId_LeaveTypeId_Perio~",
                schema: "hr",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "EmploymentId", "LeaveTypeId", "PeriodFrom" },
                unique: true,
                filter: "\"Kind\" = 'Accrual' AND \"State\" <> 'Rejected'");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_TenantId_RuleSetId_LegalEntityId",
                schema: "hr",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "RuleSetId", "LegalEntityId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrLeaveBalanceEntry",
                schema: "hr",
                table: "LeaveBalanceEntries",
                sql: "\"Kind\" IN ('Opening','Adjustment','Accrual') AND ((\"Kind\" = 'Opening' AND \"Minutes\" >= 0) OR (\"Kind\" = 'Adjustment' AND \"Minutes\" <> 0) OR \"Kind\" = 'Accrual') AND num_nonnulls(\"RuleSetId\", \"PeriodFrom\", \"PeriodTo\", \"CreditedMinutes\", \"LapsedMinutes\") = CASE WHEN \"Kind\" = 'Accrual' THEN 5 ELSE 0 END AND (\"Kind\" <> 'Accrual' OR (\"PeriodTo\" >= \"PeriodFrom\" AND \"CreditedMinutes\" >= 0 AND \"LapsedMinutes\" >= 0 AND \"Minutes\" = \"CreditedMinutes\" - \"LapsedMinutes\")) AND \"State\" IN ('Proposed','Approved','Rejected') AND ((\"State\" = 'Proposed') = (\"DecidedBy\" IS NULL)) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\" <> \"ProposedBy\")");

            migrationBuilder.CreateIndex(
                name: "IX_RuleSets_TenantId_LegalEntityId_Kind_Code",
                schema: "hr",
                table: "RuleSets",
                columns: new[] { "TenantId", "LegalEntityId", "Kind", "Code" },
                unique: true,
                filter: "\"RevisionNo\" = 1 AND \"State\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_RuleSets_TenantId_SeriesId_RevisionNo",
                schema: "hr",
                table: "RuleSets",
                columns: new[] { "TenantId", "SeriesId", "RevisionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RuleSets_TenantId_SeriesId_State",
                schema: "hr",
                table: "RuleSets",
                columns: new[] { "TenantId", "SeriesId", "State" },
                unique: true,
                filter: "\"State\" IN ('Draft','Active')");

            migrationBuilder.AddForeignKey(
                name: "FK_LeaveBalanceEntries_RuleSets_TenantId_RuleSetId_LegalEntity~",
                schema: "hr",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "RuleSetId", "LegalEntityId" },
                principalSchema: "hr",
                principalTable: "RuleSets",
                principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LeaveBalanceEntries_RuleSets_TenantId_RuleSetId_LegalEntity~",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropTable(
                name: "RuleSets",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.DropIndex(
                name: "IX_LeaveBalanceEntries_TenantId_EmploymentId_LeaveTypeId_Perio~",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropIndex(
                name: "IX_LeaveBalanceEntries_TenantId_RuleSetId_LegalEntityId",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrLeaveBalanceEntry",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropColumn(
                name: "CreditedMinutes",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropColumn(
                name: "LapsedMinutes",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropColumn(
                name: "PeriodFrom",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropColumn(
                name: "PeriodTo",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.DropColumn(
                name: "RuleSetId",
                schema: "hr",
                table: "LeaveBalanceEntries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrLeaveBalanceEntry",
                schema: "hr",
                table: "LeaveBalanceEntries",
                sql: "\"Kind\" IN ('Opening','Adjustment') AND ((\"Kind\" = 'Opening' AND \"Minutes\" >= 0) OR (\"Kind\" = 'Adjustment' AND \"Minutes\" <> 0)) AND \"State\" IN ('Proposed','Approved','Rejected') AND ((\"State\" = 'Proposed') = (\"DecidedBy\" IS NULL)) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\" <> \"ProposedBy\")");
        }
    }
}
