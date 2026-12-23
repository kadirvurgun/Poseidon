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
    // UAT3 legacy SIMOPS review (B-03) by a person with the permit approval right. Kept as history only, no longer written and no longer counted by the
    // gate: since UAT4 the gate reads an APPROVED SimopsReview record of an independent coordinator (50.01 paragraphs 176-177, 831-838).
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
    // Optional exact equipment register reference (technical.Assets of the same vessel, N21/N28); the description stays the human text.
    public Guid? AssetId { get; set; }
    public string State { get; set; } = PermitToWorkPolicy.Planned;
    public Guid AddedBy { get; set; }
    public Guid? AppliedBy { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public Guid? VerifiedBy { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public Guid? RemovedBy { get; set; }
    public DateTimeOffset? RemovedAt { get; set; }
    // OFF-05: added from an offline capture (PermitToWorkOfflineRules.Isolation). Stored, never verified by itself:
    // the point stays PLANNED until a person applies and another verifies it online.
    public bool CapturedOffline { get; set; }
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
    // OFF-05: measured and captured without a connection ("captured offline, not verified"). Never gate evidence:
    // the permit gate and stage read only online readings; verification stays an online human action (§7.6).
    public bool CapturedOffline { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

// SIMOPS review record (50.01 Rev3 paragraphs 175-177, 831-838). One mutable head per review (xmin) whose Revision moves with every command and one
// append-only event per command. The membership (overlap set) and its hash are frozen by the server at submission; the decision belongs to an
// independent coordinator and is never copied into a revision (REVISE clears it; the approved snapshot stays in the events).
public sealed class SimopsReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    // The permit whose overlap set this review covers.
    public Guid PermitId { get; set; }
    public long Revision { get; set; } = 1;
    public string State { get; set; } = SimopsReviewPolicy.Draft;
    public string ContentJson { get; set; } = "{}";
    public string ContentHash { get; set; } = "";
    public string? MembershipJson { get; set; }
    public string? MembershipHash { get; set; }
    // Everybody who wrote, submitted or revised it (sorted GUID JSON); none of them decides it.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? Decision { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
public sealed class SimopsReviewEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid ReviewId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string State { get; set; } = SimopsReviewPolicy.Draft;
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string ContentHash { get; set; } = "";
    public string? MembershipJson { get; set; }
    public string? MembershipHash { get; set; }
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
            b.HasIndex(r => new { r.TenantId, r.VesselId, r.AssetId });
        });
        model.Entity<SimopsReview>(b =>
        {
            b.ToTable("SimopsReviews", "hse", t => t.HasCheckConstraint("CK_SimopsReview_State",
                "\"Revision\">0 AND length(\"ContentHash\")=64 AND \"State\" IN " + In(SimopsReviewPolicy.States) + " AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"MembershipHash\" IS NULL OR length(\"MembershipHash\")=64) AND ((\"MembershipHash\" IS NULL)=(\"MembershipJson\" IS NULL)) AND " +
                "(\"State\" NOT IN ('IN_REVIEW','APPROVED','REJECTED') OR \"MembershipHash\" IS NOT NULL AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedAt\" IS NOT NULL) AND " +
                "(\"Decision\" IS NULL AND \"DecidedBy\" IS NULL AND \"DecidedAt\" IS NULL AND \"DecisionReason\" IS NULL OR \"Decision\" IN " + In(SimopsReviewPolicy.Decisions) +
                " AND \"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL AND \"DecisionReason\" IS NOT NULL AND \"DecidedBy\"<>\"SubmittedBy\") AND " +
                "(\"State\"<>'APPROVED' OR \"Decision\"='APPROVE') AND (\"State\"<>'REJECTED' OR \"Decision\"='REJECT') AND (\"State\" NOT IN ('DRAFT','IN_REVIEW') OR \"Decision\" IS NULL) AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','WITHDRAWN') AND \"SubmittedBy\" IS NULL AND \"Decision\" IS NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasAlternateKey(r => new { r.TenantId, r.VesselId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            // At most one live review per permit; a withdrawn one stays as history and a new one may be opened.
            b.HasIndex(r => new { r.TenantId, r.PermitId }).IsUnique().HasFilter("\"State\"<>'WITHDRAWN'").HasDatabaseName("IX_SimopsReviews_LivePermit");
            b.HasIndex(r => new { r.TenantId, r.VesselId, r.PermitId, r.SavedAt });
            b.HasOne<WorkPermit>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.PermitId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_SimopsReview_Permit").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.ContentHash).HasMaxLength(64);
            b.Property(r => r.MembershipJson).HasColumnType("text"); b.Property(r => r.MembershipHash).HasMaxLength(64); b.Property(r => r.AuthorsJson).HasColumnType("text");
            b.Property(r => r.Decision).HasMaxLength(16); b.Property(r => r.DecisionReason).HasMaxLength(1000); b.Property(r => r.Provenance).HasMaxLength(32);
        });
        model.Entity<SimopsReviewEvent>(b =>
        {
            b.ToTable("SimopsReviewEvents", "hse", t => t.HasCheckConstraint("CK_SimopsReviewEvent_Values",
                "\"Revision\">0 AND length(\"ContentHash\")=64 AND \"State\" IN " + In(SimopsReviewPolicy.States) + " AND \"Action\" IN " + In(SimopsReviewPolicy.Actions) +
                " AND (\"Action\" NOT IN " + In(SimopsReviewPolicy.ReasonActions) + " OR \"Reason\" IS NOT NULL) AND (\"MembershipHash\" IS NULL OR length(\"MembershipHash\")=64)"));
            b.HasKey(r => new { r.TenantId, r.ReviewId, r.Revision });
            b.HasOne<SimopsReview>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.ReviewId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_SimopsReviewEvent_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Action).HasMaxLength(16); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.Reason).HasMaxLength(1000); b.Property(r => r.ContentJson).HasColumnType("text");
            b.Property(r => r.ContentHash).HasMaxLength(64); b.Property(r => r.MembershipJson).HasColumnType("text"); b.Property(r => r.MembershipHash).HasMaxLength(64);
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
            (e.Property("CapturedOffline").IsModified || e.Properties.Any(p => p.IsModified && p.OriginalValue != null && p.Metadata.Name is "PermitId" or "VesselId" or "Description" or "Method" or "AssetId" or "AddedBy" or "AppliedBy" or "AppliedAt" or "VerifiedBy" or "VerifiedAt" or "RemovedBy" or "RemovedAt")))))
            throw new InvalidOperationException("An isolation point records who applied, verified and removed it once; it is never rewritten or deleted.");
        if (changes.Any(e => e.Entity is SimopsReviewEvent && e.State != EntityState.Added))
            throw new InvalidOperationException("SIMOPS review events are append-only.");
        if (changes.Any(e => e.Entity is SimopsReview && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Property("VesselId").IsModified || e.Property("PermitId").IsModified || e.Property("Provenance").IsModified && (string?)e.Property("Provenance").OriginalValue != "SyntheticUnverified" ||
             (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("A SIMOPS review stays with its vessel and permit; add one revision instead of changing or deleting.");
    }
}
