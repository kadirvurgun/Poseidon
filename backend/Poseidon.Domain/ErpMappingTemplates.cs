namespace Poseidon.Domain;

// NP-08 ERP mapping profiles on the UXF-05 integration profile engine (connector type ERP): field mapping templates for SAP S/4HANA, Microsoft
// Dynamics 365 Business Central and Logo. They are starting points written from the vendors' public API references, NOT verified against any
// customer system: object and field names, mandatory organisational values (company code, plant, purchasing organisation, no. series) and
// customisations differ per installation. Verification therefore stays NOT_VERIFIED here whatever a connection test says; only a person who
// checked the mapping in the customer's own system can treat it as verified, outside this catalogue.
public sealed record ErpFieldMap(string PoseidonField, string ErpField, bool Required, string? Note);
public sealed record ErpEntityMap(string Entity, string ErpObject, string Direction, ErpFieldMap[] Fields);
public sealed record ErpTemplate(string Code, string System, string Product, string ApiFamily, string Documentation, string Verification, ErpEntityMap[] Entities);

public static class ErpMappingTemplates
{
    public const string Sap = "SAP_S4HANA", BusinessCentral = "D365_BC", Logo = "LOGO";
    public const string NotVerified = "NOT_VERIFIED";
    public const string Supplier = "SUPPLIER", PurchaseOrder = "PURCHASE_ORDER", PurchaseOrderLine = "PURCHASE_ORDER_LINE", PurchaseInvoice = "PURCHASE_INVOICE";
    public static readonly string[] Entities = [Supplier, PurchaseOrder, PurchaseOrderLine, PurchaseInvoice];
    // Direction seen from POSEIDON: suppliers are usually kept in the ERP (INBOUND); orders and recorded invoices go to the ERP (OUTBOUND).
    private const string In = IntegrationProfilePolicy.Inbound, Out = IntegrationProfilePolicy.Outbound;
    private const string CustomerValue = "Customer-specific organisational value; set per installation.";
    private const string CheckVersion = "Field name to be confirmed in the customer's version.";

    private static ErpFieldMap F(string poseidon, string erp, bool required = false, string? note = null) => new(poseidon, erp, required, note);

