using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// MD-02 tenant classification catalogs (Poseidon.Domain.FleetClassificationPolicy). Code is unique per tenant (stored
// upper-case); a definition is retired (status, when, why), and deleted only while no vessel references it (FK Restrict).
public interface IFleetClassification : ITenantEntity
{
    Guid Id { get; }
    string Code { get; set; }
    string Name { get; set; }
    string Status { get; set; }
    DateTimeOffset? StatusChangedAt { get; set; }
    string? StatusReason { get; set; }
    uint Version { get; set; }
}

public sealed class FleetGroup : IFleetClassification
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    // UXF-02: optional English wording of the name; null = not recorded.
    public string? NameEn { get; set; }
    public string? Description { get; set; }
    // UXF-08: optional English wording of the description; null = not recorded.
    public string? DescriptionEn { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset? StatusChangedAt { get; set; }
    public string? StatusReason { get; set; }
    public uint Version { get; set; }
}

// The tenant's vessel type catalog used to classify and filter the fleet. It is not the regulatory profile's ShipType
// (a declared particular of RegulatoryDraftContent), which stays the source for applicability and is never overwritten.
public sealed class VesselType : IFleetClassification
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? NameEn { get; set; }
    public VesselKind Kind { get; set; }
    public string Status { get; set; } = "Active";
    public DateTimeOffset? StatusChangedAt { get; set; }
    public string? StatusReason { get; set; }
    public uint Version { get; set; }
}

public static class FleetClassificationStorage
{
    public static readonly string[] Statuses = ["Active", "Retired"];

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<FleetGroup>(b =>
        {
            b.ToTable("FleetGroups", t =>
            {
                t.HasCheckConstraint("CK_FleetGroups_Status", "\"Status\" IN ('Active', 'Retired')");
                t.HasCheckConstraint("CK_FleetGroups_Retirement", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                t.HasCheckConstraint("CK_FleetGroups_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 120");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_FleetGroups_Code");
            b.Property(x => x.Code).HasMaxLength(40);
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.NameEn).HasMaxLength(120);
            b.Property(x => x.Description).HasMaxLength(500);
            b.Property(x => x.DescriptionEn).HasMaxLength(500);
            b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
            b.Property(x => x.StatusReason).HasMaxLength(500);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_FleetGroups_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<VesselType>(b =>
        {
            b.ToTable("VesselTypes", t =>
            {
                t.HasCheckConstraint("CK_VesselTypes_Status", "\"Status\" IN ('Active', 'Retired')");
                t.HasCheckConstraint("CK_VesselTypes_Kind", "\"Kind\" IN ('Ship', 'Tug')");
                t.HasCheckConstraint("CK_VesselTypes_Retirement", "\"Status\" = 'Active' OR (\"StatusChangedAt\" IS NOT NULL AND \"StatusReason\" IS NOT NULL)");
                t.HasCheckConstraint("CK_VesselTypes_Text", "\"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 120");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            // Principal of the vessel's (TenantId, VesselTypeId, Kind) reference: a ship can only carry a ship type.
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.Kind }).HasName("AK_VesselTypes_Kind");
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasDatabaseName("IX_VesselTypes_Code");
            b.Property(x => x.Code).HasMaxLength(40);
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.NameEn).HasMaxLength(120);
            b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16);
            b.Property(x => x.Status).HasMaxLength(16).HasDefaultValue("Active");
            b.Property(x => x.StatusReason).HasMaxLength(500);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_VesselTypes_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Vessel>(b =>
        {
            b.HasOne<FleetGroup>().WithMany().HasForeignKey(x => new { x.TenantId, x.FleetGroupId })
                .HasConstraintName("FK_Vessels_FleetGroup").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.FleetGroupId }).HasDatabaseName("IX_Vessels_FleetGroup");
            b.HasOne<VesselType>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselTypeId, x.Kind })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.Kind }).HasConstraintName("FK_Vessels_VesselType").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.VesselTypeId, x.Kind }).HasDatabaseName("IX_Vessels_VesselType");
        });
    }
}
