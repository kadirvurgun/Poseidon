using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// One revision of a company rule of one kind. The text can change only while it is a draft; an approved revision is kept as it was used.
public sealed class CompanyRule : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = "";
    public long Revision { get; set; } = 1;
    public string State { get; set; } = CompanyRulePolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // Everybody who saved this draft (sorted GUID JSON); none of them approves it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? ApprovalReason { get; set; }
    // SYSADMIN-02: true when the tenant's system administrator approved its own work (SystemAdministratorSelfApproval); set only with the approval.
    public bool SelfApproved { get; set; }
    // Withdrawn by a person, or replaced by the approval of a newer revision.
    public Guid? EndedBy { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public string? EndReason { get; set; }
    public uint Version { get; set; }
}

internal static class CompanyRuleStorage
{
    internal static void Configure(ModelBuilder model) => model.Entity<CompanyRule>(b =>
    {
        b.ToTable("CompanyRules", ParameterStorage.Schema, t => t.HasCheckConstraint("CK_CompanyRule_State",
            $"\"Revision\">0 AND \"Kind\" IN ({string.Join(',', CompanyRulePolicy.Kinds.Select(k => "'" + k + "'"))}) AND \"State\" IN ('DRAFT','APPROVED','SUPERSEDED','WITHDRAWN') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
            "(\"ApprovedBy\" IS NULL)=(\"ApprovedAt\" IS NULL) AND (\"ApprovedBy\" IS NULL)=(\"ApprovalReason\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndedAt\" IS NULL) AND (\"EndedBy\" IS NULL)=(\"EndReason\" IS NULL) AND " +
            "(\"State\" NOT IN ('APPROVED','SUPERSEDED') OR \"ApprovedBy\" IS NOT NULL) AND (\"State\"<>'DRAFT' OR \"ApprovedBy\" IS NULL) AND (\"State\" IN ('SUPERSEDED','WITHDRAWN'))=(\"EndedBy\" IS NOT NULL) AND " +
            "(\"ApprovedBy\" IS NULL OR (position(\"ApprovedBy\"::text in \"AuthorsJson\")=0 OR \"SelfApproved\") AND \"ApprovedBy\"<>'00000000-0000-0000-0000-000000000000'::uuid) AND " +
            "(NOT \"SelfApproved\" OR \"ApprovedBy\" IS NOT NULL)"));
        b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
        b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(r => new { r.TenantId, r.Kind, r.Revision }).IsUnique();
        // One open draft and one approved revision per kind.
        b.HasIndex(r => new { r.TenantId, r.Kind, r.State }).IsUnique().HasFilter("\"State\" IN ('DRAFT','APPROVED')");
        b.Property(r => r.Kind).HasMaxLength(40); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64);
        b.Property(r => r.AuthorsJson).HasColumnType("text"); b.Property(r => r.Provenance).HasMaxLength(32); b.Property(r => r.ApprovalReason).HasMaxLength(1000); b.Property(r => r.EndReason).HasMaxLength(1000);
    });

    private static string[] Allowed(string before, string after) => (before, after) switch
    {
        ("DRAFT", "DRAFT") => ["ContentJson", "Hash", "AuthorsJson", "ActorId", "SavedAt", "Provenance"],
        ("DRAFT", "APPROVED") => ["State", "ApprovedBy", "ApprovedAt", "ApprovalReason", "SelfApproved"],
        ("DRAFT", "WITHDRAWN") or ("APPROVED", "SUPERSEDED" or "WITHDRAWN") => ["State", "EndedBy", "EndedAt", "EndReason"],
        _ => []
    };
    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        foreach (var e in changes.Where(e => e.Entity is CompanyRule && e.State != EntityState.Added))
        {
            var allowed = Allowed((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);
            if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name)))
                throw new InvalidOperationException("Approved company rules are immutable; add a new revision.");
        }
    }
}
