using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence;

// RAD-006 vessel identity history (Poseidon.Domain.VesselIdentityHistoryPolicy). Append-only, effective-dated declared entries
// (name, flag, registered owner, operator, MMSI, call sign) on the tenant's vessel definition, which carries the IMO number.
// Never updated or deleted (SaveChanges guard): a correction is a new entry that supersedes an older one of the same vessel and
// attribute (composite FK, so a correction can never point at another vessel's or tenant's entry). Declared, unverified data:
// no verification state exists here and nothing reads it for compliance, safety or planning decisions.
public sealed class VesselIdentityEntry : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public required string Attribute { get; set; }
    public required string Value { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public string? SourceReference { get; set; }
    public string? Note { get; set; }
    public Guid? SupersedesId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public Guid RecordedBy { get; set; }
}

public static class VesselIdentityHistoryStorage
{
    internal static void Configure(ModelBuilder model) => model.Entity<VesselIdentityEntry>(b =>
    {
        b.ToTable("VesselIdentityEntries", t =>
        {
            t.HasCheckConstraint("CK_VesselIdentityEntries_Attribute", "\"Attribute\" IN ('Name', 'Flag', 'RegisteredOwner', 'Operator', 'Mmsi', 'CallSign')");
            t.HasCheckConstraint("CK_VesselIdentityEntries_Value", "length(btrim(\"Value\")) BETWEEN 1 AND 200");
            t.HasCheckConstraint("CK_VesselIdentityEntries_Effective", "\"EffectiveFrom\" >= DATE '1850-01-01'");
            t.HasCheckConstraint("CK_VesselIdentityEntries_Supersedes", "\"SupersedesId\" IS NULL OR \"SupersedesId\" <> \"Id\"");
            t.HasCheckConstraint("CK_VesselIdentityEntries_CorrectionNote", "\"SupersedesId\" IS NULL OR \"Note\" IS NOT NULL");
        });
        b.HasKey(x => new { x.TenantId, x.Id });
        // Principal key for a correction: the superseded entry must belong to the same tenant, vessel and attribute.
        b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Attribute, x.Id }).HasName("AK_VesselIdentityEntries_Scope");
        b.Property(x => x.Attribute).HasMaxLength(24);
        b.Property(x => x.Value).HasMaxLength(200);
        b.Property(x => x.SourceReference).HasMaxLength(300);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.HasIndex(x => new { x.TenantId, x.VesselId, x.Attribute, x.EffectiveFrom }).HasDatabaseName("IX_VesselIdentityEntries_History");
        // One correction per entry: a superseded entry cannot be superseded twice (a later correction supersedes the correction).
        b.HasIndex(x => new { x.TenantId, x.SupersedesId }).IsUnique().HasFilter("\"SupersedesId\" IS NOT NULL").HasDatabaseName("IX_VesselIdentityEntries_Supersedes");
        b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_VesselIdentityEntries_Vessel").OnDelete(DeleteBehavior.Restrict);
        b.HasOne<VesselIdentityEntry>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.Attribute, x.SupersedesId })
            .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Attribute, x.Id }).HasConstraintName("FK_VesselIdentityEntries_Supersedes").OnDelete(DeleteBehavior.Restrict);
    });
}
