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

// SCREENS-CREW on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] CrewPlanningAll = ["crew.competence.read", "crew.competence.write", "competence.catalog.edit", "competence.catalog.publish", "crew.work_rest.read", "crew.work_rest.write",
        "crew.work_rest.verify", "crew.eligibility.read", "crew.emergency_role.read", "crew.emergency_role.write", "crew.rotation.read", "crew.rotation.write", "crew.rotation.review"];
    private void CrewPlanningActor(IServiceProvider services, Guid actor, params string[] permissions) {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(CrewPlanningAll).Except([CrewRotationPolicy.ApplyPermission]), .. permissions] };
    }
    private async Task<T> Read<T>(HttpClient client, string path) => (await client.GetFromJsonAsync<T>("/api/v1/" + path, Ct))!;
    private async Task<string> Refused(HttpClient client, string path, object body, HttpStatusCode status) {
        using var response = await Send(client, path, body); Assert.Equal(status, response.StatusCode); return await response.Content.ReadAsStringAsync(Ct);
    }
    private async Task<CrewCommandOutcome> Accepted(HttpClient client, string path, object body) {
        using var response = await Send(client, path, body); Assert.Equal(HttpStatusCode.OK, response.StatusCode); return (await response.Content.ReadFromJsonAsync<CrewCommandOutcome>(Ct))!;
    }

    [Fact]
    public async Task Competence_definition_is_published_only_by_another_person_and_stays_immutable()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var draft = new CompetenceDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL-ECDIS", new("FICTIONAL ECDIS use", null, null, null, null, null, null, null, null, null));
        var saved = await Accepted(client, "competency-pool", draft);
        Assert.Contains("required_fields_missing", await Refused(client, $"competency-pool/{draft.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null), HttpStatusCode.BadRequest));
        var complete = draft with { ExpectedVersion = saved.Version, Content = draft.Content with { Family = "FICTIONAL", Statement = "FICTIONAL statement of an observable task", Critical = true, VesselTypeScope = "ALL",
            EvidenceType = "SIMULATOR", SourceReference = "FICTIONAL-SOURCE", Scale = "FICTIONAL-1-4" } };
        saved = await Accepted(client, "competency-pool", complete);
        Assert.Contains("version_conflict", await Refused(client, "competency-pool", complete, HttpStatusCode.Conflict));
        saved = await Accepted(client, $"competency-pool/{draft.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        Assert.Contains("separation_of_duties", await Refused(client, $"competency-pool/{draft.Id}/state", new CrewPlanningStateCommand(saved.Version, "PUBLISH", null), HttpStatusCode.Forbidden));
        CrewPlanningActor(host.Services, Guid.NewGuid(), CrewPlanningAll); await Token(client);
        saved = await Accepted(client, $"competency-pool/{draft.Id}/state", new CrewPlanningStateCommand(saved.Version, "PUBLISH", null));
        Assert.Contains("invalid_transition", await Refused(client, "competency-pool", complete with { ExpectedVersion = saved.Version }, HttpStatusCode.Conflict));
        // A requirement that uses the code blocks retirement.
        await Accepted(client, CrewBase + "/competence-matrix", new CrewCompetenceRequirementCommand(Guid.NewGuid(), null, SeedVessel.Id, CrewRequirementTypes.Competence, draft.Code, true, null, null, null, null, null, "ACTIVE"));
        Assert.Contains("resource_in_use", await Refused(client, $"competency-pool/{draft.Id}/state", new CrewPlanningStateCommand(saved.Version, "RETIRE", "FICTIONAL reason"), HttpStatusCode.Conflict));
        var view = await Read<CompetenceDefinitionView>(client, "competency-pool/" + draft.Id);
        Assert.Equal("PUBLISHED", view.Definition.State); Assert.Equal(view.Definition.Revision, view.Definition.PublishedRevision); Assert.Equal(SeedVessel.Id, Assert.Single(view.Usage).VesselId);
        var management = await Read<CompetenceManagementView>(client, $"{CrewBase}/competency-management?from={Today}&to={Today}");
        var row = Assert.Single(management.Rows, r => r.Reference == draft.Code); Assert.NotEqual(CrewGapStates.Satisfied, row.GapState); Assert.Equal(draft.Content.Title, row.DefinitionTitle); Assert.Null(row.CompletedOn);
        await using var db = Db(); var stored = await db.CompetenceDefinitionRevisions.FirstAsync(r => r.DefinitionId == draft.Id, Ct); stored.Title = "changed";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        await using var audit = Db(); Assert.DoesNotContain("FICTIONAL statement", JsonSerializer.Serialize(await audit.AuditEvents.Where(e => e.ResourceId == draft.Id).ToArrayAsync(Ct)));
    }

    [Fact]
    public async Task Work_rest_record_counts_only_after_independent_verification_and_gaps_stay_unknown()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var end = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var start = end.AddDays(-1); var path = CrewBase + "/work-rest";
        var command = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, start, end, [new(start, start.AddHours(16), "WORK", "WATCH"), new(start.AddHours(16), end, "REST")], "FICTIONAL-SHEET");
        var saved = await Accepted(client, path + "/ledgers", command);
        Assert.Contains("duty_period_overlap", await Refused(client, path + "/ledgers", command with { Id = Guid.NewGuid() }, HttpStatusCode.Conflict));
        Assert.Contains("validation_failed", await Refused(client, path + "/ledgers", command with { Id = Guid.NewGuid(), CoverageStart = end, CoverageEnd = end.AddDays(2), Segments = [] }, HttpStatusCode.BadRequest));
        saved = await Accepted(client, $"{path}/ledgers/{command.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/ledgers/{command.Id}/state", new CrewPlanningStateCommand(saved.Version, "VERIFY", null), HttpStatusCode.Forbidden));
        var before = await Read<WorkRestView>(client, path); Assert.Equal(CrewWorkRestPolicy.NoRecord, Assert.Single(before.Rows, r => r.Member.AssignmentId == SeedVessel.Id).Result.State);
        CrewPlanningActor(host.Services, Guid.NewGuid(), CrewPlanningAll); await Token(client);
        await Accepted(client, $"{path}/ledgers/{command.Id}/state", new CrewPlanningStateCommand(saved.Version, "VERIFY", null));
        var row = Assert.Single((await Read<WorkRestView>(client, path)).Rows, r => r.Member.AssignmentId == SeedVessel.Id);
        Assert.Equal(CrewWorkRestPolicy.Below, row.Result.State); Assert.Equal("INCOMPLETE", row.Coverage); Assert.Equal(8 * 3600, row.Result.Measurements[0].LowestRestSeconds); Assert.True(row.Result.UnknownSeconds > 0);
        // The advisory evaluation names the reason and still asks for a human review.
        var yesterday = DateOnly.FromDateTime(start.UtcDateTime).ToString("yyyy-MM-dd");
        var person = Assert.Single((await Read<CrewEligibilityView>(client, $"{CrewBase}/eligibility?from={yesterday}&to={yesterday}")).Rows, r => r.Member.AssignmentId == SeedVessel.Id);
        Assert.Contains(person.Reasons, r => r.Code == "WORK_REST_BELOW_STATED_MINIMUM"); Assert.NotEqual(CrewEligibilityStates.Eligible, person.State);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}?from=2020-01-01&to=2020-03-01", Ct)).StatusCode);
    }

    [Fact]
    public async Task Database_rejects_changed_history_and_a_reviewer_who_prepared_the_record()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var end = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var start = end.AddDays(-1); var path = CrewBase + "/work-rest/ledgers";
        var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, start, end, [new(start, end, "REST")], "FICTIONAL-SHEET");
        var saved = await Accepted(client, path, ledger);
        await Accepted(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        var definition = new CompetenceDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL-GUARD", new("FICTIONAL guard", null, null, null, null, null, null, null, null, null));
        await Accepted(client, "competency-pool", definition);
        // Raw SQL on purpose: these statements bypass the application rules.
        await using var db = Db();
        async Task Rejected(FormattableString sql) => await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync(sql, Ct));
        await Rejected($"""UPDATE crew."DutyLedgerRevisions" SET "SegmentsJson"='[]' WHERE "LedgerId"={ledger.Id}""");
        await Rejected($"""DELETE FROM crew."CompetenceDefinitionRevisions" WHERE "DefinitionId"={definition.Id}""");
        await Rejected($"""
            INSERT INTO crew."DutyLedgerRevisions" ("TenantId","LedgerId","Revision","VesselId","State","Action","CoverageStart","CoverageEnd","SegmentsJson","Origin","ActorId","SavedAt")
            SELECT "TenantId","LedgerId",99,"VesselId",'VERIFIED','VERIFY',"CoverageStart","CoverageEnd","SegmentsJson","Origin","ActorId","SavedAt"
            FROM crew."DutyLedgerRevisions" WHERE "LedgerId"={ledger.Id} AND "Action"='SUBMIT'
            """);
        await Rejected($"""
            INSERT INTO crew."CompetenceDefinitionRevisions" ("TenantId","DefinitionId","Revision","State","Action","Title","Provenance","ActorId","SavedAt")
            SELECT "TenantId","DefinitionId",99,'DRAFT','RETURN',"Title","Provenance","ActorId","SavedAt"
            FROM crew."CompetenceDefinitionRevisions" WHERE "DefinitionId"={definition.Id} AND "Action"='SAVE'
            """);
    }

    // Three people and a second cycle. The raw statements bypass the application rules on purpose.
    [Fact]
    public async Task A_reopened_work_rest_record_is_verified_only_by_somebody_who_never_wrote_it()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(); var path = CrewBase + "/work-rest/ledgers";
        async Task As(Guid actor) { CrewPlanningActor(host.Services, actor, CrewPlanningAll); await Token(client); }
        var end = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, end.AddDays(-1), end, [new(end.AddDays(-1), end, "REST")], "FICTIONAL-SHEET");
        async Task<CrewCommandOutcome> Step(CrewCommandOutcome at, string action) => await Accepted(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(at.Version, action, "FICTIONAL reason"));
        await As(a); var saved = await Step(await Accepted(client, path, ledger), "SUBMIT"); await As(b); saved = await Step(saved, "VERIFY"); await As(c); saved = await Step(await Step(saved, "REOPEN"), "SUBMIT");
        await using var db = Db();
        foreach (var excluded in new[] { a, c }) {
            await As(excluded); Assert.True((await Read<DutyLedgerView>(client, $"{path}/{ledger.Id}")).PreparedByYou);
            foreach (var action in new[] { "VERIFY", "RETURN" })
                Assert.Contains("separation_of_duties", await Refused(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, action, "FICTIONAL reason"), HttpStatusCode.Forbidden));
            var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
                INSERT INTO crew."DutyLedgerRevisions" ("TenantId","LedgerId","Revision","VesselId","State","Action","CoverageStart","CoverageEnd","SegmentsJson","Origin","ActorId","SavedAt")
                SELECT "TenantId","LedgerId",99,"VesselId",'VERIFIED','VERIFY',"CoverageStart","CoverageEnd","SegmentsJson","Origin",{excluded},"SavedAt" FROM crew."DutyLedgerRevisions" WHERE "LedgerId"={ledger.Id} AND "Revision"={saved.Revision}
                """, Ct)); Assert.Contains("prepared this record", error.MessageText);
        }
        await As(b); Assert.False((await Read<DutyLedgerView>(client, $"{path}/{ledger.Id}")).PreparedByYou); await Step(saved, "VERIFY");
    }

    [Fact]
    public async Task A_new_competence_version_is_published_only_by_somebody_who_wrote_nothing_of_it()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        async Task As(Guid actor) { CrewPlanningActor(host.Services, actor, CrewPlanningAll); await Token(client); }
        var definition = new CompetenceDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL-AUTHORS", new("FICTIONAL use", "FICTIONAL", "FICTIONAL statement of a task", true, "ALL", "SIMULATOR", "FICTIONAL-SOURCE", null, null, "FICTIONAL-1-4"));
        var state = $"competency-pool/{definition.Id}/state";
        async Task<CrewCommandOutcome> Step(CrewCommandOutcome at, string action) => await Accepted(client, state, new CrewPlanningStateCommand(at.Version, action, "FICTIONAL reason"));
        async Task<CrewCommandOutcome> NewVersion(CrewCommandOutcome at, int months) =>
            await Step(await Accepted(client, "competency-pool", definition with { ExpectedVersion = (await Step(at, "REVISE")).Version, Content = definition.Content with { ValidityMonths = months } }), "SUBMIT");
        await using var db = Db();
        async Task Excluded(Guid actor, CrewCommandOutcome at) {
            await As(actor); Assert.True((await Read<CompetenceDefinitionView>(client, "competency-pool/" + definition.Id)).PreparedByYou);
            Assert.Contains("separation_of_duties", await Refused(client, state, new CrewPlanningStateCommand(at.Version, "PUBLISH", null), HttpStatusCode.Forbidden));
            var error = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
                INSERT INTO crew."CompetenceDefinitionRevisions" ("TenantId","DefinitionId","Revision","State","Action","Title","Family","Statement","Critical","VesselTypeScope","EvidenceType","SourceReference","ValidityMonths","Scale","Provenance","ActorId","SavedAt")
                SELECT "TenantId","DefinitionId",99,'PUBLISHED','PUBLISH',"Title","Family","Statement","Critical","VesselTypeScope","EvidenceType","SourceReference","ValidityMonths","Scale","Provenance",{actor},"SavedAt"
                FROM crew."CompetenceDefinitionRevisions" WHERE "DefinitionId"={definition.Id} AND "Revision"={at.Revision}
                """, Ct)); Assert.Contains("prepared this revision", error.MessageText);
        }
        await As(a); var saved = await Step(await Accepted(client, "competency-pool", definition), "SUBMIT"); await As(b); saved = await Step(saved, "PUBLISH");
        await As(c); saved = await NewVersion(saved, 12); await Excluded(a, saved); await Excluded(c, saved);
        await As(b); Assert.False((await Read<CompetenceDefinitionView>(client, "competency-pool/" + definition.Id)).PreparedByYou); saved = await Step(saved, "PUBLISH");
        // C's only value is replaced in the next version, so C wrote nothing of it; the trigger agrees with the API.
        await As(a); saved = await NewVersion(saved, 24); await Excluded(a, saved); await As(c); await Step(saved, "PUBLISH");
    }

    [Fact]
    public async Task Emergency_duty_needs_a_vacancy_reason_and_is_never_ready_by_listing_people()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var duty = new EmergencyDutyCommand(Guid.NewGuid(), null, "FICTIONAL-FIRE", "F-01", "FICTIONAL hose team", "FICTIONAL station", null, null, null, null, "ACTIVE"); var path = CrewBase + "/emergency-roles";
        Assert.Contains("validation_failed", await Refused(client, path, duty, HttpStatusCode.BadRequest));
        var saved = await Accepted(client, path, duty with { VacancyReason = "FICTIONAL vacancy" });
        Assert.Equal("FAIL", Assert.Single((await Read<EmergencyRoleView>(client, path)).Duties, d => d.Id == duty.Id).Result);
        Assert.Contains("linked_resource_unavailable", await Refused(client, path, duty with { ExpectedVersion = saved.Version, PrimaryAssignmentId = Guid.NewGuid() }, HttpStatusCode.BadRequest));
        await Accepted(client, path, duty with { ExpectedVersion = saved.Version, PrimaryAssignmentId = SeedVessel.Id });
        var listed = Assert.Single((await Read<EmergencyRoleView>(client, path)).Duties, d => d.Id == duty.Id);
        Assert.Contains(listed.Checks, c => c is { Code: "PRIMARY_ASSIGNED", State: "PASS" }); Assert.Contains(listed.Checks, c => c is { Code: "ACKNOWLEDGEMENT", State: "UNKNOWN" }); Assert.NotEqual("PASS", listed.Result);
    }

    [Fact]
    public async Task Rotation_plan_never_changes_an_assignment_and_has_no_approval_without_the_handover_rule()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        await using var before = Db(); var count = await before.CrewAssignments.CountAsync(Ct); var path = CrewBase + "/rotation-plans";
        var plan = new RotationPlanCommand(Guid.NewGuid(), null, SeedVessel.Id, SeedVessel.Id, null, null, "TRANSFER", null, null, null, null, null);
        var saved = await Accepted(client, path, plan);
        Assert.Contains("required_fields_missing", await Refused(client, $"{path}/{plan.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null), HttpStatusCode.BadRequest));
        saved = await Accepted(client, path, plan with { ExpectedVersion = saved.Version, PositionId = SeedVessel.Id, PlannedReliefOn = new(2027, 1, 10), ProposedFrom = new(2027, 1, 10), ProposedTo = new(2027, 5, 10) });
        saved = await Accepted(client, $"{path}/{plan.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        Assert.Contains("validation_failed", await Refused(client, $"{path}/{plan.Id}/state", new CrewPlanningStateCommand(saved.Version, "APPROVE", "FICTIONAL"), HttpStatusCode.BadRequest));
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/{plan.Id}/state", new CrewPlanningStateCommand(saved.Version, "REJECT", "FICTIONAL"), HttpStatusCode.Forbidden));
        CrewPlanningActor(host.Services, Guid.NewGuid(), CrewPlanningAll); await Token(client);
        await Accepted(client, $"{path}/{plan.Id}/state", new CrewPlanningStateCommand(saved.Version, "RETURN", "FICTIONAL reason"));
        var view = await Read<RotationPlanView>(client, path); Assert.Equal("RETURNED", Assert.Single(view.Plans, p => p.Id == plan.Id).State); Assert.Null(view.HandoverRule);
        await using var after = Db(); Assert.Equal(count, await after.CrewAssignments.CountAsync(Ct));
    }

    // F3: the review permission in the hands of an AI or a service opens and offers nothing; preparing a draft stays possible.
    [Theory]
    [InlineData("AI")]
    [InlineData("Service")]
    public async Task Crew_planning_reviews_need_a_human_membership(string kind)
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var end = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, end.AddDays(-1), end, [new(end.AddDays(-1), end, "REST")], "FICTIONAL-SHEET");
        var plan = new RotationPlanCommand(Guid.NewGuid(), null, SeedVessel.Id, SeedVessel.Id, null, SeedVessel.Id, "TRANSFER", new(2027, 1, 10), new(2027, 1, 10), new(2027, 5, 10), null, null);
        var definition = new CompetenceDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL-F3", new("FICTIONAL use", "FICTIONAL", "FICTIONAL statement of an observable task", true, "ALL", "SIMULATOR", "FICTIONAL-SOURCE", null, null, "FICTIONAL-1-4"));
        (string Save, string State, object Body, string Review)[] records = [(CrewBase + "/work-rest/ledgers", $"{CrewBase}/work-rest/ledgers/{ledger.Id}/state", ledger, "VERIFY"),
            (CrewBase + "/rotation-plans", $"{CrewBase}/rotation-plans/{plan.Id}/state", plan, "RETURN"), ("competency-pool", $"competency-pool/{definition.Id}/state", definition, "PUBLISH")];
        var submitted = new List<uint>();
        foreach (var r in records) submitted.Add((await Accepted(client, r.State, new CrewPlanningStateCommand((await Accepted(client, r.Save, r.Body)).Version, "SUBMIT", null))).Version);
        CrewPlanningActor(host.Services, Guid.NewGuid(), CrewPlanningAll); var settings = host.Services.GetRequiredService<FederationSettings>(); var human = settings.Memberships[0];
        settings.Memberships[0] = human with { ActorKind = kind }; await Token(client);
        foreach (var (r, version) in records.Zip(submitted)) Assert.Contains("human_actor_required", await Refused(client, r.State, new CrewPlanningStateCommand(version, r.Review, "FICTIONAL reason"), HttpStatusCode.Forbidden));
        Assert.False((await Read<WorkRestView>(client, CrewBase + "/work-rest")).CanVerify); Assert.False((await Read<RotationPlanView>(client, CrewBase + "/rotation-plans")).CanReview); Assert.False((await Read<CompetencePool>(client, "competency-pool")).CanPublish);
        settings.Memberships[0] = human; await Token(client);
        foreach (var (r, version) in records.Zip(submitted)) await Accepted(client, r.State, new CrewPlanningStateCommand(version, r.Review, "FICTIONAL reason"));
    }

    [Fact]
    public async Task Ocimf_matrix_reports_missing_sources_instead_of_zero_or_a_threshold_result()
    {
        await using var host = Host(crewRead: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, "crew.competence.read"); await Token(client);
        var view = await Read<OcimfMatrixView>(client, $"{CrewBase}/ocimf-matrix?date={Today}"); Assert.Equal("NOT_CONFIGURED", view.RuleState);
        var row = Assert.Single(view.Rows, r => r.Member.AssignmentId == SeedVessel.Id);
        Assert.Null(row.DeclaredDaysOnVessel); Assert.Equal("WITHHELD", row.CertificateState); Assert.Equal("WITHHELD", row.ExperienceState); Assert.Null(row.DeclaredTankerMonths);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{CrewBase}/ocimf-matrix?date=yesterday", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{CrewBase}/ocimf-matrix?date=2099-01-01", Ct)).StatusCode);
    }

    [Fact]
    public async Task Crew_planning_reads_and_writes_are_denied_without_their_permission_or_vessel()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId); await Token(client);
        string[] reads = ["competency-pool", CrewBase + "/competency-management", CrewBase + "/work-rest", CrewBase + "/eligibility", CrewBase + "/emergency-roles", CrewBase + "/rotation-plans", CrewBase + "/ocimf-matrix"];
        foreach (var path in reads) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        CrewPlanningActor(host.Services, actorId, CrewPlanningAll.Where(p => p.EndsWith(".read", StringComparison.Ordinal)).ToArray()); await Token(client);
        foreach (var path in reads) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        foreach (var path in reads.Skip(1)) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/" + path.Replace(SeedVessel.Id.ToString(), seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id.ToString()), Ct)).StatusCode);
        await Refused(client, "competency-pool", new CompetenceDefinitionCommand(Guid.NewGuid(), null, "FICTIONAL-X", new("FICTIONAL", null, null, null, null, null, null, null, null, null)), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Crew_planning_menu_follows_the_read_permission_of_each_screen()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host);
        async Task<string[]> Keys(params string[] permissions) {
            CrewPlanningActor(host.Services, actorId, permissions); await Token(client);
            return (await Read<JsonElement>(client, "workspace")).GetProperty("destinations").EnumerateArray().Select(x => x.GetProperty("key").GetString()!).ToArray();
        }
        string[] all = ["competency-pool", "competency-management", "ocimf-crew-matrix", "watchkeeping", "fatigue-intelligence", "emergency-role-readiness", "crew-eligibility", "crew-rotation-planner"];
        Assert.Empty(all.Except(await Keys(CrewPlanningAll)));
        Assert.Empty(all.Intersect(await Keys()));
        Assert.Equal(new[] { "fatigue-intelligence", "watchkeeping" }, (await Keys("crew.work_rest.read")).Intersect(all).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal("crew-rotation-planner", Assert.Single((await Keys("crew.rotation.read")).Intersect(all)));
    }

    [Fact]
    public async Task Crew_planning_fixture_is_add_missing_and_seeds_only_drafts()
    {
        for (var run = 0; run < 2; run++) {
            await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new("system:crew-planning-fixture", "System", "crew-planning-fixture-" + run), administrativeImport: true);
            await using var tx = await db.Database.BeginTransactionAsync(Ct); await CrewPlanningFixtures.AddMissingAsync(db, [SeedVessel], Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db();
        Assert.Equal("DRAFT", Assert.Single(await check.CompetenceDefinitions.ToArrayAsync(Ct)).State); Assert.Equal("DRAFT", Assert.Single(await check.CrewDutyLedgers.ToArrayAsync(Ct)).State);
        Assert.Null(Assert.Single(await check.CrewEmergencyDuties.ToArrayAsync(Ct)).PrimaryAssignmentId); Assert.Equal("DRAFT", Assert.Single(await check.CrewRotationPlans.ToArrayAsync(Ct)).State);
    }
}
