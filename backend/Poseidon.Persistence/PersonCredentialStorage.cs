using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// STCW-01 (53.01 §11 S03-010): PersonCredential is the person-rooted record of an external document (CoC, CoP, endorsement,
// medical, identity/travel, company training). PersonId is fixed at creation. A ship or an assignment never owns it; they
// read it. The legacy vessel-card declaration (crew.Credentials) stays readable as history and is linked by LegacyCredentialId.
public sealed class PersonCredential : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid PersonId { get; set; }
    public string? TypeCode { get; set; }
    public string? Number { get; set; }
    public string? NormalizedNumber { get; set; }
    public string? NumberAbsentReason { get; set; }
    public string? Issuer { get; set; }
    public string? IssuingCountryCode { get; set; }
    public DateOnly? IssueDate { get; set; }
    public string? ExpiryKind { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? NoExpiryReason { get; set; }
    public string? Limitations { get; set; }
    public string? VesselTypeScope { get; set; }
    public string? StcwReference { get; set; }
    public string? EndorsementNumber { get; set; }
    public DateOnly? EndorsementExpiry { get; set; }
    public string? Notes { get; set; }
    public Guid? EvidenceFileId { get; set; }
    public string State { get; set; } = PersonCredentialStates.Draft;
    // A renewal is a new record for the newly issued document; the old one becomes Superseded when the new one is verified.
    public Guid? SupersedesCredentialId { get; set; }
    public Guid? LegacyCredentialId { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }

    public PersonCredentialDraft Draft() => new(TypeCode, Number, NumberAbsentReason, Issuer, IssuingCountryCode, IssueDate, ExpiryKind, ExpiryDate,
        NoExpiryReason, Limitations, VesselTypeScope, StcwReference, EndorsementNumber, EndorsementExpiry, Notes);

    public void Capture(PersonCredentialDraft d)
    {
        TypeCode = PersonCredentialPolicy.Clean(d.TypeCode)?.ToUpperInvariant(); Number = PersonCredentialPolicy.Clean(d.Number);
        NormalizedNumber = PersonCredentialPolicy.NormalizeNumber(d.Number); NumberAbsentReason = PersonCredentialPolicy.Clean(d.NumberAbsentReason);
        Issuer = PersonCredentialPolicy.Clean(d.Issuer); IssuingCountryCode = PersonCredentialPolicy.Clean(d.IssuingCountryCode);
        IssueDate = d.IssueDate; ExpiryKind = d.ExpiryKind; ExpiryDate = d.ExpiryDate; NoExpiryReason = PersonCredentialPolicy.Clean(d.NoExpiryReason);
        Limitations = PersonCredentialPolicy.Clean(d.Limitations); VesselTypeScope = PersonCredentialPolicy.Clean(d.VesselTypeScope);
        StcwReference = PersonCredentialPolicy.Clean(d.StcwReference); EndorsementNumber = PersonCredentialPolicy.Clean(d.EndorsementNumber);
        EndorsementExpiry = d.EndorsementExpiry; Notes = PersonCredentialPolicy.Clean(d.Notes);
    }

    public override string ToString() => nameof(PersonCredential);
}

// Append-only history. No document number, note or other body value is copied here.
public sealed class PersonCredentialRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CredentialId { get; set; }
    public long Revision { get; set; }
    public required string Action { get; set; }
    public required string State { get; set; }
    public required string ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    public string? Reason { get; set; }
}

// 53.01 §12: an immutable human decision on one exact revision. Never produced by the system.
public sealed class PersonCredentialVerification : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid CredentialId { get; set; }
    public long CredentialRevision { get; set; }
    public long Sequence { get; set; }
    public required string Decision { get; set; }
    public string? ReasonCode { get; set; }
    public required string Rationale { get; set; }
    public Guid EvidenceFileId { get; set; }
    public required string ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
    // UAT 23.12 (NP-02 rule on person documents): the CredentialVerification appointment the verifier held when a Verified decision was recorded.
    // All three are set together or not at all; a decision without them is never a current verification.
    public Guid? AuthorityId { get; set; }
    public Guid? AuthorityRoleId { get; set; }
    public Guid? AuthorityVesselId { get; set; }
}

// The scanned document of a credential (53.01 §10). Same transport/scan life cycle as an HR contract file.
public sealed class PersonCredentialFile : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid CredentialId { get; set; }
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

