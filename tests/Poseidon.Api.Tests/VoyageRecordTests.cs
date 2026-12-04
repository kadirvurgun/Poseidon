using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-VOYAGE on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] VoyageAll = ["operations.voyage.read", "operations.voyage.write", "operations.watch.read", "operations.watch.prepare", "operations.watch.accept",
        "operations.arrival.read", "operations.arrival.assess", "operations.arrival.decide"];
    private static void VoyageActor(IServiceProvider services, Guid actor, params string[] permissions) {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(VoyageAll), .. permissions] };
    }
    private static string VesselPath(Guid vessel) => $"vessels/{vessel}";
    private static WatchHandoverContent Handover(DateTimeOffset start) => new("DECK", start, start.AddHours(4), null, null, "UNDERWAY", null, null, "FICTIONAL machinery", "none", "FICTIONAL standing orders", "FICTIONAL note");

    [Fact]
    public async Task Handover_is_accepted_only_by_another_account_and_is_corrected_by_a_new_revision()
    {
        await using var host = Host(); using var client = Client(host); VoyageActor(host.Services, actorId, VoyageAll); await Token(client);
        var path = VesselPath(SeedVessel.Id) + "/watch-handovers"; var start = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1);
        var draft = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(start) with { StandingOrders = null });
        var saved = await Accepted(client, path, draft); var state = $"{path}/{draft.Id}/state";
        WatchHandoverStateCommand act(string action, string? reason = null, bool orders = false, DateTimeOffset? at = null) => new(saved.Version, action, reason, orders, at);
        Assert.Contains("required_fields_missing", await Refused(client, state, act("OFFER"), HttpStatusCode.BadRequest));
        Assert.Contains("invalid_transition", await Refused(client, state, act("ACCEPT", orders: true), HttpStatusCode.Conflict));
        saved = await Accepted(client, path, draft with { ExpectedVersion = saved.Version, Content = Handover(start) });
        Assert.Contains("version_conflict", await Refused(client, path, draft, HttpStatusCode.Conflict));
        saved = await Accepted(client, state, act("OFFER"));
        Assert.Contains("invalid_transition", await Refused(client, path, draft with { ExpectedVersion = saved.Version, Content = Handover(start) }, HttpStatusCode.Conflict));
        Assert.Contains("separation_of_duties", await Refused(client, state, act("ACCEPT", orders: true), HttpStatusCode.Forbidden));
        Assert.Contains("separation_of_duties", await Refused(client, state, act("RETURN", "FICTIONAL reason"), HttpStatusCode.Forbidden));
        var relieving = Guid.NewGuid(); VoyageActor(host.Services, relieving, VoyageAll); await Token(client);
        Assert.Contains("validation_failed", await Refused(client, state, act("RETURN"), HttpStatusCode.BadRequest));
        saved = await Accepted(client, state, act("RETURN", "FICTIONAL engine note is missing"));
        VoyageActor(host.Services, actorId, VoyageAll); await Token(client); saved = await Accepted(client, state, act("OFFER"));
        VoyageActor(host.Services, relieving, VoyageAll); await Token(client);
        Assert.Contains("standing_orders_not_acknowledged", await Refused(client, state, act("ACCEPT"), HttpStatusCode.BadRequest));
        Assert.Contains("occurrence_time_invalid", await Refused(client, state, act("ACCEPT", orders: true, at: start.AddHours(-1)), HttpStatusCode.BadRequest));
        saved = await Accepted(client, state, act("ACCEPT", orders: true, at: start.AddHours(4)));
        Assert.Contains("invalid_transition", await Refused(client, path, draft with { ExpectedVersion = saved.Version, Content = Handover(start) }, HttpStatusCode.Conflict));
        var accepted = await Read<WatchHandoverView>(client, $"{path}/{draft.Id}");
        Assert.Equal(("ACCEPTED", accepted.Handover.Revision), (accepted.Handover.State, accepted.Handover.AcceptedRevision)); Assert.Equal(start.AddHours(4), accepted.History[0].TakenOverAt);
        saved = await Accepted(client, state, act("CORRECT", "FICTIONAL wrong visibility"));
        var corrected = await Read<WatchHandoverView>(client, $"{path}/{draft.Id}");
        Assert.Equal("DRAFT", corrected.Handover.State); Assert.Equal(accepted.Handover.Revision, corrected.Handover.AcceptedRevision); Assert.False(corrected.History[0].StandingOrdersAcknowledged); Assert.Null(corrected.History[0].TakenOverAt);
        Assert.Contains(corrected.History, r => r.Action == "ACCEPT" && r.StandingOrdersAcknowledged);
        // The account that started the correction prepares it and cannot sign it.
        saved = await Accepted(client, state, act("OFFER")); Assert.Contains("separation_of_duties", await Refused(client, state, act("ACCEPT", orders: true), HttpStatusCode.Forbidden));
        Assert.Contains("WATCH_FITNESS_NOT_ASSESSED", (await Read<WatchHandoverList>(client, path)).UnprovenSources);
        await using var audit = Db(); Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await audit.AuditEvents.Where(e => e.ResourceId == draft.Id).ToArrayAsync(Ct)));
    }

    // F4 with three people: A writes and offers, B accepts, C corrects and offers the same text. A and C never sign it, B may.
    [Fact]
    public async Task Handover_after_a_correction_is_not_accepted_by_anybody_who_wrote_the_text()
    {
        await using var host = Host(); using var client = Client(host); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        async Task As(Guid actor) { VoyageActor(host.Services, actor, VoyageAll); await Token(client); }
        var path = VesselPath(SeedVessel.Id) + "/watch-handovers"; var draft = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1)));
        var state = $"{path}/{draft.Id}/state"; CrewCommandOutcome saved = null!; WatchHandoverStateCommand act(string action, string? reason = null) => new(saved.Version, action, reason, action == "ACCEPT", null);
        await As(a); saved = await Accepted(client, path, draft); saved = await Accepted(client, state, act("OFFER"));
        await As(b); saved = await Accepted(client, state, act("ACCEPT"));
        await As(c); saved = await Accepted(client, state, act("CORRECT", "FICTIONAL reason")); saved = await Accepted(client, state, act("OFFER"));
        await using var db = Db();
        foreach (var author in new[] { a, c }) {
            await As(author); Assert.True((await Read<WatchHandoverView>(client, $"{path}/{draft.Id}")).Handover.PreparedByYou);
            Assert.Contains("separation_of_duties", await Refused(client, state, act("ACCEPT"), HttpStatusCode.Forbidden)); Assert.Contains("separation_of_duties", await Refused(client, state, act("RETURN", "FICTIONAL reason"), HttpStatusCode.Forbidden));
            // Raw SQL on purpose: the trigger refuses the same signature without the application.
            FormattableString sql = $"""
                INSERT INTO ship."WatchHandoverRevisions" ("TenantId","HandoverId","VesselId","Revision","State","Action","Department","StandingOrdersAcknowledged","ActorId","SavedAt")
                SELECT "TenantId","HandoverId","VesselId",99,'ACCEPTED','ACCEPT',"Department",true,{author},"SavedAt" FROM ship."WatchHandoverRevisions" WHERE "HandoverId"={draft.Id} AND "Revision"=1
                """;
            Assert.Contains("prepared this handover", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, Ct))).Message);
        }
        await As(b); await Accepted(client, state, act("ACCEPT"));
    }

    // F3: an AI or a service may keep a draft; it neither offers, accepts, returns nor corrects, and no signature is offered to it.
    [Theory]
    [InlineData("AI")]
    [InlineData("Service")]
    public async Task Handover_signatures_need_a_human_membership(string kind)
    {
        await using var host = Host(); using var client = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        async Task As(Guid actor, string actorKind) { VoyageActor(host.Services, actor, VoyageAll); settings.Memberships[0] = settings.Memberships[0] with { ActorKind = actorKind }; await Token(client); }
        var path = VesselPath(SeedVessel.Id) + "/watch-handovers"; var draft = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1)));
        var state = $"{path}/{draft.Id}/state"; CrewCommandOutcome saved = null!; WatchHandoverStateCommand act(string action) => new(saved.Version, action, action is "RETURN" or "CORRECT" ? "FICTIONAL reason" : null, action == "ACCEPT", null);
        var machine = Guid.NewGuid(); await As(machine, kind); saved = await Accepted(client, path, draft);
        Assert.Contains("human_actor_required", await Refused(client, state, act("OFFER"), HttpStatusCode.Forbidden));
        var list = await Read<WatchHandoverList>(client, path); Assert.Equal((true, false, false), (list.CanPrepare, list.CanSign, list.CanAccept));
        await As(Guid.NewGuid(), "Human"); saved = await Accepted(client, state, act("OFFER"));
        await As(Guid.NewGuid(), kind); foreach (var action in new[] { "ACCEPT", "RETURN" }) Assert.Contains("human_actor_required", await Refused(client, state, act(action), HttpStatusCode.Forbidden));
        await As(Guid.NewGuid(), "Human"); saved = await Accepted(client, state, act("ACCEPT"));
        await As(machine, kind); Assert.Contains("human_actor_required", await Refused(client, state, act("CORRECT"), HttpStatusCode.Forbidden));
    }

    [Fact]
    public async Task Handover_before_the_watch_start_and_unknown_officers_are_refused()
    {
        await using var host = Host(crewRead: true); using var client = Client(host); VoyageActor(host.Services, actorId, VoyageAll); await Token(client);
        var path = VesselPath(SeedVessel.Id) + "/watch-handovers"; var later = DateTimeOffset.UtcNow.AddHours(5);
        var future = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(later) with { OutgoingAssignmentId = SeedVessel.Id }); var saved = await Accepted(client, path, future);
        Assert.Contains("watch_not_started", await Refused(client, $"{path}/{future.Id}/state", new WatchHandoverStateCommand(saved.Version, "OFFER", null, false, null), HttpStatusCode.Conflict));
        Assert.Contains("linked_resource_unavailable", await Refused(client, path, new WatchHandoverCommand(Guid.NewGuid(), null, Handover(later) with { IncomingAssignmentId = Guid.NewGuid() }), HttpStatusCode.BadRequest));
        Assert.Contains("same_person_handover", await Refused(client, path, new WatchHandoverCommand(Guid.NewGuid(), null, Handover(later) with { OutgoingAssignmentId = SeedVessel.Id, IncomingAssignmentId = SeedVessel.Id }), HttpStatusCode.BadRequest));
    }

    [Fact]
    public async Task Voyage_keeps_plan_and_actual_times_apart_and_reports_no_live_position()
    {
        await using var host = Host(); using var client = Client(host); VoyageActor(host.Services, actorId, VoyageAll); await Token(client);
        var path = VesselPath(SeedVessel.Id) + "/voyages"; var start = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-2);
        var draft = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-V1", "FICTIONAL port A", null, start, start.AddDays(5), null)); var saved = await Accepted(client, path, draft);
        var item = $"{path}/{draft.Id}";
        Assert.Contains("code_already_used", await Refused(client, path, draft with { Id = Guid.NewGuid() }, HttpStatusCode.Conflict));
        Assert.Contains("required_fields_missing", await Refused(client, item + "/state", new VoyageStateCommand(saved.Version, "PLAN", null), HttpStatusCode.BadRequest));
        saved = await Accepted(client, path, draft with { ExpectedVersion = saved.Version, Content = draft.Content with { ToPort = "FICTIONAL port B" } });
        saved = await Accepted(client, item + "/state", new VoyageStateCommand(saved.Version, "PLAN", null));
        Assert.Contains("invalid_transition", await Refused(client, path, draft with { ExpectedVersion = saved.Version }, HttpStatusCode.Conflict));
        Assert.Contains("occurrence_time_invalid", await Refused(client, item + "/actuals", new VoyageActualCommand(saved.Version, "DEPARTURE", DateTimeOffset.UtcNow.AddHours(2), null), HttpStatusCode.BadRequest));
        saved = await Accepted(client, item + "/actuals", new VoyageActualCommand(saved.Version, "DEPARTURE", start.AddHours(1), null));
        Assert.Contains("voyage_already_started", await Refused(client, item + "/state", new VoyageStateCommand(saved.Version, "CANCEL", "FICTIONAL reason"), HttpStatusCode.Conflict));
        Assert.Contains("reason_required", await Refused(client, item + "/actuals", new VoyageActualCommand(saved.Version, "DEPARTURE", start.AddHours(2), null), HttpStatusCode.BadRequest));
        await Accepted(client, item + "/actuals", new VoyageActualCommand(saved.Version, "DEPARTURE", start.AddHours(2), "FICTIONAL wrong clock"));
        var view = await Read<VoyageView>(client, item); Assert.Equal(("PLANNED", "UNDERWAY", start), (view.Voyage.State, view.Voyage.Phase, view.Voyage.Content.PlannedDepartureAt));
        Assert.Contains(view.History, r => r.ActualDepartureAt == start.AddHours(1)); Assert.Equal("NOT_CONFIGURED", (await Read<VoyageList>(client, path)).LivePosition);
        var screen = await Command(client, "voyage-live", SeedVessel.Id);
        Assert.Contains("PHASE_UNDERWAY", Assert.Single(screen.Sections.Single(s => s.Key == "voyage").Rows).Reasons); Assert.Equal(CommandDashboards.NotConfigured, screen.Sections.Single(s => s.Key == "vessel_position").State);
    }

    [Fact]
    public async Task Arrival_assessment_belongs_to_one_voyage_revision_and_release_stays_closed()
    {
        await using var host = Host(); using var client = Client(host); VoyageActor(host.Services, actorId, VoyageAll); await Token(client);
        var root = VesselPath(SeedVessel.Id); var start = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-V2", "FICTIONAL port A", "FICTIONAL port B", start, start.AddDays(3), null)); var saved = await Accepted(client, root + "/voyages", voyage);
        var assess = $"{root}/voyages/{voyage.Id}/arrival-assessments";
        Assert.Contains("voyage_not_planned", await Refused(client, assess, new ArrivalAssessmentCommand(saved.Version, null, null), HttpStatusCode.Conflict));
        saved = await Accepted(client, $"{root}/voyages/{voyage.Id}/state", new VoyageStateCommand(saved.Version, "PLAN", null));
        var first = await Accepted(client, assess, new ArrivalAssessmentCommand(saved.Version, null, null));
        var row = Assert.Single((await Read<ArrivalReadinessView>(client, root + "/arrival-assessments")).Voyages); var assessment = Assert.Single(row.Assessments);
        Assert.True(assessment.Current); Assert.Equal("FORECAST", assessment.Mode); Assert.Contains(assessment.State, ArrivalAssessmentPolicy.States); Assert.Contains(assessment.Items, i => i is { Reason: "ARRIVAL_CHECKLIST_NOT_APPROVED", Result: "UNKNOWN" });
        // The permission alone is not an appointment, and a departure appointment does not open the arrival.
        ArrivalDecisionCommand decide(string decision, Guid authority, long sequence = 0) => new(sequence, decision, "FICTIONAL reason for the record", authority, decision == "RELEASE" ? [] : null); var decisions = $"{root}/arrival-assessments/{first.Id}/decisions";
        Assert.Contains("arrival_authority_required", await Refused(client, decisions, decide("HOLD", Guid.NewGuid()), HttpStatusCode.Forbidden));
        var departure = OpsAppointment(host.Services, "DepartureDecision", "Master"); await Token(client);
        Assert.Contains("arrival_authority_required", await Refused(client, decisions, decide("HOLD", departure.Id), HttpStatusCode.Forbidden));
        var master = OpsAppointment(host.Services, ArrivalAssessmentPolicy.Scope, "Master"); await Token(client);
        // This Master may not read every source behind the assessment, so a release is refused before any rule is looked at.
        Assert.Contains("arrival_sources_unreadable", await Refused(client, decisions, decide("RELEASE", master.Id), HttpStatusCode.Forbidden));
        await Accepted(client, decisions, decide("HOLD", master.Id));
        Assert.Contains("decision_sequence_conflict", await Refused(client, decisions, decide("DENY", master.Id), HttpStatusCode.Conflict));
        // A later voyage fact makes the assessment and its decision outdated.
        await Accepted(client, $"{root}/voyages/{voyage.Id}/actuals", new VoyageActualCommand(saved.Version, "DEPARTURE", DateTimeOffset.UtcNow.AddSeconds(-5), null));
        Assert.Contains("assessment_stale", await Refused(client, decisions, decide("DENY", master.Id, 1), HttpStatusCode.Conflict));
        row = Assert.Single((await Read<ArrivalReadinessView>(client, root + "/arrival-assessments")).Voyages); Assert.False(Assert.Single(row.Assessments).Current); Assert.False(Assert.Single(row.Decisions).Current);
        Assert.Contains(CommandDashboards.AssessmentOutdated, Assert.Single((await Command(client, "arrival-readiness", SeedVessel.Id)).Sections.Single(s => s.Key == "arrival_assessment").Rows).Reasons);
        await using var db = Db(); Assert.Empty(await db.DepartureDecisions.ToArrayAsync(Ct));
        async Task Rejected(FormattableString sql) => await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, Ct));
        // Raw SQL on purpose: these statements bypass the application rules.
        await Rejected($"""UPDATE ship."ArrivalDecisions" SET "Decision"='DENY' WHERE "VoyageId"={voyage.Id}""");
        await Rejected($"""DELETE FROM ship."ArrivalAssessments" WHERE "VoyageId"={voyage.Id}""");
        await Rejected($"""
            INSERT INTO ship."ArrivalDecisions" ("TenantId","Id","VesselId","VoyageId","AssessmentId","Sequence","Decision","AssessmentHash","Reason","ActorId","AuthorityId","RoleId","Duty","AuthorityHash","RecordedAt")
            SELECT "TenantId",gen_random_uuid(),"VesselId","VoyageId","AssessmentId",99,'RELEASE',"AssessmentHash","Reason","ActorId","AuthorityId","RoleId","Duty","AuthorityHash","RecordedAt" FROM ship."ArrivalDecisions" WHERE "VoyageId"={voyage.Id}
            """);
    }

    // F1: the whole answer of every reader before and after a confidential report, as in the shared safety reads.
    [Fact]
    public async Task Arrival_assessment_shows_a_component_only_with_its_source_right_and_never_counts_a_confidential_report()
    {
        await using var host = Host(); using var client = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        string[] arrival = ["operations.arrival.read", "operations.voyage.read"], technical = ["equipment.read", "maintenance.read", "workorder.read", "defect.read", "spare.read"],
            statutory = ["certificate.read", .. ControlStatusPermissions], crew = ["crew.read", "crew.eligibility.read"], safety = [SafetyEventPolicy.ReadPermission];
        string[] modules = ["hse.", "defect.", "equipment.", "maintenance.", "workorder.", "spare.", "crew.", "certificate.", "regulatory.", "control.", "evidence.", "file.", "applicability.", "operations."];
        var plain = settings.Memberships[0]; plain = plain with { ActorKind = "Human", Permissions = [.. plain.Permissions.Where(p => !modules.Any(m => p.StartsWith(m, StringComparison.Ordinal)))] };
        async Task As(Guid actor, params string[] permissions) { settings.Memberships = [plain with { ActorId = actor, Permissions = [.. plain.Permissions, .. permissions] }]; await Token(client); }
        var recorder = Guid.NewGuid(); string[] everything = [.. VoyageAll, .. technical, .. statutory, .. crew, .. safety];
        (Guid Actor, string[] Rights, string[] Readable)[] readers = [(Guid.NewGuid(), arrival, []), (Guid.NewGuid(), [.. arrival, .. crew], ["crew"]), (Guid.NewGuid(), [.. arrival, .. technical], ["technical"]),
            (Guid.NewGuid(), [.. arrival, .. statutory], ["statutory"]), (Guid.NewGuid(), [.. arrival, .. safety], ["safety"]), (Guid.NewGuid(), [.. arrival, "certificate.read", "equipment.read"], []), (Guid.NewGuid(), everything, ArrivalAssessmentPolicy.SourceComponents)];
        var root = VesselPath(SeedVessel.Id); var start = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero);
        await As(recorder, everything); var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-F1", "FICTIONAL port A", "FICTIONAL port B", start, start.AddDays(3), null)); var saved = await Accepted(client, root + "/voyages", voyage);
        saved = await Accepted(client, $"{root}/voyages/{voyage.Id}/state", new VoyageStateCommand(saved.Version, "PLAN", null));
        // Assess again, then read as everybody. Only the identity and the time of the new assessment may differ between two snapshots.
        async Task<string[]> Snapshot()
        {
            await As(recorder, everything); var command = await Send(client, $"{root}/voyages/{voyage.Id}/arrival-assessments", new ArrivalAssessmentCommand(saved.Version, null, null)); Assert.Equal(HttpStatusCode.OK, command.StatusCode);
            var answer = await command.Content.ReadAsStringAsync(Ct); Assert.DoesNotContain("items", answer, StringComparison.OrdinalIgnoreCase);
            var bodies = new List<string>();
            foreach (var (actor, rights, readable) in readers)
            {
                await As(actor, rights); var body = System.Text.Json.Nodes.JsonNode.Parse(await client.GetStringAsync($"/api/v1/{root}/arrival-assessments", Ct))!.AsObject();
                var assessments = Assert.Single(body["voyages"]!.AsArray())!["assessments"]!.AsArray(); var latest = assessments[0]!.AsObject();
                foreach (var field in new[] { "id", "sequence", "recordedAt" }) Assert.True(latest.Remove(field));
                Assert.False(latest.ContainsKey("hash")); while (assessments.Count > 1) assessments.RemoveAt(1);
                var items = latest["items"]!.Deserialize<ArrivalItemView[]>(JsonSerializerOptions.Web)!;
                Assert.Equal(ArrivalAssessmentPolicy.SourceComponents.Except(readable).ToArray(), items.Where(i => i.AccessRequired).Select(i => i.Component).ToArray());
                Assert.All(items, i => Assert.Equal(i.AccessRequired, i is { Result: null, Reason: null, Count: null }));
                Assert.Equal(readable.Order(StringComparer.Ordinal).ToArray(), items.Where(i => !i.AccessRequired).Select(i => i.Component).Intersect(ArrivalAssessmentPolicy.SourceComponents).Order(StringComparer.Ordinal).ToArray());
                if (readable.Contains("safety")) { Assert.Contains(items, i => i is { Component: "safety", Result: "UNKNOWN", Reason: "CONFIDENTIAL_REPORTS_NOT_INCLUDED", Count: 1 }); Assert.DoesNotContain(items, i => i is { Component: "safety", Result: "PASS" }); }
                bodies.Add(body.ToJsonString());
            }
            return [.. bodies];
        }
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), reviewer = Guid.NewGuid(), owner = Guid.NewGuid();
        async Task Report(string mode) { await As(reporter); await TrackedSafetyEvent(client, host.Services, mode, reporter, lead, reviewer, owner); }
        var before = await Snapshot(); await Report(SafetyEventPolicy.Confidential); Assert.Equal(before, await Snapshot());
        // The same steps on a NAMED report do appear, only for a reader of the safety source.
        await Report(SafetyEventPolicy.Named); var named = await Snapshot(); Assert.Contains("SAFETY_EVENT:", named[4]);
        foreach (var other in named.Where((_, i) => i is not (4 or 6))) Assert.DoesNotContain("SAFETY_EVENT", other);
        await Report(SafetyEventPolicy.Confidential); Assert.Equal(named, await Snapshot());
        // The stored facts and their hash are the same as well.
        await using var db = Db(); var rows = await db.ArrivalAssessments.Where(a => a.VoyageId == voyage.Id).OrderBy(a => a.Sequence).ToArrayAsync(Ct); Assert.Equal(4, rows.Length);
        Assert.Equal((rows[0].ItemsJson, rows[0].Hash, rows[0].State), (rows[1].ItemsJson, rows[1].Hash, rows[1].State)); Assert.Equal((rows[2].ItemsJson, rows[2].Hash, rows[2].State), (rows[3].ItemsJson, rows[3].Hash, rows[3].State));
        Assert.NotEqual(rows[1].Hash, rows[2].Hash);
    }

    [Fact]
    public async Task Database_rejects_a_relieving_signature_of_the_preparing_account()
    {
        await using var host = Host(); using var client = Client(host); VoyageActor(host.Services, actorId, VoyageAll); await Token(client);
        var path = VesselPath(SeedVessel.Id) + "/watch-handovers"; var command = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1))); await Accepted(client, path, command);
        await using var db = Db();
        async Task Rejected(FormattableString sql) => await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, Ct));
        await Rejected($"""UPDATE ship."WatchHandoverRevisions" SET "Notes"='changed' WHERE "HandoverId"={command.Id}""");
        await Rejected($"""
            INSERT INTO ship."WatchHandoverRevisions" ("TenantId","HandoverId","VesselId","Revision","State","Action","Department","StandingOrdersAcknowledged","ActorId","SavedAt")
            SELECT "TenantId","HandoverId","VesselId",99,'ACCEPTED','ACCEPT',"Department",true,"ActorId","SavedAt" FROM ship."WatchHandoverRevisions" WHERE "HandoverId"={command.Id}
            """);
    }

    [Fact]
    public async Task Voyage_records_are_denied_without_permission_vessel_or_for_a_tug()
    {
        await using var host = Host(); using var client = Client(host); VoyageActor(host.Services, actorId); await Token(client);
        string[] lists = ["/watch-handovers", "/voyages", "/arrival-assessments"]; var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        foreach (var list in lists) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + VesselPath(SeedVessel.Id) + list, Ct)).StatusCode);
        VoyageActor(host.Services, actorId, VoyageAll.Where(p => p.EndsWith(".read", StringComparison.Ordinal)).ToArray()); await Token(client);
        foreach (var list in lists) {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/" + VesselPath(SeedVessel.Id) + list, Ct)).StatusCode);
            foreach (var other in new[] { foreign, Tug.Id }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/" + VesselPath(other) + list, Ct)).StatusCode);
        }
        await Refused(client, VesselPath(SeedVessel.Id) + "/voyages", new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-X", null, null, null, null, null)), HttpStatusCode.Forbidden);
        await Refused(client, VesselPath(SeedVessel.Id) + "/watch-handovers", new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1))), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Voyage_fixture_is_add_missing_and_seeds_only_drafts()
    {
        for (var run = 0; run < 2; run++) {
            await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new("system:voyage-fixture", "System", "voyage-fixture-" + run), administrativeImport: true);
            await using var tx = await db.Database.BeginTransactionAsync(Ct); await VoyageRecordFixtures.AddMissingAsync(db, [SeedVessel, Tug], Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db();
        Assert.Equal("DRAFT", Assert.Single(await check.WatchHandovers.ToArrayAsync(Ct)).State); Assert.Equal("DRAFT", Assert.Single(await check.Voyages.ToArrayAsync(Ct)).State);
        Assert.Empty(await check.ArrivalAssessments.ToArrayAsync(Ct)); Assert.Empty(await check.ArrivalDecisions.ToArrayAsync(Ct));
    }
}
