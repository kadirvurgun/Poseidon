using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-12 mapping of PurchaseRecords. Every reference stays inside its tenant and, where the record has one, its vessel.
public static class PurchaseStorage
{
    public static readonly string[] EventActions = ["CREATE", "EDIT", "QUOTE", "AWARD", "RECEIVE", "TAKE_OVER", "SEND", .. PurchasePolicy.RequisitionActions.Union(PurchasePolicy.OrderActions)];
    private const string NotAuthor = "(\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)";
    private static string In(IEnumerable<string> values) => SupplyStorage.In(values);

    internal static void Configure(ModelBuilder model)
    {
        const string schema = SupplyStorage.Schema;
        model.Entity<PurchaseRequisition>(b =>
        {
            b.ToTable("PurchaseRequisitions", schema, t => t.HasCheckConstraint("CK_PurchaseRequisition_State", "\"Revision\">0 AND \"Number\">0 AND \"State\" IN (" + In(PurchasePolicy.RequisitionStates) + ") AND (\"State\"<>'APPROVED' OR \"ApprovedBy\" IS NOT NULL) AND " + NotAuthor +
                " AND (\"Origin\"='MANUAL' AND \"TechnicalRequisitionId\" IS NULL AND \"WorkOrderId\" IS NULL OR \"Origin\"='CRITICAL_SPARE' AND \"TechnicalRequisitionId\" IS NOT NULL AND \"WorkOrderId\" IS NULL OR \"Origin\"='WORK_ORDER' AND \"TechnicalRequisitionId\" IS NULL AND \"WorkOrderId\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_PurchaseRequisition_Vessel");
            b.HasOne<TechnicalRequisition>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.TechnicalRequisitionId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseRequisition_Spare").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<WorkOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.WorkOrderId }).HasPrincipalKey(w => new { w.TenantId, w.VesselId, w.Id }).HasConstraintName("FK_PurchaseRequisition_WorkOrder").OnDelete(DeleteBehavior.Restrict);
            // A low-stock proposal is asked for once; a rejected or cancelled requisition frees it again.
            b.HasIndex(x => new { x.TenantId, x.TechnicalRequisitionId }).HasDatabaseName("UX_PurchaseRequisition_Proposal").IsUnique().HasFilter("\"TechnicalRequisitionId\" IS NOT NULL AND \"State\" <> 'REJECTED' AND \"State\" <> 'CANCELLED'");
            b.Property(x => x.Title).HasMaxLength(200); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Origin).HasMaxLength(16); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<PurchaseRequisitionLine>(b =>
        {
            b.ToTable("PurchaseRequisitionLines", schema, t => t.HasCheckConstraint("CK_PurchaseRequisitionLine_Values", "\"LineNo\">0 AND (\"Quantity\" IS NULL OR \"Quantity\">0) AND (\"Urgency\" IS NULL OR \"Urgency\" IN (" + In(PurchasePolicy.Urgencies) + "))"));
            b.HasKey(x => new { x.TenantId, x.RequisitionId, x.LineNo });
            b.HasOne<PurchaseRequisition>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequisitionId }).HasConstraintName("FK_PurchaseRequisitionLine_Head").OnDelete(DeleteBehavior.Restrict);
            SupplyStorage.OfItem(b, x => new { x.TenantId, x.ItemId }, "FK_PurchaseRequisitionLine_Item");
            b.Property(x => x.Description).HasMaxLength(200); b.Property(x => x.Quantity).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.QuantityScale); b.Property(x => x.Unit).HasMaxLength(16);
            b.Property(x => x.Urgency).HasMaxLength(16); b.Property(x => x.CostCentre).HasMaxLength(60); b.Property(x => x.Notes).HasMaxLength(500);
        });
        model.Entity<PurchaseRfq>(b =>
        {
            b.ToTable("PurchaseRfqs", schema, t => t.HasCheckConstraint("CK_PurchaseRfq_State", "\"Revision\">0 AND \"Number\">0 AND \"State\" IN (" + In(PurchasePolicy.RfqStates) + ") AND (\"ComparisonCurrency\" IS NULL OR " + SupplyStorage.Currency("ComparisonCurrency") + ")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.RequisitionId, x.Id }).HasName("AK_PurchaseRfq_Requisition");
            b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            b.HasOne<PurchaseRequisition>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RequisitionId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseRfq_Requisition").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ComparisonCurrency).HasMaxLength(3); b.Property(x => x.Notes).HasMaxLength(2000);
        });
        model.Entity<PurchaseRfqLine>(b =>
        {
            b.ToTable("PurchaseRfqLines", schema); b.HasKey(x => new { x.TenantId, x.RfqId, x.LineNo });
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequisitionId, x.RfqId }).HasPrincipalKey(r => new { r.TenantId, r.RequisitionId, r.Id }).HasConstraintName("FK_PurchaseRfqLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRequisitionLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequisitionId, x.LineNo }).HasConstraintName("FK_PurchaseRfqLine_Line").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<PurchaseRfqSupplier>(b =>
        {
            b.ToTable("PurchaseRfqSuppliers", schema); b.HasKey(x => new { x.TenantId, x.RfqId, x.SupplierId });
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.RfqId }).HasConstraintName("FK_PurchaseRfqSupplier_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Supplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).HasConstraintName("FK_PurchaseRfqSupplier_Supplier").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<SupplierQuotation>(b =>
        {
            b.ToTable("SupplierQuotations", schema, t => t.HasCheckConstraint("CK_SupplierQuotation_Values", "\"Sequence\">0 AND " + SupplyStorage.Currency("Currency") + " AND length(btrim(\"Reference\"))>0"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.RfqId, x.Id }).HasName("AK_SupplierQuotation_Rfq"); b.HasIndex(x => new { x.TenantId, x.RfqId, x.SupplierId, x.Sequence }).IsUnique();
            b.HasOne<PurchaseRfqSupplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.RfqId, x.SupplierId }).HasConstraintName("FK_SupplierQuotation_Supplier").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RfqId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_SupplierQuotation_Rfq").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Reference).HasMaxLength(100); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.Remarks).HasMaxLength(1000);
        });
        model.Entity<SupplierQuotationLine>(b =>
        {
            b.ToTable("SupplierQuotationLines", schema, t => t.HasCheckConstraint("CK_SupplierQuotationLine_Values", "\"UnitPrice\">=0 AND (\"LeadTimeDays\" IS NULL OR \"LeadTimeDays\" BETWEEN 0 AND 3650)"));
            b.HasKey(x => new { x.TenantId, x.QuotationId, x.LineNo });
            b.HasOne<SupplierQuotation>().WithMany().HasForeignKey(x => new { x.TenantId, x.RfqId, x.QuotationId }).HasPrincipalKey(q => new { q.TenantId, q.RfqId, q.Id }).HasConstraintName("FK_SupplierQuotationLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRfqLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.RfqId, x.LineNo }).HasConstraintName("FK_SupplierQuotationLine_Line").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.UnitPrice).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.PriceScale); b.Property(x => x.Remarks).HasMaxLength(500);
        });
        model.Entity<ExchangeRate>(b =>
        {
            b.ToTable("ExchangeRates", schema, t => t.HasCheckConstraint("CK_ExchangeRate_Values", "\"Rate\">0 AND \"FromCurrency\"<>\"ToCurrency\" AND " + SupplyStorage.Currency("FromCurrency") + " AND " + SupplyStorage.Currency("ToCurrency") + " AND length(btrim(\"Source\"))>0 AND (\"ReplacesId\" IS NULL)=(\"Reason\" IS NULL) AND (\"ReplacesId\" IS NULL OR \"ReplacesId\"<>\"Id\" AND length(\"Reason\")>=10)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.FromCurrency, x.ToCurrency, x.RateOn });
            // A rate is replaced once; a second correction replaces the correction.
            b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReplacesId }).HasConstraintName("FK_ExchangeRate_Replaces").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.ReplacesId }).HasDatabaseName("UX_ExchangeRate_Replaces").IsUnique().HasFilter("\"ReplacesId\" IS NOT NULL"); b.Property(x => x.Reason).HasMaxLength(1000);
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.FromCurrency).HasMaxLength(3); b.Property(x => x.ToCurrency).HasMaxLength(3); b.Property(x => x.Source).HasMaxLength(200); b.Property(x => x.Rate).HasPrecision(18, SupplyAmounts.RateScale);
        });
        model.Entity<PurchaseAward>(b =>
        {
            b.ToTable("PurchaseAwards", schema, t => t.HasCheckConstraint("CK_PurchaseAward_Reason", "\"Basis\" IN (" + In(PurchasePolicy.AwardBases) + ") AND (\"Basis\"='LOWEST_COMPARABLE' OR length(\"Reason\")>=10) AND (\"ComparedPrice\" IS NULL OR \"ComparisonCurrency\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.RfqId, x.LineNo });
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RfqId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseAward_Rfq").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<SupplierQuotation>().WithMany().HasForeignKey(x => new { x.TenantId, x.RfqId, x.QuotationId }).HasPrincipalKey(q => new { q.TenantId, q.RfqId, q.Id }).HasConstraintName("FK_PurchaseAward_OwnQuotation").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<SupplierQuotationLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.QuotationId, x.LineNo }).HasConstraintName("FK_PurchaseAward_Quotation").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => new { x.TenantId, x.RateId }).HasConstraintName("FK_PurchaseAward_Rate").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.RecordersJson).HasColumnType("text"); b.Property(x => x.Basis).HasMaxLength(20); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ComparisonCurrency).HasMaxLength(3);
            b.Property(x => x.ComparedPrice).HasPrecision(SupplyStorage.Wide, SupplyAmounts.PriceScale + SupplyAmounts.RateScale);
        });
        model.Entity<PurchaseOrder>(b =>
        {
            b.ToTable("PurchaseOrders", schema, t =>
            {
                t.HasCheckConstraint("CK_PurchaseOrder_State", "\"Revision\">0 AND \"Number\">0 AND \"OrderRevision\">=0 AND \"State\" IN (" + In(PurchasePolicy.OrderStates) + ") AND \"Total\">=0 AND " + SupplyStorage.Currency("Currency"));
                t.HasCheckConstraint("CK_PurchaseOrder_Approval", "(\"State\" NOT IN ('APPROVED','ISSUED','PARTIALLY_RECEIVED','RECEIVED','CLOSED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"LimitSetId\" IS NULL) AND " + NotAuthor);
                t.HasCheckConstraint("CK_PurchaseOrder_Issue", "\"State\" NOT IN ('ISSUED','PARTIALLY_RECEIVED','RECEIVED','CLOSED') OR \"IssuedAt\" IS NOT NULL");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.RequisitionId, x.Id }).HasName("AK_PurchaseOrder_Requisition");
            b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RfqId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseOrder_Rfq").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRequisition>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RequisitionId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseOrder_Requisition").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Supplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).HasConstraintName("FK_PurchaseOrder_Supplier").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseLimitSet>().WithMany().HasForeignKey(x => new { x.TenantId, x.LimitSetId }).HasConstraintName("FK_PurchaseOrder_Limits").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(20); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.Total).HasPrecision(SupplyStorage.Wide, SupplyAmounts.TotalScale);
            b.Property(x => x.DeliveryPlace).HasMaxLength(200); b.Property(x => x.Terms).HasMaxLength(2000); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.WritersJson).HasColumnType("text");
        });
        model.Entity<PurchaseOrderLine>(b =>
        {
            b.ToTable("PurchaseOrderLines", schema, t => t.HasCheckConstraint("CK_PurchaseOrderLine_Values", "\"Quantity\">0 AND \"UnitPrice\">=0")); b.HasKey(x => new { x.TenantId, x.OrderId, x.LineNo });
            b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequisitionId, x.OrderId }).HasPrincipalKey(o => new { o.TenantId, o.RequisitionId, o.Id }).HasConstraintName("FK_PurchaseOrderLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRequisitionLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.RequisitionId, x.LineNo }).HasConstraintName("FK_PurchaseOrderLine_Line").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<SupplierQuotationLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.QuotationId, x.LineNo }).HasConstraintName("FK_PurchaseOrderLine_Quotation").OnDelete(DeleteBehavior.Restrict);
            SupplyStorage.OfItem(b, x => new { x.TenantId, x.ItemId }, "FK_PurchaseOrderLine_Item");
            b.Property(x => x.Description).HasMaxLength(200); b.Property(x => x.Unit).HasMaxLength(16); b.Property(x => x.Quantity).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.QuantityScale); b.Property(x => x.UnitPrice).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.PriceScale);
        });
        model.Entity<GoodsReceipt>(b =>
        {
            b.ToTable("GoodsReceipts", schema, t => t.HasCheckConstraint("CK_GoodsReceipt_Sequence", "\"Sequence\">0 AND \"OrderRevision\">=0")); b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.OrderId, x.Id }).HasName("AK_GoodsReceipt_Order"); b.HasIndex(x => new { x.TenantId, x.OrderId, x.Sequence }).IsUnique();
            b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.OrderId }).HasPrincipalKey(o => new { o.TenantId, o.VesselId, o.Id }).HasConstraintName("FK_GoodsReceipt_Order").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<StockLocation>().WithMany().HasForeignKey(x => new { x.TenantId, x.LocationId }).HasConstraintName("FK_GoodsReceipt_Location").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.DeliveryNote).HasMaxLength(100);
        });
        model.Entity<GoodsReceiptLine>(b =>
        {
            b.ToTable("GoodsReceiptLines", schema, t => t.HasCheckConstraint("CK_GoodsReceiptLine_Values", "\"Received\"=0 AND \"Damaged\"=0 AND \"Accepted\">0 AND \"Excess\"=-\"Accepted\" AND \"ReasonCode\" IS NULL OR \"Received\">0 AND \"Damaged\">=0 AND \"Damaged\"<=\"Received\" AND \"Accepted\">=0 AND \"Excess\">=0 AND \"Accepted\"=\"Received\"-\"Damaged\"-\"Excess\" AND (\"Damaged\"=0 AND \"Excess\"=0 OR \"ReasonCode\" IS NOT NULL) AND (\"ReasonCode\" IS NULL OR \"ReasonCode\" IN (" + In(PurchasePolicy.DiscrepancyReasons) + "))"));
            b.HasKey(x => new { x.TenantId, x.ReceiptId, x.LineNo });
            b.HasOne<GoodsReceipt>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrderId, x.ReceiptId }).HasPrincipalKey(r => new { r.TenantId, r.OrderId, r.Id }).HasConstraintName("FK_GoodsReceiptLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.OrderId, x.LineNo }).HasConstraintName("FK_GoodsReceiptLine_Line").OnDelete(DeleteBehavior.Restrict);
            foreach (var name in new[] { nameof(GoodsReceiptLine.Received), nameof(GoodsReceiptLine.Damaged), nameof(GoodsReceiptLine.Accepted), nameof(GoodsReceiptLine.Excess) }) b.Property<decimal>(name).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.QuantityScale);
            b.Property(x => x.ReasonCode).HasMaxLength(24); b.Property(x => x.Note).HasMaxLength(1000);
        });
        model.Entity<PurchaseEvent>(b =>
        {
            b.ToTable("PurchaseEvents", schema, t => t.HasCheckConstraint("CK_PurchaseEvent_Subject", "\"Revision\">0 AND num_nonnulls(\"RequisitionId\",\"RfqId\",\"OrderId\")=1 AND \"Action\" IN (" + In(EventActions) + ")")); b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<PurchaseRequisition>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RequisitionId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseEvent_Requisition").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RfqId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseEvent_Rfq").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.OrderId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_PurchaseEvent_Order").OnDelete(DeleteBehavior.Restrict);
            foreach (var name in new[] { nameof(PurchaseEvent.RequisitionId), nameof(PurchaseEvent.RfqId), nameof(PurchaseEvent.OrderId) }) b.HasIndex("TenantId", name, "Revision").IsUnique().HasFilter($"\"{name}\" IS NOT NULL");
            b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(20); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text");
        });
        model.Entity<PurchaseLimitSet>(b =>
        {
            b.ToTable("PurchaseLimitSets", schema, t => t.HasCheckConstraint("CK_PurchaseLimitSet_State", "\"Revision\">0 AND \"State\" IN (" + In(CompanyRulePolicy.States) + ") AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"ApprovedBy\" IS NULL) AND " + NotAuthor +
                " AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.Revision }).IsUnique();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            // One open draft and one approved version.
            b.HasIndex(x => new { x.TenantId, x.State }).IsUnique().HasFilter("\"State\" IN ('DRAFT','APPROVED')");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
            b.Property(x => x.ApprovalReason).HasMaxLength(1000); b.Property(x => x.EndReason).HasMaxLength(1000);
        });
    }

    private static string[] LimitFields(string before, string after) => (before, after) switch
    {
        ("DRAFT", "DRAFT") => ["ContentJson", "AuthorsJson", "ActorId", "SavedAt", "Provenance"],
        ("DRAFT", "APPROVED") => ["State", "ApprovedBy", "ApprovedAt", "ApprovalReason"],
        ("DRAFT", "WITHDRAWN") or ("APPROVED", "SUPERSEDED" or "WITHDRAWN") => ["State", "EndedBy", "EndedAt", "EndReason"],
        _ => []
    };
    private static (Type Head, Guid Id) HeadOf(object line) => line switch
    {
        PurchaseRequisitionLine l => (typeof(PurchaseRequisition), l.RequisitionId), PurchaseRfqLine l => (typeof(PurchaseRfq), l.RfqId),
        PurchaseRfqSupplier l => (typeof(PurchaseRfq), l.RfqId), PurchaseOrderLine l => (typeof(PurchaseOrder), l.OrderId), _ => throw new InvalidOperationException("Unknown purchasing line.")
    };
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is SupplierQuotation or SupplierQuotationLine or ExchangeRate or PurchaseAward or GoodsReceipt or GoodsReceiptLine or PurchaseEvent && e.State != EntityState.Added))
            throw new InvalidOperationException("Quotations, rates, awards, receipts and purchasing history are immutable.");
        foreach (var e in changes.Where(e => e.Entity is IPurchaseHead && e.State != EntityState.Added))
            if (e.State == EntityState.Deleted || !SupplyStorage.Advanced(e) || SupplyStorage.Changed(e, "Id", "VesselId", "Number", "RequisitionId", "RfqId", "SupplierId", "Origin", "TechnicalRequisitionId", "WorkOrderId", "CreatedBy"))
                throw new InvalidOperationException("The identity of a purchasing record is immutable; append one revision.");
        // What was asked for, offered and ordered changes only together with its record, while that is a draft.
        foreach (var e in changes.Where(e => e.Entity is PurchaseRequisitionLine or PurchaseRfqLine or PurchaseRfqSupplier or PurchaseOrderLine))
        {
            var (type, id) = HeadOf(e.Entity); var head = changes.SingleOrDefault(h => h.Entity.GetType() == type && ((IPurchaseHead)h.Entity).Id == id);
            if (head == null || head.State == EntityState.Modified && (string)head.Property("State").OriginalValue! != PurchasePolicy.Draft) throw new InvalidOperationException("Purchasing lines change only with their draft.");
        }
        foreach (var e in changes.Where(e => e.Entity is PurchaseLimitSet && e.State != EntityState.Added))
        {
            var allowed = LimitFields((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);
            if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name))) throw new InvalidOperationException("Approved purchase limits are immutable; add a new version.");
        }
    }
}
