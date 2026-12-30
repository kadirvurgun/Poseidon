using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-008-S1 (design note docs/analysis/rad-008-remote-operations-20261230.md §6) over the actual host, current migrations and real PostgreSQL
// (CI; locally DEFERRED without Docker). All data FICTIONAL; no profile, event or intervention is seeded (the seed only knows the "off" state).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] RemoteOpsPeople = [RemoteOperationPolicy.ReadPermission, RemoteOperationPolicy.WritePermission, RemoteOperationPolicy.ConfigurePermission];
    private string RemoteOps => $"remote-operations/{SeedVessel.Id}";

    private async Task<RemoteOperationProfileDto> RemoteOpsProfile(HttpClient client, IServiceProvider services, Guid author, Guid approver, string[] openOn, string[]? alarms = null, int minutes = 15)
    {
        RemoteOpsActor(services, author, "Human", RemoteOpsPeople); await Token(client);
        var page = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        var draft = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles",
            new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS", openOn, minutes, alarms, "FICTIONAL ROC", "FIC-ROC-1", "FICTIONAL contact", page.Draft?.Version)))).Profile;
        RemoteOpsActor(services, approver, "Human", RemoteOpsPeople); await Token(client);
        return (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)))).Profile;
    }
    // QA S1 B1: PmsActorOfKind keeps the rights earlier calls added; this actor holds exactly the given remote operation rights.
    private void RemoteOpsActor(IServiceProvider services, Guid actor, string kind, params string[] rights)
    {
        PmsActorOfKind(services, actor, kind);
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => !p.StartsWith("remoteops.", StringComparison.Ordinal)), .. rights] };
    }
    private void RemoteOpsIngestor(IServiceProvider services, Guid actor) => RemoteOpsActor(services, actor, "Service", RemoteOperationPolicy.IngestPermission);

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-008")]
    public async Task Without_an_approved_profile_remote_operations_are_off_and_the_profile_needs_a_second_person()
    {
        await using var host = Host(); using var client = Client(host);
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid();
        RemoteOpsActor(host.Services, author, "Human", RemoteOpsPeople); await Token(client);

        // No profile: explicitly NOT_CONFIGURED, nothing normal; every event and intervention write is refused.
        var off = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        Assert.Equal((RemoteOperationPolicy.NotConfigured, (RemoteOperationProfileDto?)null, 0), (off.State, off.Active, off.OpenInterventions));
        Assert.Empty(off.Events); Assert.Empty(off.Interventions);
        await PmsCode(await Send(client, $"{RemoteOps}/events", new RemoteOperationEventCommand(Guid.NewGuid(), RemoteOperationPolicy.OperatorNote, Note: "FICTIONAL note")),
            HttpStatusCode.UnprocessableEntity, RemoteOperationPolicy.NotConfiguredCode);
        await PmsCode(await Send(client, $"{RemoteOps}/interventions", new RemoteOperationInterventionOpenCommand(Guid.NewGuid(), "FICTIONAL check")),
            HttpStatusCode.UnprocessableEntity, RemoteOperationPolicy.NotConfiguredCode);

        // A draft alone keeps the feature off; its author cannot approve it.
        await PmsCode(await Send(client, $"{RemoteOps}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), " ", ["LINK_LOST"], 15)), HttpStatusCode.BadRequest, "validation_failed");
        var draft = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles",
            new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS", ["LINK_LOST"], 15)))).Profile;
        Assert.Equal((RemoteOperationPolicy.Draft, 1L, RemoteOperationPolicy.Provenance), (draft.State, draft.Revision, draft.Provenance));
        var pending = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        Assert.Equal(RemoteOperationPolicy.PendingApproval, pending.State); Assert.False(pending.CanApprove);
        await PmsCode(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)),
            HttpStatusCode.Forbidden, RemoteOperationPolicy.SeparationOfDuties);
        await PmsCode(await Send(client, $"{RemoteOps}/events", new RemoteOperationEventCommand(Guid.NewGuid(), RemoteOperationPolicy.OperatorNote, Note: "FICTIONAL note")),
            HttpStatusCode.UnprocessableEntity, RemoteOperationPolicy.NotConfiguredCode);

        // An AI principal never approves; the second person does.
        RemoteOpsActor(host.Services, Guid.NewGuid(), "AI", RemoteOpsPeople); await Token(client);
        await PmsCode(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)), HttpStatusCode.Forbidden, "human_actor_required");
        RemoteOpsActor(host.Services, approver, "Human", RemoteOpsPeople); await Token(client);
        Assert.True((await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct))).CanApprove);
        var active = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)))).Profile;
        Assert.Equal((RemoteOperationPolicy.Active, (Guid?)approver), (active.State, active.ApprovedBy));
        Assert.Equal(RemoteOperationPolicy.Configured, (await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct))).State);

        // A new revision supersedes the active one only when another person approves it.
        var next = await RemoteOpsProfile(client, host.Services, approver, author, ["LINK_LOST", "ALARM_RAISED"], ["FIRE"], 30);
        Assert.Equal((2L, RemoteOperationPolicy.Active, 30), (next.Revision, next.State, next.ResponseMinutes));
        await using (var db = Db())
        {
            var states = await db.RemoteOperationProfiles.AsNoTracking().Where(p => p.VesselId == SeedVessel.Id).OrderBy(p => p.Revision).Select(p => p.State).ToArrayAsync(Ct);
            Assert.Equal([RemoteOperationPolicy.Superseded, RemoteOperationPolicy.Active], states);
            // Audit holds closed codes only; never the class or the ROC texts.
            var audit = await db.AuditEvents.Where(e => e.EntityType == "RemoteOperationProfile").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
            Assert.NotEmpty(audit); Assert.DoesNotContain(audit, s => s != null && s.Contains("FICTIONAL"));
        }

        // QA S1 m6: the feature is switched off again by a retirement that a second person approves; afterwards nothing is accepted.
        RemoteOpsActor(host.Services, author, "Human", RemoteOpsPeople); await Token(client);
        var retirement = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/retire", new RemoteOperationProfileRetireCommand(Guid.NewGuid())))).Profile;
        Assert.Equal((RemoteOperationPolicy.Draft, RemoteOperationPolicy.RetirementKind, 3L), (retirement.State, retirement.Kind, retirement.Revision));
        Assert.Equal(RemoteOperationPolicy.Configured, (await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct))).State);
        await PmsCode(await Send(client, $"{RemoteOps}/profiles/{retirement.Id}/approve", new RemoteOperationProfileApproveCommand(retirement.Version)),
            HttpStatusCode.Forbidden, RemoteOperationPolicy.SeparationOfDuties);
        RemoteOpsActor(host.Services, approver, "Human", RemoteOpsPeople); await Token(client);
        var retired = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/{retirement.Id}/approve", new RemoteOperationProfileApproveCommand(retirement.Version)))).Profile;
        Assert.Equal(RemoteOperationPolicy.Retired, retired.State);
        var offAgain = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        Assert.Equal((RemoteOperationPolicy.NotConfigured, (RemoteOperationProfileDto?)null), (offAgain.State, offAgain.Active));
        await PmsCode(await Send(client, $"{RemoteOps}/events", new RemoteOperationEventCommand(Guid.NewGuid(), RemoteOperationPolicy.OperatorNote, Note: "FICTIONAL note")),
            HttpStatusCode.UnprocessableEntity, RemoteOperationPolicy.NotConfiguredCode);
        await PmsCode(await Send(client, $"{RemoteOps}/profiles/retire", new RemoteOperationProfileRetireCommand(Guid.NewGuid())), HttpStatusCode.UnprocessableEntity, RemoteOperationPolicy.NotConfiguredCode);

        // Another tenant's vessel does not exist for this person.
        await PmsCode(await client.GetAsync($"/api/v1/remote-operations/{ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await PmsCode(await Send(client, $"remote-operations/{ForeignVessel.Id}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "X", [], 10)),
            HttpStatusCode.NotFound, "resource_not_found");
        // Without the read right nothing is shown.
        RemoteOpsActor(host.Services, Guid.NewGuid(), "Human", RemoteOperationPolicy.WritePermission, RemoteOperationPolicy.ConfigurePermission); await Token(client);
        await PmsCode(await client.GetAsync("/api/v1/" + RemoteOps, Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-008")]
    public async Task A_lost_link_opens_one_intervention_that_only_a_person_claims_and_closes()
    {
        await using var host = Host(); using var client = Client(host); using var other = Client(host);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), system = Guid.NewGuid();
        await RemoteOpsProfile(client, host.Services, first, second, ["LINK_LOST"], minutes: 15);
        var source = "FIC-ROC-" + Guid.NewGuid().ToString("N")[..6]; var at = DateTimeOffset.UtcNow.AddMinutes(-1);

        // The connected system sends LINK_LOST: one event, one OPEN intervention in the same transaction, due after the profile's minutes.
        RemoteOpsIngestor(host.Services, system); await Token(client);
        var lost = new RemoteOperationIngestCommand(source, "evt-lost-1", RemoteOperationPolicy.LinkLost, at);
        var ingested = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", lost));
        Assert.Equal((RemoteOperationPolicy.Integration, (Guid?)null), (ingested.Event.Origin, ingested.Event.InterventionId));
        var opened = ingested.Intervention!;
        Assert.Equal((RemoteOperationPolicy.Open, RemoteOperationPolicy.RuleTrigger, (Guid?)ingested.Event.Id), (opened.State, opened.Trigger, opened.OpeningEventId));
        Assert.Equal(opened.OpenedAt.AddMinutes(15), opened.DueAt); Assert.False(opened.Overdue); Assert.False(opened.CanClaim);
        // The same external event again (another key) is the same row: no second event and no second intervention. Other content is refused.
        Assert.Equal(ingested.Event.Id, (await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", lost))).Event.Id);
        await PmsCode(await Send(client, $"{RemoteOps}/events/ingest", lost with { SourceTime = at.AddSeconds(5) }), HttpStatusCode.Conflict, RemoteOperationPolicy.EventConflict);
        await using (var db = Db())
        {
            Assert.Equal(1, await db.RemoteOperationEvents.CountAsync(e => e.Source == source && e.ExternalId == "evt-lost-1", Ct));
            Assert.Equal(1, await db.InterventionRequests.CountAsync(i => i.OpeningSource == source, Ct));
        }
        // A person's note is not an integration event, and an event for another tenant's vessel is not found.
        await PmsCode(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "evt-note", RemoteOperationPolicy.OperatorNote, at, Note: "x")),
            HttpStatusCode.BadRequest, "validation_failed");
        await PmsCode(await Send(client, $"remote-operations/{ForeignVessel.Id}/events/ingest", lost), HttpStatusCode.NotFound, "resource_not_found");

        // LINK_RESTORED from the source never closes the intervention: it only becomes visible on it.
        var restored = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest",
            new RemoteOperationIngestCommand(source, "evt-restored-1", RemoteOperationPolicy.LinkRestored, at.AddSeconds(30))));
        Assert.Equal((Guid?)opened.Id, restored.Event.InterventionId);
        Assert.Equal(RemoteOperationPolicy.Open, restored.Intervention!.State);
        // The service principal cannot claim or close anything.
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/claim", new RemoteOperationInterventionClaimCommand(opened.Version)), HttpStatusCode.Forbidden, "permission_denied");
        RemoteOpsActor(host.Services, Guid.NewGuid(), "AI", RemoteOpsPeople); await Token(client);
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/claim", new RemoteOperationInterventionClaimCommand(opened.Version)), HttpStatusCode.Forbidden, "human_actor_required");

        // Two concurrent claims: exactly one wins, the other gets 409 version_conflict.
        RemoteOpsActor(host.Services, first, "Human", RemoteOpsPeople); await Token(client); await Token(other);
        var view = await PmsOk<RemoteOperationInterventionOutcome>(await client.GetAsync($"/api/v1/{RemoteOps}/interventions/{opened.Id}", Ct));
        Assert.Equal(RemoteOperationPolicy.Open, view.Intervention.State); Assert.True(view.Intervention.CanClaim);
        Assert.Equal([ingested.Event.Id, restored.Event.Id], view.Events.Select(e => e.Id).ToArray());
        var claims = await Task.WhenAll(
            Send(client, $"{RemoteOps}/interventions/{opened.Id}/claim", new RemoteOperationInterventionClaimCommand(view.Intervention.Version)),
            Send(other, $"{RemoteOps}/interventions/{opened.Id}/claim", new RemoteOperationInterventionClaimCommand(view.Intervention.Version)));
        Assert.Single(claims, r => r.StatusCode == HttpStatusCode.OK);
        var loser = Assert.Single(claims, r => r.StatusCode != HttpStatusCode.OK);
        await PmsCode(loser, HttpStatusCode.Conflict, "version_conflict");
        foreach (var r in claims) r.Dispose();
        var claimed = (await PmsOk<RemoteOperationInterventionOutcome>(await client.GetAsync($"/api/v1/{RemoteOps}/interventions/{opened.Id}", Ct))).Intervention;
        Assert.Equal((RemoteOperationPolicy.Claimed, (Guid?)first, true), (claimed.State, claimed.ClaimedBy, claimed.CanClose));
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/claim", new RemoteOperationInterventionClaimCommand(claimed.Version)),
            HttpStatusCode.Conflict, RemoteOperationPolicy.InterventionNotOpen);

        // Only the claimant closes it; a blank reason or action taken is 400.
        RemoteOpsActor(host.Services, second, "Human", RemoteOpsPeople); await Token(client);
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/resolve", new RemoteOperationInterventionResolveCommand(claimed.Version, "FICTIONAL", "FICTIONAL")),
            HttpStatusCode.Forbidden, RemoteOperationPolicy.ClaimantRequired);
        RemoteOpsActor(host.Services, first, "Human", RemoteOpsPeople); await Token(client);
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/resolve", new RemoteOperationInterventionResolveCommand(claimed.Version, " ", "FICTIONAL restarted link")),
            HttpStatusCode.BadRequest, "invalid_request");
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/resolve", new RemoteOperationInterventionResolveCommand(claimed.Version, "FICTIONAL link back", "")),
            HttpStatusCode.BadRequest, "invalid_request");
        var resolved = (await PmsOk<RemoteOperationInterventionOutcome>(await Send(client, $"{RemoteOps}/interventions/{opened.Id}/resolve",
            new RemoteOperationInterventionResolveCommand(claimed.Version, "FICTIONAL link back", "FICTIONAL checked with the ROC")))).Intervention;
        Assert.Equal((RemoteOperationPolicy.Resolved, (Guid?)first, false), (resolved.State, resolved.ClosedBy, resolved.Overdue));

        // A person's note on the closed intervention is a new event; the event log stays append-only. Note text never reaches the audit.
        var note = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events",
            new RemoteOperationEventCommand(Guid.NewGuid(), RemoteOperationPolicy.OperatorNote, Note: "FICTIONAL-SECRET-NOTE", InterventionId: opened.Id)));
        Assert.Equal((RemoteOperationPolicy.Person, (Guid?)opened.Id), (note.Event.Origin, note.Event.InterventionId));
        await PmsCode(await Send(client, $"{RemoteOps}/events", new RemoteOperationEventCommand(Guid.NewGuid(), RemoteOperationPolicy.LinkLost)), HttpStatusCode.BadRequest, "validation_failed");
        await using (var db = Db())
        {
            var summaries = await db.AuditEvents.Where(e => e.EntityType == "RemoteOperationEvent" || e.EntityType == "InterventionRequest").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
            Assert.NotEmpty(summaries);
            Assert.DoesNotContain(summaries, s => s != null && (s.Contains("FICTIONAL") || s.Contains(source)));
        }

        // A new LINK_LOST after the resolution opens a new intervention; a person may hand a claimed one over with a recipient.
        RemoteOpsIngestor(host.Services, system); await Token(client);
        var again = (await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest",
            new RemoteOperationIngestCommand(source, "evt-lost-2", RemoteOperationPolicy.LinkLost, at.AddMinutes(1))))).Intervention!;
        Assert.NotEqual(opened.Id, again.Id);
        RemoteOpsActor(host.Services, second, "Human", RemoteOpsPeople); await Token(client);
        var mine = (await PmsOk<RemoteOperationInterventionOutcome>(await Send(client, $"{RemoteOps}/interventions/{again.Id}/claim", new RemoteOperationInterventionClaimCommand(again.Version)))).Intervention;
        await PmsCode(await Send(client, $"{RemoteOps}/interventions/{again.Id}/handover", new RemoteOperationInterventionHandOverCommand(mine.Version, "FICTIONAL shift end", " ")),
            HttpStatusCode.BadRequest, "invalid_request");
        var handed = (await PmsOk<RemoteOperationInterventionOutcome>(await Send(client, $"{RemoteOps}/interventions/{again.Id}/handover",
            new RemoteOperationInterventionHandOverCommand(mine.Version, "FICTIONAL shift end", "FICTIONAL ROC desk B")))).Intervention;
        Assert.Equal((RemoteOperationPolicy.HandedOver, "FICTIONAL ROC desk B"), (handed.State, handed.Recipient));

        // A manual intervention is opened by a person with a summary; another vessel's event cannot be its opening event.
        await PmsCode(await Send(client, $"{RemoteOps}/interventions", new RemoteOperationInterventionOpenCommand(Guid.NewGuid(), "   ")), HttpStatusCode.BadRequest, "invalid_request");
        await PmsCode(await Send(client, $"{RemoteOps}/interventions", new RemoteOperationInterventionOpenCommand(Guid.NewGuid(), "FICTIONAL", Guid.NewGuid())), HttpStatusCode.NotFound, "resource_not_found");
        var manual = (await PmsOk<RemoteOperationInterventionOutcome>(await Send(client, $"{RemoteOps}/interventions",
            new RemoteOperationInterventionOpenCommand(Guid.NewGuid(), "FICTIONAL camera view lost", ingested.Event.Id)))).Intervention;
        Assert.Equal((RemoteOperationPolicy.Open, RemoteOperationPolicy.PersonTrigger, (Guid?)second), (manual.State, manual.Trigger, (Guid?)manual.OpenedBy));
        // The other vessel of the tenant has no profile: it stays off.
        Assert.Equal(RemoteOperationPolicy.NotConfigured, (await PmsOk<RemoteOperationOverview>(await client.GetAsync($"/api/v1/remote-operations/{SecondVessel.Id}", Ct))).State);
        await PmsCode(await client.GetAsync($"/api/v1/{RemoteOps}/interventions/{Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-008")]
    public async Task Only_a_listed_alarm_class_opens_an_intervention_and_a_cleared_alarm_only_adds_to_it()
    {
        await using var host = Host(); using var client = Client(host);
        await RemoteOpsProfile(client, host.Services, Guid.NewGuid(), Guid.NewGuid(), ["ALARM_RAISED"], ["FIRE"]);
        RemoteOpsIngestor(host.Services, Guid.NewGuid()); await Token(client);
        var source = "FIC-AMS-" + Guid.NewGuid().ToString("N")[..6]; var at = DateTimeOffset.UtcNow.AddMinutes(-2);
        // QA S1 M2: a source clock with a +03:00 offset is the same instant; the replay with the UTC form is the same row.
        var east = new DateTimeOffset(at.UtcDateTime.AddHours(3).Ticks / 10 * 10, TimeSpan.FromHours(3));
        var offset = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "t-1", RemoteOperationPolicy.ModeChange, east, "REMOTE")));
        Assert.Equal(east.UtcDateTime, offset.Event.SourceTime.UtcDateTime);
        Assert.Equal(offset.Event.Id, (await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest",
            new RemoteOperationIngestCommand(source, "t-1", RemoteOperationPolicy.ModeChange, east.ToUniversalTime(), "REMOTE")))).Event.Id);
        var other = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "a-1", RemoteOperationPolicy.AlarmRaised, at, "BILGE")));
        Assert.Null(other.Intervention);
        // A lost link is recorded but opens nothing when the rule lists only alarms.
        Assert.Null((await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "l-1", RemoteOperationPolicy.LinkLost, at)))).Intervention);
        var fire = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "a-2", RemoteOperationPolicy.AlarmRaised, at, "FIRE")));
        Assert.Equal(RemoteOperationPolicy.Open, fire.Intervention!.State);
        // The same alarm class raised again while live is shown on the same intervention, not opened twice.
        var repeat = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "a-3", RemoteOperationPolicy.AlarmRaised, at.AddSeconds(10), "FIRE")));
        Assert.Equal((Guid?)fire.Intervention.Id, repeat.Event.InterventionId);
        var cleared = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "c-1", RemoteOperationPolicy.AlarmCleared, at.AddSeconds(20), "FIRE")));
        Assert.Equal(((Guid?)fire.Intervention.Id, RemoteOperationPolicy.Open), (cleared.Event.InterventionId, cleared.Intervention!.State));
        // An event too far in the future is refused; an unknown type is refused.
        await PmsCode(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "f-1", RemoteOperationPolicy.LinkLost, DateTimeOffset.UtcNow.AddHours(1))),
            HttpStatusCode.BadRequest, "validation_failed");
        await PmsCode(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "u-1", "ENGINE_STOP", at)), HttpStatusCode.BadRequest, "validation_failed");
        // QA S1 M1: a person never sends integration events, even with the ingest right.
        RemoteOpsActor(host.Services, Guid.NewGuid(), "Human", RemoteOperationPolicy.ReadPermission, RemoteOperationPolicy.IngestPermission); await Token(client);
        await PmsCode(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "h-1", RemoteOperationPolicy.LinkLost, at)),
            HttpStatusCode.Forbidden, RemoteOperationPolicy.IntegrationActorRequired);
        // Without the ingest right a principal cannot send events.
        RemoteOpsActor(host.Services, Guid.NewGuid(), "Service", RemoteOperationPolicy.ReadPermission); await Token(client);
        await PmsCode(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(source, "x-1", RemoteOperationPolicy.LinkLost, at)), HttpStatusCode.Forbidden, "permission_denied");
        await using var db = Db();
        Assert.Equal(1, await db.InterventionRequests.CountAsync(i => i.OpeningSource == source, Ct));
        Assert.Equal(6, await db.RemoteOperationEvents.CountAsync(e => e.Source == source, Ct));
    }
}
