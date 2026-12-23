using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-06. A certificate the person declared about the own person. It is a DRAFT declaration and never a Credential: nothing that decides
// eligibility, manning or readiness reads this table. VERIFIED records the review of another person; it is not a register entry.
public sealed class CrewCredentialDraft : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    // The account that uploaded it; a draft is withdrawn only by that account while it is still linked to the person.
    public Guid AccountId { get; set; }
    public string CertificateType { get; set; } = "";
    public string? CertificateNumber { get; set; }
    public string? Issuer { get; set; }
    public DateOnly? IssueDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string State { get; set; } = CrewSelfServicePolicy.Draft;
    public Guid? ReviewedBy { get; set; }
    public Guid? ReviewerPersonId { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// The document of a draft: the same quarantine, scan and object store as every secure file; only CleanTransport has readable bytes.
public sealed class CrewCredentialDraftFile : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid DraftId { get; set; }
    public Guid ActorId { get; set; }
    public required string Mime { get; set; }
    public long Length { get; set; }
    public required string Checksum { get; set; }
    public string State { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; }
    public string? StorageReference { get; set; }
    public string? ProviderVersion { get; set; }
    public string? ProviderETag { get; set; }
    public string? RetentionReference { get; set; }
    public string? ScannerReference { get; set; }
    public DateTimeOffset? ScannedAt { get; set; }
    public uint Version { get; set; }
}

// A request of the person to HR to correct personal data. HR changes the data on its own screens; answering the request changes nothing.
public sealed class CrewCorrectionRequest : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public Guid AccountId { get; set; }
    public string Field { get; set; } = "OTHER";
    public string Requested { get; set; } = "";
    public string State { get; set; } = CrewSelfServicePolicy.Open;
    public Guid? DecidedBy { get; set; }
    public string? DecisionNote { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// NP-09. Which starter proposal (code and catalog version) a tenant draft was copied from, by whom and when. Append-only.
public sealed class RiskStarterCopy : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string StarterCode { get; set; } = "";
    public string StarterVersion { get; set; } = "";
    public string TargetKind { get; set; } = RiskStarterCatalog.Method;
    public Guid TargetId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset CopiedAt { get; set; }
}

