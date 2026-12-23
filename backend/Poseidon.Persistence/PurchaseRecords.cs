using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-12 requisition -> request for quotation -> quotations -> award -> order -> goods receipt. Heads move by whole steps and every step is kept
// in PurchaseEvents; quotations, rates, awards and receipts are only ever added. Amounts are numeric and always stand beside their currency.
public interface IPurchaseHead : ITenantEntity
{
    Guid Id { get; }
    Guid VesselId { get; }
    long Revision { get; set; }
    string State { get; set; }
}
public sealed class PurchaseRequisition : IPurchaseHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public long Number { get; set; }
    public string Title { get; set; } = "";
    public string? Notes { get; set; }
    public string State { get; set; } = PurchasePolicy.Draft;
    public string Origin { get; set; } = PurchasePolicy.Manual;
    public Guid? TechnicalRequisitionId { get; set; }
    public Guid? WorkOrderId { get; set; }
    // Everybody who wrote or sent it (sorted GUID JSON); none of them approves it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class PurchaseRequisitionLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RequisitionId { get; set; }
    public int LineNo { get; set; }
    public Guid? ItemId { get; set; }
    public string? Description { get; set; }
    public decimal? Quantity { get; set; }
    public string? Unit { get; set; }
    public DateOnly? NeededBy { get; set; }
    public string? Urgency { get; set; }
    public string? CostCentre { get; set; }
    public string? Notes { get; set; }
}
public sealed class PurchaseRfq : IPurchaseHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid RequisitionId { get; set; }
    public long Number { get; set; }
    public string State { get; set; } = PurchasePolicy.Draft;
    public DateOnly? DueOn { get; set; }
    // The currency quotations of different currencies are compared in. Null: they are compared only when they share one.
    public string? ComparisonCurrency { get; set; }
    public string? Notes { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class PurchaseRfqLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RfqId { get; set; }
    public Guid RequisitionId { get; set; }
    public int LineNo { get; set; }
}
public sealed class PurchaseRfqSupplier : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RfqId { get; set; }
    public Guid SupplierId { get; set; }
}
// What a supplier offered, as the buyer recorded it. A later sequence of the same supplier replaces the earlier one; nothing is overwritten.
public sealed class SupplierQuotation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid RfqId { get; set; }
    public Guid SupplierId { get; set; }
    public int Sequence { get; set; }
    public string Reference { get; set; } = "";
    public string Currency { get; set; } = "";
    public DateOnly ValidUntil { get; set; }
    public string? Remarks { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
public sealed class SupplierQuotationLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid QuotationId { get; set; }
    public Guid RfqId { get; set; }
    public int LineNo { get; set; }
    public decimal UnitPrice { get; set; }
    public int? LeadTimeDays { get; set; }
    public string? Remarks { get; set; }
}
// One unit of FromCurrency was Rate units of ToCurrency on RateOn, as the named source said.
public sealed class ExchangeRate : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string FromCurrency { get; set; } = "";
    public string ToCurrency { get; set; } = "";
    public decimal Rate { get; set; }
    public DateOnly RateOn { get; set; }
    public string Source { get; set; } = "";
    // A wrong rate is replaced by a new one with the reason. The old one stays readable and is not used any more.
    public Guid? ReplacesId { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
public sealed class PurchaseAward : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid RfqId { get; set; }
    public int LineNo { get; set; }
    public Guid VesselId { get; set; }
    public Guid QuotationId { get; set; }
    public string Basis { get; set; } = "";
    public string? Reason { get; set; }
    public string? ComparisonCurrency { get; set; }
    public decimal? ComparedPrice { get; set; }
    public Guid? RateId { get; set; }
    // Everybody who recorded an offer or an exchange rate of the comparison this choice was made from.
    public string RecordersJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset AwardedAt { get; set; }
}
public sealed class PurchaseOrder : IPurchaseHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid RfqId { get; set; }
    public Guid RequisitionId { get; set; }
    public Guid SupplierId { get; set; }
    public long Number { get; set; }
    // The revision the supplier sees: it advances when an approved order is opened again.
    public int OrderRevision { get; set; }
    public string State { get; set; } = PurchasePolicy.Draft;
    public string Currency { get; set; } = "";
    public decimal Total { get; set; }
    public string? DeliveryPlace { get; set; }
    public DateOnly? DeliveryOn { get; set; }
    public string? Terms { get; set; }
    // Everybody who wrote the order or its requisition, chose the supplier or recorded the offers and rates behind that choice; none of them approves it.
    public string AuthorsJson { get; set; } = "[]";
    // Everybody who wrote or changed the order itself; none of them receives its goods.
    public string WritersJson { get; set; } = "[]";
    // When the order was issued first, and the order revision that was issued last.
    public DateTimeOffset? IssuedAt { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    // The approved version of the limits the approval was given under.
    public Guid? LimitSetId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class PurchaseOrderLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public Guid RequisitionId { get; set; }
    // The number of the requisition line.
    public int LineNo { get; set; }
    public Guid QuotationId { get; set; }
    public Guid? ItemId { get; set; }
    public string Description { get; set; } = "";
    public string Unit { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    // Inventory of hazardous materials: a material declaration and a supplier's declaration of conformity are asked for with this line.
    public bool RequiresMaterialDeclaration { get; set; }
    public bool RequiresConformityDeclaration { get; set; }
}
public sealed class GoodsReceipt : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid OrderId { get; set; }
    // The issued order revision the goods came in under.
    public int OrderRevision { get; set; }
    public int Sequence { get; set; }
    public Guid? LocationId { get; set; }
    public string? DeliveryNote { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
public sealed class GoodsReceiptLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ReceiptId { get; set; }
    public Guid OrderId { get; set; }
    public int LineNo { get; set; }
    public decimal Received { get; set; }
    public decimal Damaged { get; set; }
    public decimal Accepted { get; set; }
    // Above the order and its tolerance: recorded, but neither accepted nor stocked nor part of the value. A line with nothing received and a
    // negative excess takes over goods recorded earlier: the sum of all lines is what is still above the order.
    public decimal Excess { get; set; }
    public string? ReasonCode { get; set; }
    public string? Note { get; set; }
}
// One step of one requisition, request for quotation or order, with the content it had. Exactly one of the three references is set.
public sealed class PurchaseEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid? RequisitionId { get; set; }
    public Guid? RfqId { get; set; }
    public Guid? OrderId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string State { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// One version of the approval limits. The text changes only in a draft; an approved version is kept as it was used.
public sealed class PurchaseLimitSet : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = CompanyRulePolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovalReason { get; set; }
    public Guid? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public uint Version { get; set; }
}
