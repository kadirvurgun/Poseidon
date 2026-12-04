using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-CARGO storage (62.03). The head holds the closed values that lists and checks need. Every step adds one immutable revision;
// only a saved declaration carries content. No column can hold a limit, a rule result, a confirmed classification or a passed check.
public sealed class CargoCase : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Form { get; set; } = CargoCasePolicy.Unknown;
    public string State { get; set; } = CargoCasePolicy.Draft;
    // Only while a retraction waits for its second person: where a refused request returns to, and the named cause.
    public string? PriorState { get; set; }
    public string? RetractionCause { get; set; }
    // How often a declaration was submitted. Observations and reviews belong to one of these versions.
    public long VersionNo { get; set; }
    public long ContentRevision { get; set; } = 1;
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

public sealed class CargoCaseRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CaseId { get; set; }
    public long Revision { get; set; }
    public Guid VesselId { get; set; }
    public long VersionNo { get; set; }
    public string State { get; set; } = CargoCasePolicy.Draft;
    public string Action { get; set; } = CargoCasePolicy.Save;
    public string? Cause { get; set; }
    public string? ContentJson { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

public sealed class CargoObservation : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid CaseId { get; set; }
    public Guid VesselId { get; set; }
    public long VersionNo { get; set; }
    public long Revision { get; set; }
    public string Kind { get; set; } = CargoObservationPolicy.Kinds[0];
    public string Outcome { get; set; } = CargoObservationPolicy.Unknown;
    public string Description { get; set; } = "";
    public DateTimeOffset ObservedAt { get; set; }
    // A correction never changes the corrected observation. It has one successor at most.
    public Guid? Supersedes { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// The decision of a second person about the classification (no observation) or about one observation.
public sealed class CargoReview : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid CaseId { get; set; }
    public long Revision { get; set; }
    public Guid VesselId { get; set; }
    public long VersionNo { get; set; }
    public Guid? ObservationId { get; set; }
    public string Result { get; set; } = CargoObservationPolicy.Unknown;
    public string Reason { get; set; } = "";
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

internal static class CargoStorage
{
    private static string In(string column, IEnumerable<string> values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => "'" + v + "'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CargoCase>(b => {
            b.ToTable("CargoCases", "cargo", t => t.HasCheckConstraint("CK_CargoCase_Values", In("State", CargoCasePolicy.States) + " AND " + In("Form", CargoCasePolicy.Forms) +
                " AND \"Revision\">0 AND \"ContentRevision\">0 AND \"ContentRevision\"<=\"Revision\" AND \"VersionNo\">=0 AND (\"State\" NOT IN ('SUBMITTED','CLOSED') OR \"VersionNo\">0)" +
                " AND (\"State\"='RETRACTION_REQUESTED')=(\"PriorState\" IS NOT NULL) AND (\"PriorState\" IS NULL OR \"PriorState\" IN ('DRAFT','SUBMITTED'))" +
                " AND (\"State\" IN ('RETRACTION_REQUESTED','RETRACTED'))=(\"RetractionCause\" IS NOT NULL) AND (\"RetractionCause\" IS NULL OR " + In("RetractionCause", CargoCasePolicy.Causes) + ")" +
                " AND \"Code\" ~ '^[A-Z0-9_-]{2,40}$' AND length(btrim(\"Name\"))>0"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Code }).IsUnique();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(40); b.Property(x => x.Name).HasMaxLength(240); b.Property(x => x.Form).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.PriorState).HasMaxLength(32);
            b.Property(x => x.RetractionCause).HasMaxLength(32); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<CargoCaseRevision>(b => {
            b.ToTable("CargoCaseRevisions", "cargo", t => t.HasCheckConstraint("CK_CargoCaseRevision_Values", In("State", CargoCasePolicy.States) + " AND " + In("Action", CargoCasePolicy.RevisionActions) +
                " AND \"Revision\">0 AND \"VersionNo\">=0 AND (\"Action\"='SAVE')=(\"ContentJson\" IS NOT NULL) AND (\"Action\"='REQUEST_RETRACTION')=(\"Cause\" IS NOT NULL) AND (\"Cause\" IS NULL OR " + In("Cause", CargoCasePolicy.Causes) + ")" +
                " AND (\"Action\" IN ('SAVE','SUBMIT','OBSERVE','REVIEW_OBSERVATION','REVIEW_CLASSIFICATION') OR \"Reason\" IS NOT NULL AND char_length(\"Reason\")>=10) AND (\"Action\"='ACCEPT_RETRACTION')=(\"State\"='RETRACTED')"));
            b.HasKey(x => new { x.TenantId, x.CaseId, x.Revision });
            b.HasOne<CargoCase>().WithMany().HasForeignKey(x => new { x.TenantId, x.CaseId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(32); b.Property(x => x.Action).HasMaxLength(32); b.Property(x => x.Cause).HasMaxLength(32); b.Property(x => x.Reason).HasMaxLength(2000); b.Property(x => x.ContentJson).HasColumnType("text");
        });
        model.Entity<CargoObservation>(b => {
            b.ToTable("CargoObservations", "cargo", t => t.HasCheckConstraint("CK_CargoObservation_Values", "(" + string.Join(" OR ", CargoObservationPolicy.Kinds.Select(k => $"\"Kind\"='{k}' AND " + In("Outcome", CargoObservationPolicy.Outcomes(k)))) + ")" +
                " AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Description\")>=10 AND \"Supersedes\" IS DISTINCT FROM \"Id\""));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.CaseId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.Supersedes }).IsUnique().HasFilter("\"Supersedes\" IS NOT NULL");
            b.HasOne<CargoCase>().WithMany().HasForeignKey(x => new { x.TenantId, x.CaseId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CargoObservation>().WithMany().HasForeignKey(x => new { x.TenantId, x.CaseId, x.Supersedes }).HasPrincipalKey(x => new { x.TenantId, x.CaseId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Kind).HasMaxLength(32); b.Property(x => x.Outcome).HasMaxLength(16); b.Property(x => x.Description).HasMaxLength(2000);
        });
        model.Entity<CargoReview>(b => {
            // VERIFIED, PASS and NOT_APPLICABLE need an approved source or rule set; none exists, so none of them can be stored.
            b.ToTable("CargoReviews", "cargo", t => t.HasCheckConstraint("CK_CargoReview_Values", "(\"ObservationId\" IS NULL AND " + In("Result", CargoClassificationPolicy.Storable) + " OR \"ObservationId\" IS NOT NULL AND " +
                In("Result", CargoObservationPolicy.Storable) + ") AND \"VersionNo\">0 AND \"Revision\">0 AND char_length(\"Reason\")>=10"));
            b.HasKey(x => new { x.TenantId, x.CaseId, x.Revision });
            b.HasIndex(x => new { x.TenantId, x.ObservationId }).IsUnique().HasFilter("\"ObservationId\" IS NOT NULL");
            b.HasIndex(x => new { x.TenantId, x.CaseId, x.VersionNo }).IsUnique().HasFilter("\"ObservationId\" IS NULL");
            b.HasOne<CargoCase>().WithMany().HasForeignKey(x => new { x.TenantId, x.CaseId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CargoObservation>().WithMany().HasForeignKey(x => new { x.TenantId, x.CaseId, x.ObservationId }).HasPrincipalKey(x => new { x.TenantId, x.CaseId, x.Id }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Result).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(2000);
        });
    }
}
