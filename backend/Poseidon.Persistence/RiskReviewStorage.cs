using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// One human periodic review of one approved revision of a risk assessment. Append-only; the interval and the rule revision used are kept,
// so a later change of the company rule never rewrites an earlier due date. Not a permit, an expert risk acceptance or an HSE gate PASS.
public sealed class RiskPeriodicReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid AssessmentId { get; set; }
    public long AssessmentRevision { get; set; }
    public string Decision { get; set; } = "";
    public string Reason { get; set; } = "";
    public int? IntervalDays { get; set; }
    public Guid? RuleId { get; set; }
    public long? RuleRevision { get; set; }
    public DateOnly? NextDueOn { get; set; }
    public string AuthorsJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

internal static class RiskReviewStorage
{
    internal static void Configure(ModelBuilder model) => model.Entity<RiskPeriodicReview>(b =>
    {
        b.ToTable("RiskPeriodicReviews", "hse", t => t.HasCheckConstraint("CK_RiskPeriodicReview_Decision",
            "\"Decision\" IN ('" + string.Join("','", RiskReviewPolicy.Decisions) + "') AND length(\"Reason\")>=10 AND \"AssessmentRevision\">0 AND " +
            "(\"Decision\"<>'CONFIRM' OR \"IntervalDays\">0 AND \"NextDueOn\" IS NOT NULL AND \"RuleId\" IS NOT NULL) AND NOT (\"AuthorsJson\"::jsonb @> jsonb_build_array(\"ActorId\"::text))"));
        b.HasKey(r => new { r.TenantId, r.Id });
        b.HasOne<RiskAssessment>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.AssessmentId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
            .HasConstraintName("FK_RiskPeriodicReview_Assessment").OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(r => new { r.TenantId, r.AssessmentId, r.DecidedAt });
        b.Property(r => r.Decision).HasMaxLength(16); b.Property(r => r.Reason).HasMaxLength(1000); b.Property(r => r.AuthorsJson).HasColumnType("text");
    });

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RiskPeriodicReview && e.State != EntityState.Added)) throw new InvalidOperationException("Periodic risk reviews are immutable.");
    }
}
