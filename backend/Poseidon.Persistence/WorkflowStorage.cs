using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 54.03 §6: one workflow text of a company. Mutable head (xmin, one revision per command) with append-only revisions and decisions.
// The runs of a published version are in WorkflowRunStorage; a later change of this text never changes them.
public sealed class WorkflowDefinition : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    // The record type the text describes. It never changes.
    public string SubjectType { get; set; } = "";
    public string Code { get; set; } = "";
    // Number of the text a person sees; it rises only when a decided version is opened again.
    public int VersionNo { get; set; } = 1;
    public long Revision { get; set; } = 1;
    public string State { get; set; } = "DRAFT";
    public string ContentJson { get; set; } = "{}";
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
public sealed class WorkflowDefinitionRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid DefinitionId { get; set; }
    public long Revision { get; set; }
    public int VersionNo { get; set; }
    public string State { get; set; } = "DRAFT";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// The independent decision of one person on one submitted revision.
public sealed class WorkflowDefinitionDecision : ITenantEntity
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

public static class WorkflowStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    private const string NotAuthor = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<WorkflowDefinition>(b =>
        {
            b.ToTable("Definitions", "workflow", t => t.HasCheckConstraint("CK_WorkflowDefinition_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(IntegrationPolicy.States) + ") AND \"SubjectType\" IN (" + In(WorkflowCatalog.DefinableCodes) + ") AND " +
                "\"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND (\"ApprovedRevision\" IS NULL)=(\"ApprovedVersionNo\" IS NULL) AND (\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL) AND " +
                "(\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"ApprovedVersionNo\"=\"VersionNo\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND " + NotAuthor + ") AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','RETIRED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion(); b.HasIndex(x => new { x.TenantId, x.CompanyId, x.Code }).IsUnique();
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.SubjectType).HasMaxLength(40); b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text");
            b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.AuthorsJson).HasColumnType("text"); b.Property(x => x.Provenance).HasMaxLength(32);
        });
        model.Entity<WorkflowDefinitionRevision>(b =>
        {
            b.ToTable("DefinitionRevisions", "workflow", t => t.HasCheckConstraint("CK_WorkflowDefinitionRevision_State",
                "\"Revision\">0 AND \"VersionNo\">0 AND \"State\" IN (" + In(IntegrationPolicy.States) + ") AND \"ReasonCode\" IN (" + In(IntegrationPolicy.ReasonCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.DefinitionId, x.Revision });
            b.HasOne<WorkflowDefinition>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId }).HasConstraintName("FK_WorkflowDefinitionRevision_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64);
        });
        model.Entity<WorkflowDefinitionDecision>(b =>
        {
            b.ToTable("DefinitionDecisions", "workflow", t => t.HasCheckConstraint("CK_WorkflowDefinitionDecision_Independent",
                "\"Decision\" IN (" + In(IntegrationPolicy.Decisions) + ") AND length(\"Reason\")>=10 AND \"ActorId\"<>\"SubmittedBy\" AND " + NotAuthor));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasIndex(x => new { x.TenantId, x.DefinitionId, x.Revision }).IsUnique();
            b.HasOne<WorkflowDefinitionRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.DefinitionId, x.Revision }).HasConstraintName("FK_WorkflowDefinitionDecision_Submission").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.ContentHash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
    }

    // Called by PoseidonDbContext before audit projection. Content changes only while a draft is open, and no author is ever dropped.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is WorkflowDefinitionRevision or WorkflowDefinitionDecision && e.State != EntityState.Added))
            throw new InvalidOperationException("Workflow definition revisions and decisions are immutable.");
        foreach (var e in changes.Where(e => e.Entity is WorkflowDefinition && e.State is EntityState.Deleted or EntityState.Modified))
        {
            T Was<T>(string name) => (T)e.Property(name).OriginalValue!; T Is<T>(string name) => (T)e.Property(name).CurrentValue!;
            static string[] Ids(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
            if (e.State == EntityState.Deleted || Is<long>("Revision") != Was<long>("Revision") + 1 || e.Properties.Any(p => p.IsModified && p.Metadata.Name is "TenantId" or "CompanyId" or "Id" or "SubjectType" or "Code" or "CreatedBy" && !Equals(p.OriginalValue, p.CurrentValue)))
                throw new InvalidOperationException("Workflow definition identity is immutable; append one revision.");
            if (Ids(Was<string>("AuthorsJson")).Except(Ids(Is<string>("AuthorsJson"))).Any()) throw new InvalidOperationException("An author of a workflow definition cannot be removed.");
            if (Was<string>("ContentJson") != Is<string>("ContentJson") && Was<string>("State") is not ("DRAFT" or "RETURNED")) throw new InvalidOperationException("The content of a workflow definition changes only while its draft is open.");
        }
    }
}
