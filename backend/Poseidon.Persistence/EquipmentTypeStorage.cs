using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// MD-03 tenant equipment type catalog (Poseidon.Domain.EquipmentTypePolicy). Tenant scoped master data, not vessel scoped: code unique
// per tenant (stored upper-case) and fixed once created; deactivated (status, when, why) rather than deleted once an equipment record
// references it. Category and description are optional texts; a blank category stays null ("not recorded"), never a default group.
public sealed class EquipmentType : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    // UXF-02: optional English wording of the name; null = not recorded.
    public string? NameEn { get; set; }
    public string? Category { get; set; }
    public string? Description { get; set; }
    // UXF-08: optional English wording of the description; null = not recorded.
    public string? DescriptionEn { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset? StatusChangedAt { get; set; }
    public string? StatusReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public static class EquipmentTypeStorage
{
    public static readonly string[] Statuses = ["Active", "Inactive"];

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<EquipmentType>(b =>
        {
            b.ToTable("EquipmentTypes", "core", t =>
            {
                t.HasCheckConstraint("CK_EquipmentTypes_Status", "\"Status\" IN ('Active', 'Inactive')");
                t.HasCheckConstraint("CK_EquipmentTypes_Inactive", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                t.HasCheckConstraint("CK_EquipmentTypes_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200");
                t.HasCheckConstraint("CK_EquipmentTypes_Revision", "\"Revision\" >= 1");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_EquipmentTypes_Code");
            b.Property(x => x.Code).HasMaxLength(40);
            b.Property(x => x.Name).HasMaxLength(200);
            b.Property(x => x.NameEn).HasMaxLength(200);
            b.Property(x => x.Category).HasMaxLength(100);
            b.Property(x => x.Description).HasMaxLength(1000);
            b.Property(x => x.DescriptionEn).HasMaxLength(1000);
            b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
            b.Property(x => x.StatusReason).HasMaxLength(500);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_EquipmentTypes_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        // An equipment record references its type by a tenant-composite RESTRICT foreign key (the MD-02 vessel classification pattern):
        // a type of another tenant cannot be referenced and a used type cannot be deleted, only deactivated.
        model.Entity<Asset>(b =>
        {
            b.HasOne<EquipmentType>().WithMany().HasForeignKey(x => new { x.TenantId, x.EquipmentTypeId })
                .HasConstraintName("FK_Assets_EquipmentType").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.EquipmentTypeId }).HasDatabaseName("IX_Assets_EquipmentType");
        });
    }
}
