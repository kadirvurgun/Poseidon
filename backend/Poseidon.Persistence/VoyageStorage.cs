using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// SCREENS-VOYAGE storage (60.01 paragraph:693-717). Heads hold the current values; every step adds one immutable revision.

public sealed class WatchHandover : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string Department { get; set; } = WatchHandoverPolicy.Deck;
    public string State { get; set; } = WatchHandoverPolicy.Draft;
    public DateTimeOffset? WatchStart { get; set; }
    public DateTimeOffset? WatchEnd { get; set; }
    // The last accepted revision stays readable while a correction is prepared.
    public long? AcceptedRevision { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class WatchHandoverRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid HandoverId { get; set; }
    public Guid VesselId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = WatchHandoverPolicy.Draft;
    public string Action { get; set; } = WatchHandoverPolicy.Save;
    public string Department { get; set; } = WatchHandoverPolicy.Deck;
    public DateTimeOffset? WatchStart { get; set; }
    public DateTimeOffset? WatchEnd { get; set; }
    public Guid? OutgoingAssignmentId { get; set; }
    public Guid? IncomingAssignmentId { get; set; }
    public string? NavigationState { get; set; }
    public string? Traffic { get; set; }
    public string? Visibility { get; set; }
    public string? Machinery { get; set; }
    public string? OpenOperations { get; set; }
    public string? StandingOrders { get; set; }
    public string? Notes { get; set; }
    // Only an ACCEPT revision carries these two statements of the relieving officer.
    public bool StandingOrdersAcknowledged { get; set; }
    public DateTimeOffset? TakenOverAt { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

public sealed class Voyage : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public string Code { get; set; } = "";
    public string State { get; set; } = VoyagePolicy.Draft;
    // Declared port names: the product has no port catalog.
    public string? FromPort { get; set; }
    public string? ToPort { get; set; }
    public DateTimeOffset? PlannedDepartureAt { get; set; }
    public DateTimeOffset? PlannedArrivalAt { get; set; }
    public DateTimeOffset? ActualDepartureAt { get; set; }
    public DateTimeOffset? ActualArrivalAt { get; set; }
    public string? Notes { get; set; }
    // The revision that closed the voyage. A higher current revision means that a time was changed afterwards.
    public long? ClosedRevision { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class VoyageRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VoyageId { get; set; }
    public Guid VesselId { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = VoyagePolicy.Draft;
    public string Action { get; set; } = VoyagePolicy.Save;
    public string Code { get; set; } = "";
    public string? FromPort { get; set; }
    public string? ToPort { get; set; }
    public DateTimeOffset? PlannedDepartureAt { get; set; }
    public DateTimeOffset? PlannedArrivalAt { get; set; }
    public DateTimeOffset? ActualDepartureAt { get; set; }
    public DateTimeOffset? ActualArrivalAt { get; set; }
    public string? Notes { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// 60.01 paragraph:261-266: a port of the voyage in its order. The port comes from the approved port list of the company; the version of the list is kept.
public sealed class VoyagePortCall : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid VoyageId { get; set; }
    public int Sequence { get; set; }
    public Guid PortListId { get; set; }
    public string PortCode { get; set; } = "";
    public string? Terminal { get; set; }
    public DateTimeOffset? PlannedArrivalAt { get; set; }
    public DateTimeOffset? PlannedDepartureAt { get; set; }
    public string? Notes { get; set; }
    // A withdrawn call keeps its place in the history and cannot be chosen any more.
    public bool Withdrawn { get; set; }
    public DateTimeOffset SavedAt { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}
public sealed class VoyagePortCallRevision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid PortCallId { get; set; }
    public Guid VesselId { get; set; }
    public Guid VoyageId { get; set; }
    public long Revision { get; set; }
    public int Sequence { get; set; }
    public Guid PortListId { get; set; }
    public string PortCode { get; set; } = "";
    public string? Terminal { get; set; }
    public DateTimeOffset? PlannedArrivalAt { get; set; }
    public DateTimeOffset? PlannedDepartureAt { get; set; }
    public string? Notes { get; set; }
    public bool Withdrawn { get; set; }
    public string? Reason { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset SavedAt { get; set; }
}

// The closing of one voyage revision: the version of the company rule and every answer the closing person gave.
public sealed class VoyageClosure : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VoyageId { get; set; }
    public Guid VesselId { get; set; }
    public long Revision { get; set; }
    public Guid RuleId { get; set; }
    public long RuleRevision { get; set; }
    public string AnswersJson { get; set; } = "[]";
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

// An append-only reading of the sources and of the company checklist for one voyage revision. Without a checklist it is never READY.
public sealed class ArrivalAssessment : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid VoyageId { get; set; }
    public long VoyageRevision { get; set; }
    public long Sequence { get; set; }
    public string Mode { get; set; } = ArrivalAssessmentPolicy.Forecast;
    public string State { get; set; } = ArrivalAssessmentPolicy.ReviewRequired;
    public string ItemsJson { get; set; } = "[]";
    public string Hash { get; set; } = "";
    public Guid? RuleId { get; set; }
    public long? RuleRevision { get; set; }
    public string? AnswersJson { get; set; }
    public DateTimeOffset? ValidUntil { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}
// The Master's own arrival record. It has no link to a departure decision, and no external grant or reservation follows from it.
public sealed class ArrivalDecision : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public Guid VesselId { get; set; }
    public Guid VoyageId { get; set; }
    public Guid AssessmentId { get; set; }
    public long Sequence { get; set; }
    public string Decision { get; set; } = ArrivalAssessmentPolicy.Hold;
    public string AssessmentHash { get; set; } = "";
    // RELEASE only: the safeguard the Master wrote for every component that was accepted with an open point.
    public string? ConditionsJson { get; set; }
    public string Reason { get; set; } = "";
    public Guid ActorId { get; set; }
    public Guid AuthorityId { get; set; }
    public Guid RoleId { get; set; }
    public string Duty { get; set; } = ArrivalAssessmentPolicy.MasterDuty;
    public string AuthorityHash { get; set; } = "";
    public DateTimeOffset RecordedAt { get; set; }
}

internal static class VoyageStorage
{
    private static string In(string column, string[] values) => $"\"{column}\" IN ({string.Join(',', values.Select(v => "'" + v + "'"))})";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<WatchHandover>(b => {
            b.ToTable("WatchHandovers", "ship", t => t.HasCheckConstraint("CK_WatchHandover_Values", In("State", WatchHandoverPolicy.States) + " AND " + In("Department", WatchHandoverPolicy.Departments) +
                " AND \"Revision\">0 AND (\"WatchEnd\" IS NULL OR \"WatchStart\" IS NULL OR \"WatchEnd\">\"WatchStart\") AND (\"State\"<>'ACCEPTED' OR \"AcceptedRevision\" IS NOT DISTINCT FROM \"Revision\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Department).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<WatchHandoverRevision>(b => {
            b.ToTable("WatchHandoverRevisions", "ship", t => t.HasCheckConstraint("CK_WatchHandoverRevision_Values", In("State", WatchHandoverPolicy.States) + " AND " + In("Department", WatchHandoverPolicy.Departments) +
                " AND \"Revision\">0 AND " + In("Action", [WatchHandoverPolicy.Save, .. WatchHandoverPolicy.Actions]) + " AND (\"NavigationState\" IS NULL OR " + In("NavigationState", WatchHandoverPolicy.NavigationStates) + ")" +
                " AND (\"WatchEnd\" IS NULL OR \"WatchStart\" IS NULL OR \"WatchEnd\">\"WatchStart\") AND (\"IncomingAssignmentId\" IS NULL OR \"IncomingAssignmentId\" IS DISTINCT FROM \"OutgoingAssignmentId\")" +
                " AND (\"Action\"='ACCEPT')=(\"State\"='ACCEPTED') AND (\"Action\"='ACCEPT')=\"StandingOrdersAcknowledged\" AND (\"TakenOverAt\" IS NULL OR \"Action\"='ACCEPT')" +
                " AND (\"Action\" NOT IN ('RETURN','CORRECT') OR \"Reason\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.HandoverId, x.Revision });
            b.HasOne<WatchHandover>().WithMany().HasForeignKey(x => new { x.TenantId, x.HandoverId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.OutgoingAssignmentId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CrewAssignment>().WithMany().HasForeignKey(x => new { x.TenantId, x.IncomingAssignmentId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.Department).HasMaxLength(16); b.Property(x => x.NavigationState).HasMaxLength(16);
            b.Property(x => x.Traffic).HasMaxLength(2000); b.Property(x => x.Visibility).HasMaxLength(2000); b.Property(x => x.Machinery).HasMaxLength(2000); b.Property(x => x.OpenOperations).HasMaxLength(2000);
            b.Property(x => x.StandingOrders).HasMaxLength(2000); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<Voyage>(b => {
            b.ToTable("Voyages", "ship", t => t.HasCheckConstraint("CK_Voyage_Values", In("State", VoyagePolicy.States) + " AND \"Revision\">0 AND length(btrim(\"Code\"))>0" +
                " AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedArrivalAt\">\"PlannedDepartureAt\") AND (\"ActualArrivalAt\" IS NULL OR \"ActualDepartureAt\" IS NULL OR \"ActualArrivalAt\">=\"ActualDepartureAt\") AND (\"State\"='CLOSED')=(\"ClosedRevision\" IS NOT NULL) AND (\"ClosedRevision\" IS NULL OR \"ClosedRevision\"<=\"Revision\")"));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Code }).IsUnique();
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt });
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.FromPort).HasMaxLength(200); b.Property(x => x.ToPort).HasMaxLength(200);
            b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<VoyageRevision>(b => {
            b.ToTable("VoyageRevisions", "ship", t => t.HasCheckConstraint("CK_VoyageRevision_Values", In("State", VoyagePolicy.States) + " AND \"Revision\">0 AND " +
                In("Action", [VoyagePolicy.Save, .. VoyagePolicy.Actions, .. VoyagePolicy.Events, VoyagePolicy.Close]) + " AND (\"Action\" NOT IN ('REVISE','CANCEL','CLOSE') OR \"Reason\" IS NOT NULL)"));
            b.HasKey(x => new { x.TenantId, x.VoyageId, x.Revision });
            b.HasOne<Voyage>().WithMany().HasForeignKey(x => new { x.TenantId, x.VoyageId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Code).HasMaxLength(64); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Action).HasMaxLength(16); b.Property(x => x.FromPort).HasMaxLength(200);
            b.Property(x => x.ToPort).HasMaxLength(200); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        const string portCall = " AND \"Sequence\">0 AND length(btrim(\"PortCode\"))>0 AND (\"PlannedArrivalAt\" IS NULL OR \"PlannedDepartureAt\" IS NULL OR \"PlannedDepartureAt\">\"PlannedArrivalAt\")";
        model.Entity<VoyagePortCall>(b => {
            b.ToTable("VoyagePortCalls", "ship", t => t.HasCheckConstraint("CK_VoyagePortCall_Values", "\"Revision\">0" + portCall));
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VoyageId, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.VoyageId, x.Sequence }).IsUnique().HasFilter("NOT \"Withdrawn\"");
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.SavedAt });
            b.HasOne<Voyage>().WithMany().HasForeignKey(x => new { x.TenantId, x.VoyageId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.PortListId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.PortCode).HasMaxLength(64); b.Property(x => x.Terminal).HasMaxLength(200); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.Version).IsRowVersion();
        });
        model.Entity<VoyagePortCallRevision>(b => {
            b.ToTable("VoyagePortCallRevisions", "ship", t => t.HasCheckConstraint("CK_VoyagePortCallRevision_Values", "\"Revision\">0 AND (NOT \"Withdrawn\" OR \"Reason\" IS NOT NULL)" + portCall));
            b.HasKey(x => new { x.TenantId, x.PortCallId, x.Revision });
            b.HasOne<VoyagePortCall>().WithMany().HasForeignKey(x => new { x.TenantId, x.PortCallId, x.VoyageId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VoyageId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.PortListId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.PortCode).HasMaxLength(64); b.Property(x => x.Terminal).HasMaxLength(200); b.Property(x => x.Notes).HasMaxLength(2000); b.Property(x => x.Reason).HasMaxLength(1000);
        });
        model.Entity<VoyageClosure>(b => {
            b.ToTable("VoyageClosures", "ship", t => t.HasCheckConstraint("CK_VoyageClosure_Values", "\"RuleRevision\">0"));
            b.HasKey(x => new { x.TenantId, x.VoyageId, x.Revision });
            b.HasOne<VoyageRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.VoyageId, x.Revision }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Voyage>().WithMany().HasForeignKey(x => new { x.TenantId, x.VoyageId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.AnswersJson).HasColumnType("text");
        });
        model.Entity<ArrivalAssessment>(b => {
            b.ToTable("ArrivalAssessments", "ship", t => t.HasCheckConstraint("CK_ArrivalAssessment_Values", In("State", ArrivalAssessmentPolicy.States) + " AND " + In("Mode", ArrivalAssessmentPolicy.Modes) +
                " AND \"Sequence\">0 AND \"VoyageRevision\">0 AND length(\"Hash\")=64 AND (\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL) AND (\"RuleId\" IS NULL)=(\"AnswersJson\" IS NULL) AND (\"RuleId\" IS NULL)=(\"ValidUntil\" IS NULL)" +
                " AND (\"State\"<>'READY' OR \"RuleId\" IS NOT NULL) AND (\"ValidUntil\" IS NULL OR \"ValidUntil\">\"RecordedAt\")"));
            b.HasOne<CompanyRule>().WithMany().HasForeignKey(x => new { x.TenantId, x.RuleId }).OnDelete(DeleteBehavior.Restrict); b.Property(x => x.AnswersJson).HasColumnType("text");
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasAlternateKey(x => new { x.TenantId, x.Id, x.VoyageId, x.VesselId });
            b.HasIndex(x => new { x.TenantId, x.VoyageId, x.Sequence }).IsUnique();
            b.HasOne<VoyageRevision>().WithMany().HasForeignKey(x => new { x.TenantId, x.VoyageId, x.VoyageRevision }).OnDelete(DeleteBehavior.Restrict);
            b.HasOne<Voyage>().WithMany().HasForeignKey(x => new { x.TenantId, x.VoyageId, x.VesselId }).HasPrincipalKey(x => new { x.TenantId, x.Id, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Mode).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Hash).HasMaxLength(64); b.Property(x => x.ItemsJson).HasColumnType("text");
        });
        model.Entity<ArrivalDecision>(b => {
            // The trigger of the migration binds a RELEASE to a current, unexpired assessment with a checklist and to a person who assessed nothing (60.01 paragraph:239, 280).
            b.ToTable("ArrivalDecisions", "ship", t => t.HasCheckConstraint("CK_ArrivalDecision_Values", In("Decision", ArrivalAssessmentPolicy.Decisions) + " AND " + In("Duty", ArrivalAssessmentPolicy.Duties) +
                " AND \"Sequence\">0 AND char_length(\"Reason\")>=10 AND length(\"AssessmentHash\")=64 AND (\"Decision\"='RELEASE')=(\"ConditionsJson\" IS NOT NULL)")); b.Property(x => x.ConditionsJson).HasColumnType("text");
            b.HasKey(x => new { x.TenantId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VoyageId, x.Sequence }).IsUnique();
            b.HasOne<ArrivalAssessment>().WithMany().HasForeignKey(x => new { x.TenantId, x.AssessmentId, x.VoyageId, x.VesselId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id, x.VoyageId, x.VesselId }).OnDelete(DeleteBehavior.Restrict);
            b.Property(x => x.Decision).HasMaxLength(16); b.Property(x => x.Duty).HasMaxLength(16); b.Property(x => x.Reason).HasMaxLength(ArrivalAssessmentPolicy.ReasonMax);
            b.Property(x => x.AssessmentHash).HasMaxLength(64); b.Property(x => x.AuthorityHash).HasMaxLength(64);
        });
    }
}
