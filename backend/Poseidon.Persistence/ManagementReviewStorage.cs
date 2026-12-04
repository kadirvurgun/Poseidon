using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 63.04 §4 company management review. Mutable head (xmin, one revision per command); plan, minutes and decision texts, meeting facts
// and the history are append-only. A correction is a new revision or a new fact that points to the one it replaces.
public sealed class ManagementReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public string ReviewNo { get; set; } = "";
    public string Kind { get; set; } = "PERIODIC";
    public string Title { get; set; } = "";
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
    public string State { get; set; } = "DRAFT";
    public long Revision { get; set; } = 1;
    // Reopening starts a new cycle: its minutes, approvals and rules are new.
    public int CycleNo { get; set; } = 1;
    // The company rules of this cycle, fixed at its first submission.
    public Guid? ReviewRuleId { get; set; }
    public Guid? MandateRuleId { get; set; }
    public Guid? IndependenceRuleId { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
// One revision of the plan, the minutes or one decision proposal (ItemKey is the decision key, otherwise empty).
public sealed class ManagementReviewItem : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ReviewId { get; set; }
    public string Kind { get; set; } = "PLAN";
    public string ItemKey { get; set; } = "";
    public long ItemRevision { get; set; } = 1;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
public sealed class ManagementReviewFact : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ReviewId { get; set; }
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public string Kind { get; set; } = "GENERAL";
    public string? Disposition { get; set; }
    public string? AgendaKey { get; set; }
    // null: the exact time is not known. It is never filled with the recording time.
    public DateTimeOffset? OccurredAt { get; set; }
    public Guid? PersonId { get; set; }
    public string? PersonName { get; set; }
    public string? Text { get; set; }
    public Guid? SupersedesId { get; set; }
    public string? CorrectionReason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
public sealed class ManagementReviewEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ReviewId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "DRAFT";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// A submission, review, commitment step, closing or reopening. Revision is the event revision of the same command.
public sealed class ManagementReviewStep : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid ReviewId { get; set; }
    public long Revision { get; set; }
    public int CycleNo { get; set; } = 1;
    public string Target { get; set; } = "PLAN";
    public string ItemKey { get; set; } = "";
    // The text revision a step belongs to; 0 only for the review itself.
    public long ItemRevision { get; set; }
    public string CommitmentKey { get; set; } = "";
    public string Action { get; set; } = "";
    public string? Outcome { get; set; }
    public string? ContentHash { get; set; }
    public string? Evidence { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

internal static class ManagementReviewStorage
{
    private static string In(IEnumerable<string> values) => "(" + string.Join(',', values.Select(v => "'" + v + "'")) + ")";
    private static readonly string States = "\"State\" IN " + In(ManagementReviewPolicy.States);
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ManagementReview>(b =>
        {
            b.ToTable("ManagementReviews", "governance", t => t.HasCheckConstraint("CK_ManagementReview_State",
                "\"Revision\">0 AND " + States + " AND \"Kind\" IN ('PERIODIC','EXTRAORDINARY') AND \"PeriodTo\">=\"PeriodFrom\" AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "\"CycleNo\">0 AND (\"ReviewRuleId\" IS NULL)=(\"MandateRuleId\" IS NULL) AND (\"ReviewRuleId\" IS NULL)=(\"IndependenceRuleId\" IS NULL) AND " +
                "(\"State\" NOT IN ('PLANNED','RECORD_REVIEW','APPROVED','FOLLOW_UP','CLOSED') OR \"ReviewRuleId\" IS NOT NULL) AND (\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED'))"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewRuleId }).HasConstraintName("FK_ManagementReview_ReviewRule").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(r => new { r.TenantId, r.MandateRuleId }).HasConstraintName("FK_ManagementReview_MandateRule").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(r => new { r.TenantId, r.IndependenceRuleId }).HasConstraintName("FK_ManagementReview_IndependenceRule").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.CycleNo).HasDefaultValue(1); b.HasIndex(r => new { r.TenantId, r.CompanyId, r.ReviewNo }).IsUnique(); b.HasIndex(r => new { r.TenantId, r.SavedAt, r.Id });
            b.Property(r => r.ReviewNo).HasMaxLength(50); b.Property(r => r.Kind).HasMaxLength(16); b.Property(r => r.Title).HasMaxLength(200); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.Provenance).HasMaxLength(32);
        });
        model.Entity<ManagementReviewItem>(b =>
        {
            b.ToTable("ManagementReviewItems", "governance", t => t.HasCheckConstraint("CK_ManagementReviewItem_Kind", "\"ItemRevision\">0 AND \"Kind\" IN ('PLAN','MINUTES','DECISION') AND (\"Kind\"='DECISION')=(\"ItemKey\"<>'')"));
            b.HasKey(r => new { r.TenantId, r.ReviewId, r.Kind, r.ItemKey, r.ItemRevision });
            b.HasOne<ManagementReview>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewId }).HasConstraintName("FK_ManagementReviewItem_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Kind).HasMaxLength(16); b.Property(r => r.ItemKey).HasMaxLength(40); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64);
        });
        model.Entity<ManagementReviewFact>(b =>
        {
            b.ToTable("ManagementReviewFacts", "governance", t => t.HasCheckConstraint("CK_ManagementReviewFact_Kind",
                "\"Kind\" IN ('SESSION_START','SESSION_FINISH','ATTENDANCE','DISCUSSION','DECISION_REPORTED','GENERAL') AND (\"OccurredAt\" IS NULL OR \"OccurredAt\"<=\"RecordedAt\") AND " +
                "(\"SupersedesId\" IS NULL)=(\"CorrectionReason\" IS NULL) AND (\"Kind\"<>'ATTENDANCE' OR (\"PersonId\" IS NULL)<>(\"PersonName\" IS NULL)) AND " +
                "(\"Kind\" IN ('SESSION_FINISH','ATTENDANCE'))=(\"Disposition\" IS NOT NULL) AND (\"OccurredAt\" IS NOT NULL OR \"Text\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.ReviewId, r.Id }); b.HasIndex(r => new { r.TenantId, r.ReviewId, r.SupersedesId }).IsUnique().HasFilter("\"SupersedesId\" IS NOT NULL");
            b.HasOne<ManagementReview>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewId }).HasConstraintName("FK_ManagementReviewFact_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<ManagementReviewFact>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewId, r.SupersedesId }).HasConstraintName("FK_ManagementReviewFact_Corrected").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Kind).HasMaxLength(24); b.Property(r => r.Disposition).HasMaxLength(24); b.Property(r => r.AgendaKey).HasMaxLength(40); b.Property(r => r.PersonName).HasMaxLength(200);
            b.Property(r => r.Text).HasMaxLength(4000); b.Property(r => r.CorrectionReason).HasMaxLength(1000);
        });
        model.Entity<ManagementReviewEvent>(b =>
        {
            b.ToTable("ManagementReviewEvents", "governance", t => t.HasCheckConstraint("CK_ManagementReviewEvent_State", "\"Revision\">0 AND " + States +
                " AND \"ReasonCode\" IN ('CREATE','PLAN_SAVE','MINUTES_SAVE','DECISION_SAVE','FACT','FACT_CORRECTION','CANCEL','STEP','SYNTHETIC_INCOMPLETE_DRAFT')"));
            b.HasKey(r => new { r.TenantId, r.ReviewId, r.Revision });
            b.HasOne<ManagementReview>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewId }).HasConstraintName("FK_ManagementReviewEvent_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ReasonCode).HasMaxLength(32); b.Property(r => r.Reason).HasMaxLength(1000);
        });
        model.Entity<ManagementReviewStep>(b =>
        {
            b.ToTable("ManagementReviewSteps", "governance", t => t.HasCheckConstraint("CK_ManagementReviewStep_Kind", "\"CycleNo\">0 AND \"Target\" IN " + In(ManagementReviewPolicy.Targets) + " AND \"Action\" IN " + In(ManagementReviewPolicy.Actions) +
                " AND (\"Outcome\" IS NULL OR \"Outcome\" IN " + In(ManagementReviewPolicy.Outcomes) + ") AND (\"Target\" IN ('DECISION','COMMITMENT'))=(\"ItemKey\"<>'') AND (\"Target\"='COMMITMENT')=(\"CommitmentKey\"<>'') AND " +
                "(\"Target\"='REVIEW')=(\"ItemRevision\"=0) AND \"ItemRevision\">=0 AND (\"Action\"='COMPLETE')=(\"Evidence\" IS NOT NULL) AND (\"Action\" IN ('REVIEW','VERIFY','EVALUATE','DECLINE','REOPEN'))=(\"Outcome\" IS NOT NULL) AND " +
                "(\"Target\" IN ('PLAN','MINUTES','DECISION'))=(\"ContentHash\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.ReviewId, r.Revision });
            b.HasOne<ManagementReviewEvent>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewId, r.Revision }).HasConstraintName("FK_ManagementReviewStep_Event").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Target).HasMaxLength(16); b.Property(r => r.ItemKey).HasMaxLength(40); b.Property(r => r.CommitmentKey).HasMaxLength(40); b.Property(r => r.Action).HasMaxLength(16);
            b.Property(r => r.Outcome).HasMaxLength(24); b.Property(r => r.ContentHash).HasMaxLength(64); b.Property(r => r.Evidence).HasMaxLength(4000);
        });
    }

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is ManagementReviewItem or ManagementReviewFact or ManagementReviewEvent or ManagementReviewStep && e.State != EntityState.Added))
            throw new InvalidOperationException("Management review texts, meeting facts and history are immutable.");
        if (changes.Any(e => e.Entity is ManagementReview && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("Revision" or "State" or "CycleNo" or "ReviewRuleId" or "MandateRuleId" or "IndependenceRuleId" or "ActorId" or "SavedAt" or "Provenance")) ||
             (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Management review identity is immutable; append one revision.");
    }
}
