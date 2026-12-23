using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 63.02 §3 and §6: one connector or one field mapping of a company. Mutable head (xmin, one revision per command) with append-only
// revisions and decisions. ContentJson holds the name of a secret store entry at most; a secret value has no column anywhere.
public sealed class IntegrationDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public string Kind { get; set; } = "CONNECTOR";
    // Mapping only: the connector it belongs to.
    public Guid? ConnectorId { get; set; }
    public string Code { get; set; } = "";
    // Number of the text a person sees; it rises only when a decided version is opened again.
    public int VersionNo { get; set; } = 1;
    public long Revision { get; set; } = 1;
    public string State { get; set; } = "DRAFT";
    public string ContentJson { get; set; } = "{}";
    // Server pin: the allow-listed address of a connector, or the template fingerprint of a mapping target.
    public string? Pin { get; set; }
    public string Hash { get; set; } = "";
    // Everyone who wrote or submitted any version (sorted GUID JSON). The list only grows.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? SubmittedBy { get; set; }
    // Revision of the last approval; it stays after a new version is opened.
    public long? ApprovedRevision { get; set; }
    public int? ApprovedVersionNo { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
public sealed class IntegrationDefinitionRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid DefinitionId { get; set; }
    public long Revision { get; set; }
    public int VersionNo { get; set; }
    public string State { get; set; } = "DRAFT";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string? Pin { get; set; }
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// The independent decision of one person on one submitted revision.
public sealed class IntegrationDefinitionDecision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid DefinitionId { get; set; }
    public long Revision { get; set; }
    public string Decision { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string Reason { get; set; } = "";
    public string AuthorsJson { get; set; } = "[]";
    public Guid SubmittedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

public static class IntegrationStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    private const string NotAuthor = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<IntegrationDefinition>(b =>
        {
            b.ToTable("Definitions", "integration", t => t.HasCheckConstraint("CK_IntegrationDefinition_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(IntegrationPolicy.States) + ") AND \"Kind\" IN (" + In(IntegrationPolicy.Kinds) + ") AND (\"Kind\"='MAPPING')=(\"ConnectorId\" IS NOT NULL) AND " +
                "\"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedRevision\" IS NULL)=(\"ApprovedVersionNo\" IS NULL) AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL) AND " +
                "(\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"ApprovedVersionNo\"=\"VersionNo\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND " + NotAuthor + ") AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.CompanyId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<IntegrationDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId, x.ConnectorId }).HasPrincipalKey(x => new { x.TenantId, x.CompanyId, x.Id })
                .HasConstraintName("FK_IntegrationDefinition_Connector").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Kind, x.Code }).IsUnique();
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.Code).HasMaxLength(50); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text");
            b.Property(x => x.Pin).HasMaxLength(2048); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Provenance).HasMaxLength(32);
        });
        model.Entity<IntegrationDefinitionRevision>(b =>
        {
            b.ToTable("DefinitionRevisions", "integration", t => t.HasCheckConstraint("CK_IntegrationDefinitionRevision_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(IntegrationPolicy.States) + ") AND \"ReasonCode\" IN (" + In(IntegrationPolicy.ReasonCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.DefinitionId, x.Revision });
            b.HasOne<IntegrationDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId }).HasConstraintName("FK_IntegrationDefinitionRevision_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(1000);
            b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Pin).HasMaxLength(2048); b.Property(x => x.Hash).HasMaxLength(64);
        });
        model.Entity<IntegrationDefinitionDecision>(b =>
        {
            b.ToTable("DefinitionDecisions", "integration", t => t.HasCheckConstraint("CK_IntegrationDefinitionDecision_Independent",
                "\"Decision\" IN (" + In(IntegrationPolicy.Decisions) + ") AND length(\"Reason\")>=10 AND \"ActorId\"<>\"SubmittedBy\" AND " + NotAuthor));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.DefinitionId, x.Revision }).IsUnique();
            b.HasOne<IntegrationDefinitionRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId, x.Revision }).HasConstraintName("FK_IntegrationDefinitionDecision_Submission").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.ContentHash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
    }

    // Called by PoseidonDbContext before audit projection. Content changes only while a draft is open, and no author is ever dropped.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is IntegrationDefinitionRevision or IntegrationDefinitionDecision && e.State != EntityState.Added))
            throw new InvalidOperationException("Integration definition revisions and decisions are immutable.");
        foreach (var e in changes.Where(e => e.Entity is IntegrationDefinition && e.State is EntityState.Deleted or EntityState.Modified))
        {
            T Was<T>(string name) => (T)e.Property(name).OriginalValue!; T Is<T>(string name) => (T)e.Property(name).CurrentValue!;
            static string[] Ids(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
            if (e.State == EntityState.Deleted || Is<long>("Revision") != Was<long>("Revision") + 1 || e.Properties.Any(p => p.IsModified && p.Metadata.Name is "TenantId" or "CompanyId" or "Id" or "Kind" or "ConnectorId" or "Code" or "CreatedBy" && !Equals(p.OriginalValue, p.CurrentValue)))
                throw new InvalidOperationException("Integration definition identity is immutable; append one revision.");
            if (Ids(Was<string>("AuthorsJson")).Except(Ids(Is<string>("AuthorsJson"))).Any()) throw new InvalidOperationException("An author of an integration definition cannot be removed.");
            if ((Was<string>("ContentJson") != Is<string>("ContentJson") || Was<string?>("Pin") != Is<string?>("Pin")) && Was<string>("State") is not ("DRAFT" or "RETURNED"))
                throw new InvalidOperationException("The content of an integration definition changes only while its draft is open.");
        }
    }
}
