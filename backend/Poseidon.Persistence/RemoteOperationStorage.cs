using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Poseidon.Persistence;

// RAD-008-S1: the remote operation profile of a vessel, one revision per saved draft. The class and the ROC texts are the customer's declaration,
// never verified. A draft becomes ACTIVE only by a second person; content of a revision never changes.
public sealed class RemoteOperationProfile : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public long Revision { get; set; }
    public string State { get; set; } = "DRAFT";
    // CONFIGURATION (becomes ACTIVE) or RETIREMENT (switches the feature off; keeps the retired content for the record).
    public string Kind { get; set; } = "CONFIGURATION";
    public string AutonomyClass { get; set; } = "";
    public string? RocName { get; set; }
    public string? RocIdentifier { get; set; }
    public string? RocContact { get; set; }
    // Closed subset of LINK_LOST, ALARM_RAISED (fixed order, comma separated; "" = never automatic) and the alarm classes for ALARM_RAISED ("" = every class).
    public string OpenOn { get; set; } = "";
    public string AlarmClasses { get; set; } = "";
    public int ResponseMinutes { get; set; }
    // RAD-008-S2: minutes a LINK_LOST must last (by the source's clock) before it opens an intervention; 0 = at once.
    public int OpenDelayMinutes { get; set; }
    // RAD-008-S3: who is told that an intervention is overdue: null = the people who may act on the vessel; otherwise a role of the tenant (a fixed
    // role bundle or a published operator role, checked when drafted and again at each notice; no FK because a bundle has no row).
    public Guid? OverdueTargetRoleId { get; set; }
    public Guid DraftedBy { get; set; }
    public DateTimeOffset DraftedAt { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string Provenance { get; set; } = "UserDeclaredUnverified";
    public uint Version { get; set; }
}

// One recorded operation event. Append-only: a correction is a new event. SourceTime is the clock of the source, ReceivedAt the server's.
public sealed class RemoteOperationEvent : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string Type { get; set; } = "";
    public string Origin { get; set; } = "";
    public string? Source { get; set; }
    public string? ExternalId { get; set; }
    public string? SubjectCode { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset SourceTime { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }
    public Guid RecordedBy { get; set; }
    // The live intervention this event became visible on (never the one it opened, which names the event itself).
    public Guid? InterventionId { get; set; }
}

// One situation that needs a person: OPEN -> CLAIMED -> RESOLVED | HANDED_OVER. Only a person moves it; no event closes it.
public sealed class InterventionRequest : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public string State { get; set; } = "OPEN";
    public string Trigger { get; set; } = "PERSON";
    public string? Summary { get; set; }
    public Guid? OpeningEventId { get; set; }
    public string? OpeningType { get; set; }
    public string? OpeningSource { get; set; }
    public string? OpeningSubject { get; set; }
    public Guid ProfileId { get; set; }
    public long ProfileRevision { get; set; }
    public Guid OpenedBy { get; set; }
    public DateTimeOffset OpenedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public Guid? ClaimedBy { get; set; }
    public DateTimeOffset? ClaimedAt { get; set; }
    public Guid? ClosedBy { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? Reason { get; set; }
    public string? ActionTaken { get; set; }
    public string? Recipient { get; set; }
    public long Revision { get; set; } = 1;
    public uint Version { get; set; }
}

// RAD-008-S2: that the people who may act were told that an intervention is overdue (OVERDUE), or that a company escalation rule passed an unclaimed
// one on (ESCALATION). One OVERDUE row per intervention and (RAD-008-S3) one ESCALATION row per intervention and rule (a step of the chain); NO_RECIPIENT (nobody could be told) becomes RAISED once somebody can be. It changes nothing
// of the intervention and is no proof that anybody read the notice.
public sealed class RemoteInterventionNotice : ITenantEntity
{
    public Guid TenantId { get; set; }
    public Guid VesselId { get; set; }
    public Guid Id { get; set; }
    public Guid InterventionId { get; set; }
    public string Kind { get; set; } = "OVERDUE";
    public string State { get; set; } = "NO_RECIPIENT";
    // ESCALATION only: the company rule of this step (no FK: a deleted rule stays as history) and its target kind (ROLE / PERSON), never a name.
    // OVERDUE: TargetKind null (the people who may act) or ROLE (the role of the profile, RAD-008-S3).
    public Guid? EscalationRuleId { get; set; }
    public string? TargetKind { get; set; }
    public int RecipientCount { get; set; }
    public DateTimeOffset RaisedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public uint Version { get; set; }
}

