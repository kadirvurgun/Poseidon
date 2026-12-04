using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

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

internal static class ManagementReviewStorage
{
    private const string States = "\"State\" IN ('DRAFT','IN_PROGRESS','CANCELLED')";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<ManagementReview>(b =>
        {
            b.ToTable("ManagementReviews", "governance", t => t.HasCheckConstraint("CK_ManagementReview_State",
                "\"Revision\">0 AND " + States + " AND \"Kind\" IN ('PERIODIC','EXTRAORDINARY') AND \"PeriodTo\">=\"PeriodFrom\" AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED'))"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Company>().WithMany().HasForeignKey(r => new { r.TenantId, r.CompanyId }).HasPrincipalKey(c => new { c.TenantId, c.Id }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.CompanyId, r.ReviewNo }).IsUnique(); b.HasIndex(r => new { r.TenantId, r.SavedAt, r.Id });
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
                " AND \"ReasonCode\" IN ('CREATE','PLAN_SAVE','MINUTES_SAVE','DECISION_SAVE','FACT','FACT_CORRECTION','CANCEL','SYNTHETIC_INCOMPLETE_DRAFT')"));
            b.HasKey(r => new { r.TenantId, r.ReviewId, r.Revision });
            b.HasOne<ManagementReview>().WithMany().HasForeignKey(r => new { r.TenantId, r.ReviewId }).HasConstraintName("FK_ManagementReviewEvent_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ReasonCode).HasMaxLength(32); b.Property(r => r.Reason).HasMaxLength(1000);
        });
    }

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is ManagementReviewItem or ManagementReviewFact or ManagementReviewEvent && e.State != EntityState.Added))
            throw new InvalidOperationException("Management review texts, meeting facts and history are immutable.");
        if (changes.Any(e => e.Entity is ManagementReview && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("Revision" or "State" or "ActorId" or "SavedAt" or "Provenance")) ||
             (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Management review identity is immutable; append one revision.");
    }
}
