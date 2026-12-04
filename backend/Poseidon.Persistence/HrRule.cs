using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// OPEN-HR. One version of one company-defined HR setting. An approved version is never edited; a change is a new version that
// starts later, and another person approves it. The content is a closed object per kind and is validated in the domain.
public sealed class HrRuleSet : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid SeriesId { get; set; }
    public int RevisionNo { get; set; } = 1;
    public Guid LegalEntityId { get; set; }
    public required string Kind { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    // Written only when the series is retired: the last day on which it still governs.
    public DateOnly? EffectiveTo { get; set; }
    public required string Content { get; set; }
    public string State { get; set; } = "Draft";
    public string[] Authors { get; set; } = [];
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class HrRuleStorage
{
    private static readonly string[] Lifecycle = ["State", "Revision", "Version"], Editable = ["Name", "EffectiveFrom", "Content", "Authors", "ApprovedBy", "ApprovedAt"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is HrRuleSet && e.State == EntityState.Deleted)) throw new InvalidOperationException("HR settings are retained; cancel or retire them.");
        if (changes.Any(e => e.Entity is HrRuleSet && e.State == EntityState.Modified && !((string)e.Property("State").OriginalValue! switch {
                "Draft" => e.Properties.All(p => !p.IsModified || Lifecycle.Contains(p.Metadata.Name) || Editable.Contains(p.Metadata.Name)) &&
                    HrAuthorship.Kept((string[])e.Property("Authors").OriginalValue!, (string[])e.Property("Authors").CurrentValue!),
                "Active" => e.Properties.All(p => !p.IsModified || Lifecycle.Contains(p.Metadata.Name) || p.Metadata.Name == "EffectiveTo"),
                _ => false })))
            throw new InvalidOperationException("Approved HR settings are immutable; append a new version.");
    }

    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(x => $"'{x}'"));

    internal static void Configure(ModelBuilder model) => model.Entity<HrRuleSet>(b => {
        b.ToTable("RuleSets", HrStorage.Schema, t => {
            t.HasCheckConstraint("CK_HrRuleSet", $"\"Kind\" IN ({In(HrRulePolicy.Kinds)}) AND \"State\" IN ({In(HrRulePolicy.States)}) AND \"RevisionNo\" > 0 AND (\"EffectiveTo\" IS NULL) = (\"State\" <> 'Retired')");
            t.HasCheckConstraint("CK_HrRuleSet_Approval", $"cardinality(\"Authors\") > 0 AND (\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL OR NOT (\"ApprovedBy\" = ANY (\"Authors\"))) AND " +
                $"(\"State\" IN ({In(HrRulePolicy.ApprovedStates)})) = (\"ApprovedBy\" IS NOT NULL)");
        });
        b.HasKey(x => new { x.TenantId, x.Id });
        b.HasAlternateKey(x => new { x.TenantId, x.Id, x.LegalEntityId });
        b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.LegalEntityId }).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.TenantId, x.LegalEntityId, x.Kind, x.Code }).IsUnique().HasFilter("\"RevisionNo\" = 1 AND \"State\" <> 'Cancelled'");
        b.HasIndex(x => new { x.TenantId, x.SeriesId, x.RevisionNo }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.SeriesId, x.State }).IsUnique().HasFilter("\"State\" IN ('Draft','Active')");
        b.Property(x => x.Kind).HasMaxLength(32); b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.Name).HasMaxLength(200); b.Property(x => x.Content).HasMaxLength(HrRulePolicy.MaxContent);
        b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.CreatedBy).HasMaxLength(200); b.Property(x => x.ApprovedBy).HasMaxLength(200);
        b.Property(x => x.Version).IsRowVersion();
    });
}
