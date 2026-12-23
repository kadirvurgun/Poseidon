using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-13 finance: budgets, invoices, payments, finance settings and the supplier portal. No ledger, account or journal table (ErpBoundaryArchitectureTests).
// A head without a vessel belongs to the office of the company.
public interface IFinanceHead : ITenantEntity
{
    Guid Id { get; }
    Guid? VesselId { get; }
    long Revision { get; set; }
    string State { get; set; }
}
// One version of the budget of one year, cost centre and vessel (or office). A changed plan is a new version; approving it supersedes the old one.
public sealed class Budget : IFinanceHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int VersionNo { get; set; } = 1;
    public Guid? VesselId { get; set; }
    public int Year { get; set; }
    public string CostCentre { get; set; } = "";
    public string Currency { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Notes { get; set; }
    public decimal Total { get; set; }
    public string State { get; set; } = FinancePolicy.Draft;
    // SyntheticUnverified: the FICTIONAL demo draft; it is never submitted or approved until a person saves it (which makes it UserDeclaredUnverified).
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class BudgetLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid BudgetId { get; set; }
    public int LineNo { get; set; }
    public int Period { get; set; }
    public string Category { get; set; } = "";
    public decimal Amount { get; set; }
}
public sealed class Invoice : IFinanceHead
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = FinancePolicy.Purchase;
    public long Number { get; set; }
    public Guid? VesselId { get; set; }
    public Guid? SupplierId { get; set; }
    public Guid? OrderId { get; set; }
    public string? Counterparty { get; set; }
    public string? ExternalNumber { get; set; }
    public DateOnly? IssuedOn { get; set; }
    public DateOnly? DueOn { get; set; }
    public string Currency { get; set; } = "";
    public decimal Total { get; set; }
    public decimal TaxTotal { get; set; }
    public string? CostCentre { get; set; }
    public string? Category { get; set; }
    public string? Notes { get; set; }
    public string State { get; set; } = FinancePolicy.Draft;
    public string Origin { get; set; } = FinancePolicy.Internal;
    public Guid? SubmissionId { get; set; }
    // The recorded rate the total was shown in the base currency with, pinned when the invoice is recorded. Null: no base currency or no rate.
    public string? BaseCurrency { get; set; }
    public Guid? BaseRateId { get; set; }
    public decimal? BaseTotal { get; set; }
    // Everybody who wrote, recorded or accepted it from the portal; none of them approves it for payment.
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    // The three-way match the approval was given on, and the reason when it had found a difference.
    public string? ApprovedMatch { get; set; }
    public string? OverrideReason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class InvoiceLine : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid InvoiceId { get; set; }
    public int LineNo { get; set; }
    public string Description { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal Amount { get; set; }
    public int? OrderLineNo { get; set; }
}
// Money paid or received against an approved invoice, as the company records it. No bank is called. A wrong record is reversed by a new one.
public sealed class Payment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid InvoiceId { get; set; }
    public Guid? VesselId { get; set; }
    public int Sequence { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "";
    public DateOnly PaidOn { get; set; }
    public string Method { get; set; } = "";
    public string? Reference { get; set; }
    public Guid? ReversesId { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
// One step of a budget or an invoice with the content it had. Exactly one of the two references is set.
public sealed class FinanceEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid? VesselId { get; set; }
    public Guid? BudgetId { get; set; }
    public Guid? InvoiceId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string State { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
public sealed class FinanceSettingSet : ITenantEntity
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
// A link for one supplier: only the SHA-256 hash of its secret is kept. It ends at ExpiresAt or when a person revokes it.
public sealed class SupplierPortalLink : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SupplierId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
    public bool AllowQuotes { get; set; }
    public bool AllowInvoices { get; set; }
    public string? Note { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid? RevokedBy { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokeReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
// What a supplier sent through its link. It changes nothing else until a person of the company accepts or declines it.
public sealed class SupplierPortalSubmission : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid LinkId { get; set; }
    public Guid SupplierId { get; set; }
    public Guid VesselId { get; set; }
    public string Kind { get; set; } = "";
    public Guid? RfqId { get; set; }
    public Guid? OrderId { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Fingerprint { get; set; } = "";
    public string State { get; set; } = FinancePolicy.Received;
    public DateTimeOffset SubmittedAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    // The quotation or the invoice draft an acceptance created.
    public Guid? ResultId { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public static class FinanceStorage
{
    public const string Schema = "finance";
    public static readonly string[] EventActions = ["CREATE", "EDIT", "PAYMENT", .. FinancePolicy.BudgetActions.Union(FinancePolicy.InvoiceActions)];
    private static string In(IEnumerable<string> values) => SupplyStorage.In(values);
    private const string NotAuthor = "(\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid)";
    private const int Money = 22;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<Budget>(b =>
        {
            b.ToTable("Budgets", Schema, t => t.HasCheckConstraint("CK_Budget_State", "\"Revision\">0 AND \"VersionNo\">0 AND \"Year\" BETWEEN 2000 AND 2100 AND \"Total\">=0 AND \"State\" IN (" + In(FinancePolicy.BudgetStates) + ") AND " + SupplyStorage.Currency("Currency") +
                " AND length(btrim(\"CostCentre\"))>0 AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"State\"='DRAFT') AND " + NotAuthor));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => new { x.TenantId, x.SeriesId, x.VersionNo }).IsUnique();
            // One approved version and one open version of a plan.
            b.HasIndex(x => new { x.TenantId, x.Year, x.CostCentre, x.VesselId }).HasDatabaseName("UX_Budget_Approved").IsUnique().AreNullsDistinct(false).HasFilter("\"State\" = 'APPROVED'");
            b.HasIndex(x => new { x.TenantId, x.CostCentre, x.Year, x.VesselId }).HasDatabaseName("UX_Budget_Open").IsUnique().AreNullsDistinct(false).HasFilter("\"State\" IN ('DRAFT','SUBMITTED')");
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_Budget_Vessel");
            b.Property(x => x.CostCentre).HasMaxLength(60); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.Title).HasMaxLength(200); b.Property(x => x.Notes).HasMaxLength(2000);
            b.Property(x => x.Total).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<BudgetLine>(b =>
        {
            b.ToTable("BudgetLines", Schema, t => t.HasCheckConstraint("CK_BudgetLine_Values", "\"LineNo\">0 AND \"Period\" BETWEEN 1 AND 12 AND \"Amount\">=0 AND length(btrim(\"Category\"))>0"));
            b.HasKey(x => new { x.TenantId, x.BudgetId, x.LineNo }); b.HasIndex(x => new { x.TenantId, x.BudgetId, x.Period, x.Category }).IsUnique();
            b.HasOne<Budget>().WithMany().HasForeignKey(x => new { x.TenantId, x.BudgetId }).HasConstraintName("FK_BudgetLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Category).HasMaxLength(60); b.Property(x => x.Amount).HasPrecision(Money, SupplyAmounts.PriceScale);
        });
        model.Entity<Invoice>(b =>
        {
            b.ToTable("Invoices", Schema, t =>
            {
                t.HasCheckConstraint("CK_Invoice_State", "\"Revision\">0 AND \"Number\">0 AND \"Kind\" IN (" + In(FinancePolicy.InvoiceKinds) + ") AND \"State\" IN (" + In(FinancePolicy.InvoiceStates) + ") AND \"Origin\" IN (" + In(FinancePolicy.Origins) + ") AND " +
                    SupplyStorage.Currency("Currency") + " AND \"Total\">=0 AND \"TaxTotal\">=0 AND (\"DueOn\" IS NULL OR \"IssuedOn\" IS NULL OR \"DueOn\">=\"IssuedOn\")");
                t.HasCheckConstraint("CK_Invoice_Party", "(\"Kind\"='PURCHASE' AND \"Counterparty\" IS NULL OR \"Kind\"='SALES' AND \"SupplierId\" IS NULL AND \"OrderId\" IS NULL) AND (\"OrderId\" IS NULL OR \"SupplierId\" IS NOT NULL AND \"VesselId\" IS NOT NULL) AND (\"Origin\"='PORTAL')=(\"SubmissionId\" IS NOT NULL)");
                t.HasCheckConstraint("CK_Invoice_Approval", "(\"State\"<>'APPROVED' OR \"ApprovedBy\" IS NOT NULL AND \"ApprovedMatch\" IS NOT NULL) AND (\"State\" NOT IN ('DRAFT','SUBMITTED') OR \"ApprovedBy\" IS NULL) AND (\"ApprovedMatch\" IS NULL OR \"ApprovedMatch\" IN (" + In(FinancePolicy.MatchStates) + ")) AND (\"ApprovedMatch\"<>'MISMATCH' OR length(\"OverrideReason\")>=10) AND " + NotAuthor);
                t.HasCheckConstraint("CK_Invoice_Base", "(\"BaseRateId\" IS NULL OR \"BaseCurrency\" IS NOT NULL AND \"BaseTotal\" IS NOT NULL) AND (\"BaseCurrency\" IS NULL OR " + SupplyStorage.Currency("BaseCurrency") + ")");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.Kind, x.Number }).IsUnique();
            // A supplier's invoice number is recorded once while the record stands.
            b.HasIndex(x => new { x.TenantId, x.SupplierId, x.ExternalNumber }).HasDatabaseName("UX_Invoice_SupplierNumber").IsUnique().HasFilter("\"Kind\"='PURCHASE' AND \"SupplierId\" IS NOT NULL AND \"ExternalNumber\" IS NOT NULL AND \"State\" NOT IN ('CANCELLED','REJECTED')");
            SupplyStorage.OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_Invoice_Vessel");
            b.HasOne<Supplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).HasConstraintName("FK_Invoice_Supplier").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.OrderId }).HasPrincipalKey(o => new { o.TenantId, o.VesselId, o.Id }).HasConstraintName("FK_Invoice_Order").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ExchangeRate>().WithMany().HasForeignKey(x => new { x.TenantId, x.BaseRateId }).HasConstraintName("FK_Invoice_Rate").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<SupplierPortalSubmission>().WithMany().HasForeignKey(x => new { x.TenantId, x.SubmissionId }).HasConstraintName("FK_Invoice_Submission").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(10); b.Property(x => x.Counterparty).HasMaxLength(200); b.Property(x => x.ExternalNumber).HasMaxLength(60); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.BaseCurrency).HasMaxLength(3);
            b.Property(x => x.Total).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.TaxTotal).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.BaseTotal).HasPrecision(Money, SupplyAmounts.PriceScale);
            b.Property(x => x.CostCentre).HasMaxLength(60); b.Property(x => x.Category).HasMaxLength(60); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Origin).HasMaxLength(10);
            b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.ApprovedMatch).HasMaxLength(20); b.Property(x => x.OverrideReason).HasMaxLength(1000);
        });
        model.Entity<InvoiceLine>(b =>
        {
            b.ToTable("InvoiceLines", Schema, t => t.HasCheckConstraint("CK_InvoiceLine_Values", "\"LineNo\">0 AND \"Quantity\">0 AND \"UnitPrice\">=0 AND \"TaxAmount\">=0 AND \"Amount\">=0 AND (\"OrderLineNo\" IS NULL OR \"OrderLineNo\">0)"));
            b.HasKey(x => new { x.TenantId, x.InvoiceId, x.LineNo });
            b.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasConstraintName("FK_InvoiceLine_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Description).HasMaxLength(200); b.Property(x => x.Quantity).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.QuantityScale); b.Property(x => x.UnitPrice).HasPrecision(SupplyStorage.Quantity, SupplyAmounts.PriceScale);
            b.Property(x => x.TaxAmount).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.Amount).HasPrecision(Money, SupplyAmounts.PriceScale);
        });
        model.Entity<Payment>(b =>
        {
            b.ToTable("Payments", Schema, t => t.HasCheckConstraint("CK_Payment_Values", "\"Sequence\">0 AND \"Amount\"<>0 AND " + SupplyStorage.Currency("Currency") + " AND \"Method\" IN (" + In(FinancePolicy.PaymentMethods) + ") AND (\"ReversesId\" IS NULL)=(\"Amount\">0) AND (\"ReversesId\" IS NULL)=(\"Reason\" IS NULL) AND (\"Reason\" IS NULL OR length(\"Reason\")>=10)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.InvoiceId, x.Sequence }).IsUnique();
            b.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasConstraintName("FK_Payment_Invoice").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Payment>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReversesId }).HasConstraintName("FK_Payment_Reverses").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.ReversesId }).HasDatabaseName("UX_Payment_Reverses").IsUnique().HasFilter("\"ReversesId\" IS NOT NULL");
            b.Property(x => x.Amount).HasPrecision(Money, SupplyAmounts.PriceScale); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.Method).HasMaxLength(16); b.Property(x => x.Reference).HasMaxLength(100); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<FinanceEvent>(b =>
        {
            b.ToTable("FinanceEvents", Schema, t => t.HasCheckConstraint("CK_FinanceEvent_Subject", "\"Revision\">0 AND num_nonnulls(\"BudgetId\",\"InvoiceId\")=1 AND \"Action\" IN (" + In(EventActions) + ")")); b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<Budget>().WithMany().HasForeignKey(x => new { x.TenantId, x.BudgetId }).HasConstraintName("FK_FinanceEvent_Budget").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Invoice>().WithMany().HasForeignKey(x => new { x.TenantId, x.InvoiceId }).HasConstraintName("FK_FinanceEvent_Invoice").OnDelete(DeleteBehavior.Restrict);
            foreach (var name in new[] { nameof(FinanceEvent.BudgetId), nameof(FinanceEvent.InvoiceId) }) b.HasIndex("TenantId", name, "Revision").IsUnique().HasFilter($"\"{name}\" IS NOT NULL");
            b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text");
        });
        model.Entity<FinanceSettingSet>(b =>
        {
            b.ToTable("FinanceSettingSets", Schema, t => t.HasCheckConstraint("CK_FinanceSettingSet_State", "\"Revision\">0 AND \"State\" IN (" + In(CompanyRulePolicy.States) + ") AND (\"Provenance\"='UserDeclaredUnverified' OR \"Provenance\"='SyntheticUnverified' AND \"ApprovedBy\" IS NULL) AND " + NotAuthor +
                " AND (\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.Revision }).IsUnique();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.State }).IsUnique().HasFilter("\"State\" IN ('DRAFT','APPROVED')");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
            b.Property(x => x.ApprovalReason).HasMaxLength(1000); b.Property(x => x.EndReason).HasMaxLength(1000);
        });
        model.Entity<SupplierPortalLink>(b =>
        {
            b.ToTable("SupplierPortalLinks", Schema, t => t.HasCheckConstraint("CK_SupplierPortalLink_Values", "\"Revision\">0 AND \"TokenHash\" ~ '^[0-9a-f]{64}$' AND \"ExpiresAt\">\"CreatedAt\" AND (\"AllowQuotes\" OR \"AllowInvoices\") AND (\"RevokedBy\" IS NULL)=(\"RevokedAt\" IS NULL) AND (\"RevokedAt\" IS NULL)=(\"RevokeReason\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => x.TokenHash).IsUnique();
            b.HasOne<Supplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).HasConstraintName("FK_SupplierPortalLink_Supplier").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.TokenHash).HasMaxLength(64); b.Property(x => x.Note).HasMaxLength(500); b.Property(x => x.RevokeReason).HasMaxLength(1000);
        });
        model.Entity<SupplierPortalSubmission>(b =>
        {
            b.ToTable("SupplierPortalSubmissions", Schema, t => t.HasCheckConstraint("CK_SupplierPortalSubmission_Values", "\"Revision\">0 AND \"Kind\" IN (" + In(FinancePolicy.SubmissionKinds) + ") AND \"State\" IN (" + In(FinancePolicy.SubmissionStates) + ") AND " +
                "(\"Kind\"='QUOTE' AND \"RfqId\" IS NOT NULL AND \"OrderId\" IS NULL OR \"Kind\"='INVOICE' AND \"OrderId\" IS NOT NULL AND \"RfqId\" IS NULL) AND (\"State\"='RECEIVED')=(\"DecidedBy\" IS NULL) AND (\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"State\"='ACCEPTED')=(\"ResultId\" IS NOT NULL) AND (\"State\"<>'DECLINED' OR length(\"DecisionReason\")>=10)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.State, x.SubmittedAt });
            b.HasOne<SupplierPortalLink>().WithMany().HasForeignKey(x => new { x.TenantId, x.LinkId }).HasConstraintName("FK_SupplierPortalSubmission_Link").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Supplier>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupplierId }).HasConstraintName("FK_SupplierPortalSubmission_Supplier").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseRfq>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.RfqId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id }).HasConstraintName("FK_SupplierPortalSubmission_Rfq").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.OrderId }).HasPrincipalKey(o => new { o.TenantId, o.VesselId, o.Id }).HasConstraintName("FK_SupplierPortalSubmission_Order").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(10); b.Property(x => x.State).HasMaxLength(10); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Fingerprint).HasMaxLength(64); b.Property(x => x.DecisionReason).HasMaxLength(1000);
        });
    }

    private static string[] SettingFields(string before, string after) => (before, after) switch
    {
        ("DRAFT", "DRAFT") => ["ContentJson", "AuthorsJson", "ActorId", "SavedAt", "Provenance"],
        ("DRAFT", "APPROVED") => ["State", "ApprovedBy", "ApprovedAt", "ApprovalReason"],
        ("DRAFT", "WITHDRAWN") or ("APPROVED", "SUPERSEDED" or "WITHDRAWN") => ["State", "EndedBy", "EndedAt", "EndReason"],
        _ => []
    };
    private static (Type Head, Guid Id) HeadOf(object line) => line switch
    {
        BudgetLine l => (typeof(Budget), l.BudgetId), InvoiceLine l => (typeof(Invoice), l.InvoiceId), _ => throw new InvalidOperationException("Unknown finance line.")
    };
    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is Payment or FinanceEvent && e.State != EntityState.Added))
            throw new InvalidOperationException("Payments and finance history are immutable; record a reversal.");
        foreach (var e in changes.Where(e => e.Entity is IFinanceHead && e.State != EntityState.Added))
            if (e.State == EntityState.Deleted || !SupplyStorage.Advanced(e) || SupplyStorage.Changed(e, "Id", "VesselId", "Kind", "Number", "SeriesId", "VersionNo", "Origin", "SubmissionId", "CreatedBy"))
                throw new InvalidOperationException("The identity of a finance record is immutable; append one revision.");
        foreach (var e in changes.Where(e => e.Entity is BudgetLine or InvoiceLine))
        {
            var (type, id) = HeadOf(e.Entity); var head = changes.SingleOrDefault(h => h.Entity.GetType() == type && ((IFinanceHead)h.Entity).Id == id);
            if (head == null || head.State == EntityState.Modified && (string)head.Property("State").OriginalValue! != FinancePolicy.Draft) throw new InvalidOperationException("Finance lines change only with their draft.");
        }
        foreach (var e in changes.Where(e => e.Entity is FinanceSettingSet && e.State != EntityState.Added))
        {
            var allowed = SettingFields((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);
            if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name))) throw new InvalidOperationException("Approved finance settings are immutable; add a new version.");
        }
        // A link is revoked once and never brought back; what it pointed to and its hash never change.
        foreach (var e in changes.Where(e => e.Entity is SupplierPortalLink && e.State != EntityState.Added))
            if (e.State == EntityState.Deleted || !SupplyStorage.Advanced(e) || (DateTimeOffset?)e.Property("RevokedAt").OriginalValue != null || e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("RevokedBy" or "RevokedAt" or "RevokeReason" or "Revision" or "Version")))
                throw new InvalidOperationException("A supplier portal link is only revoked, once.");
        // What the supplier sent stays as it was sent; only the decision is added, once.
        foreach (var e in changes.Where(e => e.Entity is SupplierPortalSubmission && e.State != EntityState.Added))
            if (e.State == EntityState.Deleted || !SupplyStorage.Advanced(e) || (string)e.Property("State").OriginalValue! != FinancePolicy.Received || e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "DecidedBy" or "DecidedAt" or "DecisionReason" or "ResultId" or "Revision" or "Version")))
                throw new InvalidOperationException("A supplier portal submission is decided once and never changed.");
    }
}
