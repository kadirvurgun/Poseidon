using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// RAD-007-S2: one AI description of an equipment photo and its single human decision. The suggestion is never a defect; a confirmation
// creates one Defect declaration (UserDeclaredUnverified) with the person's text in the same audited transaction.
public sealed class PhotoDefectDraft : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid FileId { get; set; }
    public long FileRevision { get; set; }
    public string FileChecksum { get; set; } = "";
    public string Task { get; set; } = "DEFECT_OBSERVATION";
    public string PromptVersion { get; set; } = "";
    public string State { get; set; } = "PENDING";
    public string? ProviderCode { get; set; }
    public string? ModelCode { get; set; }
    public string? ObservationStatus { get; set; }
    public string? SuggestedKind { get; set; }
    public string? SuggestedText { get; set; }
    public decimal? Confidence { get; set; }
    public string? FailureCode { get; set; }
    public Guid RequestedBy { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? AnsweredAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    public Guid? DefectId { get; set; }
    public string Provenance { get; set; } = "AiSuggestionUnverified";
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class PhotoDefectStorage
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PhotoDefectDraft>(b => {
            b.ToTable("PhotoDefectDrafts", "technical", t => {
                t.HasCheckConstraint("CK_PhotoDefectDraft_State", "\"State\" IN ('PENDING','SUGGESTED','NOTHING_FOUND','UNREADABLE','FAILED','CONFIRMED','REJECTED') AND " +
                    "\"Task\" = 'DEFECT_OBSERVATION' AND \"Revision\" > 0 AND \"FileRevision\" > 0 AND \"Provenance\" = 'AiSuggestionUnverified'");
                // Only an OBSERVED answer carries a kind and a text, and an OBSERVED answer always does.
                t.HasCheckConstraint("CK_PhotoDefectDraft_Answer", "(\"ObservationStatus\" IS NULL OR \"ObservationStatus\" IN ('OBSERVED','NOTHING_VISIBLE','UNREADABLE')) AND " +
                    "((\"ObservationStatus\" = 'OBSERVED') = (\"SuggestedKind\" IS NOT NULL)) AND ((\"ObservationStatus\" = 'OBSERVED') = (\"SuggestedText\" IS NOT NULL)) AND " +
                    "(\"Confidence\" IS NULL OR \"Confidence\" BETWEEN 0 AND 1) AND (\"State\" <> 'PENDING' OR \"ObservationStatus\" IS NULL AND \"AnsweredAt\" IS NULL) AND " +
                    "(\"State\" <> 'SUGGESTED' OR \"ObservationStatus\" = 'OBSERVED') AND (\"State\" <> 'NOTHING_FOUND' OR \"ObservationStatus\" = 'NOTHING_VISIBLE') AND " +
                    "(\"State\" <> 'UNREADABLE' OR \"ObservationStatus\" = 'UNREADABLE') AND (\"State\" <> 'FAILED' OR \"FailureCode\" IS NOT NULL AND \"ObservationStatus\" IS NULL)");
                // A decision is a person's record; a confirmation always points at the declaration it created.
                t.HasCheckConstraint("CK_PhotoDefectDraft_Decision", "((\"State\" IN ('CONFIRMED','REJECTED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND " +
                    "((\"State\" = 'CONFIRMED') = (\"DefectId\" IS NOT NULL)) AND (\"State\" <> 'REJECTED' OR \"DecisionReason\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.RequestedAt });
            b.HasIndex(x => new { x.TenantId, x.DefectId }).IsUnique().HasFilter("\"DefectId\" IS NOT NULL");
            b.Property(x => x.FileChecksum).HasMaxLength(64); b.Property(x => x.Task).HasMaxLength(24); b.Property(x => x.PromptVersion).HasMaxLength(40);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ProviderCode).HasMaxLength(24); b.Property(x => x.ModelCode).HasMaxLength(64);
            b.Property(x => x.ObservationStatus).HasMaxLength(16); b.Property(x => x.SuggestedKind).HasMaxLength(24); b.Property(x => x.SuggestedText).HasMaxLength(600);
            b.Property(x => x.Confidence).HasPrecision(4, 3); b.Property(x => x.FailureCode).HasMaxLength(40); b.Property(x => x.DecisionReason).HasMaxLength(500);
            b.Property(x => x.Provenance).HasMaxLength(40); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_PhotoDefectDraft_Vessel").OnDelete(DeleteBehavior.Restrict);
            // The photo of this vessel at the pinned revision and checksum (AK_StoredFiles_Evidence).
            b.HasOne<StoredFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.FileId, x.FileRevision, x.FileChecksum })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id, x.Revision, x.Checksum }).HasConstraintName("FK_PhotoDefectDraft_File").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Defect>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.DefectId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_PhotoDefectDraft_Defect").OnDelete(DeleteBehavior.Restrict);
        });
    }

    // A draft is answered once by the service and decided once by a person; it is never deleted and its photo pin never moves.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is PhotoDefectDraft && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !PmsStorage.DraftStep(e,
            ["SUGGESTED", "NOTHING_FOUND", "UNREADABLE", "FAILED"], ["ProviderCode", "ModelCode", "ObservationStatus", "SuggestedKind", "SuggestedText", "Confidence", "FailureCode", "AnsweredAt"], "DefectId"))))
            throw new InvalidOperationException("A photo defect draft is answered once and decided once; its photo and request are immutable.");
    }
}
