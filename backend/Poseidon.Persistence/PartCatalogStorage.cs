using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// MD-04 tenant part catalog (Poseidon.Domain.PartCatalogPolicy). Tenant scoped master data, not vessel scoped: code unique
// per tenant (stored upper-case), deactivated (status, when, why) rather than deleted once anything references it. Nothing
// references a catalog part yet; when a later package links spares, requisitions or plans to it, that link must be added to
// the delete reference check (PartCatalogEndpoints.Referenced) and be a RESTRICT foreign key.
// MD-03/MD-04: a part names the equipment type it belongs to by the tenant catalog (EquipmentTypeId, tenant-composite RESTRICT foreign
// key, EquipmentTypePolicy.ResolveLink). EquipmentType keeps the text: the linked type's name, or - unlinked - the free text recorded
// before the catalog (review required, never silently re-typed).
public sealed class PartCatalogItem : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    // UXF-08: optional English wording of the name and the notes; null = not recorded.
    public string? NameEn { get; set; }
    public string? NotesEn { get; set; }
    public string? Maker { get; set; }
    public string? MakerPartNumber { get; set; }
    public required string Unit { get; set; }
    public string? EquipmentType { get; set; }
    public Guid? EquipmentTypeId { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset? StatusChangedAt { get; set; }
    public string? StatusReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public static class PartCatalogStorage
{
    public static readonly string[] Statuses = ["Active", "Inactive"];

    internal static void Configure(ModelBuilder model) => model.Entity<PartCatalogItem>(b =>
    {
        b.ToTable("PartCatalogItems", t =>
        {
            t.HasCheckConstraint("CK_PartCatalogItems_Status", "\"Status\" IN ('Active', 'Inactive')");
            t.HasCheckConstraint("CK_PartCatalogItems_Inactive", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
            t.HasCheckConstraint("CK_PartCatalogItems_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200 AND length(btrim(\"Unit\")) BETWEEN 1 AND 16");
            t.HasCheckConstraint("CK_PartCatalogItems_Revision", "\"Revision\" >= 1");
        });
        b.HasKey(x => new { x.TenantId, x.Id });
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_PartCatalogItems_Code");
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Maker).HasMaxLength(120);
        b.Property(x => x.MakerPartNumber).HasMaxLength(80);
        b.Property(x => x.Unit).HasMaxLength(16);
        // 200 = EquipmentTypePolicy.NameLimit: a linked part stores its type's name.
        b.Property(x => x.EquipmentType).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.NameEn).HasMaxLength(200);
        b.Property(x => x.NotesEn).HasMaxLength(1000);
        b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
        b.Property(x => x.StatusReason).HasMaxLength(500);
        b.Property(x => x.Version).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_PartCatalogItems_Tenant").OnDelete(DeleteBehavior.Restrict);
        // A type of another tenant cannot be referenced and a used type cannot be deleted, only deactivated.
        b.HasOne<EquipmentType>().WithMany().HasForeignKey(x => new { x.TenantId, x.EquipmentTypeId })
            .HasConstraintName("FK_PartCatalogItems_EquipmentType").OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.EquipmentTypeId }).HasDatabaseName("IX_PartCatalogItems_EquipmentType");
    });
}
