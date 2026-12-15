using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-12 suppliers and stock. The balance of an item at a location is the sum of its movements; no other table holds a quantity.
public sealed class Supplier : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    // Null: no usual currency was recorded; a quotation always names its own.
    public string? Currency { get; set; }
    public string CategoriesJson { get; set; } = "[]";
    public string ContactsJson { get; set; } = "[]";
    public string? Notes { get; set; }
    public string Status { get; set; } = SupplierPolicy.Active;
    public DateTimeOffset? StatusChangedAt { get; set; }
    public string? StatusReason { get; set; }
    // The version of the approved company list this supplier was taken from.
    public Guid? ListId { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class StockLocation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    // Null: ashore.
    public Guid? VesselId { get; set; }
    // The vessel, or the empty id ashore: a composite key with a null column would not bind a location to its own vessel.
    public Guid ScopeId { get => VesselId ?? Guid.Empty; private set { } }
    public Guid? ParentId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = SupplierPolicy.Active;
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
// The smallest and largest quantity the company wants of one item at one location. Null: not configured.
public sealed class StockLevel : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid LocationId { get; set; }
    public Guid ItemId { get; set; }
    public Guid? VesselId { get; set; }
    public decimal? Minimum { get; set; }
    public decimal? Maximum { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class StockMovement : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid? VesselId { get; set; }
    public Guid ScopeId { get => VesselId ?? Guid.Empty; private set { } }
    public Guid LocationId { get; set; }
    public Guid ItemId { get; set; }
    // 1, 2, 3 ... per item and location: two people can never both write the next movement of the same stock.
    public long Sequence { get; set; }
    public string Kind { get; set; } = "";
    public decimal Quantity { get; set; }
    // The running balance after this movement; the database refuses a negative one.
    public decimal BalanceAfter { get; set; }
    public string Unit { get; set; } = "";
    public string? Reason { get; set; }
    // Both sides of a transfer carry the same group.
    public Guid GroupId { get; set; }
    public Guid? WorkOrderId { get; set; }
    public Guid? ReceiptId { get; set; }
    public int? ReceiptLineNo { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
// A person said that this critical spare is this catalog part. From then on its stock is the stock of the ledger.
public sealed class CriticalSpareStockLink : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid SpareId { get; set; }
    public Guid ItemId { get; set; }
    public Guid LinkedBy { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
}

public static class SupplyStorage
{
    public const string Schema = "supply";
    internal static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    internal static string Currency(string column) => $"\"{column}\" ~ '^[A-Z]{{3}}$'";
    internal const int Quantity = 14, Wide = 28;
    private const string Scoped = "\"ScopeId\"=COALESCE(\"VesselId\",'00000000-0000-0000-0000-000000000000'::uuid)";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<Supplier>(b =>
        {
            b.ToTable("Suppliers", Schema, t => t.HasCheckConstraint("CK_Supplier_State", "\"Revision\">0 AND \"Status\" IN (" + In(SupplierPolicy.Statuses) + ") AND (\"Status\"='Active' OR length(\"StatusReason\")>=10) AND " +
                "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\"))>0 AND (\"Currency\" IS NULL OR " + Currency("Currency") + ")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.ListId }).HasConstraintName("FK_Supplier_List").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Currency).HasMaxLength(3); b.Property(x => x.CategoriesJson).HasColumnType("text");
            b.Property(x => x.ContactsJson).HasColumnType("text"); b.Property(x => x.Notes).HasMaxLength(1000); b.Property(x => x.Status).HasMaxLength(16); b.Property(x => x.StatusReason).HasMaxLength(1000);
        });
        model.Entity<StockLocation>(b =>
        {
            b.ToTable("StockLocations", Schema, t => t.HasCheckConstraint("CK_StockLocation_State", "\"Revision\">0 AND \"Status\" IN (" + In(SupplierPolicy.Statuses) + ") AND \"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\"))>0 AND " +
                "(\"ParentId\" IS NULL OR \"ParentId\"<>\"Id\") AND " + Scoped));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.ScopeId, x.Id }).HasName("AK_StockLocation_Scope"); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_StockLocation_Vessel");
            // A location lies in a location of the same vessel, or both are ashore.
            b.HasOne<StockLocation>().WithMany().HasForeignKey(x => new { x.TenantId, x.ScopeId, x.ParentId }).HasPrincipalKey(x => new { x.TenantId, x.ScopeId, x.Id }).HasConstraintName("FK_StockLocation_Parent").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.ScopeId, x.Code }).IsUnique();
            b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Status).HasMaxLength(16);
        });
        model.Entity<StockLevel>(b =>
        {
            b.ToTable("StockLevels", Schema, t => t.HasCheckConstraint("CK_StockLevel_Values", "\"Revision\">0 AND (\"Minimum\" IS NULL OR \"Minimum\">=0) AND (\"Maximum\" IS NULL OR \"Maximum\">=0) AND (\"Minimum\" IS NULL OR \"Maximum\" IS NULL OR \"Maximum\">=\"Minimum\")"));
            b.HasKey(x => new { x.TenantId, x.LocationId, x.ItemId }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<StockLocation>().WithMany().HasForeignKey(x => new { x.TenantId, x.LocationId }).HasConstraintName("FK_StockLevel_Location").OnDelete(DeleteBehavior.Restrict);
            OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_StockLevel_Vessel");
            OfItem(b, x => new { x.TenantId, x.ItemId }, "FK_StockLevel_Item");
            b.Property(x => x.Minimum).HasPrecision(Quantity, SupplyAmounts.QuantityScale); b.Property(x => x.Maximum).HasPrecision(Quantity, SupplyAmounts.QuantityScale);
        });
        model.Entity<StockMovement>(b =>
        {
            b.ToTable("StockMovements", Schema, t =>
            {
                t.HasCheckConstraint("CK_StockMovement_Kind", "\"Sequence\">0 AND \"BalanceAfter\">=0 AND " + Scoped + " AND (\"Kind\" IN ('RECEIPT','TRANSFER_IN') AND \"Quantity\">0 OR \"Kind\" IN ('ISSUE','TRANSFER_OUT') AND \"Quantity\"<0 OR \"Kind\"='ADJUSTMENT' AND \"Quantity\"<>0 OR \"Kind\"='STOCKTAKE')");
                t.HasCheckConstraint("CK_StockMovement_Reason", "(\"Kind\"<>'ADJUSTMENT' OR length(\"Reason\")>=10) AND (\"Kind\"='RECEIPT')=(\"ReceiptId\" IS NOT NULL) AND (\"ReceiptId\" IS NULL)=(\"ReceiptLineNo\" IS NULL) AND (\"WorkOrderId\" IS NULL OR \"Kind\"='ISSUE' AND \"VesselId\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasOne<StockLocation>().WithMany().HasForeignKey(x => new { x.TenantId, x.ScopeId, x.LocationId }).HasPrincipalKey(x => new { x.TenantId, x.ScopeId, x.Id }).HasConstraintName("FK_StockMovement_Location").OnDelete(DeleteBehavior.Restrict);
            OfVessel(b, x => new { x.TenantId, x.VesselId }, "FK_StockMovement_Vessel");
            b.HasOne<WorkOrder>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.WorkOrderId }).HasPrincipalKey(w => new { w.TenantId, w.VesselId, w.Id }).HasConstraintName("FK_StockMovement_WorkOrder").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<GoodsReceiptLine>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReceiptId, x.ReceiptLineNo }).HasPrincipalKey(r => new { r.TenantId, r.ReceiptId, r.LineNo }).HasConstraintName("FK_StockMovement_Receipt").OnDelete(DeleteBehavior.Restrict);
            OfItem(b, x => new { x.TenantId, x.ItemId }, "FK_StockMovement_Item");
            b.HasIndex(x => new { x.TenantId, x.LocationId, x.ItemId, x.Sequence }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.GroupId });
            // A receipt line is put into stock once.
            b.HasIndex(x => new { x.TenantId, x.ReceiptId, x.ReceiptLineNo }).IsUnique().HasFilter("\"ReceiptId\" IS NOT NULL");
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Unit).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.Quantity).HasPrecision(Quantity, SupplyAmounts.QuantityScale); b.Property(x => x.BalanceAfter).HasPrecision(Quantity, SupplyAmounts.QuantityScale);
        });
        model.Entity<CriticalSpareStockLink>(b =>
        {
            b.ToTable("CriticalSpareStockLinks", Schema); b.HasKey(x => new { x.TenantId, x.SpareId });
            b.HasOne<CriticalSpare>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.SpareId }).HasPrincipalKey(s => new { s.TenantId, s.VesselId, s.Id }).HasConstraintName("FK_CriticalSpareStockLink_Spare").OnDelete(DeleteBehavior.Restrict);
            OfItem(b, x => new { x.TenantId, x.ItemId }, "FK_CriticalSpareStockLink_Item");
            // One part aboard is the stock of one critical spare.
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.ItemId }).IsUnique();
        });
    }
    internal static void OfItem<T>(EntityTypeBuilder<T> b, System.Linq.Expressions.Expression<Func<T, object?>> key, string name) where T : class =>
        b.HasOne<PartCatalogItem>().WithMany().HasForeignKey(key).HasConstraintName(name).OnDelete(DeleteBehavior.Restrict);
    internal static void OfVessel<T>(EntityTypeBuilder<T> b, System.Linq.Expressions.Expression<Func<T, object?>> key, string name) where T : class =>
        b.HasOne<Vessel>().WithMany().HasForeignKey(key).HasPrincipalKey(v => new { v.TenantId, v.Id }).HasConstraintName(name).OnDelete(DeleteBehavior.Restrict);

    internal static bool Changed(EntityEntry e, params string[] fixedNames) => e.Properties.Any(p => fixedNames.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue));
    internal static bool Advanced(EntityEntry e) => (long)e.Property("Revision").CurrentValue! == (long)e.Property("Revision").OriginalValue! + 1;
    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is StockMovement or CriticalSpareStockLink && e.State != EntityState.Added)) throw new InvalidOperationException("Stock movements are immutable; post a correcting movement.");
        if (changes.Any(e => e.Entity is Supplier or StockLocation or StockLevel && (e.State == EntityState.Deleted || e.State == EntityState.Modified && (!Advanced(e) || Changed(e, "Id", "VesselId", "LocationId", "ItemId", "ListId")))))
            throw new InvalidOperationException("Suppliers, stock locations and stock limits are kept; change one revision.");
        PurchaseStorage.Guard(changes);
    }
}
