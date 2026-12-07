using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// PTW (50.01 Rev3 paragraphs 468-668, N19-N39). One mutable head per permit (xmin) whose Revision moves with every command, and one
// append-only event per command. Isolation points keep their own applied/verified/removed people; gas readings are append-only measurements.
public sealed class WorkPermit : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string PermitNo { get; set; } = "";
    public long Revision { get; set; } = 1;
    public string State { get; set; } = PermitToWorkPolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // Everybody who wrote or submitted the content (sorted GUID JSON); none of them returns, rejects, approves or resumes it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? SubmittedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    // The linked risk assessment of the content, kept as a column so the high-risk work view finds the permit of an assessment.
    public Guid? RiskAssessmentId { get; set; }
    // The approved risk assessment revision the approval was given for.
    public long? RiskRevision { get; set; }
    public bool EverActive { get; set; }
    public string? HandbackJson { get; set; }
    public Guid? HandbackBy { get; set; }
    // SIMOPS review (B-03): the overlap set a person with the approval right reviewed, by its hash; a changed set makes it stale (never deleted).
    public string? SimopsReviewHash { get; set; }
    public Guid? SimopsReviewedBy { get; set; }
    public DateTimeOffset? SimopsReviewedAt { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
public sealed class WorkPermitEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid PermitId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string State { get; set; } = PermitToWorkPolicy.Draft;
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
public sealed class WorkPermitIsolation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid PermitId { get; set; }
    public Guid Id { get; set; }
    public string Description { get; set; } = "";
    public string Method { get; set; } = "";
    public string State { get; set; } = PermitToWorkPolicy.Planned;
    public Guid AddedBy { get; set; }
    public Guid? AppliedBy { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? RemovedBy { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    public uint Version { get; set; }
}
public sealed class WorkPermitGasReading : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid PermitId { get; set; }
    public Guid Id { get; set; }
    public DateTimeOffset MeasuredAt { get; set; }
    public string Location { get; set; } = "";
    public decimal? O2 { get; set; }
    public decimal? Lel { get; set; }
    public decimal? H2s { get; set; }
    public decimal? Co { get; set; }
    public string Device { get; set; } = "";
    public DateOnly? CalibrationDueOn { get; set; }
    // The company threshold rule in force when the value was written and the result against it (the current rule decides the gate).
    public Guid? RuleId { get; set; }
    public long? RuleRevision { get; set; }
    public string Result { get; set; } = "NO_LIMITS";
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

internal static class PermitToWorkStorage
{
    private static string In(IEnumerable<string> values) => "(" + string.Join(',', values.Select(v => "'" + v + "'")) + ")";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<WorkPermit>(b =>
        {
            b.ToTable("WorkPermits", "hse", t => t.HasCheckConstraint("CK_WorkPermit_State",
                "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN " + In(PermitToWorkPolicy.States) + " AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"State\" IN ('DRAFT','CANCELLED') OR \"SubmittedBy\" IS NOT NULL) AND " +
                "(\"State\" NOT IN ('ISSUED','ACTIVE','SUSPENDED','HANDBACK_PENDING','CLOSED') OR \"ApprovedBy\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL AND \"ApprovedBy\"<>\"SubmittedBy\") AND " +
                "(\"State\" NOT IN ('HANDBACK_PENDING','CLOSED') OR \"HandbackJson\" IS NOT NULL AND \"HandbackBy\" IS NOT NULL) AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedBy\" IS NULL AND \"SubmittedBy\" IS NULL AND \"SimopsReviewHash\" IS NULL) AND " +
                "(\"SimopsReviewHash\" IS NULL AND \"SimopsReviewedBy\" IS NULL AND \"SimopsReviewedAt\" IS NULL OR length(\"SimopsReviewHash\")=64 AND \"SimopsReviewedBy\" IS NOT NULL AND \"SimopsReviewedAt\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasAlternateKey(r => new { r.TenantId, r.VesselId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasIndex(r => new { r.TenantId, r.PermitNo }).IsUnique();
            b.HasIndex(r => new { r.TenantId, r.VesselId, r.State, r.SavedAt });
            b.HasIndex(r => new { r.TenantId, r.VesselId, r.RiskAssessmentId });
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.PermitNo).HasMaxLength(50); b.Property(r => r.State).HasMaxLength(24); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64);
            b.Property(r => r.AuthorsJson).HasColumnType("text"); b.Property(r => r.HandbackJson).HasColumnType("text"); b.Property(r => r.Provenance).HasMaxLength(32);
            b.Property(r => r.SimopsReviewHash).HasMaxLength(64);
        });
        model.Entity<WorkPermitEvent>(b =>
        {
            b.ToTable("WorkPermitEvents", "hse", t => t.HasCheckConstraint("CK_WorkPermitEvent_Values",
                "\"Revision\">0 AND length(\"Hash\")=64 AND \"State\" IN " + In(PermitToWorkPolicy.States) + " AND \"Action\" IN " + In(PermitToWorkPolicy.EventActions) +
                " AND (\"Action\" NOT IN " + In(PermitToWorkPolicy.ReasonActions) + " OR \"Reason\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.PermitId, r.Revision });
            b.HasOne<WorkPermit>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.PermitId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_WorkPermitEvent_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Action).HasMaxLength(24); b.Property(r => r.State).HasMaxLength(24); b.Property(r => r.Reason).HasMaxLength(1000); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64);
        });
        model.Entity<WorkPermitIsolation>(b =>
        {
            b.ToTable("WorkPermitIsolations", "hse", t => t.HasCheckConstraint("CK_WorkPermitIsolation_State",
                "\"State\" IN " + In(PermitToWorkPolicy.IsolationStates) + " AND (\"State\"='PLANNED' OR \"AppliedBy\" IS NOT NULL AND \"AppliedAt\" IS NOT NULL) AND " +
                "(\"VerifiedBy\" IS NULL OR \"VerifiedBy\"<>\"AppliedBy\") AND (\"State\"<>'VERIFIED' OR \"VerifiedBy\" IS NOT NULL) AND (\"State\"<>'REMOVED' OR \"RemovedBy\" IS NOT NULL AND \"RemovedAt\" IS NOT NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id });
            b.HasIndex(r => new { r.TenantId, r.PermitId });
            b.Property(r => r.Version).IsRowVersion();
            b.HasOne<WorkPermit>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.PermitId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_WorkPermitIsolation_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Description).HasMaxLength(200); b.Property(r => r.Method).HasMaxLength(200); b.Property(r => r.State).HasMaxLength(16);
        });
        model.Entity<WorkPermitGasReading>(b =>
        {
            b.ToTable("WorkPermitGasReadings", "hse", t => t.HasCheckConstraint("CK_WorkPermitGasReading_Values",
                "\"Result\" IN " + In(PermitToWorkPolicy.GasResults) + " AND (\"O2\" IS NOT NULL OR \"Lel\" IS NOT NULL OR \"H2s\" IS NOT NULL OR \"Co\" IS NOT NULL) AND " +
                "(\"O2\" IS NULL OR \"O2\" BETWEEN 0 AND 100) AND (\"Lel\" IS NULL OR \"Lel\" BETWEEN 0 AND 100) AND (\"H2s\" IS NULL OR \"H2s\">=0) AND (\"Co\" IS NULL OR \"Co\">=0) AND ((\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL))"));
            b.HasKey(r => new { r.TenantId, r.Id });
            b.HasIndex(r => new { r.TenantId, r.PermitId, r.MeasuredAt });
            b.HasOne<WorkPermit>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.PermitId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_WorkPermitGasReading_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Location).HasMaxLength(200); b.Property(r => r.Device).HasMaxLength(200); b.Property(r => r.Result).HasMaxLength(24);
            b.Property(r => r.O2).HasPrecision(9, 2); b.Property(r => r.Lel).HasPrecision(9, 2); b.Property(r => r.H2s).HasPrecision(9, 2); b.Property(r => r.Co).HasPrecision(9, 2);
        });
    }

    // Called before audit projection: history and measurements are never rewritten, a head moves by exactly one revision, a point keeps its people.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is WorkPermitEvent or WorkPermitGasReading && e.State != EntityState.Added))
            throw new InvalidOperationException("Permit events and gas readings are append-only.");
        if (changes.Any(e => e.Entity is WorkPermit && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property("VesselId").IsModified || e.Property("PermitNo").IsModified || (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("A permit stays with its vessel and number; add one revision instead of changing or deleting.");
        if (changes.Any(e => e.Entity is WorkPermitIsolation && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            e.Properties.Any(p => p.IsModified && p.OriginalValue != null && p.Metadata.Name is "PermitId" or "VesselId" or "Description" or "Method" or "AddedBy" or "AppliedBy" or "AppliedAt" or "VerifiedBy" or "VerifiedAt" or "RemovedBy" or "RemovedAt"))))
            throw new InvalidOperationException("An isolation point records who applied, verified and removed it once; it is never rewritten or deleted.");
    }
}
