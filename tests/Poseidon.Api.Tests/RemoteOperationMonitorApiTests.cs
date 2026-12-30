using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-008-S2 over the actual host, current migrations and real PostgreSQL (CI; locally DEFERRED without Docker). The background loop is off; the
// test drives the monitor with a clock that runs ahead. All data FICTIONAL; no profile, event, rule or intervention is seeded.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed class RemoteOpsClock(TimeSpan ahead) : TimeProvider { public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + ahead; }
    private static RemoteOperationMonitor RemoteOpsMonitor(IServiceProvider s, TimeSpan ahead) => new(s.GetRequiredService<DueNoticeDatabase>(), new RemoteOperationMonitorSettings { Enabled = false },
        s.GetRequiredService<FederationSettings>(), new RemoteOpsClock(ahead), s.GetRequiredService<ILogger<RemoteOperationMonitor>>());
    // The shared host keeps the background loop off (DirectoryWorkspaceTests.Host).
    private WebApplicationFactory<Program> QuietRemoteOpsHost() => Host();

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-008")]
    public async Task A_delayed_link_loss_opens_once_unless_restored_and_an_unanswered_intervention_is_told_and_passed_on()
    {
        await using var host = QuietRemoteOpsHost(); using var client = Client(host);
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid(), system = Guid.NewGuid(), tenant = seed.Tenants[0].Id;
        var shoreOps = MembershipRoleBundles.Find("shore-ops")!.RoleId;
        // A profile whose LINK_LOST rule waits 10 minutes; response time 15 minutes.
        RemoteOpsActor(host.Services, author, "Human", RemoteOpsPeople); await Token(client);
        var page = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        await PmsCode(await Send(client, $"{RemoteOps}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS", ["ALARM_RAISED"], 15,
            DraftVersion: page.Draft?.Version, OpenDelayMinutes: 10)), System.Net.HttpStatusCode.BadRequest, "validation_failed");
        var draft = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS",
            ["LINK_LOST"], 15, DraftVersion: page.Draft?.Version, OpenDelayMinutes: 10)))).Profile;
        Assert.Equal(10, draft.OpenDelayMinutes);
        RemoteOpsActor(host.Services, approver, "Human", RemoteOpsPeople); await Token(client);
        await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)));

        var waiting = "FIC-ROC-" + Guid.NewGuid().ToString("N")[..6]; var back = "FIC-ROC-" + Guid.NewGuid().ToString("N")[..6]; var at = DateTimeOffset.UtcNow.AddMinutes(-2);
        RemoteOpsIngestor(host.Services, system); await Token(client);
        // With a delay the loss is only recorded: no intervention yet.
        var lost = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(waiting, "evt-lost-1", RemoteOperationPolicy.LinkLost, at)));
        Assert.Null(lost.Intervention);
        await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(waiting, "evt-lost-2", RemoteOperationPolicy.LinkLost, at.AddSeconds(20))));
        // The other source restores its link within the delay: it never opens.
        await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(back, "evt-lost-1", RemoteOperationPolicy.LinkLost, at)));
        await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(back, "evt-back-1", RemoteOperationPolicy.LinkRestored, at.AddMinutes(1))));

        // The person who may act holds a role of the company: they are a person of the notice engine.
        var person = Guid.NewGuid();
        RemoteOpsActor(host.Services, person, "Human", RemoteOpsPeople);
        var federation = host.Services.GetRequiredService<FederationSettings>();
        federation.Memberships[0] = federation.Memberships[0] with { RoleReferences = [shoreOps.ToString("D")] };
        await Token(client);
        var overview = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        Assert.True(overview.PendingOpenings >= 2);
        Assert.Equal(at.AddMinutes(10), overview.Events.Single(e => e.Id == lost.Event.Id).OpensAt!.Value, TimeSpan.FromMilliseconds(1));
        Assert.All(overview.Events.Where(e => e.Source == back), e => Assert.Null(e.OpensAt));

        // Before the delay nothing opens; after it exactly one intervention opens for the waiting source, also when two runs race.
        Assert.Equal(0, (await RemoteOpsMonitor(host.Services, TimeSpan.Zero).RunTenantAsync(tenant, Ct)).Opened);
        var later = RemoteOpsMonitor(host.Services, TimeSpan.FromMinutes(9));
        await Task.WhenAll(later.RunTenantAsync(tenant, Ct), later.RunTenantAsync(tenant, Ct)); await later.RunTenantAsync(tenant, Ct);
        Guid opened;
        await using (var db = Db())
        {
            var rows = await db.InterventionRequests.AsNoTracking().Where(i => i.OpeningSource == waiting || i.OpeningSource == back).ToArrayAsync(Ct);
            var single = Assert.Single(rows);
            Assert.Equal((waiting, RemoteOperationPolicy.RuleTrigger, RemoteOperationPolicy.Open, (Guid?)lost.Event.Id), (single.OpeningSource, single.Trigger, single.State, single.OpeningEventId));
            opened = single.Id;
            Assert.Empty(await db.RemoteInterventionNotices.Where(n => n.InterventionId == opened).ToArrayAsync(Ct));
        }
        Assert.All((await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct))).Events.Where(e => e.Source == waiting), e => Assert.Null(e.OpensAt));

        // A company escalation rule for interventions (UXF-10) names the role of the person.
        var rule = new NotificationEscalationRule { TenantId = tenant, Id = Guid.NewGuid(), Name = "FICTIONAL intervention escalation " + Guid.NewGuid().ToString("N")[..6],
            SourceKind = RemoteOperationPolicy.InterventionKind, MinSeverity = NotificationEscalationRulePolicy.Warning, WaitMinutes = 20, TargetKind = NotificationEscalationRulePolicy.RoleTarget,
            TargetRoleId = shoreOps, Active = true, CreatedBy = "FICTIONAL", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
        await using (var db = Db()) { db.NotificationEscalationRules.Add(rule); await db.SaveChangesAsync(Ct); }
        try
        {
            // Past the response time and the wait: the person is told once that it is overdue, and the rule passes it on once.
            var ahead = RemoteOpsMonitor(host.Services, TimeSpan.FromMinutes(40));
            await Task.WhenAll(ahead.RunTenantAsync(tenant, Ct), ahead.RunTenantAsync(tenant, Ct)); await ahead.RunTenantAsync(tenant, Ct);
            await using (var db = Db())
            {
                var notices = await db.RemoteInterventionNotices.AsNoTracking().Where(n => n.InterventionId == opened).OrderBy(n => n.Kind).ToArrayAsync(Ct);
                Assert.Equal([RemoteOperationPolicy.EscalationNotice, RemoteOperationPolicy.OverdueNotice], notices.Select(n => n.Kind).ToArray());
                Assert.All(notices, n => Assert.Equal(RemoteOperationPolicy.NoticeRaised, n.State));
                Assert.Equal(((Guid?)rule.Id, NotificationEscalationRulePolicy.RoleTarget), (notices[0].EscalationRuleId, notices[0].TargetKind));
                var inbox = await db.InboxNotices.AsNoTracking().Where(n => n.RecordId == opened && n.RecipientId == person).OrderBy(n => n.Topic).ToArrayAsync(Ct);
                Assert.Equal([RemoteOperationPolicy.EscalatedTopic, RemoteOperationPolicy.OverdueTopic], inbox.Select(n => n.Topic).ToArray());
                Assert.All(inbox, n => Assert.Equal((RemoteOperationPolicy.InterventionKind, RemoteOperationPolicy.InterventionRoute(SeedVessel.Id, opened)), (n.RecordKind, n.Route)));
                // Audit: closed codes and counts only.
                var audit = await db.AuditEvents.Where(e => e.EntityType == "RemoteInterventionNotice").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
                Assert.NotEmpty(audit); Assert.DoesNotContain(audit, s => s != null && (s.Contains("FICTIONAL") || s.Contains(person.ToString())));
            }
            // The intervention shows who was told, as codes and a count. Telling changed nothing of it.
            var view = (await PmsOk<RemoteOperationInterventionOutcome>(await client.GetAsync($"/api/v1/{RemoteOps}/interventions/{opened}", Ct))).Intervention;
            Assert.Equal((RemoteOperationPolicy.Open, 1L), (view.State, view.Revision));
            Assert.Equal([(RemoteOperationPolicy.OverdueNotice, RemoteOperationPolicy.NoticeRaised, 1), (RemoteOperationPolicy.EscalationNotice, RemoteOperationPolicy.NoticeRaised, 1)],
                view.Notices.Select(n => (n.Kind, n.State, n.RecipientCount)).ToArray());

            // A claimed intervention is acknowledged: a new loss of the same source is covered by it and nothing more is passed on.
            RemoteOpsIngestor(host.Services, system); await Token(client);
            await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(waiting, "evt-lost-3", RemoteOperationPolicy.LinkLost, at.AddMinutes(1))));
            RemoteOpsActor(host.Services, person, "Human", RemoteOpsPeople); await Token(client);
            await PmsOk<RemoteOperationInterventionOutcome>(await Send(client, $"{RemoteOps}/interventions/{opened}/claim", new RemoteOperationInterventionClaimCommand(view.Version)));
            Assert.Equal(0, (await RemoteOpsMonitor(host.Services, TimeSpan.FromMinutes(60)).RunTenantAsync(tenant, Ct)).Opened);
            await using (var db = Db()) Assert.Equal(1, await db.InterventionRequests.CountAsync(i => i.OpeningSource == waiting, Ct));
        }
        finally
        {
            await using var db = Db();
            var row = await db.NotificationEscalationRules.SingleAsync(r => r.Id == rule.Id, Ct); row.Active = false; row.Revision++; row.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(Ct);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-008")]
    public async Task QA_S2_many_restored_losses_and_a_new_revision_never_hide_a_waiting_loss()
    {
        await using var host = QuietRemoteOpsHost(); using var client = Client(host);
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), system = Guid.NewGuid(), tenant = seed.Tenants[0].Id;
        await RemoteOpsDelayProfile(client, host.Services, a, b, 10);
        var flapping = "FIC-ROC-" + Guid.NewGuid().ToString("N")[..6]; var real = "FIC-ROC-" + Guid.NewGuid().ToString("N")[..6];
        var at = DateTimeOffset.UtcNow.AddMinutes(-3);
        // QA S2 #1: more restored losses than the bound of one read, all older than the real one (FICTIONAL rows of a flapping link).
        await using (var db = Db())
        {
            var now = DateTimeOffset.UtcNow;
            for (var n = 0; n < RemoteOperationPolicy.MaxPending + 5; n++)
            {
                var lostAt = at.AddMinutes(-60).AddSeconds(n);
                db.RemoteOperationEvents.Add(new() { TenantId = tenant, VesselId = SeedVessel.Id, Id = Guid.NewGuid(), Type = RemoteOperationPolicy.LinkLost, Origin = RemoteOperationPolicy.Integration,
                    Source = flapping, ExternalId = $"flap-lost-{n}", SourceTime = lostAt, ReceivedAt = now, RecordedBy = system });
                db.RemoteOperationEvents.Add(new() { TenantId = tenant, VesselId = SeedVessel.Id, Id = Guid.NewGuid(), Type = RemoteOperationPolicy.LinkRestored, Origin = RemoteOperationPolicy.Integration,
                    Source = flapping, ExternalId = $"flap-back-{n}", SourceTime = lostAt.AddMilliseconds(500), ReceivedAt = now, RecordedBy = system });
            }
            await db.SaveChangesAsync(Ct);
        }
        RemoteOpsIngestor(host.Services, system); await Token(client);
        var lost = await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest", new RemoteOperationIngestCommand(real, "evt-real-1", RemoteOperationPolicy.LinkLost, at)));
        Assert.Null(lost.Intervention);
        // QA S2 #2: a new revision (now without a delay) is approved while the loss waits; the loss still waits and then opens.
        await RemoteOpsDelayProfile(client, host.Services, b, a, 0);
        RemoteOpsActor(host.Services, a, "Human", RemoteOpsPeople); await Token(client);
        var overview = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        // Other tests share the vessel: at least this loss waits, and no loss of the flapping link does.
        Assert.True(overview.PendingOpenings >= 1);
        Assert.NotNull(overview.Events.Single(e => e.Id == lost.Event.Id).OpensAt);
        Assert.All(overview.Events.Where(e => e.Source == flapping), e => Assert.Null(e.OpensAt));
        await RemoteOpsMonitor(host.Services, TimeSpan.Zero).RunTenantAsync(tenant, Ct);
        await using (var db = Db())
        {
            Assert.Equal((Guid?)lost.Event.Id, (await db.InterventionRequests.AsNoTracking().SingleAsync(i => i.OpeningSource == real, Ct)).OpeningEventId);
            Assert.False(await db.InterventionRequests.AnyAsync(i => i.OpeningSource == flapping, Ct));
        }
    }
    // RAD-008-S3: every due company rule is one step of the chain (an unreachable step stays NO_RECIPIENT, a person named twice gets one inbox entry);
    // the overdue notice goes to the role the approved profile names, never silently to somebody else.
    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-008")]
    public async Task S3_each_due_rule_is_a_step_of_the_chain_and_the_overdue_notice_goes_to_the_profile_role()
    {
        await using var host = QuietRemoteOpsHost(); using var client = Client(host);
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid(), system = Guid.NewGuid(), person = Guid.NewGuid(), tenant = seed.Tenants[0].Id;
        var shoreOps = MembershipRoleBundles.Find("shore-ops")!.RoleId; var dpa = MembershipRoleBundles.Find("dpa-hseq")!.RoleId;
        RemoteOpsActor(host.Services, author, "Human", RemoteOpsPeople); await Token(client);
        var page = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        Assert.Contains(page.TargetRoles!, r => r.Id == dpa && r.Code == "dpa-hseq");
        // A role the tenant does not have is refused; the draft names a live one.
        var refused = await Send(client, $"{RemoteOps}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS", ["LINK_LOST"], 15,
            DraftVersion: page.Draft?.Version, OverdueTargetRoleId: Guid.NewGuid()));
        await PmsCode(refused, System.Net.HttpStatusCode.BadRequest, "validation_failed");
        var draft = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS",
            ["LINK_LOST"], 15, DraftVersion: page.Draft?.Version, OverdueTargetRoleId: dpa)))).Profile;
        Assert.Equal((Guid?)dpa, draft.OverdueTargetRoleId);
        RemoteOpsActor(host.Services, approver, "Human", RemoteOpsPeople); await Token(client);
        await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)));

        var source = "FIC-ROC-" + Guid.NewGuid().ToString("N")[..6];
        RemoteOpsIngestor(host.Services, system); await Token(client);
        var opened = (await PmsOk<RemoteOperationEventOutcome>(await Send(client, $"{RemoteOps}/events/ingest",
            new RemoteOperationIngestCommand(source, "evt-s3-lost", RemoteOperationPolicy.LinkLost, DateTimeOffset.UtcNow.AddMinutes(-1))))).Intervention!.Id;

        // The person who may act holds shore-ops only, not the overdue role of the profile.
        RemoteOpsActor(host.Services, person, "Human", RemoteOpsPeople);
        var federation = host.Services.GetRequiredService<FederationSettings>();
        federation.Memberships[0] = federation.Memberships[0] with { RoleReferences = [shoreOps.ToString("D")] };
        await Token(client);
        NotificationEscalationRule Rule(string name, int wait, Guid role) => new() { TenantId = tenant, Id = Guid.NewGuid(), Name = $"FICTIONAL {name} " + Guid.NewGuid().ToString("N")[..6],
            SourceKind = RemoteOperationPolicy.InterventionKind, MinSeverity = NotificationEscalationRulePolicy.Info, WaitMinutes = wait, TargetKind = NotificationEscalationRulePolicy.RoleTarget,
            TargetRoleId = role, Active = true, CreatedBy = "FICTIONAL", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow };
        // Step 1 and 3 reach the person; step 2 names a role nobody holds; step 4 is not due yet.
        NotificationEscalationRule[] rules = [Rule("step one", 20, shoreOps), Rule("step two", 25, Guid.NewGuid()), Rule("step three", 30, shoreOps), Rule("not yet", 600, shoreOps)];
        await using (var db = Db()) { db.NotificationEscalationRules.AddRange(rules); await db.SaveChangesAsync(Ct); }
        try
        {
            var ahead = RemoteOpsMonitor(host.Services, TimeSpan.FromMinutes(40));
            await Task.WhenAll(ahead.RunTenantAsync(tenant, Ct), ahead.RunTenantAsync(tenant, Ct)); await ahead.RunTenantAsync(tenant, Ct);
            await using (var db = Db())
            {
                var notices = await db.RemoteInterventionNotices.AsNoTracking().Where(n => n.InterventionId == opened).ToArrayAsync(Ct);
                var overdue = Assert.Single(notices, n => n.Kind == RemoteOperationPolicy.OverdueNotice);
                Assert.Equal((RemoteOperationPolicy.NoticeNoRecipient, NotificationEscalationRulePolicy.RoleTarget, 0), (overdue.State, overdue.TargetKind, overdue.RecipientCount));
                var steps = notices.Where(n => n.Kind == RemoteOperationPolicy.EscalationNotice).ToDictionary(n => n.EscalationRuleId!.Value);
                Assert.Equal(3, steps.Count); Assert.DoesNotContain(rules[3].Id, steps.Keys);
                Assert.Equal((RemoteOperationPolicy.NoticeRaised, 1), (steps[rules[0].Id].State, steps[rules[0].Id].RecipientCount));
                Assert.Equal(RemoteOperationPolicy.NoticeNoRecipient, steps[rules[1].Id].State);
                Assert.Equal((RemoteOperationPolicy.NoticeRaised, 1), (steps[rules[2].Id].State, steps[rules[2].Id].RecipientCount));
                // Named by two steps, told once; nothing about the overdue role yet.
                var inbox = await db.InboxNotices.AsNoTracking().Where(n => n.RecordId == opened && n.RecipientId == person).ToArrayAsync(Ct);
                Assert.Equal([RemoteOperationPolicy.EscalatedTopic], inbox.Select(n => n.Topic).ToArray());
            }
            var view = (await PmsOk<RemoteOperationInterventionOutcome>(await client.GetAsync($"/api/v1/{RemoteOps}/interventions/{opened}", Ct))).Intervention;
            Assert.Equal((RemoteOperationPolicy.Open, 1L), (view.State, view.Revision));
            Assert.Equal(RemoteOperationPolicy.OverdueNotice, view.Notices[0].Kind);
            Assert.Equal([1, 2, 3], view.Notices.Skip(1).Select(n => n.Step!.Value).ToArray());
            Assert.Equal([20, 25, 30], view.Notices.Skip(1).Select(n => n.WaitMinutes!.Value).Order().ToArray());

            // Nothing new to tell: a further run writes nothing for this intervention.
            await RemoteOpsMonitor(host.Services, TimeSpan.FromMinutes(45)).RunTenantAsync(tenant, Ct);
            await using (var db = Db()) Assert.Equal(4, await db.RemoteInterventionNotices.CountAsync(n => n.InterventionId == opened, Ct));

            // The person now also holds the overdue role: the overdue notice reaches them, the unreachable step still waits.
            federation.Memberships[0] = federation.Memberships[0] with { RoleReferences = [shoreOps.ToString("D"), dpa.ToString("D")] };
            await RemoteOpsMonitor(host.Services, TimeSpan.FromMinutes(50)).RunTenantAsync(tenant, Ct);
            await using (var db = Db())
            {
                var overdue = await db.RemoteInterventionNotices.AsNoTracking().SingleAsync(n => n.InterventionId == opened && n.Kind == RemoteOperationPolicy.OverdueNotice, Ct);
                Assert.Equal((RemoteOperationPolicy.NoticeRaised, NotificationEscalationRulePolicy.RoleTarget, 1), (overdue.State, overdue.TargetKind, overdue.RecipientCount));
                Assert.Equal(RemoteOperationPolicy.NoticeNoRecipient, (await db.RemoteInterventionNotices.AsNoTracking().SingleAsync(n => n.InterventionId == opened && n.EscalationRuleId == rules[1].Id, Ct)).State);
                var topics = await db.InboxNotices.AsNoTracking().Where(n => n.RecordId == opened && n.RecipientId == person).Select(n => n.Topic).OrderBy(t => t).ToArrayAsync(Ct);
                Assert.Equal([RemoteOperationPolicy.EscalatedTopic, RemoteOperationPolicy.OverdueTopic], topics);
                var audit = await db.AuditEvents.Where(e => e.EntityType == "RemoteInterventionNotice" || e.EntityType == "RemoteOperationProfile").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
                Assert.DoesNotContain(audit, s => s != null && (s.Contains("FICTIONAL") || s.Contains(person.ToString()) || s.Contains(dpa.ToString())));
            }
        }
        finally
        {
            await using var db = Db();
            foreach (var row in await db.NotificationEscalationRules.Where(r => rules.Select(x => x.Id).Contains(r.Id)).ToArrayAsync(Ct)) { row.Active = false; row.Revision++; row.UpdatedAt = DateTimeOffset.UtcNow; }
            await db.SaveChangesAsync(Ct);
        }
    }
    private async Task RemoteOpsDelayProfile(HttpClient client, IServiceProvider services, Guid author, Guid approver, int delay)
    {
        RemoteOpsActor(services, author, "Human", RemoteOpsPeople); await Token(client);
        var page = await PmsOk<RemoteOperationOverview>(await client.GetAsync("/api/v1/" + RemoteOps, Ct));
        var draft = (await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles", new RemoteOperationProfileDraftCommand(Guid.NewGuid(), "FICTIONAL-REMOTE-CLASS",
            ["LINK_LOST"], 15, DraftVersion: page.Draft?.Version, OpenDelayMinutes: delay)))).Profile;
        RemoteOpsActor(services, approver, "Human", RemoteOpsPeople); await Token(client);
        await PmsOk<RemoteOperationProfileOutcome>(await Send(client, $"{RemoteOps}/profiles/{draft.Id}/approve", new RemoteOperationProfileApproveCommand(draft.Version)));
    }
}