internal static class PersonCredentialStorage
{
    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => "'" + v + "'"))})";
    private static readonly string[] FileStates = ["Pending", "Receiving", "CleanTransport", "Abandoned"];
    private static readonly string[] FileOutcome = ["State", "Version", "ProviderVersion", "ProviderETag", "RetentionReference", "ScannerReference", "ScannedAt"];
    private static readonly string[] Owner = ["PersonId", "TenantId", "CreatedBy", "CreatedAt", "LegacyCredentialId", "SupersedesCredentialId"];

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is PersonCredential && (e.State == EntityState.Deleted || e.State == EntityState.Modified && Owner.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("Person credential ownership is immutable.");
        // A submitted or verified revision is never rewritten; only its state moves forward.
        if (changes.Any(e => e.Entity is PersonCredential && e.State == EntityState.Modified &&
            !PersonCredentialStates.Editable.Contains((string)e.Property("State").OriginalValue!) &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Version" or "Revision" or "SubmittedBy" or "SubmittedAt" or "EvidenceFileId"))))
            throw new InvalidOperationException("A submitted or verified person credential revision is immutable; open a correction or a renewal instead.");
        if (changes.Any(e => e.Entity is PersonCredentialRevision or PersonCredentialVerification && e.State != EntityState.Added))
            throw new InvalidOperationException("Person credential history and decisions are append-only.");
        if (changes.Any(e => e.Entity is PersonCredentialFile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && ((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!) switch
            {
                ("Pending", "Receiving") or ("Pending", "Abandoned") or ("Receiving", "Abandoned") => e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "Version")),
                ("Receiving", "CleanTransport") => e.Properties.Any(p => p.IsModified && !FileOutcome.Contains(p.Metadata.Name)),
                _ => true
            })))
            throw new InvalidOperationException("Credential files are immutable; upload a new one.");
    }

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PersonCredential>(b => {
            b.ToTable("PersonCredentials", "crew", t => t.HasCheckConstraint("CK_PersonCredential_Values",
                In("State", PersonCredentialStates.All) + " AND (\"ExpiryKind\" IS NULL OR " + In("ExpiryKind", PersonCredentialExpiryKinds.All) + ")" +
                " AND \"Revision\">0" +
                // POL-DEFAULT-01: a draft keeps inconsistent dates as entered (e.g. an imported expiry before issue); submission refuses them.
                " AND (\"State\" IN ('Draft','Rejected','Cancelled') OR \"IssueDate\" IS NULL OR \"ExpiryDate\" IS NULL OR \"ExpiryDate\">=\"IssueDate\")" +
                // A submitted, verified or superseded record has passed the submission rules.
                " AND (\"State\" IN ('Draft','Rejected','Cancelled') OR \"TypeCode\" IS NOT NULL AND \"Issuer\" IS NOT NULL AND \"IssueDate\" IS NOT NULL AND \"ExpiryKind\" IN ('Dated','NoStatedExpiry')" +
                " AND (\"ExpiryKind\"<>'Dated' OR \"ExpiryDate\" IS NOT NULL) AND (\"Number\" IS NOT NULL OR \"NumberAbsentReason\" IS NOT NULL))" +
                " AND (\"SupersedesCredentialId\" IS NULL OR \"SupersedesCredentialId\"<>\"Id\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.PersonId });
            b.HasOne<Person>().WithMany().HasForeignKey(x => new { x.TenantId, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PersonCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.SupersedesCredentialId, x.PersonId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.PersonId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.State });
            b.HasIndex(x => new { x.TenantId, x.State, x.ExpiryDate });
            b.HasIndex(x => new { x.TenantId, x.PersonId, x.TypeCode, x.NormalizedNumber });
            // One open renewal per old document; one migrated copy per legacy declaration.
            b.HasIndex(x => new { x.TenantId, x.SupersedesCredentialId }).IsUnique().HasFilter("\"SupersedesCredentialId\" IS NOT NULL AND \"State\" NOT IN ('Cancelled','Rejected')");
            b.HasIndex(x => new { x.TenantId, x.LegacyCredentialId }).IsUnique().HasFilter("\"LegacyCredentialId\" IS NOT NULL");
            b.Property(x => x.TypeCode).HasMaxLength(PersonCredentialPolicy.MaxCode);
            b.Property(x => x.Number).HasMaxLength(PersonCredentialPolicy.MaxNumber); b.Property(x => x.NormalizedNumber).HasMaxLength(PersonCredentialPolicy.MaxNumber);
            b.Property(x => x.NumberAbsentReason).HasMaxLength(PersonCredentialPolicy.MaxReason); b.Property(x => x.Issuer).HasMaxLength(PersonCredentialPolicy.MaxIssuer);
            b.Property(x => x.IssuingCountryCode).HasMaxLength(3); b.Property(x => x.ExpiryKind).HasMaxLength(16);
            b.Property(x => x.NoExpiryReason).HasMaxLength(PersonCredentialPolicy.MaxReason); b.Property(x => x.Limitations).HasMaxLength(PersonCredentialPolicy.MaxText);
            b.Property(x => x.VesselTypeScope).HasMaxLength(PersonCredentialPolicy.MaxIssuer); b.Property(x => x.StcwReference).HasMaxLength(PersonCredentialPolicy.MaxIssuer);
            b.Property(x => x.EndorsementNumber).HasMaxLength(PersonCredentialPolicy.MaxNumber); b.Property(x => x.Notes).HasMaxLength(PersonCredentialPolicy.MaxText);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Provenance).HasMaxLength(32);
            b.Property(x => x.CreatedBy).HasMaxLength(64); b.Property(x => x.SubmittedBy).HasMaxLength(64);
            b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<PersonCredentialRevision>(b => {
            b.ToTable("PersonCredentialRevisions", "crew");
            b.HasKey(x => new { x.TenantId, x.CredentialId, x.Revision });
            b.HasOne<PersonCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.CredentialId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Action).HasMaxLength(32); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ActorId).HasMaxLength(64);
            b.Property(x => x.Reason).HasMaxLength(PersonCredentialPolicy.MaxReason);
        });
        model.Entity<PersonCredentialVerification>(b => {
            b.ToTable("PersonCredentialVerifications", "crew", t => t.HasCheckConstraint("CK_PersonCredentialVerification_Values",
                In("Decision", PersonCredentialDecisions.All) + " AND \"CredentialRevision\">0 AND \"Sequence\">0" +
                " AND (\"Decision\"<>'Rejected' OR \"ReasonCode\" IS NOT NULL)" +
                " AND ((\"AuthorityId\" IS NULL AND \"AuthorityRoleId\" IS NULL AND \"AuthorityVesselId\" IS NULL) OR" +
                " (\"AuthorityId\" IS NOT NULL AND \"AuthorityRoleId\" IS NOT NULL AND \"AuthorityVesselId\" IS NOT NULL AND \"Decision\"='Verified'))"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.CredentialId, x.Sequence }).IsUnique();
            b.HasOne<PersonCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.CredentialId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<PersonCredentialFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.EvidenceFileId, x.CredentialId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CredentialId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(32);
            b.Property(x => x.Rationale).HasMaxLength(2000); b.Property(x => x.ActorId).HasMaxLength(64);
        });
        model.Entity<PersonCredentialFile>(b => {
            b.ToTable("PersonCredentialFiles", "crew", t => t.HasCheckConstraint("CK_PersonCredentialFile", In("State", FileStates) + " AND \"Length\" > 0 AND " +
                "(\"State\" = 'CleanTransport') = (\"ScannedAt\" IS NOT NULL) AND (\"ScannedAt\" IS NULL) = (\"ScannerReference\" IS NULL) AND (\"ScannedAt\" IS NULL) = (\"RetentionReference\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.CredentialId });
            b.HasOne<PersonCredential>().WithMany().HasForeignKey(x => new { x.TenantId, x.CredentialId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.State, x.CreatedAt });
            b.Property(x => x.Mime).HasMaxLength(32); b.Property(x => x.Checksum).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.StorageReference).HasMaxLength(64);
            b.Property(x => x.ProviderVersion).HasMaxLength(1024); b.Property(x => x.ProviderETag).HasMaxLength(256); b.Property(x => x.RetentionReference).HasMaxLength(64); b.Property(x => x.ScannerReference).HasMaxLength(64);
            b.Property(x => x.Version).IsRowVersion();
        });
        // The evidence of a credential is always a file uploaded for exactly that credential.
        model.Entity<PersonCredential>().HasOne<PersonCredentialFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.EvidenceFileId, x.Id })
            .HasPrincipalKey(x => new { x.TenantId, x.Id, x.CredentialId }).OnDelete(DeleteBehavior.Restrict);
    }
}
