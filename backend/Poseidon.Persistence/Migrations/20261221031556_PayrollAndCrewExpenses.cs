using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PayrollAndCrewExpenses : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payroll");

            migrationBuilder.CreateTable(
                name: "Allotments",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Beneficiary = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Relationship = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    PayeeReference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Allotments", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Allotment_Values", "\"Revision\">0 AND \"State\" IN ('REQUESTED','ACTIVE','DECLINED','ENDED') AND \"Amount\">0 AND \"Currency\" ~ '^[A-Z]{3}$' AND (\"ValidTo\" IS NULL OR \"ValidTo\">=\"ValidFrom\") AND (\"State\" IN ('ACTIVE','DECLINED') OR \"State\"='ENDED' OR \"DecidedBy\" IS NULL) AND (\"State\" NOT IN ('ACTIVE','DECLINED') OR \"DecidedBy\" IS NOT NULL) AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"State\"<>'DECLINED' OR length(\"DecisionReason\")>=10) AND (\"State\"='ENDED')=(\"EndedAt\" IS NOT NULL) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\"<>\"AccountId\")");
                    table.ForeignKey(
                        name: "FK_Allotment_Person",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WageScales",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ProRataBasis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WageScales", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_WageScale_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','SUPERSEDED','WITHDRAWN') AND \"Currency\" ~ '^[A-Z]{3}$' AND (\"ProRataBasis\" IS NULL OR \"ProRataBasis\" IN ('CALENDAR_DAYS','THIRTY_DAYS')) AND (\"State\" IN ('DRAFT','REJECTED','WITHDRAWN') OR \"ProRataBasis\" IS NOT NULL) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED','SETTLED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"State\"='DRAFT') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_WageScale_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PayrollStatements",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    Month = table.Column<int>(type: "integer", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    ScaleId = table.Column<Guid>(type: "uuid", nullable: true),
                    DaysOnBoard = table.Column<int>(type: "integer", nullable: true),
                    DaysInMonth = table.Column<int>(type: "integer", nullable: false),
                    Gross = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    Earnings = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    Deductions = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    Reimbursed = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    Net = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    UnknownJson = table.Column<string>(type: "text", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollStatements", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PayrollStatement_Known", "\"State\" NOT IN ('SUBMITTED','APPROVED') OR \"Currency\" IS NOT NULL AND \"ScaleId\" IS NOT NULL AND \"DaysOnBoard\" IS NOT NULL AND \"Gross\" IS NOT NULL AND \"Earnings\" IS NOT NULL AND \"Deductions\" IS NOT NULL AND \"Reimbursed\" IS NOT NULL AND \"Net\">=0 AND \"UnknownJson\"='[]'");
                    table.CheckConstraint("CK_PayrollStatement_State", "\"Revision\">0 AND \"Year\" BETWEEN 2000 AND 2100 AND \"Month\" BETWEEN 1 AND 12 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','WITHDRAWN') AND (\"State\" NOT IN ('APPROVED','SUPERSEDED','SETTLED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (\"Currency\" IS NULL OR \"Currency\" ~ '^[A-Z]{3}$') AND \"DaysOnBoard\" BETWEEN 0 AND 31 AND \"DaysInMonth\" BETWEEN 0 AND 31");
                    table.ForeignKey(
                        name: "FK_PayrollStatement_Person",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollStatement_Scale",
                        columns: x => new { x.TenantId, x.ScaleId },
                        principalSchema: "payroll",
                        principalTable: "WageScales",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollStatement_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WageScaleLines",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScaleId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    Rank = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Component = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    MonthlyAmount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WageScaleLines", x => new { x.TenantId, x.ScaleId, x.LineNo });
                    table.CheckConstraint("CK_WageScaleLine_Values", "\"LineNo\">0 AND \"MonthlyAmount\">=0 AND length(btrim(\"Rank\"))>0 AND \"Component\" IN ('BASIC','FIXED_OVERTIME','LEAVE_PAY','SUBSISTENCE','OTHER_FIXED')");
                    table.ForeignKey(
                        name: "FK_WageScaleLine_Head",
                        columns: x => new { x.TenantId, x.ScaleId },
                        principalSchema: "payroll",
                        principalTable: "WageScales",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExpenseClaims",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: false),
                    SpentOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Category = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ReceiptFileIdsJson = table.Column<string>(type: "text", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SettledStatementId = table.Column<Guid>(type: "uuid", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseClaims", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ExpenseClaim_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','WITHDRAWN','SETTLED') AND (\"State\" NOT IN ('APPROVED','SUPERSEDED','SETTLED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND \"Currency\" ~ '^[A-Z]{3}$' AND \"Amount\">0 AND \"Category\" IN ('TRAVEL','MEDICAL','ACCOMMODATION','MEALS','COMMUNICATION','TRAINING','OTHER') AND (\"State\"='SETTLED')=(\"SettledStatementId\" IS NOT NULL) AND (\"State\"='DRAFT' OR \"ReceiptFileIdsJson\"<>'[]')");
                    table.ForeignKey(
                        name: "FK_ExpenseClaim_Person",
                        columns: x => new { x.TenantId, x.PersonId },
                        principalSchema: "crew",
                        principalTable: "Persons",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseClaim_Statement",
                        columns: x => new { x.TenantId, x.SettledStatementId },
                        principalSchema: "payroll",
                        principalTable: "PayrollStatements",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExpenseClaim_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PayrollEvents",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScaleId = table.Column<Guid>(type: "uuid", nullable: true),
                    StatementId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExpenseClaimId = table.Column<Guid>(type: "uuid", nullable: true),
                    AllotmentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollEvents", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PayrollEvent_Subject", "\"Revision\">0 AND num_nonnulls(\"ScaleId\",\"StatementId\",\"ExpenseClaimId\",\"AllotmentId\")=1 AND \"Action\" IN ('CREATE','EDIT','REQUEST','CONFIRM','DECLINE','END','SETTLE','RELEASE','SUBMIT','RETURN','APPROVE','REJECT','WITHDRAW')");
                    table.ForeignKey(
                        name: "FK_PayrollEvent_Allotment",
                        columns: x => new { x.TenantId, x.AllotmentId },
                        principalSchema: "payroll",
                        principalTable: "Allotments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollEvent_Claim",
                        columns: x => new { x.TenantId, x.ExpenseClaimId },
                        principalSchema: "payroll",
                        principalTable: "ExpenseClaims",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollEvent_Scale",
                        columns: x => new { x.TenantId, x.ScaleId },
                        principalSchema: "payroll",
                        principalTable: "WageScales",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollEvent_Statement",
                        columns: x => new { x.TenantId, x.StatementId },
                        principalSchema: "payroll",
                        principalTable: "PayrollStatements",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollEvent_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PayrollStatementLines",
                schema: "payroll",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    StatementId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    Original = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    OriginalCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    RateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: true),
                    RateOn = table.Column<DateOnly>(type: "date", nullable: true),
                    RateSource = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ContractId = table.Column<Guid>(type: "uuid", nullable: true),
                    Days = table.Column<int>(type: "integer", nullable: true),
                    ExpenseClaimId = table.Column<Guid>(type: "uuid", nullable: true),
                    AllotmentId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PayrollStatementLines", x => new { x.TenantId, x.StatementId, x.LineNo });
                    table.CheckConstraint("CK_PayrollStatementLine_Values", "\"LineNo\">0 AND \"Kind\" IN ('BASIC','FIXED_OVERTIME','LEAVE_PAY','SUBSISTENCE','OTHER_FIXED','OVERTIME','ALLOWANCE','BONUS','OTHER_EARNING','ADVANCE','DEDUCTION','ALLOTMENT','EXPENSE') AND \"Source\" IN ('SCALE','MANUAL','ALLOTMENT','EXPENSE') AND \"Original\">=0 AND (\"Amount\" IS NULL OR \"Amount\">=0) AND \"OriginalCurrency\" ~ '^[A-Z]{3}$' AND (\"RateId\" IS NULL)=(\"Rate\" IS NULL) AND (\"RateId\" IS NULL)=(\"RateOn\" IS NULL) AND (\"RateId\" IS NULL)=(\"RateSource\" IS NULL) AND (\"Source\"='EXPENSE')=(\"ExpenseClaimId\" IS NOT NULL) AND (\"Source\"='ALLOTMENT')=(\"AllotmentId\" IS NOT NULL) AND (\"Source\"='SCALE')=(\"ContractId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PayrollStatementLine_Allotment",
                        columns: x => new { x.TenantId, x.AllotmentId },
                        principalSchema: "payroll",
                        principalTable: "Allotments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollStatementLine_Claim",
                        columns: x => new { x.TenantId, x.ExpenseClaimId },
                        principalSchema: "payroll",
                        principalTable: "ExpenseClaims",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollStatementLine_Contract",
                        columns: x => new { x.TenantId, x.ContractId },
                        principalSchema: "hr",
                        principalTable: "Contracts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollStatementLine_Head",
                        columns: x => new { x.TenantId, x.StatementId },
                        principalSchema: "payroll",
                        principalTable: "PayrollStatements",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PayrollStatementLine_Rate",
                        columns: x => new { x.TenantId, x.RateId },
                        principalSchema: "supply",
                        principalTable: "ExchangeRates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Allotments_TenantId_PersonId_State",
                schema: "payroll",
                table: "Allotments",
                columns: new[] { "TenantId", "PersonId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseClaims_TenantId_PersonId_State",
                schema: "payroll",
                table: "ExpenseClaims",
                columns: new[] { "TenantId", "PersonId", "State" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseClaims_TenantId_SettledStatementId",
                schema: "payroll",
                table: "ExpenseClaims",
                columns: new[] { "TenantId", "SettledStatementId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseClaims_TenantId_VesselId",
                schema: "payroll",
                table: "ExpenseClaims",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollEvents_TenantId_AllotmentId_Revision",
                schema: "payroll",
                table: "PayrollEvents",
                columns: new[] { "TenantId", "AllotmentId", "Revision" },
                unique: true,
                filter: "\"AllotmentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollEvents_TenantId_ExpenseClaimId_Revision",
                schema: "payroll",
                table: "PayrollEvents",
                columns: new[] { "TenantId", "ExpenseClaimId", "Revision" },
                unique: true,
                filter: "\"ExpenseClaimId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollEvents_TenantId_ScaleId_Revision",
                schema: "payroll",
                table: "PayrollEvents",
                columns: new[] { "TenantId", "ScaleId", "Revision" },
                unique: true,
                filter: "\"ScaleId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollEvents_TenantId_StatementId_Revision",
                schema: "payroll",
                table: "PayrollEvents",
                columns: new[] { "TenantId", "StatementId", "Revision" },
                unique: true,
                filter: "\"StatementId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PayrollEvents_TenantId_VesselId",
                schema: "payroll",
                table: "PayrollEvents",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollStatementLines_TenantId_AllotmentId",
                schema: "payroll",
                table: "PayrollStatementLines",
                columns: new[] { "TenantId", "AllotmentId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollStatementLines_TenantId_ContractId",
                schema: "payroll",
                table: "PayrollStatementLines",
                columns: new[] { "TenantId", "ContractId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollStatementLines_TenantId_ExpenseClaimId",
                schema: "payroll",
                table: "PayrollStatementLines",
                columns: new[] { "TenantId", "ExpenseClaimId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollStatementLines_TenantId_RateId",
                schema: "payroll",
                table: "PayrollStatementLines",
                columns: new[] { "TenantId", "RateId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollStatements_TenantId_ScaleId",
                schema: "payroll",
                table: "PayrollStatements",
                columns: new[] { "TenantId", "ScaleId" });

            migrationBuilder.CreateIndex(
                name: "IX_PayrollStatements_TenantId_VesselId",
                schema: "payroll",
                table: "PayrollStatements",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "UX_PayrollStatement_Month",
                schema: "payroll",
                table: "PayrollStatements",
                columns: new[] { "TenantId", "PersonId", "Year", "Month", "VesselId" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','SUBMITTED','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_WageScaleLines_TenantId_ScaleId_Rank_Component",
                schema: "payroll",
                table: "WageScaleLines",
                columns: new[] { "TenantId", "ScaleId", "Rank", "Component" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WageScales_TenantId_SeriesId_VersionNo",
                schema: "payroll",
                table: "WageScales",
                columns: new[] { "TenantId", "SeriesId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_WageScale_Approved",
                schema: "payroll",
                table: "WageScales",
                columns: new[] { "TenantId", "VesselId" },
                unique: true,
                filter: "\"State\" = 'APPROVED'")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "UX_WageScale_Open",
                schema: "payroll",
                table: "WageScales",
                columns: new[] { "TenantId", "VesselId" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','SUBMITTED')")
                .Annotation("Npgsql:NullsDistinct", false);

            // QA NP-14: crew expense receipts are private files of their claim (files.FileStages, PersonalKind PayrollReceipt).
            migrationBuilder.AddColumn<Guid>(
                name: "ExpenseClaimId",
                schema: "files",
                table: "FileStages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_FileStages_TenantId_ExpenseClaimId",
                schema: "files",
                table: "FileStages",
                columns: new[] { "TenantId", "ExpenseClaimId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_FileStages_ExpenseReceipt",
                schema: "files",
                table: "FileStages",
                sql: "(\"ExpenseClaimId\" IS NULL)=(\"PersonalKind\" IS DISTINCT FROM 'PayrollReceipt')");

            migrationBuilder.AddForeignKey(
                name: "FK_FileStages_ExpenseClaim",
                schema: "files",
                table: "FileStages",
                columns: new[] { "TenantId", "ExpenseClaimId" },
                principalSchema: "payroll",
                principalTable: "ExpenseClaims",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Restrict);

            // Payroll history is append-only; heads are never deleted (the audited SaveChanges path refuses the same).
            migrationBuilder.Sql("""
                CREATE TRIGGER "PayrollEvents_Immutable" BEFORE UPDATE OR DELETE ON payroll."PayrollEvents" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PayrollEvents_NoTruncate" BEFORE TRUNCATE ON payroll."PayrollEvents" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "WageScales_NoDelete" BEFORE DELETE OR TRUNCATE ON payroll."WageScales" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PayrollStatements_NoDelete" BEFORE DELETE OR TRUNCATE ON payroll."PayrollStatements" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "ExpenseClaims_NoDelete" BEFORE DELETE OR TRUNCATE ON payroll."ExpenseClaims" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "Allotments_NoDelete" BEFORE DELETE OR TRUNCATE ON payroll."Allotments" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
            // NP-14: nobody approves a wage scale, a monthly account or an expense claim that the same PERSON wrote, and nobody approves his own pay
            // or claim. Persons are compared through approved account-person links (ended links count for writers); the approver needs an active
            // approved link. Same order and codes as FinanceSecondPerson (finance.finance_authority).
            migrationBuilder.Sql("""
                CREATE FUNCTION payroll.payroll_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                DECLARE writers uuid[];
                BEGIN
                    IF OLD."ApprovedBy" IS NOT NULL OR NEW."ApprovedBy" IS NULL THEN RETURN NEW; END IF;
                    SELECT coalesce(array_agg(DISTINCT x::uuid), ARRAY[]::uuid[]) INTO writers FROM jsonb_array_elements_text(NEW."AuthorsJson"::jsonb) x;
                    IF NEW."ApprovedBy" = ANY (writers) THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."ApprovedBy" AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    IF EXISTS (SELECT 1 FROM unnest(writers) w WHERE NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = w AND p."ApprovedBy" IS NOT NULL)) THEN
                        RAISE EXCEPTION 'writer_person_link_required'; END IF;
                    IF EXISTS (SELECT 1 FROM hr."PersonAccounts" d JOIN hr."PersonAccounts" w ON w."TenantId" = d."TenantId" AND w."PersonId" = d."PersonId"
                        WHERE d."TenantId" = NEW."TenantId" AND d."AccountId" = NEW."ApprovedBy" AND d."ApprovedBy" IS NOT NULL AND w."ApprovedBy" IS NOT NULL AND w."AccountId" = ANY (writers)) THEN
                        RAISE EXCEPTION 'separation_of_duties'; END IF;
                    -- Nested: a wage scale has no PersonId, and plpgsql reads every NEW field of a statement it runs.
                    IF TG_TABLE_NAME IN ('PayrollStatements', 'ExpenseClaims') THEN
                        IF EXISTS (SELECT 1 FROM hr."PersonAccounts" d WHERE d."TenantId" = NEW."TenantId" AND d."AccountId" = NEW."ApprovedBy" AND d."ApprovedBy" IS NOT NULL AND d."PersonId" = NEW."PersonId") THEN
                            RAISE EXCEPTION 'separation_of_duties'; END IF;
                    END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "WageScales_Authority" BEFORE UPDATE ON payroll."WageScales" FOR EACH ROW EXECUTE FUNCTION payroll.payroll_authority();
                CREATE TRIGGER "PayrollStatements_Authority" BEFORE UPDATE ON payroll."PayrollStatements" FOR EACH ROW EXECUTE FUNCTION payroll.payroll_authority();
                CREATE TRIGGER "ExpenseClaims_Authority" BEFORE UPDATE ON payroll."ExpenseClaims" FOR EACH ROW EXECUTE FUNCTION payroll.payroll_authority();
                """);
            // QA NP-14: an allotment is decided by another PERSON: the decider needs an active approved link, the requesting account an approved link,
            // and neither the requester's person nor the seafarer may be the decider's person (a second, unlinked account of the seafarer decides nothing).
            migrationBuilder.Sql("""
                CREATE FUNCTION payroll.allotment_authority() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF OLD."DecidedBy" IS NOT NULL OR NEW."DecidedBy" IS NULL THEN RETURN NEW; END IF;
                    IF NEW."DecidedBy" = NEW."AccountId" THEN RAISE EXCEPTION 'separation_of_duties'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."DecidedBy" AND p."State" = 'Active' AND p."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'person_link_required_to_decide'; END IF;
                    IF NOT EXISTS (SELECT 1 FROM hr."PersonAccounts" p WHERE p."TenantId" = NEW."TenantId" AND p."AccountId" = NEW."AccountId" AND p."ApprovedBy" IS NOT NULL) THEN
                        RAISE EXCEPTION 'writer_person_link_required'; END IF;
                    IF EXISTS (SELECT 1 FROM hr."PersonAccounts" d WHERE d."TenantId" = NEW."TenantId" AND d."AccountId" = NEW."DecidedBy" AND d."ApprovedBy" IS NOT NULL AND
                        (d."PersonId" = NEW."PersonId" OR EXISTS (SELECT 1 FROM hr."PersonAccounts" w WHERE w."TenantId" = d."TenantId" AND w."PersonId" = d."PersonId" AND w."AccountId" = NEW."AccountId" AND w."ApprovedBy" IS NOT NULL))) THEN
                        RAISE EXCEPTION 'separation_of_duties'; END IF;
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "Allotments_Authority" BEFORE UPDATE ON payroll."Allotments" FOR EACH ROW EXECUTE FUNCTION payroll.allotment_authority();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Monthly accounts, claims and allotment instructions are attributed records about people's pay; going back would drop them. Stop first.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM payroll."WageScales") OR EXISTS (SELECT 1 FROM payroll."PayrollStatements") OR EXISTS (SELECT 1 FROM payroll."ExpenseClaims") OR EXISTS (SELECT 1 FROM payroll."Allotments")
                THEN RAISE EXCEPTION 'payroll_rollback_refused: payroll records exist; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                DROP FUNCTION IF EXISTS payroll.payroll_authority() CASCADE;
                DROP FUNCTION IF EXISTS payroll.allotment_authority() CASCADE;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_FileStages_ExpenseClaim",
                schema: "files",
                table: "FileStages");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FileStages_ExpenseReceipt",
                schema: "files",
                table: "FileStages");

            migrationBuilder.DropIndex(
                name: "IX_FileStages_TenantId_ExpenseClaimId",
                schema: "files",
                table: "FileStages");

            migrationBuilder.DropColumn(
                name: "ExpenseClaimId",
                schema: "files",
                table: "FileStages");

            migrationBuilder.DropTable(
                name: "PayrollEvents",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "PayrollStatementLines",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "WageScaleLines",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "Allotments",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "ExpenseClaims",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "PayrollStatements",
                schema: "payroll");

            migrationBuilder.DropTable(
                name: "WageScales",
                schema: "payroll");
        }
    }
}
