using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// STCW-02 (53.01 §9; PO-20261219-02 paragraph 79-99): tenant catalog of personnel document types (Poseidon.Domain.CredentialTypePolicy).
// The code never changes; a published (Active) type is not edited, only retired, so a document entered against it keeps its meaning.
// Every edit is a revision row with its actor: whoever wrote any revision of the draft cannot publish it.
public sealed class CredentialType : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public required string Code { get; set; }
    public required string Name { get; set; }
    public required string Group { get; set; }
    public string? StcwReference { get; set; }
    public int? DefaultValidityMonths { get; set; }
    public bool NoExpiryAllowed { get; set; }
    public bool EndorsementRequired { get; set; }
    public string? NoticeDays { get; set; }
    public string? Substitutes { get; set; }
    public string? Notes { get; set; }
    public string State { get; set; } = CredentialTypePolicy.Draft;
    public string Provenance { get; set; } = CredentialTypePolicy.Manual;
    public required string CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string? StatusReason { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class CredentialTypeRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid TypeId { get; set; }
    public long Revision { get; set; }
    public required string Action { get; set; }
    public required string State { get; set; }
    public required string ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

public static class CredentialTypeStorage
{
    private static readonly string[] Fixed = ["TenantId", "Id", "Code", "CreatedBy", "CreatedAt", "Provenance"];
    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(", ", values.Select(v => $"'{v}'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CredentialType>(b =>
        {
            b.ToTable("CredentialTypes", "crew", t => t.HasCheckConstraint("CK_CredentialType_Values",
                In("State", CredentialTypePolicy.States) + " AND " + In("Group", CredentialTypePolicy.Groups) +
                " AND \"Code\" ~ '^[A-Z0-9][A-Z0-9_.-]{0,39}$' AND length(btrim(\"Name\")) BETWEEN 1 AND 200 AND \"Revision\">0" +
                " AND (\"DefaultValidityMonths\" IS NULL OR \"DefaultValidityMonths\" BETWEEN 1 AND 240) AND NOT (\"NoExpiryAllowed\" AND \"DefaultValidityMonths\" IS NOT NULL)" +
                " AND (\"State\"<>'Active' OR \"ApprovedBy\" IS NOT NULL AND \"ApprovedAt\" IS NOT NULL AND \"ApprovedBy\"<>\"CreatedBy\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique().HasFilter("\"State\" IN ('Draft', 'Active')").HasDatabaseName("IX_CredentialTypes_OpenCode");
            b.Property(x => x.Code).HasMaxLength(CredentialTypePolicy.MaxCode);
            b.Property(x => x.Name).HasMaxLength(CredentialTypePolicy.MaxName);
            b.Property(x => x.Group).HasMaxLength(24);
            b.Property(x => x.StcwReference).HasMaxLength(CredentialTypePolicy.MaxReference);
            b.Property(x => x.NoticeDays).HasMaxLength(64);
            b.Property(x => x.Substitutes).HasMaxLength(500);
            b.Property(x => x.Notes).HasMaxLength(1000);
            b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.Provenance).HasMaxLength(32);
            b.Property(x => x.CreatedBy).HasMaxLength(128);
            b.Property(x => x.ApprovedBy).HasMaxLength(128);
            b.Property(x => x.StatusReason).HasMaxLength(500);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Tenant>().WithMany().HasForeignKey(x => x.TenantId).HasConstraintName("FK_CredentialTypes_Tenant").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CredentialTypeRevision>(b =>
        {
            b.ToTable("CredentialTypeRevisions", "crew", t => t.HasCheckConstraint("CK_CredentialTypeRevision_Values", In("State", CredentialTypePolicy.States) + " AND \"Revision\">0"));
            b.HasKey(x => new { x.TenantId, x.TypeId, x.Revision });
            b.Property(x => x.Action).HasMaxLength(32);
            b.Property(x => x.State).HasMaxLength(16);
            b.Property(x => x.ActorId).HasMaxLength(128);
            b.HasOne<CredentialType>().WithMany().HasForeignKey(x => new { x.TenantId, x.TypeId }).OnDelete(DeleteBehavior.Restrict);
        });
    }

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is CredentialType && (e.State == EntityState.Deleted || e.State == EntityState.Modified && Fixed.Any(n => e.Property(n).IsModified))))
            throw new InvalidOperationException("A credential type code and origin are immutable.");
        // A published type keeps its content; only retirement (state, reason) moves forward.
        if (changes.Any(e => e.Entity is CredentialType && e.State == EntityState.Modified && (string)e.Property("State").OriginalValue! != CredentialTypePolicy.Draft &&
            e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("State" or "StatusReason" or "Revision" or "Version"))))
            throw new InvalidOperationException("A published credential type is not edited; retire it and publish a new one.");
        if (changes.Any(e => e.Entity is CredentialTypeRevision && e.State != EntityState.Added))
            throw new InvalidOperationException("Credential type history is append-only.");
    }
}
