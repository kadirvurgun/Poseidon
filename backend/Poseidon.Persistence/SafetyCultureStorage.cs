using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// A lesson without names and without a link to the report it comes from (61.01 §14). Two other people look at it before it is published.
public sealed class LearningCard : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = LearningCardPolicy.Draft;
    public string Title { get; set; } = "";
    public string Lesson { get; set; } = "";
    public string? Change { get; set; }
    // Everybody who saved or submitted any version (sorted GUID JSON); none of them reviews, publishes or verifies it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? ContentReviewedBy { get; set; }
    public Guid? PrivacyReviewedBy { get; set; }
    public Guid? PublishedBy { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public string? FollowUpText { get; set; }
    public DateOnly? FollowUpDue { get; set; }
    public Guid? FollowUpPlannedBy { get; set; }
    public string? FollowUpResult { get; set; }
    public Guid? FollowUpVerifiedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}

public sealed class LearningCardStep : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CardId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string State { get; set; } = "";
    // The full text of a saved version; the other steps keep only what they add.
    public string? ContentJson { get; set; }
    public string? Reason { get; set; }
    // Only for a planned check: its day as it was planned then.
    public DateOnly? FollowUpDue { get; set; }
    public string? Result { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// The three measures of one finished period with the method version they were computed with. All three values or none, and never why there is none.
public sealed class SafetyCultureSnapshot : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public DateOnly PeriodStart { get; set; }
    // The first day after the period.
    public DateOnly PeriodEnd { get; set; }
    public Guid RuleId { get; set; }
    public long RuleRevision { get; set; }
    public string State { get; set; } = SafetyCulturePolicy.Unavailable;
    public int? Submissions { get; set; }
    public int? Published { get; set; }
    public decimal? FollowUpPercent { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal static class SafetyCultureStorage
{
    private static string In(IEnumerable<string> values) => "(" + string.Join(',', values.Select(v => "'" + v + "'")) + ")";
    private static string NotAuthor(string column) => $"(\"{column}\" IS NULL OR position(\"{column}\"::text in \"AuthorsJson\")=0)";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<LearningCard>(b =>
        {
            b.ToTable("LearningCards", "hse", t =>
            {
                t.HasCheckConstraint("CK_LearningCard_State", "\"Revision\">0 AND \"State\" IN " + In(LearningCardPolicy.States) + " AND char_length(\"Title\")>=3 AND char_length(\"Lesson\")>=10 AND " +
                    "(\"State\" NOT IN ('APPROVED','PUBLISHED') OR \"ContentReviewedBy\" IS NOT NULL AND \"PrivacyReviewedBy\" IS NOT NULL) AND (\"State\"<>'PUBLISHED' OR \"PublishedBy\" IS NOT NULL) AND " +
                    "(\"PublishedBy\" IS NULL)=(\"PublishedAt\" IS NULL) AND (\"PublishedBy\" IS NULL OR \"State\" IN ('PUBLISHED','WITHDRAWN'))");
                t.HasCheckConstraint("CK_LearningCard_People", string.Join(" AND ", new[] { "ContentReviewedBy", "PrivacyReviewedBy", "PublishedBy", "FollowUpVerifiedBy" }.Select(NotAuthor)) +
                    " AND (\"ContentReviewedBy\" IS NULL OR \"PrivacyReviewedBy\" IS NULL OR \"ContentReviewedBy\"<>\"PrivacyReviewedBy\")");
                t.HasCheckConstraint("CK_LearningCard_FollowUp", "(\"FollowUpText\" IS NULL)=(\"FollowUpDue\" IS NULL) AND (\"FollowUpText\" IS NULL)=(\"FollowUpPlannedBy\" IS NULL) AND (\"FollowUpText\" IS NULL OR \"PublishedBy\" IS NOT NULL) AND " +
                    "(\"FollowUpResult\" IS NULL)=(\"FollowUpVerifiedBy\" IS NULL) AND (\"FollowUpResult\" IS NULL OR \"FollowUpText\" IS NOT NULL AND \"FollowUpResult\" IN " + In(LearningCardPolicy.Results) +
                    " AND \"FollowUpVerifiedBy\"<>\"FollowUpPlannedBy\" AND \"FollowUpVerifiedBy\"<>\"PublishedBy\")");
            });
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion(); b.HasIndex(r => new { r.TenantId, r.State, r.PublishedAt });
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.Title).HasMaxLength(200); b.Property(r => r.Lesson).HasMaxLength(4000); b.Property(r => r.Change).HasMaxLength(4000); b.Property(r => r.AuthorsJson).HasColumnType("text");
            b.Property(r => r.FollowUpText).HasMaxLength(1000); b.Property(r => r.FollowUpResult).HasMaxLength(16);
        });
        model.Entity<LearningCardStep>(b =>
        {
            b.ToTable("LearningCardSteps", "hse", t => t.HasCheckConstraint("CK_LearningCardStep_Action", "\"Revision\">0 AND \"State\" IN " + In(LearningCardPolicy.States) + " AND \"Action\" IN " + In(LearningCardPolicy.Actions) +
                " AND (\"Action\"='SAVE')=(\"ContentJson\" IS NOT NULL) AND (\"Action\" IN ('SAVE','SUBMIT') OR \"Reason\" IS NOT NULL) AND (\"Action\"='PLAN_FOLLOW_UP')=(\"FollowUpDue\" IS NOT NULL) AND (\"Action\"='VERIFY_FOLLOW_UP')=(\"Result\" IS NOT NULL) AND (\"Result\" IS NULL OR \"Result\" IN " + In(LearningCardPolicy.Results) + ")"));
            b.HasKey(r => new { r.TenantId, r.CardId, r.Revision });
            b.HasOne<LearningCard>().WithMany().HasForeignKey(r => new { r.TenantId, r.CardId }).HasConstraintName("FK_LearningCardStep_Card").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Action).HasMaxLength(24); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Reason).HasMaxLength(1000); b.Property(r => r.Result).HasMaxLength(16);
        });
        model.Entity<SafetyCultureSnapshot>(b =>
        {
            b.ToTable("SafetyCultureSnapshots", "hse", t => t.HasCheckConstraint("CK_SafetyCultureSnapshot_Values", "\"PeriodEnd\">\"PeriodStart\" AND \"State\" IN " + In(SafetyCulturePolicy.States) +
                " AND (\"State\"='AVAILABLE')=(\"Submissions\" IS NOT NULL) AND (\"Submissions\" IS NULL)=(\"Published\" IS NULL) AND (\"Submissions\" IS NULL)=(\"FollowUpPercent\" IS NULL) AND (\"FollowUpPercent\" IS NULL OR \"FollowUpPercent\" BETWEEN 0 AND 100) AND " +
                $"(\"Submissions\" IS NULL OR \"Submissions\">={SafetyCulturePolicy.MinimumGroup}) AND (\"Published\" IS NULL OR \"Published\">=0)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasIndex(r => new { r.TenantId, r.PeriodStart }).IsUnique().HasFilter("\"State\" = 'AVAILABLE'");
            b.HasOne<Tenant>().WithMany().HasForeignKey(r => r.TenantId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(r => new { r.TenantId, r.RuleId }).HasConstraintName("FK_SafetyCultureSnapshot_Rule").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.FollowUpPercent).HasPrecision(5, 1);
        });
    }

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is LearningCardStep or SafetyCultureSnapshot && e.State != EntityState.Added))
            throw new InvalidOperationException("Learning card steps and published measures are immutable.");
        if (changes.Any(e => e.Entity is LearningCard && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            ((long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1 ||
             e.Property("State").OriginalValue is not (LearningCardPolicy.Draft or LearningCardPolicy.Returned) && new[] { "Title", "Lesson", "Change" }.Any(n => e.Property(n).IsModified)))))
            throw new InvalidOperationException("A submitted learning card keeps its text; append one revision.");
    }
}
