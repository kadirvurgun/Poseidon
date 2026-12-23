using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// OFF-09: one revision of the tenant's offline policy setting (all catalog modules in one content). PROPOSED by one person, APPROVED or
// REJECTED by a different person, WITHDRAWN by the proposer. Only the APPROVED revision restricts the operator policies; a newer approval
// SUPERSEDES the previous one. The content never changes after the proposal; rows are never deleted.
public sealed class OfflinePolicySetting : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = OfflinePolicySettingsPolicy.Proposed;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ProposedBy { get; set; }
    public DateTimeOffset ProposedAt { get; set; }
    public string ProposalReason { get; set; } = "";
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}

public static class OfflinePolicySettingStorage
{
    private static string In(IEnumerable<string> values) => string.Join(',', values.Select(v => "'" + v + "'"));

    public static void Configure(ModelBuilder model)
    {
        model.Entity<OfflinePolicySetting>(b =>
        {
            b.ToTable("PolicySettings", "offline", t => t.HasCheckConstraint("CK_OfflinePolicySetting_State",
                $"\"Revision\">0 AND \"State\" IN ({In(OfflinePolicySettingsPolicy.States)}) AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"DecidedBy\" IS NULL)=(\"DecidedAt\" IS NULL) AND (\"DecidedBy\" IS NULL)=(\"DecisionReason\" IS NULL) AND " +
                "(\"State\"='PROPOSED')=(\"DecidedBy\" IS NULL) AND (\"State\"='SUPERSEDED')=(\"SupersededAt\" IS NOT NULL) AND " +
                // Maker-checker in the database too: an approval or rejection is never recorded by the proposer; a withdrawal only by the proposer.
                "(\"State\" NOT IN ('APPROVED','SUPERSEDED','REJECTED') OR \"DecidedBy\"<>\"ProposedBy\") AND (\"State\"<>'WITHDRAWN' OR \"DecidedBy\"=\"ProposedBy\") AND " +
                "\"ProposedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.Revision }).IsUnique();
            // One open proposal and one approved revision per tenant.
            b.HasIndex(r => new { r.TenantId, r.State }).IsUnique().HasFilter("\"State\" IN ('PROPOSED','APPROVED')").HasDatabaseName("IX_OfflinePolicySetting_OneOpen");
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64);
            b.Property(r => r.ProposalReason).HasMaxLength(1000); b.Property(r => r.DecisionReason).HasMaxLength(1000); b.Property(r => r.Provenance).HasMaxLength(32);
        });
    }

    private static string[] Allowed(string before, string after) => (before, after) switch
    {
        ("PROPOSED", "APPROVED") or ("PROPOSED", "REJECTED") or ("PROPOSED", "WITHDRAWN") => ["State", "DecidedBy", "DecidedAt", "DecisionReason"],
        ("APPROVED", "SUPERSEDED") => ["State", "SupersededAt"],
        _ => []
    };

    // Called by PoseidonDbContext before audit projection; the content and the decision are history and never rewritten or deleted.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes.Where(e => e.Entity is OfflinePolicySetting && e.State != EntityState.Added))
        {
            var allowed = Allowed((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);
            if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name)))
                throw new InvalidOperationException("Offline policy setting revisions are immutable; propose a new revision.");
        }
    }
}
