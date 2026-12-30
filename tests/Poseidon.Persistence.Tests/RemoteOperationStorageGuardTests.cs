using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// RAD-008-S1: events are append-only, a profile revision only moves its state once (approval, discard, supersession) and an intervention is
// claimed once and closed once. Every refusal comes from the audited SaveChanges guard before any database access; an allowed step only fails
// later at the unreachable database.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-008")]
public sealed class RemoteOperationStorageGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateTimeOffset At = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
    private static PoseidonDbContext Context() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    private static RemoteOperationEvent Event() => new()
    {
        TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), Type = "LINK_LOST", Origin = "INTEGRATION", Source = "ROC-A", ExternalId = "evt-1",
        SourceTime = At, ReceivedAt = At, RecordedBy = Guid.NewGuid(),
    };
    private static RemoteOperationProfile Profile(string state, string kind = "CONFIGURATION") => new()
    {
        TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), Revision = 1, State = state, Kind = kind, AutonomyClass = "FICTIONAL-RC", OpenOn = "LINK_LOST", ResponseMinutes = 15,
        DraftedBy = Guid.NewGuid(), DraftedAt = At, ApprovedBy = state is "ACTIVE" or "SUPERSEDED" or "RETIRED" ? Guid.NewGuid() : null, ApprovedAt = state is "ACTIVE" or "SUPERSEDED" or "RETIRED" ? At : null,
    };
    private static InterventionRequest Intervention(string state)
    {
        var claimant = Guid.NewGuid();
        return new()
        {
            TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), State = state, Trigger = "RULE", OpeningEventId = Guid.NewGuid(), OpeningType = "LINK_LOST", OpeningSource = "ROC-A",
            ProfileId = Guid.NewGuid(), ProfileRevision = 1, OpenedBy = Guid.NewGuid(), OpenedAt = At, DueAt = At.AddMinutes(15),
            ClaimedBy = state == "OPEN" ? null : claimant, ClaimedAt = state == "OPEN" ? null : At, ClosedBy = state is "RESOLVED" or "HANDED_OVER" ? claimant : null,
            ClosedAt = state is "RESOLVED" or "HANDED_OVER" ? At : null, Reason = state is "RESOLVED" or "HANDED_OVER" ? "FICTIONAL" : null,
            ActionTaken = state == "RESOLVED" ? "FICTIONAL" : null, Recipient = state == "HANDED_OVER" ? "FICTIONAL ROC desk" : null, Revision = state switch { "OPEN" => 1, "CLAIMED" => 2, _ => 3 },
        };
    }

    private static void Refused<T>(T row, Action<T> change, string guard) where T : class
    {
        using var db = Context(); db.Attach(row); change(row);
        Assert.Contains(guard, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }
    private static void Allowed<T>(T row, Action<T> change, string guard) where T : class
    {
        using var db = Context(); db.Attach(row); change(row);
        var error = Record.Exception(() => db.SaveChanges());
        Assert.False(error is InvalidOperationException && error.Message.Contains(guard, StringComparison.Ordinal), error?.Message);
    }
    private static void Deleted(object row, string guard)
    {
        using var db = Context(); db.Entry(row).State = EntityState.Deleted;
        Assert.Contains(guard, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
    }

    private const string EventGuard = "append-only", ProfileGuard = "profile revision is immutable", InterventionGuard = "claimed once and closed once";

    [Fact]
    public void An_event_is_never_changed_or_deleted()
    {
        Refused(Event(), e => e.Note = "FICTIONAL correction", EventGuard);
        Refused(Event(), e => e.InterventionId = Guid.NewGuid(), EventGuard);
        Refused(Event(), e => e.Type = "LINK_RESTORED", EventGuard);
        Deleted(Event(), EventGuard);
        using var db = Context(); db.Add(Event());
        var error = Record.Exception(() => db.SaveChanges());
        Assert.False(error is InvalidOperationException && error.Message.Contains(EventGuard, StringComparison.Ordinal), error?.Message);
    }

    [Fact]
    public void A_profile_revision_only_moves_its_state_once_and_its_content_never_changes()
    {
        Allowed(Profile("DRAFT"), p => { p.State = "ACTIVE"; p.ApprovedBy = Guid.NewGuid(); p.ApprovedAt = At; }, ProfileGuard);
        Allowed(Profile("DRAFT"), p => p.State = "DISCARDED", ProfileGuard);
        // QA S1 m6: an approved retirement draft is RETIRED and stays so.
        Allowed(Profile("DRAFT", "RETIREMENT"), p => { p.State = "RETIRED"; p.ApprovedBy = Guid.NewGuid(); p.ApprovedAt = At; }, ProfileGuard);
        Refused(Profile("RETIRED", "RETIREMENT"), p => p.State = "ACTIVE", ProfileGuard);
        Refused(Profile("DRAFT", "RETIREMENT"), p => { p.Kind = "CONFIGURATION"; p.State = "ACTIVE"; p.ApprovedBy = Guid.NewGuid(); p.ApprovedAt = At; }, ProfileGuard);
        Allowed(Profile("ACTIVE"), p => p.State = "SUPERSEDED", ProfileGuard);
        Refused(Profile("DRAFT"), p => { p.State = "ACTIVE"; p.ApprovedBy = Guid.NewGuid(); p.ApprovedAt = At; p.ResponseMinutes = 60; }, ProfileGuard);
        Refused(Profile("DRAFT"), p => p.OpenOn = "LINK_LOST,ALARM_RAISED", ProfileGuard);
        Refused(Profile("ACTIVE"), p => p.State = "DRAFT", ProfileGuard);
        Refused(Profile("ACTIVE"), p => { p.State = "SUPERSEDED"; p.ApprovedBy = Guid.NewGuid(); }, ProfileGuard);
        Refused(Profile("SUPERSEDED"), p => p.State = "ACTIVE", ProfileGuard);
        Refused(Profile("DISCARDED"), p => p.State = "DRAFT", ProfileGuard);
        Refused(Profile("DRAFT"), p => p.State = "SUPERSEDED", ProfileGuard);
        Deleted(Profile("DRAFT"), ProfileGuard);
    }

    [Fact]
    public void An_intervention_is_claimed_once_then_resolved_or_handed_over_and_its_opening_never_changes()
    {
        Allowed(Intervention("OPEN"), i => { i.State = "CLAIMED"; i.ClaimedBy = Guid.NewGuid(); i.ClaimedAt = At; i.Revision++; }, InterventionGuard);
        Allowed(Intervention("CLAIMED"), i => { i.State = "RESOLVED"; i.ClosedBy = i.ClaimedBy; i.ClosedAt = At; i.Reason = "FICTIONAL"; i.ActionTaken = "FICTIONAL"; i.Revision++; }, InterventionGuard);
        Allowed(Intervention("CLAIMED"), i => { i.State = "HANDED_OVER"; i.ClosedBy = i.ClaimedBy; i.ClosedAt = At; i.Reason = "FICTIONAL"; i.Recipient = "FICTIONAL"; i.Revision++; }, InterventionGuard);
        // No skipping, no going back, no reopening, no second claim, and the revision moves by exactly one.
        Refused(Intervention("OPEN"), i => { i.State = "RESOLVED"; i.Reason = "x"; i.ActionTaken = "x"; i.Revision++; }, InterventionGuard);
        Refused(Intervention("CLAIMED"), i => { i.State = "OPEN"; i.ClaimedBy = null; i.ClaimedAt = null; i.Revision++; }, InterventionGuard);
        Refused(Intervention("CLAIMED"), i => { i.ClaimedBy = Guid.NewGuid(); i.Revision++; }, InterventionGuard);
        Refused(Intervention("RESOLVED"), i => { i.State = "OPEN"; i.Revision++; }, InterventionGuard);
        Refused(Intervention("HANDED_OVER"), i => { i.Recipient = "FICTIONAL other"; i.Revision++; }, InterventionGuard);
        Refused(Intervention("OPEN"), i => { i.State = "CLAIMED"; i.ClaimedBy = Guid.NewGuid(); i.ClaimedAt = At; i.Revision += 2; }, InterventionGuard);
        // A resolution never writes the hand-over recipient, and a claim never moves the due time or the opening event.
        Refused(Intervention("CLAIMED"), i => { i.State = "RESOLVED"; i.ClosedBy = i.ClaimedBy; i.ClosedAt = At; i.Reason = "x"; i.ActionTaken = "x"; i.Recipient = "x"; i.Revision++; }, InterventionGuard);
        Refused(Intervention("OPEN"), i => { i.State = "CLAIMED"; i.ClaimedBy = Guid.NewGuid(); i.ClaimedAt = At; i.DueAt = At.AddDays(1); i.Revision++; }, InterventionGuard);
        Refused(Intervention("OPEN"), i => { i.State = "CLAIMED"; i.ClaimedBy = Guid.NewGuid(); i.ClaimedAt = At; i.OpeningEventId = Guid.NewGuid(); i.Revision++; }, InterventionGuard);
        Deleted(Intervention("RESOLVED"), InterventionGuard);
    }
}

// RAD-008-S2/S3: an intervention notice is kept; only one nobody could receive is raised again, and nothing else of it changes (the rule of a step never).
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-008")]
public sealed class RemoteInterventionNoticeGuardTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateTimeOffset At = new(2026, 12, 30, 8, 0, 0, TimeSpan.Zero);
    private const string Guard = "intervention notice is kept";
    private static PoseidonDbContext Context() => new(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("system:remote-operations", "System", "request"));
    private static RemoteInterventionNotice Notice(string state, string kind = "OVERDUE") => new()
    {
        TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), InterventionId = Guid.NewGuid(), Kind = kind, State = state, RecipientCount = state == "RAISED" ? 2 : 0,
        EscalationRuleId = kind == "ESCALATION" ? Guid.NewGuid() : null, TargetKind = kind == "ESCALATION" ? "ROLE" : null, RaisedAt = At, UpdatedAt = At,
    };
    private static Exception? Save(RemoteInterventionNotice row, Action<RemoteInterventionNotice> change, bool delete = false)
    {
        using var db = Context(); db.Attach(row); if (delete) db.Entry(row).State = EntityState.Deleted; else change(row);
        return Record.Exception(() => db.SaveChanges());
    }
    private static void Refused(Exception? e) => Assert.Contains(Guard, Assert.IsType<InvalidOperationException>(e).Message, StringComparison.Ordinal);
    private static void Allowed(Exception? e) => Assert.False(e is InvalidOperationException && e.Message.Contains(Guard, StringComparison.Ordinal), e?.Message);

    [Fact]
    public void A_notice_nobody_received_is_raised_later()
    {
        Allowed(Save(Notice("NO_RECIPIENT"), n => { n.State = "RAISED"; n.RecipientCount = 3; n.UpdatedAt = At.AddMinutes(1); }));
        Allowed(Save(Notice("NO_RECIPIENT", "ESCALATION"), n => { n.State = "RAISED"; n.RecipientCount = 1; n.UpdatedAt = At.AddMinutes(1); }));
        // RAD-008-S3: an overdue notice nobody received may name the profile's role now.
        Allowed(Save(Notice("NO_RECIPIENT"), n => { n.TargetKind = "ROLE"; n.UpdatedAt = At.AddMinutes(1); }));
    }

    // RAD-008-S3: one escalation row per step; the rule and target of a step never change.
    [Fact]
    public void A_step_of_the_chain_keeps_its_rule_and_target()
    {
        Refused(Save(Notice("NO_RECIPIENT", "ESCALATION"), n => { n.EscalationRuleId = Guid.NewGuid(); n.UpdatedAt = At.AddMinutes(1); }));
        Refused(Save(Notice("NO_RECIPIENT", "ESCALATION"), n => { n.TargetKind = "PERSON"; n.UpdatedAt = At.AddMinutes(1); }));
        Refused(Save(Notice("NO_RECIPIENT"), n => { n.EscalationRuleId = Guid.NewGuid(); n.UpdatedAt = At.AddMinutes(1); }));
    }

    [Fact]
    public void Notice_keys_are_one_overdue_row_and_one_row_per_step()
    {
        using var db = Context();
        var entity = db.Model.FindEntityType(typeof(RemoteInterventionNotice))!;
        var overdue = entity.GetIndexes().Single(i => i.GetDatabaseName() == "IX_RemoteInterventionNotices_OneOverdue");
        var step = entity.GetIndexes().Single(i => i.GetDatabaseName() == "IX_RemoteInterventionNotices_OneStep");
        Assert.True(overdue.IsUnique && step.IsUnique);
        Assert.Equal(["TenantId", "InterventionId"], overdue.Properties.Select(p => p.Name));
        Assert.Equal(["TenantId", "InterventionId", "EscalationRuleId"], step.Properties.Select(p => p.Name));
        Assert.Equal("\"Kind\" = 'OVERDUE'", overdue.GetFilter()); Assert.Equal("\"Kind\" = 'ESCALATION'", step.GetFilter());
        Assert.DoesNotContain(entity.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "InterventionId", "Kind"]));
    }

    [Fact]
    public void A_raised_notice_never_changes_and_no_notice_is_deleted_or_moved()
    {
        Refused(Save(Notice("RAISED"), n => { n.RecipientCount = 1; n.UpdatedAt = At.AddMinutes(1); }));
        Refused(Save(Notice("RAISED"), n => { n.State = "NO_RECIPIENT"; n.RecipientCount = 0; }));
        Refused(Save(Notice("NO_RECIPIENT"), n => { n.State = "RAISED"; n.RecipientCount = 1; n.InterventionId = Guid.NewGuid(); }));
        Refused(Save(Notice("NO_RECIPIENT"), n => { n.State = "RAISED"; n.RecipientCount = 1; n.Kind = "ESCALATION"; }));
        Refused(Save(Notice("NO_RECIPIENT"), n => { n.State = "RAISED"; n.RecipientCount = 1; n.RaisedAt = At.AddDays(-1); }));
        Refused(Save(Notice("RAISED"), _ => { }, delete: true));
    }
}
