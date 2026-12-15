using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Poseidon.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchasingAndStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "supply");

            migrationBuilder.CreateTable(
                name: "CriticalSpareStockLinks",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SpareId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    LinkedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CriticalSpareStockLinks", x => new { x.TenantId, x.SpareId });
                    table.ForeignKey(
                        name: "FK_CriticalSpareStockLink_Item",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "core",
                        principalTable: "PartCatalogItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CriticalSpareStockLink_Spare",
                        columns: x => new { x.TenantId, x.VesselId, x.SpareId },
                        principalSchema: "technical",
                        principalTable: "CriticalSpares",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ExchangeRates",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FromCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ToCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Rate = table.Column<decimal>(type: "numeric(18,8)", precision: 18, scale: 8, nullable: false),
                    RateOn = table.Column<DateOnly>(type: "date", nullable: false),
                    Source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReplacesId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRates", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_ExchangeRate_Values", "\"Rate\">0 AND \"FromCurrency\"<>\"ToCurrency\" AND \"FromCurrency\" ~ '^[A-Z]{3}$' AND \"ToCurrency\" ~ '^[A-Z]{3}$' AND length(btrim(\"Source\"))>0 AND (\"ReplacesId\" IS NULL)=(\"Reason\" IS NULL) AND (\"ReplacesId\" IS NULL OR \"ReplacesId\"<>\"Id\" AND length(\"Reason\")>=10)");
                    table.ForeignKey(
                        name: "FK_ExchangeRate_Replaces",
                        columns: x => new { x.TenantId, x.ReplacesId },
                        principalSchema: "supply",
                        principalTable: "ExchangeRates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ExchangeRates_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseLimitSets",
                schema: "supply",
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
                    table.PrimaryKey("PK_PurchaseLimitSets", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PurchaseLimitSet_State", "\"Revision\">0 AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PurchaseLimitSets_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseRequisitions",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Origin = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    TechnicalRequisitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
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
                    table.PrimaryKey("PK_PurchaseRequisitions", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PurchaseRequisitions_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_PurchaseRequisition_State", "\"Revision\">0 AND \"Number\">0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELLED') AND (\"State\"<>'APPROVED' OR \"ApprovedBy\" IS NOT NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND (\"Origin\"='MANUAL' AND \"TechnicalRequisitionId\" IS NULL AND \"WorkOrderId\" IS NULL OR \"Origin\"='CRITICAL_SPARE' AND \"TechnicalRequisitionId\" IS NOT NULL AND \"WorkOrderId\" IS NULL OR \"Origin\"='WORK_ORDER' AND \"TechnicalRequisitionId\" IS NULL AND \"WorkOrderId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PurchaseRequisition_Spare",
                        columns: x => new { x.TenantId, x.VesselId, x.TechnicalRequisitionId },
                        principalSchema: "technical",
                        principalTable: "TechnicalRequisitions",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseRequisition_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseRequisition_WorkOrder",
                        columns: x => new { x.TenantId, x.VesselId, x.WorkOrderId },
                        principalSchema: "technical",
                        principalTable: "WorkOrders",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockLocations",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLocations", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_StockLocation_Scope", x => new { x.TenantId, x.ScopeId, x.Id });
                    table.CheckConstraint("CK_StockLocation_State", "\"Revision\">0 AND \"Status\" IN ('Active','Inactive') AND \"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\"))>0 AND (\"ParentId\" IS NULL OR \"ParentId\"<>\"Id\") AND \"ScopeId\"=COALESCE(\"VesselId\",'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.ForeignKey(
                        name: "FK_StockLocation_Parent",
                        columns: x => new { x.TenantId, x.ScopeId, x.ParentId },
                        principalSchema: "supply",
                        principalTable: "StockLocations",
                        principalColumns: new[] { "TenantId", "ScopeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockLocation_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockLocations_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Suppliers",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    CategoriesJson = table.Column<string>(type: "text", nullable: false),
                    ContactsJson = table.Column<string>(type: "text", nullable: false),
                    Notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StatusChangedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StatusReason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ListId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Suppliers", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_Supplier_State", "\"Revision\">0 AND \"Status\" IN ('Active','Inactive') AND (\"Status\"='Active' OR length(\"StatusReason\")>=10) AND \"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\"))>0 AND (\"Currency\" IS NULL OR \"Currency\" ~ '^[A-Z]{3}$')");
                    table.ForeignKey(
                        name: "FK_Supplier_List",
                        columns: x => new { x.TenantId, x.ListId },
                        principalSchema: "config",
                        principalTable: "CompanyRules",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Suppliers_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "core",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseRequisitionLines",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    NeededBy = table.Column<DateOnly>(type: "date", nullable: true),
                    Urgency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    CostCentre = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    Notes = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseRequisitionLines", x => new { x.TenantId, x.RequisitionId, x.LineNo });
                    table.CheckConstraint("CK_PurchaseRequisitionLine_Values", "\"LineNo\">0 AND (\"Quantity\" IS NULL OR \"Quantity\">0) AND (\"Urgency\" IS NULL OR \"Urgency\" IN ('ROUTINE','URGENT','CRITICAL'))");
                    table.ForeignKey(
                        name: "FK_PurchaseRequisitionLine_Head",
                        columns: x => new { x.TenantId, x.RequisitionId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRequisitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseRequisitionLine_Item",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "core",
                        principalTable: "PartCatalogItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseRfqs",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    State = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    DueOn = table.Column<DateOnly>(type: "date", nullable: true),
                    ComparisonCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseRfqs", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PurchaseRfq_Requisition", x => new { x.TenantId, x.RequisitionId, x.Id });
                    table.UniqueConstraint("AK_PurchaseRfqs_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_PurchaseRfq_State", "\"Revision\">0 AND \"Number\">0 AND \"State\" IN ('DRAFT','SENT','AWARDED','CANCELLED') AND (\"ComparisonCurrency\" IS NULL OR \"ComparisonCurrency\" ~ '^[A-Z]{3}$')");
                    table.ForeignKey(
                        name: "FK_PurchaseRfq_Requisition",
                        columns: x => new { x.TenantId, x.VesselId, x.RequisitionId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRequisitions",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockLevels",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    LocationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    Minimum = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    Maximum = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockLevels", x => new { x.TenantId, x.LocationId, x.ItemId });
                    table.CheckConstraint("CK_StockLevel_Values", "\"Revision\">0 AND (\"Minimum\" IS NULL OR \"Minimum\">=0) AND (\"Maximum\" IS NULL OR \"Maximum\">=0) AND (\"Minimum\" IS NULL OR \"Maximum\" IS NULL OR \"Maximum\">=\"Minimum\")");
                    table.ForeignKey(
                        name: "FK_StockLevel_Item",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "core",
                        principalTable: "PartCatalogItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockLevel_Location",
                        columns: x => new { x.TenantId, x.LocationId },
                        principalSchema: "supply",
                        principalTable: "StockLocations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockLevel_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrders",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false),
                    OrderRevision = table.Column<int>(type: "integer", nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Total = table.Column<decimal>(type: "numeric(28,7)", precision: 28, scale: 7, nullable: false),
                    DeliveryPlace = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    DeliveryOn = table.Column<DateOnly>(type: "date", nullable: true),
                    Terms = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AuthorsJson = table.Column<string>(type: "text", nullable: false),
                    WritersJson = table.Column<string>(type: "text", nullable: false),
                    IssuedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IssuedRevision = table.Column<int>(type: "integer", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LimitSetId = table.Column<Guid>(type: "uuid", nullable: true),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrders", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_PurchaseOrder_Requisition", x => new { x.TenantId, x.RequisitionId, x.Id });
                    table.UniqueConstraint("AK_PurchaseOrders_TenantId_VesselId_Id", x => new { x.TenantId, x.VesselId, x.Id });
                    table.CheckConstraint("CK_PurchaseOrder_Approval", "(\"State\" NOT IN ('APPROVED','ISSUED','PARTIALLY_RECEIVED','RECEIVED','CLOSED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"LimitSetId\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)");
                    table.CheckConstraint("CK_PurchaseOrder_Issue", "(\"IssuedAt\" IS NULL)=(\"IssuedRevision\" IS NULL) AND (\"State\" NOT IN ('ISSUED','PARTIALLY_RECEIVED','RECEIVED','CLOSED') OR \"IssuedRevision\"=\"OrderRevision\")");
                    table.CheckConstraint("CK_PurchaseOrder_State", "\"Revision\">0 AND \"Number\">0 AND \"OrderRevision\">=0 AND \"State\" IN ('DRAFT','SUBMITTED','APPROVED','ISSUED','PARTIALLY_RECEIVED','RECEIVED','CLOSED','CANCELLED') AND \"Total\">=0 AND \"Currency\" ~ '^[A-Z]{3}$'");
                    table.ForeignKey(
                        name: "FK_PurchaseOrder_Limits",
                        columns: x => new { x.TenantId, x.LimitSetId },
                        principalSchema: "supply",
                        principalTable: "PurchaseLimitSets",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrder_Requisition",
                        columns: x => new { x.TenantId, x.VesselId, x.RequisitionId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRequisitions",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrder_Rfq",
                        columns: x => new { x.TenantId, x.VesselId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrder_Supplier",
                        columns: x => new { x.TenantId, x.SupplierId },
                        principalSchema: "supply",
                        principalTable: "Suppliers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseRfqLines",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseRfqLines", x => new { x.TenantId, x.RfqId, x.LineNo });
                    table.ForeignKey(
                        name: "FK_PurchaseRfqLine_Head",
                        columns: x => new { x.TenantId, x.RequisitionId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "RequisitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseRfqLine_Line",
                        columns: x => new { x.TenantId, x.RequisitionId, x.LineNo },
                        principalSchema: "supply",
                        principalTable: "PurchaseRequisitionLines",
                        principalColumns: new[] { "TenantId", "RequisitionId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseRfqSuppliers",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseRfqSuppliers", x => new { x.TenantId, x.RfqId, x.SupplierId });
                    table.ForeignKey(
                        name: "FK_PurchaseRfqSupplier_Head",
                        columns: x => new { x.TenantId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseRfqSupplier_Supplier",
                        columns: x => new { x.TenantId, x.SupplierId },
                        principalSchema: "supply",
                        principalTable: "Suppliers",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GoodsReceipts",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderRevision = table.Column<int>(type: "integer", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    LocationId = table.Column<Guid>(type: "uuid", nullable: true),
                    DeliveryNote = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsReceipts", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_GoodsReceipt_Order", x => new { x.TenantId, x.OrderId, x.Id });
                    table.CheckConstraint("CK_GoodsReceipt_Sequence", "\"Sequence\">0 AND \"OrderRevision\">=0");
                    table.ForeignKey(
                        name: "FK_GoodsReceipt_Location",
                        columns: x => new { x.TenantId, x.LocationId },
                        principalSchema: "supply",
                        principalTable: "StockLocations",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsReceipt_Order",
                        columns: x => new { x.TenantId, x.VesselId, x.OrderId },
                        principalSchema: "supply",
                        principalTable: "PurchaseOrders",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseEvents",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ContentJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseEvents", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_PurchaseEvent_Subject", "\"Revision\">0 AND num_nonnulls(\"RequisitionId\",\"RfqId\",\"OrderId\")=1 AND \"Action\" IN ('CREATE','EDIT','QUOTE','AWARD','RECEIVE','SEND','SUBMIT','RETURN','APPROVE','REJECT','CANCEL','ISSUE','REVISE','CLOSE')");
                    table.ForeignKey(
                        name: "FK_PurchaseEvent_Order",
                        columns: x => new { x.TenantId, x.VesselId, x.OrderId },
                        principalSchema: "supply",
                        principalTable: "PurchaseOrders",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseEvent_Requisition",
                        columns: x => new { x.TenantId, x.VesselId, x.RequisitionId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRequisitions",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseEvent_Rfq",
                        columns: x => new { x.TenantId, x.VesselId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierQuotations",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ValidUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierQuotations", x => new { x.TenantId, x.Id });
                    table.UniqueConstraint("AK_SupplierQuotation_Rfq", x => new { x.TenantId, x.RfqId, x.Id });
                    table.CheckConstraint("CK_SupplierQuotation_Values", "\"Sequence\">0 AND \"Currency\" ~ '^[A-Z]{3}$' AND length(btrim(\"Reference\"))>0");
                    table.ForeignKey(
                        name: "FK_SupplierQuotation_Rfq",
                        columns: x => new { x.TenantId, x.VesselId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierQuotation_Supplier",
                        columns: x => new { x.TenantId, x.RfqId, x.SupplierId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqSuppliers",
                        principalColumns: new[] { "TenantId", "RfqId", "SupplierId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SupplierQuotationLines",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuotationId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    LeadTimeDays = table.Column<int>(type: "integer", nullable: true),
                    Remarks = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupplierQuotationLines", x => new { x.TenantId, x.QuotationId, x.LineNo });
                    table.CheckConstraint("CK_SupplierQuotationLine_Values", "\"UnitPrice\">=0 AND (\"LeadTimeDays\" IS NULL OR \"LeadTimeDays\" BETWEEN 0 AND 3650)");
                    table.ForeignKey(
                        name: "FK_SupplierQuotationLine_Head",
                        columns: x => new { x.TenantId, x.RfqId, x.QuotationId },
                        principalSchema: "supply",
                        principalTable: "SupplierQuotations",
                        principalColumns: new[] { "TenantId", "RfqId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupplierQuotationLine_Line",
                        columns: x => new { x.TenantId, x.RfqId, x.LineNo },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqLines",
                        principalColumns: new[] { "TenantId", "RfqId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseAwards",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RfqId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuotationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Basis = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ComparisonCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    ComparedPrice = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    RateId = table.Column<Guid>(type: "uuid", nullable: true),
                    RecordersJson = table.Column<string>(type: "text", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    AwardedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseAwards", x => new { x.TenantId, x.RfqId, x.LineNo });
                    table.CheckConstraint("CK_PurchaseAward_Reason", "\"Basis\" IN ('LOWEST_COMPARABLE','NOT_LOWEST','NOT_COMPARABLE') AND (\"Basis\"='LOWEST_COMPARABLE' OR length(\"Reason\")>=10) AND (\"ComparedPrice\" IS NULL OR \"ComparisonCurrency\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PurchaseAward_OwnQuotation",
                        columns: x => new { x.TenantId, x.RfqId, x.QuotationId },
                        principalSchema: "supply",
                        principalTable: "SupplierQuotations",
                        principalColumns: new[] { "TenantId", "RfqId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseAward_Quotation",
                        columns: x => new { x.TenantId, x.QuotationId, x.LineNo },
                        principalSchema: "supply",
                        principalTable: "SupplierQuotationLines",
                        principalColumns: new[] { "TenantId", "QuotationId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseAward_Rate",
                        columns: x => new { x.TenantId, x.RateId },
                        principalSchema: "supply",
                        principalTable: "ExchangeRates",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseAward_Rfq",
                        columns: x => new { x.TenantId, x.VesselId, x.RfqId },
                        principalSchema: "supply",
                        principalTable: "PurchaseRfqs",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PurchaseOrderLines",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    RequisitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuotationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: true),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    UnitPrice = table.Column<decimal>(type: "numeric(14,4)", precision: 14, scale: 4, nullable: false),
                    RequiresMaterialDeclaration = table.Column<bool>(type: "boolean", nullable: false),
                    RequiresConformityDeclaration = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PurchaseOrderLines", x => new { x.TenantId, x.OrderId, x.LineNo });
                    table.CheckConstraint("CK_PurchaseOrderLine_Values", "\"Quantity\">0 AND \"UnitPrice\">=0");
                    table.ForeignKey(
                        name: "FK_PurchaseOrderLine_Head",
                        columns: x => new { x.TenantId, x.RequisitionId, x.OrderId },
                        principalSchema: "supply",
                        principalTable: "PurchaseOrders",
                        principalColumns: new[] { "TenantId", "RequisitionId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderLine_Item",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "core",
                        principalTable: "PartCatalogItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderLine_Line",
                        columns: x => new { x.TenantId, x.RequisitionId, x.LineNo },
                        principalSchema: "supply",
                        principalTable: "PurchaseRequisitionLines",
                        principalColumns: new[] { "TenantId", "RequisitionId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PurchaseOrderLine_Quotation",
                        columns: x => new { x.TenantId, x.QuotationId, x.LineNo },
                        principalSchema: "supply",
                        principalTable: "SupplierQuotationLines",
                        principalColumns: new[] { "TenantId", "QuotationId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GoodsReceiptLines",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: false),
                    LineNo = table.Column<int>(type: "integer", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Received = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    Damaged = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    Accepted = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    Excess = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    ReasonCode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoodsReceiptLines", x => new { x.TenantId, x.ReceiptId, x.LineNo });
                    table.CheckConstraint("CK_GoodsReceiptLine_Values", "\"Received\">0 AND \"Damaged\">=0 AND \"Damaged\"<=\"Received\" AND \"Accepted\">=0 AND \"Excess\">=0 AND \"Accepted\"=\"Received\"-\"Damaged\"-\"Excess\" AND (\"Damaged\"=0 AND \"Excess\"=0 OR \"ReasonCode\" IS NOT NULL) AND (\"ReasonCode\" IS NULL OR \"ReasonCode\" IN ('PARTIAL_DELIVERY','SHORT_DELIVERY','OVER_DELIVERY','DAMAGED_IN_TRANSIT','WRONG_ITEM','OTHER'))");
                    table.ForeignKey(
                        name: "FK_GoodsReceiptLine_Head",
                        columns: x => new { x.TenantId, x.OrderId, x.ReceiptId },
                        principalSchema: "supply",
                        principalTable: "GoodsReceipts",
                        principalColumns: new[] { "TenantId", "OrderId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GoodsReceiptLine_Line",
                        columns: x => new { x.TenantId, x.OrderId, x.LineNo },
                        principalSchema: "supply",
                        principalTable: "PurchaseOrderLines",
                        principalColumns: new[] { "TenantId", "OrderId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StockMovements",
                schema: "supply",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VesselId = table.Column<Guid>(type: "uuid", nullable: true),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    LocationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(14,3)", precision: 14, scale: 3, nullable: false),
                    Unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceiptId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReceiptLineNo = table.Column<int>(type: "integer", nullable: true),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockMovements", x => new { x.TenantId, x.Id });
                    table.CheckConstraint("CK_StockMovement_Kind", "\"Sequence\">0 AND \"BalanceAfter\">=0 AND \"ScopeId\"=COALESCE(\"VesselId\",'00000000-0000-0000-0000-000000000000'::uuid) AND (\"Kind\" IN ('RECEIPT','TRANSFER_IN') AND \"Quantity\">0 OR \"Kind\" IN ('ISSUE','TRANSFER_OUT') AND \"Quantity\"<0 OR \"Kind\"='ADJUSTMENT' AND \"Quantity\"<>0 OR \"Kind\"='STOCKTAKE')");
                    table.CheckConstraint("CK_StockMovement_Reason", "(\"Kind\"<>'ADJUSTMENT' OR length(\"Reason\")>=10) AND (\"Kind\"='RECEIPT')=(\"ReceiptId\" IS NOT NULL) AND (\"ReceiptId\" IS NULL)=(\"ReceiptLineNo\" IS NULL) AND (\"WorkOrderId\" IS NULL OR \"Kind\"='ISSUE' AND \"VesselId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_StockMovement_Item",
                        columns: x => new { x.TenantId, x.ItemId },
                        principalSchema: "core",
                        principalTable: "PartCatalogItems",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_Location",
                        columns: x => new { x.TenantId, x.ScopeId, x.LocationId },
                        principalSchema: "supply",
                        principalTable: "StockLocations",
                        principalColumns: new[] { "TenantId", "ScopeId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_Receipt",
                        columns: x => new { x.TenantId, x.ReceiptId, x.ReceiptLineNo },
                        principalSchema: "supply",
                        principalTable: "GoodsReceiptLines",
                        principalColumns: new[] { "TenantId", "ReceiptId", "LineNo" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_Vessel",
                        columns: x => new { x.TenantId, x.VesselId },
                        principalSchema: "core",
                        principalTable: "Vessels",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovement_WorkOrder",
                        columns: x => new { x.TenantId, x.VesselId, x.WorkOrderId },
                        principalSchema: "technical",
                        principalTable: "WorkOrders",
                        principalColumns: new[] { "TenantId", "VesselId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CriticalSpareStockLinks_TenantId_ItemId",
                schema: "supply",
                table: "CriticalSpareStockLinks",
                columns: new[] { "TenantId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_CriticalSpareStockLinks_TenantId_VesselId_ItemId",
                schema: "supply",
                table: "CriticalSpareStockLinks",
                columns: new[] { "TenantId", "VesselId", "ItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CriticalSpareStockLinks_TenantId_VesselId_SpareId",
                schema: "supply",
                table: "CriticalSpareStockLinks",
                columns: new[] { "TenantId", "VesselId", "SpareId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_TenantId_FromCurrency_ToCurrency_RateOn",
                schema: "supply",
                table: "ExchangeRates",
                columns: new[] { "TenantId", "FromCurrency", "ToCurrency", "RateOn" });

            migrationBuilder.CreateIndex(
                name: "UX_ExchangeRate_Replaces",
                schema: "supply",
                table: "ExchangeRates",
                columns: new[] { "TenantId", "ReplacesId" },
                unique: true,
                filter: "\"ReplacesId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptLines_TenantId_OrderId_LineNo",
                schema: "supply",
                table: "GoodsReceiptLines",
                columns: new[] { "TenantId", "OrderId", "LineNo" });

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceiptLines_TenantId_OrderId_ReceiptId",
                schema: "supply",
                table: "GoodsReceiptLines",
                columns: new[] { "TenantId", "OrderId", "ReceiptId" });

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_TenantId_LocationId",
                schema: "supply",
                table: "GoodsReceipts",
                columns: new[] { "TenantId", "LocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_TenantId_OrderId_Sequence",
                schema: "supply",
                table: "GoodsReceipts",
                columns: new[] { "TenantId", "OrderId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GoodsReceipts_TenantId_VesselId_OrderId",
                schema: "supply",
                table: "GoodsReceipts",
                columns: new[] { "TenantId", "VesselId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseAwards_TenantId_QuotationId_LineNo",
                schema: "supply",
                table: "PurchaseAwards",
                columns: new[] { "TenantId", "QuotationId", "LineNo" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseAwards_TenantId_RateId",
                schema: "supply",
                table: "PurchaseAwards",
                columns: new[] { "TenantId", "RateId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseAwards_TenantId_RfqId_QuotationId",
                schema: "supply",
                table: "PurchaseAwards",
                columns: new[] { "TenantId", "RfqId", "QuotationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseAwards_TenantId_VesselId_RfqId",
                schema: "supply",
                table: "PurchaseAwards",
                columns: new[] { "TenantId", "VesselId", "RfqId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseEvents_TenantId_OrderId_Revision",
                schema: "supply",
                table: "PurchaseEvents",
                columns: new[] { "TenantId", "OrderId", "Revision" },
                unique: true,
                filter: "\"OrderId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseEvents_TenantId_RequisitionId_Revision",
                schema: "supply",
                table: "PurchaseEvents",
                columns: new[] { "TenantId", "RequisitionId", "Revision" },
                unique: true,
                filter: "\"RequisitionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseEvents_TenantId_RfqId_Revision",
                schema: "supply",
                table: "PurchaseEvents",
                columns: new[] { "TenantId", "RfqId", "Revision" },
                unique: true,
                filter: "\"RfqId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseEvents_TenantId_VesselId_OrderId",
                schema: "supply",
                table: "PurchaseEvents",
                columns: new[] { "TenantId", "VesselId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseEvents_TenantId_VesselId_RequisitionId",
                schema: "supply",
                table: "PurchaseEvents",
                columns: new[] { "TenantId", "VesselId", "RequisitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseEvents_TenantId_VesselId_RfqId",
                schema: "supply",
                table: "PurchaseEvents",
                columns: new[] { "TenantId", "VesselId", "RfqId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseLimitSets_TenantId_Revision",
                schema: "supply",
                table: "PurchaseLimitSets",
                columns: new[] { "TenantId", "Revision" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseLimitSets_TenantId_State",
                schema: "supply",
                table: "PurchaseLimitSets",
                columns: new[] { "TenantId", "State" },
                unique: true,
                filter: "\"State\" IN ('DRAFT','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLines_TenantId_ItemId",
                schema: "supply",
                table: "PurchaseOrderLines",
                columns: new[] { "TenantId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLines_TenantId_QuotationId_LineNo",
                schema: "supply",
                table: "PurchaseOrderLines",
                columns: new[] { "TenantId", "QuotationId", "LineNo" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLines_TenantId_RequisitionId_LineNo",
                schema: "supply",
                table: "PurchaseOrderLines",
                columns: new[] { "TenantId", "RequisitionId", "LineNo" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrderLines_TenantId_RequisitionId_OrderId",
                schema: "supply",
                table: "PurchaseOrderLines",
                columns: new[] { "TenantId", "RequisitionId", "OrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_LimitSetId",
                schema: "supply",
                table: "PurchaseOrders",
                columns: new[] { "TenantId", "LimitSetId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_Number",
                schema: "supply",
                table: "PurchaseOrders",
                columns: new[] { "TenantId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_SupplierId",
                schema: "supply",
                table: "PurchaseOrders",
                columns: new[] { "TenantId", "SupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_VesselId_RequisitionId",
                schema: "supply",
                table: "PurchaseOrders",
                columns: new[] { "TenantId", "VesselId", "RequisitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrders_TenantId_VesselId_RfqId",
                schema: "supply",
                table: "PurchaseOrders",
                columns: new[] { "TenantId", "VesselId", "RfqId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequisitionLines_TenantId_ItemId",
                schema: "supply",
                table: "PurchaseRequisitionLines",
                columns: new[] { "TenantId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequisitions_TenantId_Number",
                schema: "supply",
                table: "PurchaseRequisitions",
                columns: new[] { "TenantId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequisitions_TenantId_VesselId_TechnicalRequisition~",
                schema: "supply",
                table: "PurchaseRequisitions",
                columns: new[] { "TenantId", "VesselId", "TechnicalRequisitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRequisitions_TenantId_VesselId_WorkOrderId",
                schema: "supply",
                table: "PurchaseRequisitions",
                columns: new[] { "TenantId", "VesselId", "WorkOrderId" });

            migrationBuilder.CreateIndex(
                name: "UX_PurchaseRequisition_Proposal",
                schema: "supply",
                table: "PurchaseRequisitions",
                columns: new[] { "TenantId", "TechnicalRequisitionId" },
                unique: true,
                filter: "\"TechnicalRequisitionId\" IS NOT NULL AND \"State\" <> 'REJECTED' AND \"State\" <> 'CANCELLED'");

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRfqLines_TenantId_RequisitionId_LineNo",
                schema: "supply",
                table: "PurchaseRfqLines",
                columns: new[] { "TenantId", "RequisitionId", "LineNo" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRfqLines_TenantId_RequisitionId_RfqId",
                schema: "supply",
                table: "PurchaseRfqLines",
                columns: new[] { "TenantId", "RequisitionId", "RfqId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRfqs_TenantId_Number",
                schema: "supply",
                table: "PurchaseRfqs",
                columns: new[] { "TenantId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRfqs_TenantId_VesselId_RequisitionId",
                schema: "supply",
                table: "PurchaseRfqs",
                columns: new[] { "TenantId", "VesselId", "RequisitionId" });

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseRfqSuppliers_TenantId_SupplierId",
                schema: "supply",
                table: "PurchaseRfqSuppliers",
                columns: new[] { "TenantId", "SupplierId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLevels_TenantId_ItemId",
                schema: "supply",
                table: "StockLevels",
                columns: new[] { "TenantId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLevels_TenantId_VesselId",
                schema: "supply",
                table: "StockLevels",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLocations_TenantId_ScopeId_Code",
                schema: "supply",
                table: "StockLocations",
                columns: new[] { "TenantId", "ScopeId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockLocations_TenantId_ScopeId_ParentId",
                schema: "supply",
                table: "StockLocations",
                columns: new[] { "TenantId", "ScopeId", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockLocations_TenantId_VesselId",
                schema: "supply",
                table: "StockLocations",
                columns: new[] { "TenantId", "VesselId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_TenantId_GroupId",
                schema: "supply",
                table: "StockMovements",
                columns: new[] { "TenantId", "GroupId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_TenantId_ItemId",
                schema: "supply",
                table: "StockMovements",
                columns: new[] { "TenantId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_TenantId_LocationId_ItemId_Sequence",
                schema: "supply",
                table: "StockMovements",
                columns: new[] { "TenantId", "LocationId", "ItemId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_TenantId_ReceiptId_ReceiptLineNo",
                schema: "supply",
                table: "StockMovements",
                columns: new[] { "TenantId", "ReceiptId", "ReceiptLineNo" },
                unique: true,
                filter: "\"ReceiptId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_TenantId_ScopeId_LocationId",
                schema: "supply",
                table: "StockMovements",
                columns: new[] { "TenantId", "ScopeId", "LocationId" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_TenantId_VesselId_WorkOrderId",
                schema: "supply",
                table: "StockMovements",
                columns: new[] { "TenantId", "VesselId", "WorkOrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierQuotationLines_TenantId_RfqId_LineNo",
                schema: "supply",
                table: "SupplierQuotationLines",
                columns: new[] { "TenantId", "RfqId", "LineNo" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierQuotationLines_TenantId_RfqId_QuotationId",
                schema: "supply",
                table: "SupplierQuotationLines",
                columns: new[] { "TenantId", "RfqId", "QuotationId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupplierQuotations_TenantId_RfqId_SupplierId_Sequence",
                schema: "supply",
                table: "SupplierQuotations",
                columns: new[] { "TenantId", "RfqId", "SupplierId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupplierQuotations_TenantId_VesselId_RfqId",
                schema: "supply",
                table: "SupplierQuotations",
                columns: new[] { "TenantId", "VesselId", "RfqId" });

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_TenantId_Code",
                schema: "supply",
                table: "Suppliers",
                columns: new[] { "TenantId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Suppliers_TenantId_ListId",
                schema: "supply",
                table: "Suppliers",
                columns: new[] { "TenantId", "ListId" });

            // NP-12: the ledger, quotations, awards, receipts and history are append-only; heads are never deleted.
            migrationBuilder.Sql("""
                CREATE TRIGGER "StockMovements_Immutable" BEFORE UPDATE OR DELETE ON supply."StockMovements" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "StockMovements_NoTruncate" BEFORE TRUNCATE ON supply."StockMovements" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "CriticalSpareStockLinks_Immutable" BEFORE UPDATE OR DELETE ON supply."CriticalSpareStockLinks" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "CriticalSpareStockLinks_NoTruncate" BEFORE TRUNCATE ON supply."CriticalSpareStockLinks" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "SupplierQuotations_Immutable" BEFORE UPDATE OR DELETE ON supply."SupplierQuotations" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "SupplierQuotations_NoTruncate" BEFORE TRUNCATE ON supply."SupplierQuotations" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "SupplierQuotationLines_Immutable" BEFORE UPDATE OR DELETE ON supply."SupplierQuotationLines" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "SupplierQuotationLines_NoTruncate" BEFORE TRUNCATE ON supply."SupplierQuotationLines" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "ExchangeRates_Immutable" BEFORE UPDATE OR DELETE ON supply."ExchangeRates" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "ExchangeRates_NoTruncate" BEFORE TRUNCATE ON supply."ExchangeRates" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseAwards_Immutable" BEFORE UPDATE OR DELETE ON supply."PurchaseAwards" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseAwards_NoTruncate" BEFORE TRUNCATE ON supply."PurchaseAwards" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "GoodsReceipts_Immutable" BEFORE UPDATE OR DELETE ON supply."GoodsReceipts" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "GoodsReceipts_NoTruncate" BEFORE TRUNCATE ON supply."GoodsReceipts" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "GoodsReceiptLines_Immutable" BEFORE UPDATE OR DELETE ON supply."GoodsReceiptLines" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "GoodsReceiptLines_NoTruncate" BEFORE TRUNCATE ON supply."GoodsReceiptLines" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseEvents_Immutable" BEFORE UPDATE OR DELETE ON supply."PurchaseEvents" FOR EACH ROW EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseEvents_NoTruncate" BEFORE TRUNCATE ON supply."PurchaseEvents" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "Suppliers_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."Suppliers" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "StockLocations_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."StockLocations" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "StockLevels_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."StockLevels" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseRequisitions_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."PurchaseRequisitions" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseRfqs_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."PurchaseRfqs" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseOrders_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."PurchaseOrders" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                CREATE TRIGGER "PurchaseLimitSets_NoDelete" BEFORE DELETE OR TRUNCATE ON supply."PurchaseLimitSets" FOR EACH STATEMENT EXECUTE FUNCTION audit.reject_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Orders, receipts and stock movements are attributed business records; going back would drop them. Stop before anything changes.
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM supply."Suppliers") OR EXISTS (SELECT 1 FROM supply."StockLocations") OR EXISTS (SELECT 1 FROM supply."StockLevels") OR EXISTS (SELECT 1 FROM supply."PurchaseRequisitions") OR EXISTS (SELECT 1 FROM supply."PurchaseRfqs") OR EXISTS (SELECT 1 FROM supply."PurchaseOrders") OR EXISTS (SELECT 1 FROM supply."PurchaseLimitSets") OR EXISTS (SELECT 1 FROM supply."ExchangeRates") OR EXISTS (SELECT 1 FROM supply."CriticalSpareStockLinks") OR EXISTS (SELECT 1 FROM supply."CriticalSpareStockLinks")
                THEN RAISE EXCEPTION 'purchasing_rollback_refused: purchasing or stock records exist; use a reviewed forward migration or a controlled restore' USING ERRCODE = '55000'; END IF; END $$;
                """);

            migrationBuilder.DropTable(
                name: "CriticalSpareStockLinks",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseAwards",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseEvents",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "StockLevels",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "StockMovements",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "ExchangeRates",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "GoodsReceiptLines",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "GoodsReceipts",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseOrderLines",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "StockLocations",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseOrders",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "SupplierQuotationLines",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseLimitSets",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "SupplierQuotations",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseRfqLines",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseRfqSuppliers",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseRequisitionLines",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseRfqs",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "Suppliers",
                schema: "supply");

            migrationBuilder.DropTable(
                name: "PurchaseRequisitions",
                schema: "supply");
        }
    }
}
