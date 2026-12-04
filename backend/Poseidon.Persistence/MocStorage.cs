using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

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

internal static class MocStorage
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<MocRecord>(b =>
        {
            b.ToTable("MocRecords", "hse", t => t.HasCheckConstraint("CK_MocRecord_State",
                "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED') AND \"Provenance\" IN ('UserDeclaredUnverified','SyntheticUnverified') AND " +
                "(\"State\"<>'IN_REVIEW' OR \"SubmittedBy\" IS NOT NULL AND \"SubmittedRevision\" IS NOT NULL AND \"RiskRevision\" IS NOT NULL) AND " +
                "(\"State\"<>'APPROVED' OR \"ApprovedRevision\"=\"Revision\" AND \"SubmittedBy\" IS NOT NULL AND \"SubmittedBy\"<>\"ActorId\" AND \"RiskRevision\" IS NOT NULL) AND " +
                "(\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED') AND \"ApprovedRevision\" IS NULL AND \"SubmittedBy\" IS NULL)"));
            b.HasKey(r => new { r.TenantId, r.Id }); b.HasAlternateKey(r => new { r.TenantId, r.VesselId, r.Id }); b.Property(r => r.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasIndex(r => new { r.TenantId, r.MocNo }).IsUnique(); b.HasIndex(r => new { r.TenantId, r.VesselId, r.SavedAt, r.Id });
            b.Property(r => r.MocNo).HasMaxLength(50); b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ContentJson).HasColumnType("text");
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
                "\"Revision\">0 AND \"State\" IN ('DRAFT','IN_REVIEW','RETURNED','REJECTED','APPROVED','CANCELLED') AND " +
                "\"ReasonCode\" IN ('CREATE','EDIT','SUBMIT','REVIEW','RETURN','REJECT','APPROVE','CANCEL','REVISE','SYNTHETIC_INCOMPLETE_DRAFT')"));
            b.HasKey(r => new { r.TenantId, r.MocId, r.Revision });
            b.HasOne<MocRecord>().WithMany().HasForeignKey(r => new { r.TenantId, r.VesselId, r.MocId }).HasPrincipalKey(r => new { r.TenantId, r.VesselId, r.Id })
                .HasConstraintName("FK_MocRevision_Head").OnDelete(DeleteBehavior.Restrict);
            b.Property(r => r.State).HasMaxLength(16); b.Property(r => r.ReasonCode).HasMaxLength(32); b.Property(r => r.Reason).HasMaxLength(1000);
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
    }

    // Called by PoseidonDbContext before audit projection; rejects history rewrites.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is MocRevision or MocDecision && e.State != EntityState.Added)) throw new InvalidOperationException("Change management history and decisions are immutable.");
        if (changes.Any(e => e.Entity is MocVessel && e.State == EntityState.Modified)) throw new InvalidOperationException("A change management vessel link is added or removed, never rewritten.");
        if (changes.Any(e => e.Entity is MocRecord && (e.State == EntityState.Deleted || e.State == EntityState.Modified &&
            (e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("Revision" or "State" or "ContentJson" or "Hash" or "AuthorsJson" or "SubmittedBy" or "SubmittedRevision" or "RiskRevision" or "ApprovedRevision" or "ActorId" or "SavedAt" or "Provenance")) ||
             (long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1))))
            throw new InvalidOperationException("Change management ownership is immutable; append one revision.");
    }
}
