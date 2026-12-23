using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FinanceAndSupplierPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "finance");

            migrationBuilder.CreateTable(
                name: "Budgets",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SeriesId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    CostCentre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Total = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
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
                    table.PrimaryKey("PK_Budgets", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Budget_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"Year\" BETWEEN 2000 AND 2100 AND \"Total\">=0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','SUPERSEDED','WITHDRAWN') AND \"Currency\" ~ '^[A-Z]{3}$' AND length(btrim(\"CostCentre\"))>0 AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"State\"='DRAFT') AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_Budget_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceSettingSets",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Provenance = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovalReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    EndedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinanceSettingSets", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FinanceSettingSet_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_FinanceSettingSets_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierPortalLinks",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    AllowQuotes = table.Column<bool>(type: "boolean", nullable: false),
                    AllowInvoices = table.Column<bool>(type: "boolean", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    RevokedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokeReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierPortalLinks", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SupplierPortalLink_Values", "\"Revision\">0 AND \"TokenHash\" ~ '^[0-9a-f]{64}$' AND \"ExpiresAt\">\"CreatedAt\" AND (\"AllowQuotes\" OR \"AllowInvoices\") AND (\"RevokedBy\" IS NULL)=(\"RevokedAt\" IS NULL) AND (\"RevokedAt\" IS NULL)=(\"RevokeReason\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_SupplierPortalLink_Supplier",
                        columns: x => new { x.TenantId, x.SupplierId },
                        principalSchema: "supply",
                        principalTable: "Suppliers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BudgetLines",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    BudgetId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    Period = table.Column<int>(type: "integer", nullable: false),
                    Category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BudgetLines", x => new { x.TenantId, x.BudgetId, x.LineNo });
                    table.CheckConstraint("CK_BudgetLine_Values", "\"LineNo\">0 AND \"Period\" BETWEEN 1 AND 12 AND \"Amount\">=0 AND length(btrim(\"Category\"))>0");
                    table.ForeignKey(
                        name: "FK_BudgetLine_Head",
                        columns: x => new { x.TenantId, x.BudgetId },
                        principalSchema: "finance",
                        principalTable: "Budgets",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierPortalSubmissions",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LinkId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    State = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DecisionReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ResultId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierPortalSubmissions", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_SupplierPortalSubmission_Values", "\"Revision\">0 AND \"Kind\" IN ('QUOTE','INVOICE') AND \"State\" IN ('RECEIVED','ACCEPTED','DECLINED') AND (\"Kind\"='QUOTE' AND \"RfqId\" IS NOT NULL AND \"OrderId\" IS NULL OR \"Kind\"='INVOICE' AND \"OrderId\" IS NOT NULL AND \"RfqId\" IS NULL) AND (\"State\"='RECEIVED')=(\"DecidedBy\" IS NULL) AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"State\"='ACCEPTED')=(\"ResultId\" IS NOT NULL) AND (\"State\"<>'DECLINED' OR length(\"DecisionReason\")>=10)");
                    table.ForeignKey(
                        name: "FK_SupplierPortalSubmission_Link",
                        columns: x => new { x.TenantId, x.LinkId },
                        principalSchema: "finance",
                        principalTable: "SupplierPortalLinks",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPortalSubmission_Order",
                        columns: x => new { x.TenantId, x.VesselId, x.OrderId },
                        principalSchema: "supply",
                        principalTable: "PurchaseOrders",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPortalSubmission_Rfq",
                        columns: x => new { x.TenantId, x.VesselId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierPortalSubmission_Supplier",
                        columns: x => new { x.TenantId, x.SupplierId },
                        principalSchema: "supply",
                        principalTable: "Suppliers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Invoices",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Counterparty = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ExternalNumber = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    IssuedOn = table.Column<DateOnly>(type: "date", nullable: true),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    TaxTotal = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    CostCentre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Category = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Origin = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SubmissionId = table.Column<Guid>(type: "uuid", nullable: true),
                    BaseCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    BaseRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    BaseTotal = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: true),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ApprovedMatch = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    OverrideReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invoices", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Invoice_Approval", "(\"State\"<>'APPROVED' OR \"ApprovedBy\" IS NOT NULL AND \"ApprovedMatch\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedMatch\" IS NULL OR \"ApprovedMatch\" IN ('NOT_APPLICABLE','MATCHED','WITHIN_TOLERANCE','MISMATCH','UNKNOWN')) AND (\"ApprovedMatch\"<>'MISMATCH' OR length(\"OverrideReason\")>=10) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.CheckConstraint("CK_Invoice_Base", "(\"BaseRateId\" IS NULL OR \"BaseCurrency\" IS NOT NULL AND \"BaseTotal\" IS NOT NULL) AND (\"BaseCurrency\" IS NULL OR \"BaseCurrency\" ~ '^[A-Z]{3}$')");
                    table.CheckConstraint("CK_Invoice_Party", "(\"Kind\"='PURCHASE' AND \"Counterparty\" IS NULL OR \"Kind\"='SALES' AND \"SupplierId\" IS NULL AND \"OrderId\" IS NULL) AND (\"OrderId\" IS NULL OR \"SupplierId\" IS NOT NULL AND \"VesselId\" IS NOT NULL) AND (\"Origin\"='PORTAL')=(\"SubmissionId\" IS NOT NULL)");
                    table.CheckConstraint("CK_Invoice_State", "\"Revision\">0 AND \"Number\">0 AND \"Kind\" IN ('PURCHASE','SALES') AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELLED') AND \"Origin\" IN ('INTERNAL','PORTAL') AND \"Currency\" ~ '^[A-Z]{3}$' AND \"Total\">=0 AND \"TaxTotal\">=0 AND (\"DueOn\" IS NULL OR \"IssuedOn\" IS NULL OR \"DueOn\">=\"IssuedOn\")");
                    table.ForeignKey(
                        name: "FK_Invoice_Order",
                        columns: x => new { x.TenantId, x.VesselId, x.OrderId },
                        principalSchema: "supply",
                        principalTable: "PurchaseOrders",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoice_Rate",
                        columns: x => new { x.TenantId, x.BaseRateId },
                        principalSchema: "supply",
                        principalTable: "ExchangeRates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoice_Submission",
                        columns: x => new { x.TenantId, x.SubmissionId },
                        principalSchema: "finance",
                        principalTable: "SupplierPortalSubmissions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoice_Supplier",
                        columns: x => new { x.TenantId, x.SupplierId },
                        principalSchema: "supply",
                        principalTable: "Suppliers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invoice_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FinanceEvents",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    BudgetId = table.Column<Guid>(type: "uuid", nullable: true),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_FinanceEvents", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_FinanceEvent_Subject", "\"Revision\">0 AND num_nonnulls(\"BudgetId\",\"InvoiceId\")=1 AND \"Action\" IN ('CREATE','EDIT','PAYMENT','SUBMIT','RETURN','APPROVE','REJECT','WITHDRAW','CANCEL')");
                    table.ForeignKey(
                        name: "FK_FinanceEvent_Budget",
                        columns: x => new { x.TenantId, x.BudgetId },
                        principalSchema: "finance",
                        principalTable: "Budgets",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinanceEvent_Invoice",
                        columns: x => new { x.TenantId, x.InvoiceId },
                        principalSchema: "finance",
                        principalTable: "Invoices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "InvoiceLines",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    TaxAmount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    OrderLineNo = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvoiceLines", x => new { x.TenantId, x.InvoiceId, x.LineNo });
                    table.CheckConstraint("CK_InvoiceLine_Values", "\"LineNo\">0 AND \"Quantity\">0 AND \"UnitPrice\">=0 AND \"TaxAmount\">=0 AND \"Amount\">=0 AND (\"OrderLineNo\" IS NULL OR \"OrderLineNo\">0)");
                    table.ForeignKey(
                        name: "FK_InvoiceLine_Head",
                        columns: x => new { x.TenantId, x.InvoiceId },
                        principalSchema: "finance",
                        principalTable: "Invoices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Payments",
                schema: "finance",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(22,4)", precision: 22, scale: 4, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    PaidOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReversesId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payments", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Payment_Values", "\"Sequence\">0 AND \"Amount\"<>0 AND \"Currency\" ~ '^[A-Z]{3}$' AND \"Method\" IN ('BANK_TRANSFER','CASH','CARD','CHEQUE','OFFSET','OTHER') AND (\"ReversesId\" IS NULL)=(\"Amount\">0) AND (\"ReversesId\" IS NULL)=(\"Reason\" IS NULL) AND (\"Reason\" IS NULL OR length(\"Reason\")>=10)");
                    table.ForeignKey(
                        name: "FK_Payment_Invoice",
                        columns: x => new { x.TenantId, x.InvoiceId },
                        principalSchema: "finance",
                        principalTable: "Invoices",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Payment_Reverses",
                        columns: x => new { x.TenantId, x.ReversesId },
                        principalSchema: "finance",
                        principalTable: "Payments",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BudgetLines_TenantId_BudgetId_Period_Category",
                schema: "finance",
                table: "BudgetLines",
                columns: new[] { "TenantId", "BudgetId", "Period", "Category" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_TenantId_SeriesId_VersionNo",
                schema: "finance",
                table: "Budgets",
                columns: new[] { "TenantId", "SeriesId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Budgets_TenantId_VesselId",
                schema: "finance",
                table: "Budgets",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "UX_Budget_Approved",
                schema: "finance",
                table: "Budgets",
                columns: new[] { "TenantId", "Year", "CostCentre", "VesselId" },
                unique: true,
                filter: "\"State\" = 'APPROVED'")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "UX_Budget_Open",
                schema: "finance",
                table: "Budgets",
                columns: new[] { "TenantId", "CostCentre", "Year", "VesselId" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','SUBMITTED')")
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_TenantId_BudgetId_Revision",
                schema: "finance",
                table: "FinanceEvents",
                columns: new[] { "TenantId", "BudgetId", "Revision" },
                unique: true,
                filter: "\"BudgetId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceEvents_TenantId_InvoiceId_Revision",
                schema: "finance",
                table: "FinanceEvents",
                columns: new[] { "TenantId", "InvoiceId", "Revision" },
                unique: true,
                filter: "\"InvoiceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingSets_TenantId_Revision",
                schema: "finance",
                table: "FinanceSettingSets",
                columns: new[] { "TenantId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinanceSettingSets_TenantId_State",
                schema: "finance",
                table: "FinanceSettingSets",
                columns: new[] { "TenantId", "State" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_BaseRateId",
                schema: "finance",
                table: "Invoices",
                columns: new[] { "TenantId", "BaseRateId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Kind_Number",
                schema: "finance",
                table: "Invoices",
                columns: new[] { "TenantId", "Kind", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SubmissionId",
                schema: "finance",
                table: "Invoices",
                columns: new[] { "TenantId", "SubmissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_VesselId_OrderId",
                schema: "finance",
                table: "Invoices",
                columns: new[] { "TenantId", "VesselId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "UX_Invoice_SupplierNumber",
                schema: "finance",
                table: "Invoices",
                columns: new[] { "TenantId", "SupplierId", "ExternalNumber" },
                unique: true,
                filter: "\"Kind\"='PURCHASE' AND \"SupplierId\" IS NOT NULL AND \"ExternalNumber\" IS NOT NULL AND \"State\" NOT IN ('CANCELLED','REJECTED')");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_TenantId_InvoiceId_Sequence",
                schema: "finance",
                table: "Payments",
                columns: new[] { "TenantId", "InvoiceId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Payment_Reverses",
                schema: "finance",
                table: "Payments",
                columns: new[] { "TenantId", "ReversesId" },
                unique: true,
                filter: "\"ReversesId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalLinks_TenantId_SupplierId",
                schema: "finance",
                table: "SupplierPortalLinks",
                columns: new[] { "TenantId", "SupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalLinks_TokenHash",
                schema: "finance",
                table: "SupplierPortalLinks",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalSubmissions_TenantId_LinkId",
                schema: "finance",
                table: "SupplierPortalSubmissions",
                columns: new[] { "TenantId", "LinkId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalSubmissions_TenantId_State_SubmittedAt",
                schema: "finance",
                table: "SupplierPortalSubmissions",
                columns: new[] { "TenantId", "State", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalSubmissions_TenantId_SupplierId",
                schema: "finance",
                table: "SupplierPortalSubmissions",
                columns: new[] { "TenantId", "SupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalSubmissions_TenantId_VesselId_OrderId",
                schema: "finance",
                table: "SupplierPortalSubmissions",
                columns: new[] { "TenantId", "VesselId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierPortalSubmissions_TenantId_VesselId_RfqId",
                schema: "finance",
                table: "SupplierPortalSubmissions",
                columns: new[] { "TenantId", "VesselId", "RfqId" });

            // Payments and the finance history are append-only; heads are never deleted (the audited SaveChanges path refuses the same).
            migrationBuilder.Sql("""
                CREATE TRIGGER "Payments_Immutable" BEFORE UPDATE OR DELETE ON finance."Payments" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "Payments_NoTruncate" BEFORE TRUNCATE ON finance."Payments" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "FinanceEvents_Immutable" BEFORE UPDATE OR DELETE ON finance."FinanceEvents" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "FinanceEvents_NoTruncate" BEFORE TRUNCATE ON finance."FinanceEvents" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "Budgets_NoDelete" BEFORE DELETE OR TRUNCATE ON finance."Budgets" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "Invoices_NoDelete" BEFORE DELETE OR TRUNCATE ON finance."Invoices" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "FinanceSettingSets_NoDelete" BEFORE DELETE OR TRUNCATE ON finance."FinanceSettingSets" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "SupplierPortalLinks_NoDelete" BEFORE DELETE OR TRUNCATE ON finance."SupplierPortalLinks" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "SupplierPortalSubmissions_NoDelete" BEFORE DELETE OR TRUNCATE ON finance."SupplierPortalSubmissions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
            // NP-13 QA: nobody approves a budget, an invoice for payment or finance settings that the same PERSON wrote. Persons are compared through
            // approved account-person links (ended links count for writers); the approver needs an active approved link. Same order as FinanceSecondPerson.
            migrationBuilder.Sql("""
                CREATE FUNCTION finance.finance_authority() RETURNS trigger LANGUAGE plpgsql AS $$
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
                    RETURN NEW;
                END $$;
                CREATE TRIGGER "Budgets_Authority" BEFORE UPDATE ON finance."Budgets" FOR EACH ROW EXECUTE FUNCTION finance.finance_authority();
                CREATE TRIGGER "Invoices_Authority" BEFORE UPDATE ON finance."Invoices" FOR EACH ROW EXECUTE FUNCTION finance.finance_authority();
                CREATE TRIGGER "FinanceSettingSets_Authority" BEFORE UPDATE ON finance."FinanceSettingSets" FOR EACH ROW EXECUTE FUNCTION finance.finance_authority();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Invoices, payments and portal submissions are attributed business records; going back would drop them. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM finance."Budgets") OR EXISTS (SELECT 1 FROM finance."Invoices") OR EXISTS (SELECT 1 FROM finance."Payments") OR EXISTS (SELECT 1 FROM finance."FinanceSettingSets") OR EXISTS (SELECT 1 FROM finance."SupplierPortalLinks") OR EXISTS (SELECT 1 FROM finance."SupplierPortalSubmissions")
                THEN RAISE EXCEPTION 'finance_rollback_refused: finance or supplier portal records exist; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                DROP FUNCTION IF EXISTS finance.finance_authority() CASCADE;
                """);

            migrationBuilder.DropTable(
                name: "BudgetLines",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "FinanceEvents",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "FinanceSettingSets",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "InvoiceLines",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "Payments",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "Budgets",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "Invoices",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "SupplierPortalSubmissions",
                schema: "finance");

            migrationBuilder.DropTable(
                name: "SupplierPortalLinks",
                schema: "finance");
        }
    }
}