    public static readonly ErpTemplate[] All =
    [
        new(Sap, "SAP", "SAP S/4HANA", "OData V2 (SAP Business Accelerator Hub)", "https://api.sap.com/package/SAPS4HANACloud/odata", NotVerified,
        [
            new(Supplier, "API_BUSINESS_PARTNER / A_Supplier", In, [F("supplier.code", "Supplier", true), F("supplier.name", "SupplierName", true), F("supplier.taxNumber", "VATRegistration", false, CheckVersion)]),
            new(PurchaseOrder, "API_PURCHASEORDER_PROCESS_SRV / A_PurchaseOrder", Out,
            [
                F("order.number", "PurchaseOrder", false, "Usually assigned by SAP; keep the POSEIDON number as an external reference."), F("order.supplierCode", "Supplier", true),
                F("order.currency", "DocumentCurrency", true), F("order.issuedAt", "PurchaseOrderDate", true), F("order.companyCode", "CompanyCode", true, CustomerValue),
                F("order.purchasingOrganization", "PurchasingOrganization", true, CustomerValue), F("order.purchasingGroup", "PurchasingGroup", true, CustomerValue), F("order.type", "PurchaseOrderType", true, CustomerValue),
            ]),
            new(PurchaseOrderLine, "API_PURCHASEORDER_PROCESS_SRV / A_PurchaseOrderItem", Out,
            [
                F("line.lineNo", "PurchaseOrderItem", true), F("line.description", "PurchaseOrderItemText"), F("line.quantity", "OrderQuantity", true), F("line.unit", "PurchaseOrderQuantityUnit", true),
                F("line.unitPrice", "NetPriceAmount", true), F("line.materialCode", "Material", false, "Empty for text items."), F("line.plant", "Plant", true, CustomerValue),
                F("line.deliveryOn", "A_PurchaseOrderScheduleLine.ScheduleLineDeliveryDate"),
            ]),
            new(PurchaseInvoice, "API_SUPPLIERINVOICE_PROCESS_SRV / A_SupplierInvoice", Out,
            [
                F("invoice.externalNumber", "SupplierInvoiceIDByInvcgParty", true), F("invoice.supplierCode", "InvoicingParty", true), F("invoice.issuedOn", "DocumentDate", true),
                F("invoice.postingDate", "PostingDate", true, CustomerValue), F("invoice.total", "InvoiceGrossAmount", true), F("invoice.currency", "DocumentCurrency", true),
                F("invoice.companyCode", "CompanyCode", true, CustomerValue), F("invoice.orderNumber", "A_SuplrInvcItemPurOrdRef.PurchaseOrder"),
            ]),
        ]),
        new(BusinessCentral, "Microsoft", "Dynamics 365 Business Central", "REST API v2.0", "https://learn.microsoft.com/dynamics365/business-central/dev-itpro/api-reference/v2.0/", NotVerified,
        [
            new(Supplier, "vendors", In, [F("supplier.code", "number", true), F("supplier.name", "displayName", true), F("supplier.taxNumber", "taxRegistrationNumber"), F("supplier.currency", "currencyCode"), F("supplier.email", "email")]),
            new(PurchaseOrder, "purchaseOrders", Out,
            [
                F("order.number", "number", false, "Business Central number series may assign its own number."), F("order.supplierCode", "vendorNumber", true), F("order.issuedAt", "orderDate", true),
                F("order.currency", "currencyCode", false, "Empty means the company's local currency."), F("order.deliveryOn", "requestedReceiptDate"),
            ]),
            new(PurchaseOrderLine, "purchaseOrderLines", Out,
            [
                F("line.lineNo", "sequence"), F("line.type", "lineType", true, CustomerValue), F("line.materialCode", "lineObjectNumber", true, "Item or G/L account number."), F("line.description", "description"),
                F("line.quantity", "quantity", true), F("line.unit", "unitOfMeasureCode"), F("line.unitPrice", "directUnitCost", true),
            ]),
            new(PurchaseInvoice, "purchaseInvoices", Out,
            [
                F("invoice.externalNumber", "vendorInvoiceNumber", true), F("invoice.supplierCode", "vendorNumber", true), F("invoice.issuedOn", "invoiceDate", true), F("invoice.dueOn", "dueDate"),
                F("invoice.currency", "currencyCode"), F("invoice.orderNumber", "orderNumber", false, CheckVersion),
            ]),
        ]),
        new(Logo, "Logo", "Logo Tiger / Logo GO", "Logo REST service (Logo Objects)", "Customer's Logo REST service documentation (installation-specific).", NotVerified,
        [
            new(Supplier, "Arps (cari hesap kartı)", In, [F("supplier.code", "CODE", true), F("supplier.name", "TITLE", true), F("supplier.taxNumber", "TAX_ID", false, CheckVersion), F("supplier.taxOffice", "TAX_OFFICE", false, CheckVersion)]),
            new(PurchaseOrder, "PurchaseOrders (satınalma siparişi)", Out,
            [
                F("order.number", "NUMBER", true), F("order.issuedAt", "DATE", true), F("order.supplierCode", "ARP_CODE", true), F("order.currency", "CURR_TRANSACTIN", false, CheckVersion),
                F("order.warehouse", "SOURCE_WH", false, CustomerValue),
            ]),
            new(PurchaseOrderLine, "PurchaseOrders.TRANSACTIONS", Out,
            [
                F("line.materialCode", "MASTER_CODE", true), F("line.quantity", "QUANTITY", true), F("line.unit", "UNIT_CODE", true), F("line.unitPrice", "PRICE", true),
                F("line.vatRate", "VAT_RATE", false, CheckVersion), F("line.description", "DESCRIPTION", false, CheckVersion),
            ]),
            new(PurchaseInvoice, "PurchaseInvoices (satınalma faturası)", Out,
            [
                F("invoice.number", "NUMBER", true), F("invoice.externalNumber", "DOC_NUMBER", true), F("invoice.issuedOn", "DATE", true), F("invoice.supplierCode", "ARP_CODE", true),
                F("invoice.currency", "CURR_INVOICE", false, CheckVersion),
            ]),
        ]),
    ];

    public static readonly string[] Codes = [.. All.Select(t => t.Code)];
    public static bool IsCode(string? code) => code != null && Codes.Contains(code);
    public static ErpTemplate? Find(string? code) => All.SingleOrDefault(t => t.Code == code);
}
