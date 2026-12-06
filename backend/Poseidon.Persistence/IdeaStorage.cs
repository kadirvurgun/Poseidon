using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// v6 IDEA-01..07: one employee improvement idea of a company, optionally about one vessel. Mutable head with xmin concurrency;
// the lifecycle history and the human evaluations are append-only. An anonymous idea keeps its submitter (for separation of duties
// and for the submitter's own view) but the name is never returned to anybody else.
public sealed class IdeaRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid Id { get; set; }
    public Guid? VesselId { get; set; }
    public string Code { get; set; } = "";
    public long Revision { get; set; } = 1;
    public string State { get; set; } = IdeaPolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string BenefitJson { get; set; } = "{}";
    public bool Anonymous { get; set; }
    // Everyone who wrote or sent the text (sorted GUID JSON). The list only grows; none of them evaluates the idea.
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    // First sending; a draft withdrawn before it was ever sent stays visible only to its writer.
    public DateTimeOffset? SubmittedAt { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class IdeaEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid IdeaId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = IdeaPolicy.Draft;
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string BenefitJson { get; set; } = "{}";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// One human evaluation of one revision: the decision, the reason and one score per criterion of the company method revision used.
public sealed class IdeaEvaluation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid IdeaId { get; set; }
    public long Revision { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    public string ScoresJson { get; set; } = "[]";
    public Guid RuleId { get; set; }
    public long RuleRevision { get; set; }
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

public static class IdeaStorage
{
    public const string Schema = "ideas";
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    private const string Independent = "NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<IdeaRecord>(b =>
        {
            b.ToTable("Ideas", Schema, t => t.HasCheckConstraint("CK_IdeaRecord_State", "\"Revision\">0 AND \"State\" IN (" + In(IdeaPolicy.States) + ") AND length(\"Code\") BETWEEN 1 AND 32 AND (\"State\" IN ('DRAFT','WITHDRAWN') OR \"SubmittedAt\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(x => new { x.TenantId, x.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasPrincipalKey(v => new { v.TenantId, v.Id }).HasConstraintName("FK_IdeaRecord_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique(); b.HasIndex(x => new { x.TenantId, x.CompanyId, x.State });
            b.Property(x => x.Code).HasMaxLength(32); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.BenefitJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<IdeaEvent>(b =>
        {
            b.ToTable("IdeaEvents", Schema, t => t.HasCheckConstraint("CK_IdeaEvent_State", "\"Revision\">0 AND \"State\" IN (" + In(IdeaPolicy.States) + ") AND \"ReasonCode\" IN (" + In(IdeaPolicy.ReasonCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.IdeaId, x.Revision });
            b.HasOne<IdeaRecord>().WithMany().HasForeignKey(x => new { x.TenantId, x.IdeaId }).HasConstraintName("FK_IdeaEvent_Idea").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.BenefitJson).HasColumnType("text");
        });
        model.Entity<IdeaEvaluation>(b =>
        {
            b.ToTable("IdeaEvaluations", Schema, t => t.HasCheckConstraint("CK_IdeaEvaluation_Independent", "\"Decision\" IN (" + In(IdeaPolicy.Decisions) + ") AND length(\"Reason\")>=10 AND \"RuleRevision\">0 AND " + Independent));
            b.HasKey(x => new { x.TenantId, x.IdeaId, x.Revision });
            b.HasOne<IdeaEvent>().WithMany().HasForeignKey(x => new { x.TenantId, x.IdeaId, x.Revision }).HasConstraintName("FK_IdeaEvaluation_Event").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ScoresJson).HasColumnType("text"); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
    }

    // Called by PoseidonDbContext before audit projection. History and evaluations are append-only; the text changes only in a draft.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is IdeaEvent or IdeaEvaluation && e.State != EntityState.Added)) throw new InvalidOperationException("Idea history and evaluations are immutable.");
        foreach (var e in changes.Where(e => e.Entity is IdeaRecord && e.State is EntityState.Deleted or EntityState.Modified))
        {
            T Was<T>(string name) => (T)e.Property(name).OriginalValue!; T Is<T>(string name) => (T)e.Property(name).CurrentValue!;
            static string[] Ids(string json) => JsonSerializer.Deserialize<string[]>(json) ?? [];
            if (e.State == EntityState.Deleted || Is<long>("Revision") != Was<long>("Revision") + 1 || e.Properties.Any(p => p.Metadata.Name is "TenantId" or "CompanyId" or "Id" or "VesselId" or "Code" or "CreatedBy" && !Equals(p.OriginalValue, p.CurrentValue) || p.Metadata.Name == "SubmittedAt" && p.OriginalValue != null && !Equals(p.OriginalValue, p.CurrentValue)))
                throw new InvalidOperationException("The identity of an idea is immutable; append one revision.");
            if (Ids(Was<string>("AuthorsJson")).Except(Ids(Is<string>("AuthorsJson"))).Any()) throw new InvalidOperationException("An author of an idea cannot be removed.");
            if ((Was<string>("ContentJson") != Is<string>("ContentJson") || Was<bool>("Anonymous") != Is<bool>("Anonymous")) && Was<string>("State") != IdeaPolicy.Draft)
                throw new InvalidOperationException("The text of an idea changes only while it is a draft.");
        }
    }
}
