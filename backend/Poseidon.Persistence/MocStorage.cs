using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// 50.01 Rev3 §14-15 management of change. Mutable head (xmin) with append-only revisions and review records.
// VesselId is the lead vessel; every affected vessel is also a MocVessel row so that a scope check never parses JSON.
public sealed class MocRecord : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string MocNo { get; set; } = "";
    public long Revision { get; set; } = 1;
    public string State { get; set; } = "DRAFT";
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    // Editors of the current cycle (sorted GUID JSON); used for separation of duties.
    public string AuthorsJson { get; set; } = "[]";
    public Guid? SubmittedBy { get; set; }
    // Revision of the last submission. Reviews count only for the cycle they were given in.
    public long? SubmittedRevision { get; set; }
    public long? RiskRevision { get; set; }
    public long? ApprovedRevision { get; set; }
    // The impact assessment of this exact content; an edit and a new revision clear it.
    public Guid? ImpactId { get; set; }
    // The assessment of going back, for the open rollback request, and the state the request was made in.
    public Guid? RollbackImpactId { get; set; }
    public string? RollbackFrom { get; set; }
    public Guid CreatedBy { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}
public sealed class MocVessel : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid MocId { get; set; }
    public Guid VesselId { get; set; }
    // The lead vessel of the record: audit rows of a link stay in the scope of the record that changed.
    public Guid LeadVesselId { get; set; }
}
public sealed class MocRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid MocId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "DRAFT";
    public string ReasonCode { get; set; } = "";
    public string? Reason { get; set; }
    public string ContentJson { get; set; } = "{}";
    public string Hash { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
}
// Human review (TECHNICAL | SAFETY | OPERATIONS) or the final APPROVAL of one submission.
public sealed class MocDecision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid MocId { get; set; }
    public long SubmittedRevision { get; set; }
    public string ReviewType { get; set; } = "";
    public string Decision { get; set; } = "";
    public string ContentHash { get; set; } = "";
    public string Reason { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

// §14 (180): the effects of a change, or of going back, answered by a person with one approved version of the company method.
public sealed class MocImpactAssessment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid MocId { get; set; }
    public string Purpose { get; set; } = "CHANGE";
    public Guid RuleId { get; set; }
    public long RuleRevision { get; set; }
    public string AnswersJson { get; set; } = "[]";
    // INCOMPLETE: at least one required effect is still unknown.
    public string State { get; set; } = "INCOMPLETE";
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
// What a person recorded in a step after the approval; Revision is the history revision of that step.
public sealed class MocStep : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid MocId { get; set; }
    public long Revision { get; set; }
    public string Action { get; set; } = "";
    public string DetailJson { get; set; } = "{}";
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

internal static class MocStorage
{
    private static string In(IEnumerable<string> values) => "(" + string.Join(',', values.Select(v => "'" + v + "'")) + ")";
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<MocRecord>(b =>
        {
            b.ToTable("MocRecords", "hse", t => t.HasCheckConstraint("CK_MocRecord_State",
                "\"Revision\">0 AND \"State\" IN " + In(MocPolicy.States) + " AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL AND \"SubmittedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND " +
                "(\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND \"RiskRevision\" IS NOT NULL) AND " +
                "(\"State\" NOT IN " + In(MocPolicy.AppliedStates) + " OR \"ApprovedRevision\"<\"Revision\" AND \"ApprovedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND " +
                "(\"State\" NOT LIKE 'ROLL%' OR \"RollbackFrom\" IS NOT NULL) AND (\"RollbackFrom\" IS NULL OR \"RollbackFrom\" IN ('IMPLEMENTING','VERIFYING','VERIFIED','CLOSED')) AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasAlternateKey(r => new { r.TenantId, r.VesselId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.MocNo }).IsUnique(); b.HasIndex(r => new { r.TenantId, r.VesselId, r.SavedAt, r.Id });
            b.HasOne<MocImpactAssessment>().WithMany().HasForeignKey(r => new { r.TenantId, r.ImpactId }).HasConstraintName("FK_MocRecord_Impact").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<MocImpactAssessment>().WithMany().HasForeignKey(r => new { r.TenantId, r.RollbackImpactId }).HasConstraintName("FK_MocRecord_RollbackImpact").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.RollbackFrom).HasMaxLength(24); b.Property(r => r.MocNo).HasMaxLength(50); b.Property(r => r.State).HasMaxLength(24); b.Property(r => r.ContentJson).HasColumnType("text");
            b.Property(r => r.Hash).HasMaxLength(64); b.Property(r => r.AuthorsJson).HasColumnType("text"); b.Property(r => r.Provenance).HasMaxLength(32);
        });
        model.Entity<MocVessel>(b =>
        {
            b.ToTable("MocVessels", "hse"); b.HasKey(r => new { r.TenantId, r.MocId, r.VesselId }); b.HasIndex(r => new { r.TenantId, r.VesselId });
            b.HasOne<MocRecord>().WithMany().HasForeignKey(r => new { r.TenantId, r.LeadVesselId, r.MocId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_MocVessel_Head").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).HasConstraintName("FK_MocVessel_Vessel").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<MocRevision>(b =>
        {
            b.ToTable("MocRevisions", "hse", t => t.HasCheckConstraint("CK_MocRevision_State",
                "\"Revision\">0 AND \"State\" IN " + In(MocPolicy.States) + " AND \"ReasonCode\" IN " + In(MocPolicy.ReasonCodes)));
            b.HasKey(r => new { r.TenantId, r.MocId, r.Revision });
            b.HasOne<MocRecord>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.MocId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_MocRevision_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(24); b.Property(r => r.ReasonCode).HasMaxLength(32); b.Property(r => r.Reason).HasMaxLength(1000);
            b.Property(r => r.ContentJson).HasColumnType("text"); b.Property(r => r.Hash).HasMaxLength(64); b.Property(r => r.Provenance).HasMaxLength(32);
        });
        model.Entity<MocDecision>(b =>
        {
            b.ToTable("MocDecisions", "hse", t => t.HasCheckConstraint("CK_MocDecision_Kind",
                "\"ReviewType\" IN ('TECHNICAL','SAFETY','OPERATIONS','APPROVAL') AND \"Decision\" IN ('APPROVE','RETURN','REJECT') AND (\"ReviewType\"<>'APPROVAL' OR \"Decision\"='APPROVE') AND length(\"Reason\")>=10"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasIndex(r => new { r.TenantId, r.MocId, r.SubmittedRevision, r.ReviewType }).IsUnique();
            b.HasOne<MocRevision>().WithMany().HasForeignKey(r => new { r.TenantId, r.MocId, r.SubmittedRevision }).HasPrincipalKey(r => new { r.TenantId, r.MocId, r.Revision })
                .HasConstraintName("FK_MocDecision_Submission").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.ReviewType).HasMaxLength(16); b.Property(r => r.Decision).HasMaxLength(16); b.Property(r => r.ContentHash).HasMaxLength(64); b.Property(r => r.Reason).HasMaxLength(1000);
        });
        model.Entity<MocImpactAssessment>(b =>
        {
            b.ToTable("MocImpactAssessments", "hse", t => t.HasCheckConstraint("CK_MocImpactAssessment_State", "\"Purpose\" IN ('CHANGE','ROLLBACK') AND \"State\" IN ('COMPLETE','INCOMPLETE') AND \"RuleRevision\">0"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasIndex(r => new { r.TenantId, r.MocId, r.RecordedAt });
            // The head points to its current assessment, so this side names the vessel only and the trigger checks the change.
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).HasConstraintName("FK_MocImpactAssessment_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(r => new { r.TenantId, r.RuleId }).HasConstraintName("FK_MocImpactAssessment_Rule").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Purpose).HasMaxLength(16); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.AnswersJson).HasColumnType("text");
        });
        model.Entity<MocStep>(b =>
        {
            b.ToTable("MocSteps", "hse", t => t.HasCheckConstraint("CK_MocStep_Action", "\"Action\" IN " + In(MocPolicy.Actions)));
            b.HasKey(r => new { r.TenantId, r.MocId, r.Revision });
            b.HasOne<MocRevision>().WithMany().HasForeignKey(r => new { r.TenantId, r.MocId, r.Revision }).HasConstraintName("FK_MocStep_Revision").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).HasConstraintName("FK_MocStep_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.Action).HasMaxLength(32); b.Property(r => r.DetailJson).HasColumnType("text");
        });
    }

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is MocRevision or MocDecision or MocImpactAssessment or MocStep && e.State != EntityState.Added)) throw new InvalidOperationException("Change management history and decisions are immutable.");
        if (changes.Any(e => e.Entity is MocVessel && e.State == EntityState.Modified)) throw new InvalidOperationException("A change management vessel link is added or removed, never rewritten.");
        if (changes.Any(e => e.Entity is MocRecord && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("Revision" or "State" or "ContentJson" or "Hash" or "AuthorsJson" or "SubmittedBy" or "SubmittedRevision" or "RiskRevision" or "ApprovedRevision" or "ImpactId" or "RollbackImpactId" or "RollbackFrom" or "ActorId" or "SavedAt" or "Provenance")) ||
             (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Change management ownership is immutable; append one revision.");
    }
}
