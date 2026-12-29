using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// RAD-007-S3: one AI reading of an equipment nameplate photo and its single human decision. The reading is never written into equipment by the
// server; a confirmation links the photo to the equipment a person chose and, when the person typed plate values, records the equipment revision
// that this person's values created in the same audited transaction.
public sealed class PhotoNameplateDraft : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid FileId { get; set; }
    public long FileRevision { get; set; }
    public string FileChecksum { get; set; } = "";
    public string Task { get; set; } = "NAMEPLATE_READING";
    public string PromptVersion { get; set; } = "";
    public string State { get; set; } = "PENDING";
    public string? ProviderCode { get; set; }
    public string? ModelCode { get; set; }
    public string? ReadStatus { get; set; }
    public string? SuggestedMaker { get; set; }
    public string? SuggestedModel { get; set; }
    public string? SuggestedSerial { get; set; }
    public decimal? Confidence { get; set; }
    public string? FailureCode { get; set; }
    public Guid RequestedBy { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? AnsweredAt { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecisionReason { get; set; }
    // The equipment a person chose, its revision at (or created by) the confirmation, and the plate fields the person typed into it.
    public Guid? AssetId { get; set; }
    public long? AssetRevision { get; set; }
    public string? AppliedFields { get; set; }
    public string Provenance { get; set; } = "AiSuggestionUnverified";
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

internal static class PhotoNameplateStorage
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<PhotoNameplateDraft>(b => {
            b.ToTable("PhotoNameplateDrafts", "technical", t => {
                t.HasCheckConstraint("CK_PhotoNameplateDraft_State", "\"State\" IN ('PENDING','SUGGESTED','UNREADABLE','NOT_FOUND','FAILED','CONFIRMED','REJECTED') AND " +
                    "\"Task\" = 'NAMEPLATE_READING' AND \"Revision\" > 0 AND \"FileRevision\" > 0 AND \"Provenance\" = 'AiSuggestionUnverified'");
                // Only a READ answer carries plate values, and a READ answer carries at least one.
                t.HasCheckConstraint("CK_PhotoNameplateDraft_Answer", "(\"ReadStatus\" IS NULL OR \"ReadStatus\" IN ('READ','UNREADABLE','NOT_PRESENT')) AND " +
                    "((\"ReadStatus\" = 'READ') = (\"SuggestedMaker\" IS NOT NULL OR \"SuggestedModel\" IS NOT NULL OR \"SuggestedSerial\" IS NOT NULL)) AND " +
                    "(\"Confidence\" IS NULL OR \"Confidence\" BETWEEN 0 AND 1) AND (\"State\" <> 'PENDING' OR \"ReadStatus\" IS NULL AND \"AnsweredAt\" IS NULL) AND " +
                    "(\"State\" <> 'SUGGESTED' OR \"ReadStatus\" = 'READ') AND (\"State\" <> 'UNREADABLE' OR \"ReadStatus\" = 'UNREADABLE') AND " +
                    "(\"State\" <> 'NOT_FOUND' OR \"ReadStatus\" = 'NOT_PRESENT') AND (\"State\" <> 'FAILED' OR \"FailureCode\" IS NOT NULL AND \"ReadStatus\" IS NULL)");
                // A decision is a person's record; a confirmation always names the equipment, its revision and the fields typed into it.
                t.HasCheckConstraint("CK_PhotoNameplateDraft_Decision", "((\"State\" IN ('CONFIRMED','REJECTED')) = (\"DecidedBy\" IS NOT NULL AND \"DecidedAt\" IS NOT NULL)) AND " +
                    "((\"State\" = 'CONFIRMED') = (\"AssetId\" IS NOT NULL)) AND ((\"AssetId\" IS NULL) = (\"AssetRevision\" IS NULL)) AND ((\"AssetId\" IS NULL) = (\"AppliedFields\" IS NULL)) AND " +
                    "(\"AppliedFields\" IS NULL OR \"AppliedFields\" IN ('','MAKER','MODEL','SERIAL','MAKER,MODEL','MAKER,SERIAL','MODEL,SERIAL','MAKER,MODEL,SERIAL')) AND " +
                    "(\"State\" <> 'REJECTED' OR \"DecisionReason\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.RequestedAt });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.AssetId });
            b.Property(x => x.FileChecksum).HasMaxLength(64); b.Property(x => x.Task).HasMaxLength(24); b.Property(x => x.PromptVersion).HasMaxLength(40);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.ProviderCode).HasMaxLength(24); b.Property(x => x.ModelCode).HasMaxLength(64);
            b.Property(x => x.ReadStatus).HasMaxLength(16); b.Property(x => x.SuggestedMaker).HasMaxLength(80); b.Property(x => x.SuggestedModel).HasMaxLength(80);
            b.Property(x => x.SuggestedSerial).HasMaxLength(80); b.Property(x => x.Confidence).HasPrecision(4, 3); b.Property(x => x.FailureCode).HasMaxLength(40);
            b.Property(x => x.DecisionReason).HasMaxLength(500); b.Property(x => x.AppliedFields).HasMaxLength(24);
            b.Property(x => x.Provenance).HasMaxLength(40); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_PhotoNameplateDraft_Vessel").OnDelete(DeleteBehavior.Restrict);
            // The photo of this vessel at the pinned revision and checksum (AK_StoredFiles_Evidence).
            b.HasOne<StoredFile>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.FileId, x.FileRevision, x.FileChecksum })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id, x.Revision, x.Checksum }).HasConstraintName("FK_PhotoNameplateDraft_File").OnDelete(DeleteBehavior.Restrict);
            // The chosen equipment of this vessel (AssetRevision: its revision after the confirmation; older equipment may have no revision row).
            b.HasOne<Asset>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.AssetId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_PhotoNameplateDraft_Asset").OnDelete(DeleteBehavior.Restrict);
        });
    }

    // A draft is answered once by the service and decided once by a person; it is never deleted and its photo pin never moves.
    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is PhotoNameplateDraft && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !PmsStorage.DraftStep(e,
            ["SUGGESTED", "UNREADABLE", "NOT_FOUND", "FAILED"], ["ProviderCode", "ModelCode", "ReadStatus", "SuggestedMaker", "SuggestedModel", "SuggestedSerial", "Confidence", "FailureCode", "AnsweredAt"],
            "AssetId", "AssetRevision", "AppliedFields"))))
            throw new InvalidOperationException("A photo nameplate draft is answered once and decided once; its photo and request are immutable.");
    }
}