internal static class RemoteOperationStorage
{
    private const string Types = "'MODE_CHANGE','CONTROL_HANDOVER','LINK_LOST','LINK_RESTORED','ALARM_RAISED','ALARM_CLEARED_BY_SOURCE','OPERATOR_NOTE'";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<RemoteOperationProfile>(b => {
            b.ToTable("RemoteOperationProfiles", "operations", t => {
                t.HasCheckConstraint("CK_RemoteOperationProfile_State", "\"State\" IN ('DRAFT','ACTIVE','SUPERSEDED','DISCARDED','RETIRED') AND \"Revision\" > 0 AND " +
                    "\"Provenance\" = 'UserDeclaredUnverified' AND \"ResponseMinutes\" BETWEEN 1 AND 1440 AND length(btrim(\"AutonomyClass\")) > 0");
                // RAD-008-S2: the delay belongs to the LINK_LOST rule.
                // RAD-008-S3: an overdue target role is a real id.
                t.HasCheckConstraint("CK_RemoteOperationProfile_OverdueTarget", "\"OverdueTargetRoleId\" IS NULL OR \"OverdueTargetRoleId\" <> '00000000-0000-0000-0000-000000000000'");
                t.HasCheckConstraint("CK_RemoteOperationProfile_Delay", "\"OpenDelayMinutes\" BETWEEN 0 AND 1440 AND (\"OpenDelayMinutes\" = 0 OR \"OpenOn\" LIKE '%LINK_LOST%')");
                t.HasCheckConstraint("CK_RemoteOperationProfile_Rule", "\"OpenOn\" IN ('','LINK_LOST','ALARM_RAISED','LINK_LOST,ALARM_RAISED') AND " +
                    "(\"AlarmClasses\" = '' OR \"OpenOn\" LIKE '%ALARM_RAISED%')");
                // Approval is recorded once, by another person than the author, and stays on a superseded revision.
                t.HasCheckConstraint("CK_RemoteOperationProfile_Approval", "((\"ApprovedBy\" IS NULL) = (\"ApprovedAt\" IS NULL)) AND " +
                    "((\"State\" IN ('ACTIVE','SUPERSEDED','RETIRED')) = (\"ApprovedBy\" IS NOT NULL)) AND (\"ApprovedBy\" IS NULL OR \"ApprovedBy\" <> \"DraftedBy\")");
                // A retirement is never ACTIVE; a configuration is never RETIRED.
                t.HasCheckConstraint("CK_RemoteOperationProfile_Kind", "\"Kind\" IN ('CONFIGURATION','RETIREMENT') AND " +
                    "(\"Kind\" = 'RETIREMENT' OR \"State\" <> 'RETIRED') AND (\"Kind\" = 'CONFIGURATION' OR \"State\" NOT IN ('ACTIVE','SUPERSEDED'))");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Revision }).IsUnique();
            // QA S1 M3: two indexes on the same columns need named index definitions (an unnamed second HasIndex replaces the first).
            b.HasIndex(x => new { x.TenantId, x.VesselId }, "IX_RemoteOperationProfiles_OneDraft").IsUnique().HasFilter("\"State\" = 'DRAFT'");
            b.HasIndex(x => new { x.TenantId, x.VesselId }, "IX_RemoteOperationProfiles_OneActive").IsUnique().HasFilter("\"State\" = 'ACTIVE'");
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.AutonomyClass).HasMaxLength(64); b.Property(x => x.RocName).HasMaxLength(120);
            b.Property(x => x.RocIdentifier).HasMaxLength(120); b.Property(x => x.RocContact).HasMaxLength(200); b.Property(x => x.OpenOn).HasMaxLength(32);
            b.Property(x => x.AlarmClasses).HasMaxLength(1300); b.Property(x => x.Provenance).HasMaxLength(40); b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_RemoteOperationProfile_Vessel").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<RemoteInterventionNotice>(b => {
            b.ToTable("RemoteInterventionNotices", "operations", t => {
                t.HasCheckConstraint("CK_RemoteInterventionNotice_Shape", "\"Kind\" IN ('OVERDUE','ESCALATION') AND \"State\" IN ('RAISED','NO_RECIPIENT') AND \"RecipientCount\" >= 0 AND " +
                    "((\"State\" = 'RAISED') = (\"RecipientCount\" > 0)) AND \"UpdatedAt\" >= \"RaisedAt\" AND " +
                    "((\"Kind\" = 'ESCALATION') = (\"EscalationRuleId\" IS NOT NULL)) AND (\"Kind\" <> 'ESCALATION' OR \"TargetKind\" IN ('ROLE','PERSON')) AND " +
                    "(\"Kind\" = 'ESCALATION' OR \"TargetKind\" IS NULL OR \"TargetKind\" = 'ROLE')");
            });
            b.HasKey(x => new { x.TenantId, x.Id });
            // RAD-008-S3: one overdue notice per intervention, one escalation notice per intervention and rule (the steps of the chain).
            b.HasIndex(x => new { x.TenantId, x.InterventionId }, "IX_RemoteInterventionNotices_OneOverdue").IsUnique().HasFilter("\"Kind\" = 'OVERDUE'");
            b.HasIndex(x => new { x.TenantId, x.InterventionId, x.EscalationRuleId }, "IX_RemoteInterventionNotices_OneStep").IsUnique().HasFilter("\"Kind\" = 'ESCALATION'");
            b.Property(x => x.Kind).HasMaxLength(16); b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.TargetKind).HasMaxLength(16);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<InterventionRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.InterventionId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_RemoteInterventionNotice_Intervention").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<RemoteOperationEvent>(b => {
            b.ToTable("RemoteOperationEvents", "operations", t => {
                t.HasCheckConstraint("CK_RemoteOperationEvent_Type", $"\"Type\" IN ({Types}) AND \"Origin\" IN ('INTEGRATION','PERSON')");
                // An integration event names its source and external id; a person's event has neither and never is a link or alarm event.
                t.HasCheckConstraint("CK_RemoteOperationEvent_Origin", "(\"Origin\" = 'INTEGRATION') = (\"Source\" IS NOT NULL AND \"ExternalId\" IS NOT NULL) AND " +
                    "(\"Origin\" = 'PERSON' OR \"Type\" <> 'OPERATOR_NOTE') AND (\"Origin\" = 'INTEGRATION' OR \"Type\" IN ('OPERATOR_NOTE','MODE_CHANGE','CONTROL_HANDOVER'))");
                t.HasCheckConstraint("CK_RemoteOperationEvent_Subject", "(\"Type\" NOT IN ('MODE_CHANGE','CONTROL_HANDOVER','ALARM_RAISED') OR \"SubjectCode\" IS NOT NULL) AND " +
                    "(\"Type\" NOT IN ('LINK_LOST','LINK_RESTORED','OPERATOR_NOTE') OR \"SubjectCode\" IS NULL) AND (\"Type\" <> 'OPERATOR_NOTE' OR \"Note\" IS NOT NULL)");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.Source, x.ExternalId }).IsUnique().HasFilter("\"ExternalId\" IS NOT NULL");
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.ReceivedAt });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.InterventionId });
            b.Property(x => x.Type).HasMaxLength(32); b.Property(x => x.Origin).HasMaxLength(16); b.Property(x => x.Source).HasMaxLength(64);
            b.Property(x => x.ExternalId).HasMaxLength(128); b.Property(x => x.SubjectCode).HasMaxLength(64); b.Property(x => x.Note).HasMaxLength(1000);
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_RemoteOperationEvent_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<InterventionRequest>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.InterventionId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_RemoteOperationEvent_Intervention").OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<InterventionRequest>(b => {
            b.ToTable("InterventionRequests", "operations", t => {
                t.HasCheckConstraint("CK_InterventionRequest_State", "\"State\" IN ('OPEN','CLAIMED','RESOLVED','HANDED_OVER') AND \"Trigger\" IN ('RULE','PERSON') AND " +
                    "\"Revision\" > 0 AND \"ProfileRevision\" > 0 AND \"DueAt\" >= \"OpenedAt\"");
                // A rule opens only from an event; a person names what needs attention.
                t.HasCheckConstraint("CK_InterventionRequest_Opening", "(\"Trigger\" <> 'RULE' OR \"OpeningEventId\" IS NOT NULL AND \"OpeningType\" IN ('LINK_LOST','ALARM_RAISED')) AND " +
                    "(\"Trigger\" <> 'PERSON' OR \"Summary\" IS NOT NULL) AND ((\"OpeningEventId\" IS NULL) = (\"OpeningType\" IS NULL))");
                // Claimed by one person; resolved with a reason and the action taken, or handed over with a reason and a recipient, by that person.
                t.HasCheckConstraint("CK_InterventionRequest_Decision", "((\"State\" = 'OPEN') = (\"ClaimedBy\" IS NULL)) AND ((\"ClaimedBy\" IS NULL) = (\"ClaimedAt\" IS NULL)) AND " +
                    "((\"State\" IN ('RESOLVED','HANDED_OVER')) = (\"ClosedBy\" IS NOT NULL AND \"ClosedAt\" IS NOT NULL AND \"Reason\" IS NOT NULL)) AND " +
                    "(\"ClosedBy\" IS NULL OR \"ClosedBy\" = \"ClaimedBy\") AND ((\"State\" = 'RESOLVED') = (\"ActionTaken\" IS NOT NULL)) AND ((\"State\" = 'HANDED_OVER') = (\"Recipient\" IS NOT NULL))");
            });
            b.HasKey(x => new { x.TenantId, x.Id }); b.HasAlternateKey(x => new { x.TenantId, x.VesselId, x.Id });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.State, x.OpenedAt });
            b.HasIndex(x => new { x.TenantId, x.VesselId, x.OpeningEventId });
            b.Property(x => x.State).HasMaxLength(16); b.Property(x => x.Trigger).HasMaxLength(16); b.Property(x => x.Summary).HasMaxLength(200);
            b.Property(x => x.OpeningType).HasMaxLength(32); b.Property(x => x.OpeningSource).HasMaxLength(64); b.Property(x => x.OpeningSubject).HasMaxLength(64);
            b.Property(x => x.Reason).HasMaxLength(1000); b.Property(x => x.ActionTaken).HasMaxLength(2000); b.Property(x => x.Recipient).HasMaxLength(200);
            b.Property(x => x.Version).IsRowVersion();
            b.HasOne<Vessel>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId }).HasConstraintName("FK_InterventionRequest_Vessel").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RemoteOperationEvent>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.OpeningEventId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_InterventionRequest_OpeningEvent").OnDelete(DeleteBehavior.Restrict);
            b.HasOne<RemoteOperationProfile>().WithMany().HasForeignKey(x => new { x.TenantId, x.VesselId, x.ProfileId })
                .HasPrincipalKey(x => new { x.TenantId, x.VesselId, x.Id }).HasConstraintName("FK_InterventionRequest_Profile").OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static bool Changed(EntityEntry e, params string[] allowed) => e.Properties.Any(p => p.IsModified && !allowed.Contains(p.Metadata.Name));
    private static (string From, string To) Step(EntityEntry e) => ((string)e.Property("State").OriginalValue!, (string)e.Property("State").CurrentValue!);

    // A profile revision is never deleted and its content never changes: DRAFT -> ACTIVE or RETIRED (with its approval), DRAFT -> DISCARDED,
    // ACTIVE -> SUPERSEDED.
    internal static bool ProfileStep(EntityEntry e) => Step(e) switch
    {
        ("DRAFT", "ACTIVE") or ("DRAFT", "RETIRED") => !Changed(e, "State", "ApprovedBy", "ApprovedAt"),
        ("DRAFT", "DISCARDED") or ("ACTIVE", "SUPERSEDED") => !Changed(e, "State"),
        _ => false,
    };

    // OPEN -> CLAIMED -> RESOLVED | HANDED_OVER, each step its own columns only and the revision by exactly one; the opening never changes.
    internal static bool InterventionStep(EntityEntry e)
    {
        if ((long)e.Property("Revision").CurrentValue! != (long)e.Property("Revision").OriginalValue! + 1) return false;
        return Step(e) switch
        {
            ("OPEN", "CLAIMED") => !Changed(e, "State", "ClaimedBy", "ClaimedAt", "Revision"),
            ("CLAIMED", "RESOLVED") => !Changed(e, "State", "ClosedBy", "ClosedAt", "Reason", "ActionTaken", "Revision"),
            ("CLAIMED", "HANDED_OVER") => !Changed(e, "State", "ClosedBy", "ClosedAt", "Reason", "Recipient", "Revision"),
            _ => false,
        };
    }

    // NO_RECIPIENT -> RAISED (somebody can be told now) or NO_RECIPIENT again; the intervention, vessel, kind and (RAD-008-S3) the rule of the step
    // never change. An overdue notice may name the profile's role now instead of the acting people (TargetKind), while still nobody was told.
    internal static bool NoticeStep(EntityEntry e) => Poseidon.Domain.RemoteOperationPolicy.NoticeStep(Step(e).From, Step(e).To) &&
        !Changed(e, "State", "TargetKind", "RecipientCount", "UpdatedAt") &&
        ((string)e.Property("Kind").CurrentValue! == "OVERDUE" || Equals(e.Property("TargetKind").OriginalValue, e.Property("TargetKind").CurrentValue));

    internal static void Guard(IReadOnlyCollection<EntityEntry> changes)
    {
        if (changes.Any(e => e.Entity is RemoteInterventionNotice && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !NoticeStep(e))))
            throw new InvalidOperationException("An intervention notice is kept; only a notice nobody could receive is raised again.");
        if (changes.Any(e => e.Entity is RemoteOperationEvent && e.State != EntityState.Added))
            throw new InvalidOperationException("A remote operation event is append-only; a correction is a new event.");
        if (changes.Any(e => e.Entity is RemoteOperationProfile && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !ProfileStep(e))))
            throw new InvalidOperationException("A remote operation profile revision is immutable; it is approved, retired, discarded or superseded once.");
        if (changes.Any(e => e.Entity is InterventionRequest && (e.State == EntityState.Deleted || e.State == EntityState.Modified && !InterventionStep(e))))
            throw new InvalidOperationException("An intervention request is claimed once and closed once by its claimant; its opening is immutable.");
    }
}
