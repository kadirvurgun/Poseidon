using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HrLeave : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.CreateTable(
                name: "LeaveTypes",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    BalanceMode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ApprovedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveTypes", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_LeaveTypes_TenantId_Id_LegalEntityId", x => new { x.TenantId, x.Id, x.LegalEntityId });
                    table.CheckConstraint("CK_HrLeaveType", "\"State\" IN ('Draft','Active','Retired','Cancelled') AND \"BalanceMode\" IN ('None','CompanyLedger') AND (\"State\" NOT IN ('Active','Retired') OR (\"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\" <> \"CreatedBy\"))");
                    table.ForeignKey(
                        name: "FK_LeaveTypes_Companies_TenantId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LegalEntityId },
                        principalSchema: "core",
                        principalTable: "Companies",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LeaveBalanceEntries",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Minutes = table.Column<int>(type: "integer", nullable: false),
                    AsOf = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProposedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProposedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveBalanceEntries", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrLeaveBalanceEntry", "\"Kind\" IN ('Opening','Adjustment') AND ((\"Kind\" = 'Opening' AND \"Minutes\" >= 0) OR (\"Kind\" = 'Adjustment' AND \"Minutes\" <> 0)) AND \"State\" IN ('Proposed','Approved','Rejected') AND ((\"State\" = 'Proposed') = (\"DecidedBy\" IS NULL)) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\" <> \"ProposedBy\")");
                    table.ForeignKey(
                        name: "FK_LeaveBalanceEntries_Employments_TenantId_EmploymentId_Perso~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaveBalanceEntries_LeaveTypes_TenantId_LeaveTypeId_LegalEn~",
                        columns: x => new { x.TenantId, x.LeaveTypeId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "LeaveTypes",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LeaveRequests",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveTypeId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ToAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DeclaredMinutes = table.Column<int>(type: "integer", nullable: true),
                    PersonInformed = table.Column<bool>(type: "boolean", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PreparedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SubmittedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelRequestedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CancelDecidedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeaveRequests", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_LeaveRequests_TenantId_Id_EmploymentId", x => new { x.TenantId, x.Id, x.EmploymentId });
                    table.CheckConstraint("CK_HrLeaveRequest_Period", "\"ToAt\" > \"FromAt\" AND (\"DeclaredMinutes\" IS NULL OR \"DeclaredMinutes\" > 0)");
                    table.CheckConstraint("CK_HrLeaveRequest_State", "\"State\" IN ('Draft','Submitted','Approved','CancelRequested','Rejected','Cancelled') AND (\"State\" IN ('Draft','Cancelled') OR (\"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL)) AND (\"State\" NOT IN ('Approved','CancelRequested','Rejected') OR \"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL) = (\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL OR (\"DecidedBy\" <> \"CreatedBy\" AND \"DecidedBy\" <> \"PreparedBy\" AND \"SubmittedBy\" IS NOT NULL AND \"DecidedBy\" <> \"SubmittedBy\")) AND (\"State\" <> 'CancelRequested' OR \"CancelRequestedBy\" IS NOT NULL) AND (\"CancelDecidedBy\" IS NULL OR (\"State\" = 'Cancelled' AND \"CancelRequestedBy\" IS NOT NULL AND \"CancelDecidedBy\" <> \"CancelRequestedBy\")) AND (\"State\" <> 'Cancelled' OR \"DecidedBy\" IS NULL OR \"CancelDecidedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_LeaveRequests_Employments_TenantId_EmploymentId_PersonId_Le~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeaveRequests_LeaveTypes_TenantId_LeaveTypeId_LegalEntityId",
                        columns: x => new { x.TenantId, x.LeaveTypeId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "LeaveTypes",
                        principalColumns: new[] { "TenantId", "Id", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Absences",
                schema: "hr",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EmploymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    LegalEntityId = table.Column<Guid>(type: "uuid", nullable: false),
                    LeaveRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActualFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActualTo = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ZoneId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReasonCategory = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceRef = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RecordedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    VerifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReturnAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReturnRecordedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ReturnVerifiedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Absences", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_HrAbsence_Period", "(\"ActualTo\" IS NULL OR \"ActualTo\" > \"ActualFrom\") AND (\"ReturnAt\" IS NULL OR \"ReturnAt\" > \"ActualFrom\")");
                    table.CheckConstraint("CK_HrAbsence_State", "\"State\" IN ('Recorded','Verified','ReturnRecorded','Cancelled') AND \"ReasonCategory\" IN ('NotProvided','ApprovedLeave','Personal','Other') AND ((\"ReasonCategory\" = 'ApprovedLeave') = (\"LeaveRequestId\" IS NOT NULL)) AND (\"State\" NOT IN ('Verified','ReturnRecorded') OR \"VerifiedBy\" IS NOT NULL) AND (\"VerifiedBy\" IS NULL) = (\"VerifiedAt\" IS NULL) AND (\"VerifiedBy\" IS NULL OR \"VerifiedBy\" <> \"RecordedBy\") AND (\"State\" <> 'ReturnRecorded' OR (\"ReturnAt\" IS NOT NULL AND \"ReturnRecordedBy\" IS NOT NULL AND \"ActualTo\" IS NULL)) AND (\"ReturnVerifiedBy\" IS NULL OR (\"ReturnRecordedBy\" IS NOT NULL AND \"ReturnVerifiedBy\" <> \"ReturnRecordedBy\" AND \"ActualTo\" = \"ReturnAt\"))");
                    table.ForeignKey(
                        name: "FK_Absences_Employments_TenantId_EmploymentId_PersonId_LegalEn~",
                        columns: x => new { x.TenantId, x.EmploymentId, x.PersonId, x.LegalEntityId },
                        principalSchema: "hr",
                        principalTable: "Employments",
                        principalColumns: new[] { "TenantId", "Id", "PersonId", "LegalEntityId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Absences_LeaveRequests_TenantId_LeaveRequestId_EmploymentId",
                        columns: x => new { x.TenantId, x.LeaveRequestId, x.EmploymentId },
                        principalSchema: "hr",
                        principalTable: "LeaveRequests",
                        principalColumns: new[] { "TenantId", "Id", "EmploymentId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department','LeaveType','LeaveRequest','LeaveBalanceEntry','Absence') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Absences_TenantId_EmploymentId_ActualFrom",
                schema: "hr",
                table: "Absences",
                columns: new[] { "TenantId", "EmploymentId", "ActualFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_Absences_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "Absences",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_Absences_TenantId_LeaveRequestId_EmploymentId",
                schema: "hr",
                table: "Absences",
                columns: new[] { "TenantId", "LeaveRequestId", "EmploymentId" });

            migrationBuilder.CreateIndex(
                name: "IX_Absences_TenantId_State_ActualFrom",
                schema: "hr",
                table: "Absences",
                columns: new[] { "TenantId", "State", "ActualFrom" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_TenantId_EmploymentId_LeaveTypeId",
                schema: "hr",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "EmploymentId", "LeaveTypeId" },
                unique: true,
                filter: "\"Kind\" = 'Opening' AND \"State\" = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_TenantId_EmploymentId_PersonId_LegalEnt~",
                schema: "hr",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveBalanceEntries_TenantId_LeaveTypeId_LegalEntityId",
                schema: "hr",
                table: "LeaveBalanceEntries",
                columns: new[] { "TenantId", "LeaveTypeId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_TenantId_EmploymentId_FromAt",
                schema: "hr",
                table: "LeaveRequests",
                columns: new[] { "TenantId", "EmploymentId", "FromAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_TenantId_EmploymentId_PersonId_LegalEntityId",
                schema: "hr",
                table: "LeaveRequests",
                columns: new[] { "TenantId", "EmploymentId", "PersonId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_TenantId_LeaveTypeId_LegalEntityId",
                schema: "hr",
                table: "LeaveRequests",
                columns: new[] { "TenantId", "LeaveTypeId", "LegalEntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveRequests_TenantId_State_FromAt",
                schema: "hr",
                table: "LeaveRequests",
                columns: new[] { "TenantId", "State", "FromAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LeaveTypes_TenantId_LegalEntityId_Code",
                schema: "hr",
                table: "LeaveTypes",
                columns: new[] { "TenantId", "LegalEntityId", "Code" },
                unique: true,
                filter: "\"State\" <> 'Cancelled'");

            // One employment never holds two overlapping leave plans and one person never has two overlapping verified absences; an open absence has no upper bound.
            migrationBuilder.Sql("""
                ALTER TABLE hr."LeaveRequests" ADD CONSTRAINT "EX_HrLeaveRequest_Overlap"
                  EXCLUDE USING gist ("TenantId" WITH =, "EmploymentId" WITH =, tstzrange("FromAt", "ToAt", '[)') WITH &&)
                  WHERE ("State" IN ('Submitted','Approved','CancelRequested'));
                ALTER TABLE hr."Absences" ADD CONSTRAINT "EX_HrAbsence_Overlap"
                  EXCLUDE USING gist ("TenantId" WITH =, "PersonId" WITH =, tstzrange("ActualFrom", "ActualTo", '[)') WITH &&)
                  WHERE ("State" IN ('Verified','ReturnRecorded'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Append-only leave and absence decisions are never discarded: with such history the restored constraint fails and the rollback stops.
            migrationBuilder.DropTable(
                name: "Absences",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "LeaveBalanceEntries",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "LeaveRequests",
                schema: "hr");

            migrationBuilder.DropTable(
                name: "LeaveTypes",
                schema: "hr");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges");

            migrationBuilder.AddCheckConstraint(
                name: "CK_HrStateChange",
                schema: "hr",
                table: "StateChanges",
                sql: "\"SubjectKind\" IN ('LegalEntityIdentifier','LegalEntityRole','Employment','PlannedAssignment','Department') AND \"FromState\" <> \"ToState\" AND length(btrim(\"Reason\")) > 0");
        }
    }
}
