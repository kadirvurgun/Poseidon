using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// NP-11, ISM Code 5.1.5. A mutable head with append-only revisions: every submitted edition of the Master stays readable as it was sent.
public sealed class SmsReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string State { get; set; } = SmsReviewPolicy.Draft;
    public long Revision { get; set; } = 1;
    // Grows with every correction that the Master opens after a submission.
    public int Edition { get; set; } = 1;
    public DateOnly? PeriodFrom { get; set; }
    public DateOnly? PeriodTo { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // The day of the submission that counts for the review interval; empty while nothing counts.
    public DateOnly? ReviewedOn { get; set; }
    public Guid CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class SmsReviewRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid ReviewId { get; set; }
    public long Revision { get; set; }
    public int Edition { get; set; } = 1;
    public string State { get; set; } = SmsReviewPolicy.Draft;
    public string Action { get; set; } = "CREATE";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}
// The answer of the company to one recommendation. Its text stays in the review: the Master wrote it.
public sealed class SmsReviewAction : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid ReviewId { get; set; }
    public Guid Id { get; set; }
    public string State { get; set; } = SmsReviewPolicy.Awaiting;
    public long Revision { get; set; } = 1;
    public Guid? OwnerId { get; set; }
    public DateOnly? DueOn { get; set; }
    public Guid? ReportedBy { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class SmsReviewActionStep : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid ActionId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "OPEN";
    public string State { get; set; } = SmsReviewPolicy.Awaiting;
    public Guid ActorId { get; set; }
    public Guid? OwnerId { get; set; }
    public DateOnly? DueOn { get; set; }
    // A reason of a decision, or what was done and where the proof is.
    public string? Reason { get; set; }
    public Guid? DocumentId { get; set; }
    // With REPORT: the record that proves the work, at the version it had then.
    public string? EvidenceKind { get; set; }
    public Guid? EvidenceId { get; set; }
    public long? EvidenceRevision { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal static class SmsReviewStorage
{
    private static readonly string[] Fixed = ["TenantId", "VesselId", "Id", "ReviewId", "CreatedBy", "CreatedAt"];
    private static bool Moved(EntityEntry e) => e.State == EntityState.Deleted || e.State == EntityState.Modified && (e.Properties.Any(p => p.IsModified && Fixed.Contains(p.Metadata.Name)) ||
        (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1) || e.State == EntityState.Added && (long)e.Property("Revision").CurrentValue! != 1;

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is SmsReviewRevision or SmsReviewActionStep && e.State != EntityState.Added)) throw new InvalidOperationException("The history of a review of the Master is immutable.");
        foreach (var e in changes.Where(e => e.Entity is SmsReview))
        {
            var row = (SmsReview)e.Entity;
            if (Moved(e) || e.State == EntityState.Added && (row.State != SmsReviewPolicy.Draft || row.Edition != 1 || row.ReviewedOn != null)) throw new InvalidOperationException("A review of the Master keeps its identity and grows by one revision.");
            // What was submitted stays as it is; a correction is a new edition.
            if (e.State == EntityState.Modified && e.Property("ContentJson").IsModified && ((string)e.Property("State").OriginalValue! != SmsReviewPolicy.Draft || row.State != SmsReviewPolicy.Draft)) throw new InvalidOperationException("A submitted review of the Master is closed.");
            if (!changes.Any(c => c.State == EntityState.Added && c.Entity is SmsReviewRevision r && r.TenantId == row.TenantId && r.ReviewId == row.Id && r.Revision == row.Revision && r.Edition == row.Edition && r.State == row.State && r.Hash == row.Hash))
                throw new InvalidOperationException("Every change of a review of the Master needs its revision.");
        }
        foreach (var e in changes.Where(e => e.Entity is SmsReviewAction))
        {
            var row = (SmsReviewAction)e.Entity;
            if (Moved(e) || e.State == EntityState.Added && row.State != SmsReviewPolicy.Awaiting) throw new InvalidOperationException("The answer to a recommendation keeps its identity and grows by one step.");
            if (!changes.Any(c => c.State == EntityState.Added && c.Entity is SmsReviewActionStep s && s.TenantId == row.TenantId && s.ActionId == row.Id && s.Revision == row.Revision && s.State == row.State && s.OwnerId == row.OwnerId && s.DueOn == row.DueOn))
                throw new InvalidOperationException("Every change of an answer to a recommendation needs its step.");
        }
    }

    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => $"'{v}'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SmsReview>(b => {
            b.ToTable("SmsReviews", "hse", t => t.HasCheckConstraint("CK_SmsReview_State", "\"Revision\" > 0 AND \"Edition\" > 0 AND " + In("State", SmsReviewPolicy.States) +
                " AND (\"PeriodFrom\" IS NULL OR \"PeriodTo\" IS NULL OR \"PeriodTo\" >= \"PeriodFrom\") AND (\"State\" IN ('DRAFT','WITHDRAWN') OR \"PeriodFrom\" IS NOT NULL AND \"PeriodTo\" IS NOT NULL) AND (\"State\" NOT IN ('SUBMITTED','ACKNOWLEDGED') OR \"ReviewedOn\" IS NOT NULL) AND (\"State\" NOT IN ('RETURNED','WITHDRAWN') OR \"ReviewedOn\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt }); b.HasIndex(x => new { x.TenantId, x.VesselId, x.ReviewedOn });
            // One review per vessel and period goes ashore; a correction is a new edition of it.
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.PeriodFrom, x.PeriodTo }).IsUnique().HasFilter("\"State\" IN ('SUBMITTED','ACKNOWLEDGED','RETURNED') OR \"Edition\" > 1").HasDatabaseName("IX_SmsReviews_OnePerPeriod");
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<SmsReviewRevision>(b => {
            b.ToTable("SmsReviewRevisions", "hse", t => t.HasCheckConstraint("CK_SmsReviewRevision", "\"Revision\" > 0 AND \"Edition\" > 0 AND " + In("State", SmsReviewPolicy.States) + " AND " + In("Action", SmsReviewPolicy.Actions) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'CREATE') AND (\"Action\" NOT IN ('RETURN','REVISE','WITHDRAW') OR char_length(\"Reason\") >= 10 AND \"Reason\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.ReviewId, x.Revision });
            b.HasOne<SmsReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.ReviewId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_SmsReviewRevisions_Review").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.ContentJson).HasColumnType("text"); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<SmsReviewAction>(b => {
            b.ToTable("SmsReviewActions", "hse", t => t.HasCheckConstraint("CK_SmsReviewAction_State", "\"Revision\" > 0 AND " + In("State", SmsReviewPolicy.ActionStates) +
                " AND (\"State\" NOT IN ('ACCEPTED','COMPLETION_REPORTED','CLOSED') OR \"OwnerId\" IS NOT NULL AND \"DueOn\" IS NOT NULL) AND (\"State\" NOT IN ('COMPLETION_REPORTED','CLOSED') OR \"ReportedBy\" IS NOT NULL)" +
                " AND (\"State\" = 'CLOSED') = (\"VerifiedBy\" IS NOT NULL) AND (\"VerifiedBy\" IS NULL OR \"VerifiedBy\" <> \"OwnerId\" AND \"VerifiedBy\" <> \"ReportedBy\")"));
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id }); b.HasIndex(x => new { x.TenantId, x.VesselId, x.State, x.DueOn });
            b.HasOne<SmsReview>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.ReviewId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_SmsReviewActions_Review").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<SmsReviewActionStep>(b => {
            b.ToTable("SmsReviewActionSteps", "hse", t => t.HasCheckConstraint("CK_SmsReviewActionStep", "\"Revision\" > 0 AND " + In("State", SmsReviewPolicy.ActionStates) + " AND " + In("Action", SmsReviewPolicy.ActionSteps) +
                " AND (\"Revision\" = 1) = (\"Action\" = 'OPEN') AND (\"Action\" IN ('OPEN','REOPEN','WITHDRAW') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\") >= 10) AND (\"Action\" = 'REPORT') = (\"DocumentId\" IS NOT NULL OR \"EvidenceId\" IS NOT NULL) AND (\"EvidenceId\" IS NULL) = (\"EvidenceKind\" IS NULL) AND (\"EvidenceId\" IS NULL) = (\"EvidenceRevision\" IS NULL)"));
            b.HasKey(x => new { x.TenantId, x.ActionId, x.Revision });
            b.HasOne<SmsReviewAction>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.ActionId }).HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_SmsReviewActionSteps_Action").OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(24); b.Property(x => x.Action).HasMaxLength(24); b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.EvidenceKind).HasMaxLength(24);
        });
    }
}
