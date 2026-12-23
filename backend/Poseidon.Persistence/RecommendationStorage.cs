using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 17.01 §34: one follow-up of one written recommendation. The text of a service report is not copied; the report revision is pinned.
public sealed class RecommendationReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string Origin { get; set; } = "PERSON";
    public Guid? SourceId { get; set; }
    public long? SourceRevision { get; set; }
    public string? Title { get; set; }
    public string? Text { get; set; }
    public string Domain { get; set; } = "";
    public string Priority { get; set; } = "NORMAL";
    public Guid? OwnerId { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? ResumeOn { get; set; }
    public string State { get; set; } = "OPEN";
    public string Disposition { get; set; } = "NONE";
    public long Revision { get; set; } = 1;
    // Who wrote the recommendation (or the report it stands in) and who entered it. Fixed at creation.
    public string AuthorsJson { get; set; } = "[]";
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class RecommendationEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid ReviewId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "OPEN";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string Disposition { get; set; } = "NONE";
    public string Priority { get; set; } = "NORMAL";
    public Guid? OwnerId { get; set; }
    public DateOnly? DueDate { get; set; }
    public DateOnly? ResumeOn { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

public static class RecommendationStorage
{
    private static string In(IEnumerable<string> values) => string.Join(",", values.Select(v => "'" + v + "'"));
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<RecommendationReview>(b =>
        {
            b.ToTable("Reviews", "recommendation", t =>
            {
                t.HasCheckConstraint("CK_RecommendationReview_State", "\"Revision\">0 AND \"State\" IN (" + In(RecommendationPolicy.States) + ") AND \"Domain\" IN (" + In(RecommendationPolicy.Domains) + ") AND \"Priority\" IN (" + In(RecommendationPolicy.Priorities) + ") AND " +
                    "\"Disposition\" IN ('NONE'," + In(RecommendationPolicy.Dispositions) + ") AND (\"State\"='CLOSED')=(\"Disposition\"<>'NONE') AND (\"State\"='DEFERRED')=(\"ResumeOn\" IS NOT NULL) AND (\"State\" NOT IN ('IN_REVIEW','DEFERRED','CLOSED') OR \"OwnerId\" IS NOT NULL)");
                t.HasCheckConstraint("CK_RecommendationReview_Origin", "(\"Origin\"='SERVICE_REPORT' AND \"SourceId\" IS NOT NULL AND \"SourceRevision\" IS NOT NULL AND \"SourceRevision\">0 AND \"Title\" IS NULL AND \"Text\" IS NULL) OR " +
                    "(\"Origin\"='PERSON' AND \"SourceId\" IS NULL AND \"SourceRevision\" IS NULL AND \"Title\" IS NOT NULL AND \"Text\" IS NOT NULL)");
                // Nobody who wrote the recommendation is its owner, and only the owner closes it: nobody closes their own words.
                t.HasCheckConstraint("CK_RecommendationReview_Independent", "(\"OwnerId\" IS NULL OR NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"OwnerId\"::text))) AND (\"State\"<>'CLOSED' OR \"ActorId\"=\"OwnerId\")");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasPrincipalKey(v => new { v.TenantId, v.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.State });
            b.HasIndex(x => new { x.TenantId, x.SourceId, x.SourceRevision }).IsUnique().HasFilter("\"SourceId\" IS NOT NULL");
            b.Property(x => x.Origin).HasMaxLength(16); b.Property(x => x.Title).HasMaxLength(200); b.Property(x => x.Text).HasMaxLength(4000); b.Property(x => x.Domain).HasMaxLength(16); b.Property(x => x.Priority).HasMaxLength(8);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Disposition).HasMaxLength(16); b.Property(x => x.AuthorsJson).HasColumnType("text");
        });
        model.Entity<RecommendationEvent>(b =>
        {
            b.ToTable("ReviewEvents", "recommendation", t => t.HasCheckConstraint("CK_RecommendationEvent_State", "\"Revision\">0 AND \"State\" IN (" + In(RecommendationPolicy.States) + ") AND \"ReasonCode\" IN (" + In(RecommendationPolicy.ReasonCodes) + ")"));
            b.HasKey(x => new { x.TenantId, x.ReviewId, x.Revision });
            b.HasOne<RecommendationReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.ReviewId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_RecommendationEvent_Review").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ReasonCode).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.Disposition).HasMaxLength(16); b.Property(x => x.Priority).HasMaxLength(8);
        });
    }
    private static readonly string[] Fixed = ["TenantId", "VesselId", "Id", "Origin", "SourceId", "SourceRevision", "Title", "Text", "Domain", "AuthorsJson", "CreatedBy", "CreatedAt"];
    // Called by PoseidonDbContext before audit projection.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RecommendationEvent && e.State != EntityState.Added)) throw new InvalidOperationException("Recommendation history is immutable.");
        if (changes.Any(e => e.Entity is RecommendationReview && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            ((long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1 || e.Properties.Any(p => Fixed.Contains(p.Metadata.Name) && !Equals(p.OriginalValue, p.CurrentValue))))))
            throw new InvalidOperationException("A recommendation, its source and its authors are immutable; append one revision.");
    }
}
