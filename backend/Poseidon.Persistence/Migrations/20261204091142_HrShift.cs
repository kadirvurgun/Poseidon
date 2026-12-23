using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrShift : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.CreateTable(
                name: "ShiftRosters",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNo = table.Column<int>(type: "integer", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    PeriodFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    PeriodTo = table.Column<DateOnly>(type: "date", nullable: false),
                    ZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PublishedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftRosters", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ShiftRosters_TenantId_Id_LegalEntityId", x => new { x.TenantId, x.Id, x.LegalEntityId });
                    table.CheckConstraint("CK_HrShiftRoster", "\"State\" IN ('Draft','InReview','Published','Superseded','Cancelled') AND \"RevisionNo\" > 0 AND \"PeriodTo\" >= \"PeriodFrom\" AND \"PeriodTo\" - \"PeriodFrom\" < 62 AND (\"SubmittedBy\" IS NULL) = (\"SubmittedAt\" IS NULL) AND (\"State\" NOT IN ('InReview','Published','Superseded') OR \"SubmittedBy\" IS NOT NULL)");
                    table.CheckConstraint("CK_HrShiftRoster_Publication", "(\"PublishedBy\" IS NULL) = (\"PublishedAt\" IS NULL) AND (\"PublishedBy\" IS NULL OR NOT (\"PublishedBy\" = ANY (\"Authors\"))) AND (\"State\" NOT IN ('Published','Superseded') OR \"PublishedBy\" IS NOT NULL) AND cardinality(\"Authors\") > 0");
                    table.ForeignKey(
                        name: "FK_ShiftRosters_Companies_TenantId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LegalEntityId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftRosters_Departments_TenantId_DepartmentId_LegalEntityId",
                        columns: x => new { x.TenantId, x.DepartmentId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Departments",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShiftTemplates",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    RevisionNo = table.Column<int>(type: "integer", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    WorkCategory = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StartTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    EndTime = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    EndDayOffset = table.Column<int>(type: "integer", nullable: false),
                    RequiredCount = table.Column<int>(type: "integer", nullable: false),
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
                    table.PrimaryKey("PK_ShiftTemplates", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ShiftTemplates_TenantId_Id_LegalEntityId", x => new { x.TenantId, x.Id, x.LegalEntityId });
                    table.CheckConstraint("CK_HrShiftTemplate", "\"State\" IN ('Draft','Active','Superseded','Retired','Cancelled') AND \"WorkCategory\" IN ('Watch','Training','Drill','Maintenance','Emergency','Other') AND \"RevisionNo\" > 0 AND \"EndDayOffset\" BETWEEN 0 AND 7 AND (\"EndDayOffset\" > 0 OR \"EndTime\" > \"StartTime\") AND \"RequiredCount\" BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_HrShiftTemplate_Approval", "(\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\"))) AND (\"State\" NOT IN ('Active','Superseded','Retired') OR \"ApprovedBy\" IS NOT NULL) AND cardinality(\"Authors\") > 0");
                    table.ForeignKey(
                        name: "FK_ShiftTemplates_Companies_TenantId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LegalEntityId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Shifts",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RosterId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    TemplateId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StartAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RequiredCount = table.Column<int>(type: "integer", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shifts", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_Shifts_TenantId_Id_RosterId", x => new { x.TenantId, x.Id, x.RosterId });
                    table.CheckConstraint("CK_HrShift", "\"EndAt\" > \"StartAt\" AND \"RequiredCount\" BETWEEN 1 AND 500");
                    table.ForeignKey(
                        name: "FK_Shifts_ShiftRosters_TenantId_RosterId_LegalEntityId",
                        columns: x => new { x.TenantId, x.RosterId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "ShiftRosters",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Shifts_ShiftTemplates_TenantId_TemplateId_LegalEntityId",
                        columns: x => new { x.TenantId, x.TemplateId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "ShiftTemplates",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShiftAssignments",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RosterId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShiftId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EndAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftAssignments", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_ShiftAssignments_TenantId_Id_EmploymentId", x => new { x.TenantId, x.Id, x.EmploymentId });
                    table.CheckConstraint("CK_HrShiftAssignment", "\"EndAt\" > \"StartAt\" AND \"State\" IN ('Proposed','Confirmed','Superseded')");
                    table.ForeignKey(
                        name: "FK_ShiftAssignments_Employments_TenantId_EmploymentId_PersonId~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftAssignments_ShiftRosters_TenantId_RosterId_LegalEntity~",
                        columns: x => new { x.TenantId, x.RosterId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "ShiftRosters",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftAssignments_Shifts_TenantId_ShiftId_RosterId",
                        columns: x => new { x.TenantId, x.ShiftId, x.RosterId },
                        principalSchema: "hr",
                        principalTable: "Shifts",
                        principalColumns: new[] { "TenantId", "Id", "RosterId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShiftAttendances",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActualFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActualTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Authors = table.Column<string[]>(type: "text[]", nullable: false),
                    RecordedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShiftAttendances", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrShiftAttendance", "\"State\" IN ('Recorded','Returned','Verified','Annulled') AND (\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"State\" <> 'Verified' OR \"ActualTo\" IS NOT NULL)");
                    table.CheckConstraint("CK_HrShiftAttendance_Verification", "(\"VerifiedBy\" IS NULL) = (\"VerifiedAt\" IS NULL) AND (\"VerifiedBy\" IS NULL OR NOT (\"VerifiedBy\" = ANY (\"Authors\"))) AND (\"State\" NOT IN ('Verified') OR \"VerifiedBy\" IS NOT NULL) AND cardinality(\"Authors\") > 0");
                    table.ForeignKey(
                        name: "FK_ShiftAttendances_Employments_TenantId_EmploymentId_PersonId~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShiftAttendances_ShiftAssignments_TenantId_AssignmentId_Emp~",
                        columns: x => new { x.TenantId, x.AssignmentId, x.EmploymentId },
                        principalSchema: "hr",
                        principalTable: "ShiftAssignments",
                        principalColumns: new[] { "TenantId", "Id", "EmploymentId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer','ShiftTemplate','ShiftRoster','ShiftAttendance') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_EmploymentId_PersonId_LegalEntity~",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_PersonId_StartAt",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "PersonId", "StartAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_RosterId_LegalEntityId",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "RosterId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_ShiftId_PersonId",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "ShiftId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAssignments_TenantId_ShiftId_RosterId",
                schema: "hr",
                table: "ShiftAssignments",
                columns: new[] { "TenantId", "ShiftId", "RosterId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAttendances_TenantId_AssignmentId_EmploymentId",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "AssignmentId", "EmploymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAttendances_TenantId_EmploymentId_PersonId_LegalEntity~",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftAttendances_TenantId_OriginId",
                schema: "hr",
                table: "ShiftAttendances",
                columns: new[] { "TenantId", "OriginId" },
                unique: true,
                filter: "\"State\" <> 'Annulled'");

            migrationBuilder.CreateIndex(
                name: "IX_HrShiftRoster_Open",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "SeriesId" },
                unique: true,
                filter: "\"State\" IN ('Draft','InReview')");

            migrationBuilder.CreateIndex(
                name: "IX_HrShiftRoster_Published",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "SeriesId" },
                unique: true,
                filter: "\"State\" = 'Published'");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosters_TenantId_DepartmentId_LegalEntityId",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "DepartmentId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosters_TenantId_LegalEntityId_PeriodFrom",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "LegalEntityId", "PeriodFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftRosters_TenantId_SeriesId_RevisionNo",
                schema: "hr",
                table: "ShiftRosters",
                columns: new[] { "TenantId", "SeriesId", "RevisionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_TenantId_RosterId_LegalEntityId",
                schema: "hr",
                table: "Shifts",
                columns: new[] { "TenantId", "RosterId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_TenantId_RosterId_TemplateId_WorkDate",
                schema: "hr",
                table: "Shifts",
                columns: new[] { "TenantId", "RosterId", "TemplateId", "WorkDate" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shifts_TenantId_TemplateId_LegalEntityId",
                schema: "hr",
                table: "Shifts",
                columns: new[] { "TenantId", "TemplateId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_ShiftTemplates_TenantId_LegalEntityId_Code",
                schema: "hr",
                table: "ShiftTemplates",
                columns: new[] { "TenantId", "LegalEntityId", "Code" },
                unique: true,
                filter: "\"RevisionNo\" = 1 AND \"State\" <> 'Cancelled'");

            migrationBuilder.CreateIndex(
                name: "IX_ShiftTemplates_TenantId_SeriesId_RevisionNo",
                schema: "hr",
                table: "ShiftTemplates",
                columns: new[] { "TenantId", "SeriesId", "RevisionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShiftTemplates_TenantId_SeriesId_State",
                schema: "hr",
                table: "ShiftTemplates",
                columns: new[] { "TenantId", "SeriesId", "State" },
                unique: true,
                filter: "\"State\" IN ('Draft','Active')");

            // One person has one confirmed shift at a time, one unit has one published plan for a day, and two verified attendances never overlap.
            migrationBuilder.Sql("""
                ALTER TABLE hr."ShiftAssignments" ADD CONSTRAINT "EX_HrShiftAssignment_Overlap"
                  EXCLUDE USING gist ("TenantId" WITH =, "PersonId" WITH =, tstzrange("StartAt", "EndAt", '[)') WITH &&)
                  WHERE ("State" = 'Confirmed');
                ALTER TABLE hr."ShiftRosters" ADD CONSTRAINT "EX_HrShiftRoster_Overlap"
                  EXCLUDE USING gist ("TenantId" WITH =, "LegalEntityId" WITH =, (COALESCE("DepartmentId", '00000000-0000-0000-0000-000000000000'::uuid)) WITH =, daterange("PeriodFrom", "PeriodTo", '[]') WITH &&)
                  WHERE ("State" = 'Published');
                ALTER TABLE hr."ShiftAttendances" ADD CONSTRAINT "EX_HrShiftAttendance_Overlap"
                  EXCLUDE USING gist ("TenantId" WITH =, "PersonId" WITH =, tstzrange("ActualFrom", "ActualTo", '[)') WITH &&)
                  WHERE ("State" = 'Verified');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Published plans and verified attendance are never discarded: with such history the restored constraint fails and the rollback stops.
            migrationBuilder.DropTable(
                name: "ShiftAttendances",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "ShiftAssignments",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "Shifts",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "ShiftRosters",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "ShiftTemplates",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence','ContractType','Contract','ContractEvidence','ExitPlan','Transfer') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");
        }
    }
}
