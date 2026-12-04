using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrShiftFollowUp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftTemplate",
                schema: "hr",
                table: "ShiftTemplates");

            migrationBuilder.DropIndex(
                name: "IX_ShiftAttendances_TenantId_OriginId",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftAttendance",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftAttendance_Verification",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropIndex(
                name: "IX_ShiftAssignments_TenantId_ShiftId_PersonId",
                schema: "hr",
                table: "ShiftAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftAssignment",
                schema: "hr",
                table: "ShiftAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets");

            migrationBuilder.AddColumn<int>(
                name: "BreakMinutes",
                schema: "hr",
                table: "ShiftTemplates",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CloseRequestedAt",
                schema: "hr",
                table: "ShiftRosters",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CloseRequestedBy",
                schema: "hr",
                table: "ShiftRosters",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                schema: "hr",
                table: "ShiftRosters",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosedBy",
                schema: "hr",
                table: "ShiftRosters",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ClosingState",
                schema: "hr",
                table: "ShiftRosters",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Open");

            migrationBuilder.AddColumn<Guid>(
                name: "WorkTimeRuleId",
                schema: "hr",
                table: "ShiftRosters",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BreakMinutes",
                schema: "hr",
                table: "ShiftAttendances",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PreviousId",
                schema: "hr",
                table: "ShiftAttendances",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Statement",
                schema: "hr",
                table: "ShiftAttendances",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StatementAt",
                schema: "hr",
                table: "ShiftAttendances",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AcknowledgedAt",
                schema: "hr",
                table: "ShiftAssignments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Acknowledgement",
                schema: "hr",
                table: "ShiftAssignments",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ShiftAttendances_TenantId_Id_OriginId",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "Id", "OriginId" });

            migrationBuilder.CreateTable(
                name: "PersonAccounts",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PersonAccounts", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrPersonAccount", "\"State\" IN ('Proposed','Active','Ended','Cancelled') AND cardinality(\"Authors\") > 0 AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"State\" IN ('Active','Ended')) = (\"ApprovedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\")) AND \"ApprovedBy\" <> \"AccountId\"::text) AND (\"EndedBy\" IS NULL) = (\"EndedAt\" IS NULL) AND (\"State\" = 'Ended') = (\"EndedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PersonAccounts_Employments_TenantId_EmploymentId_PersonId_L~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShiftCases",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RosterId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    CounterAssignmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CounterEmploymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CounterPersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReasonCode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftCases", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrShiftCase", "\"Kind\" IN ('Swap','NoShow','Late','EarlyLeave','Unavailable') AND \"State\" IN ('Requested','Accepted','Applied','Reported','Confirmed','Declined','Rejected','Returned','Cancelled') AND \"ReasonCode\" IN ('NotStated','Personal','ApprovedLeave','Other') AND (\"Kind\" = 'Swap') = (\"CounterAssignmentId\" IS NOT NULL) AND (\"CounterAssignmentId\" IS NULL) = (\"CounterPersonId\" IS NULL) AND (\"CounterAssignmentId\" IS NULL) = (\"CounterEmploymentId\" IS NULL) AND (\"CounterPersonId\" IS NULL OR \"CounterPersonId\" <> \"PersonId\") AND (\"State\" NOT IN ('Requested','Accepted','Applied','Declined','Rejected') OR \"Kind\" = 'Swap') AND (\"State\" NOT IN ('Reported','Confirmed','Returned') OR \"Kind\" <> 'Swap')");
                    table.CheckConstraint("CK_HrShiftCase_Decision", "cardinality(\"Authors\") > 0 AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR NOT (\"DecidedBy\" = ANY (\"Authors\"))) AND (\"State\" IN ('Applied','Rejected','Confirmed','Returned')) = (\"DecidedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ShiftCases_Employments_TenantId_EmploymentId_PersonId_Legal~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftCases_ShiftAssignments_TenantId_AssignmentId_Employmen~",
                        columns: x => new { x.TenantId, x.AssignmentId, x.EmploymentId },
                        principalSchema: "hr",
                        principalTable: "ShiftAssignments",
                        principalColumns: new[] { "TenantId", "Id", "EmploymentId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftCases_ShiftAssignments_TenantId_CounterAssignmentId_Co~",
                        columns: x => new { x.TenantId, x.CounterAssignmentId, x.CounterEmploymentId },
                        principalSchema: "hr",
                        principalTable: "ShiftAssignments",
                        principalColumns: new[] { "TenantId", "Id", "EmploymentId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftCases_ShiftRosters_TenantId_RosterId_LegalEntityId",
                        columns: x => new { x.TenantId, x.RosterId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "ShiftRosters",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance','RuleSet','ShiftClosing','ShiftCase','AccountLink') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftTemplate",
                schema: "hr",
                table: "ShiftTemplates",
                sql: "\"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"WorkCategory\" IN ('Watch','Training','Drill','Maintenance','Emergency','Other') AND \"RevisionNo\" > 0 AND \"EndDayOffset\" BETWEEN 0 AND 7 AND (\"EndDayOffset\" > 0 OR \"EndTime\" > \"StartTime\") AND \"RequiredCount\" BETWEEN 1 AND 500 AND (\"BreakMinutes\" IS NULL OR \"BreakMinutes\" BETWEEN 0 AND 1440)");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosters_TenantId_WorkTimeRuleId_LegalEntityId",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "WorkTimeRuleId", "LegalEntityId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftRoster_Closing",
                schema: "hr",
                table: "ShiftRosters",
                sql: "\"ClosingState\" IN ('Open','Requested','Closed') AND (\"ClosingState\" = 'Open' OR \"State\" = 'Published') AND (\"ClosingState\" = 'Open') = (\"CloseRequestedBy\" IS NULL) AND (\"CloseRequestedBy\" IS NULL) = (\"CloseRequestedAt\" IS NULL) AND (\"ClosingState\" = 'Closed') = (\"ClosedBy\" IS NOT NULL) AND (\"ClosedBy\" IS NULL) = (\"ClosedAt\" IS NULL) AND (\"ClosedBy\" IS NULL OR \"ClosedBy\" <> \"CloseRequestedBy\")");

            migrationBuilder.CreateIndex(
                name: "IX_HrShiftAttendance_Open",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "OriginId" },
                unique: true,
                filter: "\"State\" IN ('Recorded','Returned')");

            migrationBuilder.CreateIndex(
                name: "IX_HrShiftAttendance_Verified",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "OriginId" },
                unique: true,
                filter: "\"State\" = 'Verified'");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAttendances_TenantId_PreviousId_OriginId",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "PreviousId", "OriginId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftAttendance",
                schema: "hr",
                table: "ShiftAttendances",
                sql: "\"State\" IN ('Recorded','Returned','Verified','Superseded','Annulled') AND (\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"State\" NOT IN ('Verified','Superseded') OR \"ActualTo\" IS NOT NULL) AND (\"BreakMinutes\" IS NULL OR \"BreakMinutes\" BETWEEN 0 AND 1440) AND (\"Statement\" IS NULL) = (\"StatementAt\" IS NULL) AND (\"Statement\" IS NULL OR \"Statement\" IN ('Accepted','Disputed')) AND (\"State\" <> 'Verified' OR \"Statement\" IS DISTINCT FROM 'Disputed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftAttendance_Verification",
                schema: "hr",
                table: "ShiftAttendances",
                sql: "(\"VerifiedBy\" IS NULL) = (\"VerifiedAt\" IS NULL) AND (\"VerifiedBy\" IS NULL OR NOT (\"VerifiedBy\" = ANY (\"Authors\"))) AND (\"State\" NOT IN ('Verified','Superseded') OR \"VerifiedBy\" IS NOT NULL) AND cardinality(\"Authors\") > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_ShiftId_PersonId",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "ShiftId", "PersonId" },
                unique: true,
                filter: "\"State\" <> 'Swapped'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftAssignment",
                schema: "hr",
                table: "ShiftAssignments",
                sql: "\"EndAt\" > \"StartAt\" AND \"State\" IN ('Proposed','Confirmed','Superseded','Swapped') AND (\"Acknowledgement\" IS NULL) = (\"AcknowledgedAt\" IS NULL) AND (\"Acknowledgement\" IS NULL OR \"Acknowledgement\" IN ('Accepted','Declined'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets",
                sql: "\"Kind\" IN ('LeaveEntitlement','WorkTime') AND \"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"RevisionNo\" > 0 AND (\"EffectiveTo\" IS NULL) = (\"State\" <> 'Retired')");

            migrationBuilder.CreateIndex(
                name: "IX_PersonAccounts_TenantId_AccountId",
                schema: "hr",
                table: "PersonAccounts",
                columns: new[] { "TenantId", "AccountId" },
                unique: true,
                filter: "\"State\" IN ('Proposed','Active')");

            migrationBuilder.CreateIndex(
                name: "IX_PersonAccounts_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "PersonAccounts",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_PersonAccounts_TenantId_PersonId",
                schema: "hr",
                table: "PersonAccounts",
                columns: new[] { "TenantId", "PersonId" },
                unique: true,
                filter: "\"State\" IN ('Proposed','Active')");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCases_TenantId_AssignmentId_EmploymentId",
                schema: "hr",
                table: "ShiftCases",
                columns: new[] { "TenantId", "AssignmentId", "EmploymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCases_TenantId_AssignmentId_Kind",
                schema: "hr",
                table: "ShiftCases",
                columns: new[] { "TenantId", "AssignmentId", "Kind" },
                unique: true,
                filter: "\"State\" IN ('Requested','Accepted','Reported')");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCases_TenantId_CounterAssignmentId_CounterEmploymentId",
                schema: "hr",
                table: "ShiftCases",
                columns: new[] { "TenantId", "CounterAssignmentId", "CounterEmploymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCases_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "ShiftCases",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCases_TenantId_RosterId_CreatedAt",
                schema: "hr",
                table: "ShiftCases",
                columns: new[] { "TenantId", "RosterId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftCases_TenantId_RosterId_LegalEntityId",
                schema: "hr",
                table: "ShiftCases",
                columns: new[] { "TenantId", "RosterId", "LegalEntityId" });

            migrationBuilder.AddForeignKey(
                name: "FK_ShiftAttendances_ShiftAttendances_TenantId_PreviousId_Origi~",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "PreviousId", "OriginId" },
                principalSchema: "hr",
                principalTable: "ShiftAttendances",
                principalColumns: new[] { "TenantId", "Id", "OriginId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ShiftRosters_RuleSets_TenantId_WorkTimeRuleId_LegalEntityId",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "WorkTimeRuleId", "LegalEntityId" },
                principalSchema: "hr",
                principalTable: "RuleSets",
                principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ShiftAttendances_ShiftAttendances_TenantId_PreviousId_Origi~",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropForeignKey(
                name: "FK_ShiftRosters_RuleSets_TenantId_WorkTimeRuleId_LegalEntityId",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropTable(
                name: "PersonAccounts",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "ShiftCases",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftTemplate",
                schema: "hr",
                table: "ShiftTemplates");

            migrationBuilder.DropIndex(
                name: "IX_ShiftRosters_TenantId_WorkTimeRuleId_LegalEntityId",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftRoster_Closing",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ShiftAttendances_TenantId_Id_OriginId",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropIndex(
                name: "IX_HrShiftAttendance_Open",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropIndex(
                name: "IX_HrShiftAttendance_Verified",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropIndex(
                name: "IX_ShiftAttendances_TenantId_PreviousId_OriginId",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftAttendance",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftAttendance_Verification",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropIndex(
                name: "IX_ShiftAssignments_TenantId_ShiftId_PersonId",
                schema: "hr",
                table: "ShiftAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrShiftAssignment",
                schema: "hr",
                table: "ShiftAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets");

            migrationBuilder.DropColumn(
                name: "BreakMinutes",
                schema: "hr",
                table: "ShiftTemplates");

            migrationBuilder.DropColumn(
                name: "CloseRequestedAt",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropColumn(
                name: "CloseRequestedBy",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropColumn(
                name: "ClosedBy",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropColumn(
                name: "ClosingState",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropColumn(
                name: "WorkTimeRuleId",
                schema: "hr",
                table: "ShiftRosters");

            migrationBuilder.DropColumn(
                name: "BreakMinutes",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropColumn(
                name: "PreviousId",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropColumn(
                name: "Statement",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropColumn(
                name: "StatementAt",
                schema: "hr",
                table: "ShiftAttendances");

            migrationBuilder.DropColumn(
                name: "AcknowledgedAt",
                schema: "hr",
                table: "ShiftAssignments");

            migrationBuilder.DropColumn(
                name: "Acknowledgement",
                schema: "hr",
                table: "ShiftAssignments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance','RuleSet') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftTemplate",
                schema: "hr",
                table: "ShiftTemplates",
                sql: "\"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"WorkCategory\" IN ('Watch','Training','Drill','Maintenance','Emergency','Other') AND \"RevisionNo\" > 0 AND \"EndDayOffset\" BETWEEN 0 AND 7 AND (\"EndDayOffset\" > 0 OR \"EndTime\" > \"StartTime\") AND \"RequiredCount\" BETWEEN 1 AND 500");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAttendances_TenantId_OriginId",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "OriginId" },
                unique: true,
                filter: "\"State\" <> 'Annulled'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftAttendance",
                schema: "hr",
                table: "ShiftAttendances",
                sql: "\"State\" IN ('Recorded','Returned','Verified','Annulled') AND (\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"State\" <> 'Verified' OR \"ActualTo\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftAttendance_Verification",
                schema: "hr",
                table: "ShiftAttendances",
                sql: "(\"VerifiedBy\" IS NULL) = (\"VerifiedAt\" IS NULL) AND (\"VerifiedBy\" IS NULL OR NOT (\"VerifiedBy\" = ANY (\"Authors\"))) AND (\"State\" NOT IN ('Verified') OR \"VerifiedBy\" IS NOT NULL) AND cardinality(\"Authors\") > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_ShiftId_PersonId",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "ShiftId", "PersonId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrShiftAssignment",
                schema: "hr",
                table: "ShiftAssignments",
                sql: "\"EndAt\" > \"StartAt\" AND \"State\" IN ('Proposed','Confirmed','Superseded')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrRuleSet",
                schema: "hr",
                table: "RuleSets",
                sql: "\"Kind\" IN ('LeaveEntitlement') AND \"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"RevisionNo\" > 0 AND (\"EffectiveTo\" IS NULL) = (\"State\" <> 'Retired')");
        }
    }
}