internal static class CrewSelfServiceStorage
{
    private static readonly string[] FileOutcome = ["State", "Version", "ProviderVersion", "ProviderETag", "RetentionReference", "ScannerReference", "ScannedAt"];
    private static readonly string[] FileStates = ["Pending", "Receiving", "CleanTransport", "Abandoned"];
    private static readonly string[] DraftDecision = ["State", "ReviewedBy", "ReviewerPersonId", "ReviewReason", "ReviewedAt", "SavedAt", "Revision", "Version"];
    private static readonly string[] RequestDecision = ["State", "DecidedBy", "DecisionNote", "DecidedAt", "Revision", "Version"];
    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";
    private static bool Others(EntityEntry e, string[] allowed) => e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name));
    private static bool NextRevision(EntityEntry e) => (long)e.Property("Revision").CurrentValue! == (long)e.Property("Revision").OriginalValue! + 1;

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RiskStarterCopy && e.State != EntityState.Added)) throw new InvalidOperationException("A starter copy record is immutable.");
        foreach (var e in changes)
        {
            // A draft leaves DRAFT once (reviewed or withdrawn); its declared fields never change.
            if (e.Entity is CrewCredentialDraft && (e.State == EntityState.Deleted || e.State == EntityState.Added && (string)e.Property("State").CurrentValue! != CrewSelfServicePolicy.Draft ||
                e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue! != CrewSelfServicePolicy.Draft || Others(e, DraftDecision) || !NextRevision(e))))
                throw new InvalidOperationException("A certificate draft is decided once and its declaration is immutable.");
            if (e.Entity is CrewCorrectionRequest && (e.State == EntityState.Deleted || e.State == EntityState.Added && (string)e.Property("State").CurrentValue! != CrewSelfServicePolicy.Open ||
                e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue! != CrewSelfServicePolicy.Open || Others(e, RequestDecision) || !NextRevision(e))))
                throw new InvalidOperationException("A correction request is answered once and its text is immutable.");
            if (e.Entity is CrewCredentialDraftFile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!) switch
                {
                    ("Pending", "Receiving") or ("Pending", "Abandoned") or ("Receiving", "Abandoned") => e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Version")),
                    ("Receiving", "CleanTransport") => Others(e, FileOutcome),
                    _ => true
                }))
                throw new InvalidOperationException("Certificate draft files are immutable; upload a new draft.");
        }
    }

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CrewCredentialDraft>(b => {
            b.ToTable("CredentialDrafts", "crew", t => t.HasCheckConstraint("CK_CrewCredentialDraft", "\"Revision\" > 0 AND " + In("State", CrewSelfServicePolicy.DraftStates) +
                " AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ExpiryDate\" IS NULL OR \"IssueDate\" IS NULL OR \"ExpiryDate\" >= \"IssueDate\")" +
                " AND (\"State\" IN ('VERIFIED','REJECTED')) = (\"ReviewedBy\" IS NOT NULL AND \"ReviewerPersonId\" IS NOT NULL AND \"ReviewedAt\" IS NOT NULL AND char_length(\"ReviewReason\") >= 10)" +
                " AND (\"ReviewerPersonId\" IS NULL OR \"ReviewerPersonId\" <> \"PersonId\") AND (\"ReviewedBy\" IS NULL OR \"ReviewedBy\" <> \"AccountId\")" +
                " AND (\"Provenance\" <> 'SyntheticUnverified' OR \"State\" IN ('DRAFT','WITHDRAWN'))"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.PersonId, x.CreatedAt }); b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.ReviewerPersonId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.CertificateType).HasMaxLength(120); b.Property(x => x.CertificateNumber).HasMaxLength(64); b.Property(x => x.Issuer).HasMaxLength(200);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReviewReason).HasMaxLength(1000); b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewCredentialDraftFile>(b => {
            b.ToTable("CredentialDraftFiles", "crew", t => t.HasCheckConstraint("CK_CrewCredentialDraftFile", In("State", FileStates) + " AND \"Length\" > 0 AND " +
                "(\"State\" = 'CleanTransport') = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.DraftId }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
            b.HasOne<CrewCredentialDraft>().WithMany().HasForeignKey(x => new { x.TenantId, x.DraftId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Mime).HasMaxLength(32); b.Property(x => x.Checksum).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.StorageReference).HasMaxLength(64);
            b.Property(x => x.ProviderVersion).HasMaxLength(1024); b.Property(x => x.ProviderETag).HasMaxLength(256); b.Property(x => x.RetentionReference).HasMaxLength(64); b.Property(x => x.ScannerReference).HasMaxLength(64);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CrewCorrectionRequest>(b => {
            b.ToTable("CorrectionRequests", "crew", t => t.HasCheckConstraint("CK_CrewCorrectionRequest", "\"Revision\" > 0 AND " + In("State", CrewSelfServicePolicy.RequestStates) + " AND " +
                In("Field", CrewSelfServicePolicy.CorrectionFields) + " AND char_length(\"Requested\") >= 3 AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified')" +
                " AND (\"State\" IN ('DONE','DECLINED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND char_length(\"DecisionNote\") >= 10) AND (\"DecidedBy\" IS NULL OR \"DecidedBy\" <> \"AccountId\")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.PersonId, x.CreatedAt }); b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Field).HasMaxLength(24); b.Property(x => x.Requested).HasMaxLength(1000); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.DecisionNote).HasMaxLength(1000);
            b.Property(x => x.Provenance).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<RiskStarterCopy>(b => {
            b.ToTable("RiskStarterCopies", "hse", t => t.HasCheckConstraint("CK_RiskStarterCopy", "\"TargetKind\" IN ('METHOD','TEMPLATE')"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.TargetKind, x.TargetId }).IsUnique();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.StarterCode).HasMaxLength(40); b.Property(x => x.StarterVersion).HasMaxLength(40); b.Property(x => x.TargetKind).HasMaxLength(16);
        });
    }
}
