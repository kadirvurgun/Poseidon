using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-AUTOMATION; 54.03 Rev4 §7-9 and §12. Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only.
// AUTHORED; execution DEFERRED to the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
    private const string RunRoute = "workflows/instances", RunSettingRoute = "workflows/settings";
    // All people of one scenario. The person who is signed in takes the first membership, so nobody has two accounts.
    private sealed class RunCast(WebApplicationFactory<Program> host, HttpClient client, Func<HttpClient, Task> token)
    {
        private readonly FederationSettings settings = host.Services.GetRequiredService<FederationSettings>();
        private readonly Membership first = host.Services.GetRequiredService<FederationSettings>().Memberships[0];
        private readonly Dictionary<Guid, string[]> people = [];
        public Guid Add(params string[] permissions) { var id = Guid.NewGuid(); people[id] = permissions; return id; }
        public void Remove(Guid person) => people.Remove(person);
        public async Task As(Guid person)
        {
            Membership Of(Guid id, string subject) => first with { Subject = subject, ActorId = id, ActorKind = "Human", Permissions = [.. first.Permissions.Where(p => !p.StartsWith("hse.", StringComparison.Ordinal) && !p.StartsWith("workflow.", StringComparison.Ordinal)), .. people[id]] };
            settings.Memberships = [Of(person, first.Subject), .. people.Keys.Where(p => p != person).Select(p => Of(p, "synthetic-run-" + p.ToString("N")))];
            await token(client);
        }
    }
    private Task<HttpResponseMessage> RunSettingStep(HttpClient c, WorkflowCompanySettingDto s, string step) => Send(c, $"{RunSettingRoute}/{s.Id}/{step}", new DefinitionReasonCommand(s.Version, "FICTIONAL recorded reason"));
    private async Task<WorkflowCompanySettingDto> ApprovedRunSetting(HttpClient c, RunCast cast, Guid writer, Guid approver, string kind, string? subject, WorkflowCalendarContent? calendar, WorkflowApproversContent? approvers)
    {
        await cast.As(writer); var create = new WorkflowSettingCreateCommand(Guid.NewGuid(), SeedVessel.CompanyId, kind, subject); var draft = await RiskOk<WorkflowCompanySettingDto>(await Send(c, RunSettingRoute, create));
        await AssertCode(await Send(c, RunSettingRoute, create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "workflow_setting_exists");
        Assert.NotEmpty(draft.Missing); await AssertCode(await Send(c, $"{RunSettingRoute}/{draft.Id}/submit", new DefinitionSubmitCommand(draft.Version, draft.ContentHash)), HttpStatusCode.UnprocessableEntity, "workflow_incomplete");
        var saved = await RiskOk<WorkflowCompanySettingDto>(await Send(c, $"{RunSettingRoute}/{draft.Id}/draft", new WorkflowSettingDraftCommand(draft.Version, calendar, approvers), update: true)); Assert.Empty(saved.Missing);
        var sent = await RiskOk<WorkflowCompanySettingDto>(await Send(c, $"{RunSettingRoute}/{draft.Id}/submit", new DefinitionSubmitCommand(saved.Version, saved.ContentHash)));
        var decide = new DefinitionDecisionCommand(sent.Version, sent.ContentHash, "APPROVE", "FICTIONAL recorded reason"); await AssertCode(await Send(c, $"{RunSettingRoute}/{draft.Id}/decision", decide), HttpStatusCode.Forbidden, "separation_of_duties");
        await cast.As(approver); var approved = await RiskOk<WorkflowCompanySettingDto>(await Send(c, $"{RunSettingRoute}/{draft.Id}/decision", decide)); Assert.Equal(("APPROVED", (int?)1), (approved.State, approved.ApprovedVersionNo));
        return approved;
    }
    private async Task<RiskAssessmentDto> WaitingRiskAssessment(HttpClient c, RunCast cast, Guid author, Guid method)
    {
        await cast.As(author);
        var hazard = new RiskHazard(Guid.NewGuid(), "Rig staging", "FICTIONAL fall from height", ["Injury"], new("L2", "S2", "FICTIONAL rationale"), [new(Guid.NewGuid(), "FICTIONAL harness", "EXISTING", "Bosun", true, ["BAR-1"])], ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"));
        var content = new RiskAssessmentContent("FICTIONAL mast work", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", method, [hazard], true, [new(Guid.NewGuid(), "FICTIONAL wind above limit")], [new(author, "PREPARER")]);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RUN-" + Guid.NewGuid().ToString("N")[..6], content, [])));
        return await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/submit"), new RiskAssessmentSubmitCommand(draft.Version, draft.Hash)));
    }
    private Task<HttpResponseMessage> DecideRisk(HttpClient c, RiskAssessmentDto r, string decision) => Send(c, RiskPath($"/{r.Id}/review"), new RiskAssessmentReviewCommand(r.Version, r.Hash, decision, "FICTIONAL human review record"));
    private async Task<WorkflowRunDto> ReadRun(HttpClient c, Guid id) => (await c.GetFromJsonAsync<WorkflowRunDto>($"/api/v1/{RunRoute}/{id}", Ct))!;
    private Task<HttpResponseMessage> VoteRun(HttpClient c, WorkflowRunDto r, WorkflowTaskDto t, string vote = "APPROVE") => Send(c, $"{RunRoute}/{r.Id}/tasks/{t.Id}/vote", new WorkflowVoteCommand(r.Version, vote, "FICTIONAL second look"));
    private Task<HttpResponseMessage> HandOver(HttpClient c, WorkflowRunDto r, WorkflowTaskDto t, Guid person) => Send(c, $"{RunRoute}/{r.Id}/tasks/{t.Id}/reassign", new WorkflowReassignCommand(r.Version, person, "FICTIONAL person is absent"));
    private static WorkflowTaskDto OpenTask(WorkflowRunDto r) => Assert.Single(r.Tasks, t => t.State == "OPEN");

    // UAT-WF-02: deputy rules of the approved mapping, given the stage's extra approver and deputy. null: the mapping has none.
    private Func<Guid, Guid, WorkflowDeputy[]>? runDeputies;
    private sealed record RunStage(RunCast Cast, Guid Method, Guid Writer, Guid Approver, Guid Author, Guid Extra, Guid Deputy, Guid Decider, Guid Operator, WorkflowCompanySettingDto Calendar, WorkflowCompanySettingDto Approvers, WorkflowDefinitionDto Published, Guid Escalation);
    // Two approved settings, one approved definition with an additional decision before the module's decision, published by a person who wrote none of it.
    private async Task<RunStage> PublishedRunStage(WebApplicationFactory<Program> host, HttpClient c, params string[] escalation)
    {
        var method = await PublishedRiskMethod(c, host.Services, Guid.NewGuid(), Guid.NewGuid()); var cast = new RunCast(host, c, Token);
        Guid writer = cast.Add("workflow.read", "workflow.draft", "workflow.approve"), approver = cast.Add("workflow.read", "workflow.approve", "workflow.publish"), author = cast.Add([.. RiskPermissions, "workflow.read", "workflow.task.decide"]), extra = cast.Add("workflow.read", "workflow.task.decide", "hse.risk.read"),
            deputy = cast.Add("workflow.read", "workflow.task.decide", "hse.risk.read"), decider = cast.Add([.. RiskPermissions, "workflow.read", "workflow.task.decide"]), op = cast.Add("workflow.read", "workflow.start", "workflow.operate", "hse.risk.read"), escalated = escalation.Length == 0 ? op : cast.Add(escalation);

        await cast.As(writer); var draft = await RiskOk<WorkflowDefinitionDto>(await Send(c, WorkflowRoute, NewWorkflow())); var t = draft.Content;
        var content = t with { Risk = "STANDARD", OwnerId = writer, Nodes = [.. t.Nodes, new("extra", "APPROVAL", null, null, 1, [extra], "ALL", null, null), new("rejected", "END", null, null, null, [], null, null, "REJECTED")],
            Edges = [.. t.Edges.Where(e => e is not { From: "check", Outcome: "PASS" }), new("check", "extra", "PASS", null, null), new("extra", "step_decision", "APPROVE", null, null), new("extra", "rejected", "REJECT", null, null), new("extra", "back", "RETURN", null, null)] };
        var sent = await RiskOk<WorkflowDefinitionDto>(await SubmitWorkflow(c, await RiskOk<WorkflowDefinitionDto>(await SaveWorkflow(c, draft, content)))); await cast.As(approver);
        var approved = await RiskOk<WorkflowDefinitionDto>(await DecideWorkflow(c, sent, "APPROVE")); Assert.Equal(["business_calendar", "approver_mapping"], approved.ActivationBlockers); Assert.False(approved.CanPublish);
        await AssertCode(await StepWorkflow(c, approved, "publish"), HttpStatusCode.UnprocessableEntity, "workflow_incomplete");

        // Every hour of every day is working time, so the due times of the test do not depend on the day it runs.
        var calendar = await ApprovedRunSetting(c, cast, writer, approver, "CALENDAR", null, new("FICTIONAL round the clock", "Europe/Istanbul", [.. Enumerable.Range(1, 7).Select(d => new WorkflowWorkday(d, [new("00:00", "24:00")]))], [], null), null);
        var approvers = await ApprovedRunSetting(c, cast, writer, approver, "APPROVERS", "RISK_ASSESSMENT", null, new("FICTIONAL approvers", [new("DECISION", [decider], 480)], 240, 60, 60, escalated, null, runDeputies?.Invoke(extra, deputy)));
        var ready = (await c.GetFromJsonAsync<WorkflowDefinitionDto>($"/api/v1/{WorkflowRoute}/{draft.Id}", Ct))!; Assert.Empty(ready.ActivationBlockers); Assert.True(ready.CanPublish);
        var published = await RiskOk<WorkflowDefinitionDto>(await StepWorkflow(c, ready, "publish")); Assert.Equal(("PUBLISHED", (int?)1), (published.RuntimeState, published.PublishedVersionNo));
        await AssertCode(await StepWorkflow(c, published, "publish"), HttpStatusCode.Conflict, "invalid_state");
        return new(cast, method.Id, writer, approver, author, extra, deputy, decider, op, calendar, approvers, published, escalated);
    }

    // The whole way: start, additional decision by the person who took the task over, the module's decision on the module's own route, end of the run.
    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task A_run_assigns_people_and_ends_with_the_decision_of_the_module()
    {
        await using var host = Host(); using var c = Client(host); var s = await PublishedRunStage(host, c); var risk = await WaitingRiskAssessment(c, s.Cast, s.Author, s.Method);
        await s.Cast.As(s.Operator); var option = Assert.Single((await c.GetFromJsonAsync<WorkflowStartOptionDto[]>("/api/v1/workflows/start-options", Ct))!); Assert.Empty(option.Missing); Assert.Equal(risk.Id, Assert.Single(option.Records).Id);
        var start = new WorkflowStartCommand(Guid.NewGuid(), SeedVessel.CompanyId, "RISK_ASSESSMENT", risk.Id); var key = Guid.NewGuid().ToString(); var run = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, start, key));
        Assert.Equal(("RUNNING", "WAITING", 1, 1, 1), (run.State, run.SourceState, run.VersionNo, run.CalendarVersionNo, run.ApproversVersionNo)); Assert.Equal(run.Id, (await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, start, key))).Id);
        await AssertCode(await Send(c, RunRoute, start with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "workflow_running");
        var first = OpenTask(run); Assert.Equal((s.Extra, "extra", TimeSpan.FromMinutes(240), "ON_TIME"), (first.AssigneeId, first.NodeId, first.DueAt - first.OpenedAt, first.Phase)); Assert.Equal((first.DueAt.AddMinutes(60), (Guid?)s.Operator), (first.EscalateAt!.Value, first.EscalationId));
        // An operator coordinates and gives no decision; the author of the record is never offered and never accepted.
        await AssertCode(await VoteRun(c, run, first), HttpStatusCode.Forbidden, "permission_denied"); Assert.DoesNotContain(s.Author, run.Assignable.SelectMany(a => a.People)); await AssertCode(await HandOver(c, run, first, s.Author), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await HandOver(c, run, first, s.Writer), HttpStatusCode.UnprocessableEntity, "person_unavailable");

        await s.Cast.As(s.Deputy); await AssertCode(await VoteRun(c, run, first), HttpStatusCode.Forbidden, "permission_denied");
        await s.Cast.As(s.Extra); var mine = Assert.Single((await c.GetFromJsonAsync<WorkflowMyTasksDto>("/api/v1/workflows/tasks", Ct))!.Items); Assert.Equal((first.Id, "ASSIGNEE", true), (mine.Id, mine.Role, mine.Readable)); Assert.Equal(risk.AssessmentNo, mine.Reference);
        var handed = await RiskOk<WorkflowRunDto>(await HandOver(c, run, first, s.Deputy)); var second = OpenTask(handed); Assert.Equal((s.Deputy, first.DueAt), (second.AssigneeId, second.DueAt));
        await AssertCode(await VoteRun(c, handed, first), HttpStatusCode.Conflict, "workflow_task_closed"); await AssertCode(await VoteRun(c, run, second), HttpStatusCode.Conflict, "version_conflict");
        await s.Cast.As(s.Deputy); var voted = await RiskOk<WorkflowRunDto>(await VoteRun(c, handed, second)); var last = OpenTask(voted); Assert.Equal(("DECISION", s.Decider), (last.Step, last.AssigneeId));

        // The additional decision changed nothing on the record, and the run has no way to give the module's decision.
        await using (var db = Db()) { Assert.Equal("IN_REVIEW", await db.RiskAssessments.Where(r => r.Id == risk.Id).Select(r => r.State).SingleAsync(Ct)); Assert.False(await db.RiskAssessmentDecisions.AnyAsync(d => d.AssessmentId == risk.Id, Ct)); }
        await s.Cast.As(s.Decider); await AssertCode(await VoteRun(c, voted, last), HttpStatusCode.Conflict, "workflow_module_decision"); Assert.Empty(OpenTask(await ReadRun(c, run.Id)).Votes); await RiskOk<RiskAssessmentDto>(await DecideRisk(c, risk, "APPROVE"));
        var waiting = await ReadRun(c, run.Id); Assert.True(waiting.CanAdvance); var done = await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{run.Id}/advance", new WorkflowAdvanceCommand(waiting.Version)));
        Assert.Equal(("APPROVED", "MOVED_ON"), (done.State, done.SourceState)); Assert.NotNull(done.EndedAt); Assert.DoesNotContain(done.Tasks, t => t.State == "OPEN"); Assert.Equal(s.Decider, done.Tasks.Single(t => t.Step == "DECISION").DecidedBy);
        Assert.Subset(done.Events.Select(e => e.Kind).ToHashSet(), new HashSet<string> { "STARTED", "TASK_ASSIGNED", "TASK_REASSIGNED", "VOTED", "MODULE_DECISION", "FINISHED" });
        await s.Cast.As(s.Operator); await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/cancel", new DefinitionReasonCommand(done.Version, "FICTIONAL too late")), HttpStatusCode.Conflict, "invalid_state");
        await AssertCode(await Send(c, RunRoute, start with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "workflow_source_not_waiting");
        await using var check = Db(); var audit = JsonSerializer.Serialize(await check.AuditEvents.Where(e => e.ResourceId == run.Id).ToArrayAsync(Ct)); Assert.DoesNotContain("FICTIONAL", audit, StringComparison.Ordinal);
    }

    // New versions of the settings and of the definition, and the end of the publication, change no open run.
    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task An_open_run_keeps_its_versions_and_a_module_that_goes_on_alone_blocks_it()
    {
        await using var host = Host(); using var c = Client(host); var s = await PublishedRunStage(host, c); var risk = await WaitingRiskAssessment(c, s.Cast, s.Author, s.Method);
        await s.Cast.As(s.Operator); var start = new WorkflowStartCommand(Guid.NewGuid(), SeedVessel.CompanyId, "RISK_ASSESSMENT", risk.Id); var run = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, start)); var due = OpenTask(run).DueAt;

        await s.Cast.As(s.Writer); var next = await RiskOk<WorkflowCompanySettingDto>(await RunSettingStep(c, s.Calendar, "revise")); Assert.Equal((2, (int?)1, "DRAFT"), (next.VersionNo, next.ApprovedVersionNo, next.State));
        var gone = await RiskOk<WorkflowCompanySettingDto>(await RunSettingStep(c, s.Approvers, "retire")); Assert.Equal("RETIRED", gone.State); var revised = await RiskOk<WorkflowDefinitionDto>(await StepWorkflow(c, s.Published, "revise")); Assert.Equal((2, (int?)1), (revised.VersionNo, revised.PublishedVersionNo));
        await s.Cast.As(s.Approver); var off = await RiskOk<WorkflowDefinitionDto>(await StepWorkflow(c, revised, "unpublish")); Assert.Equal(("NOT_PUBLISHED", (int?)null, 1), (off.RuntimeState, off.PublishedVersionNo, off.OpenRuns)); await AssertCode(await StepWorkflow(c, off, "unpublish"), HttpStatusCode.Conflict, "invalid_state");
        await s.Cast.As(s.Operator); var kept = await ReadRun(c, run.Id); Assert.Equal((1, 1, 1, due), (kept.VersionNo, kept.CalendarVersionNo, kept.ApproversVersionNo, OpenTask(kept).DueAt)); Assert.Contains(kept.Content.Nodes, n => n.Id == "extra");

        // The approved number of people is there, so an operator adds nobody.
        Assert.False(kept.CanAssign); Assert.All(kept.Assignable, a => Assert.Empty(a.Additional)); await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/assign", new WorkflowAssignCommand(kept.Version, "extra", s.Decider, "FICTIONAL second person")), HttpStatusCode.Conflict, "workflow_person_not_missing");
        await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/assign", new WorkflowAssignCommand(kept.Version, "step_decision", s.Deputy, "FICTIONAL not open yet")), HttpStatusCode.Conflict, "workflow_task_closed");

        // The run cannot stop the module: its right to decide stays. The run says that its own steps were skipped.
        await s.Cast.As(s.Decider); await RiskOk<RiskAssessmentDto>(await DecideRisk(c, risk, "APPROVE"));
        Assert.Equal(1, await host.Services.GetRequiredService<WorkflowRunWorker>().RunOnceAsync(Ct)); Assert.Equal(0, await host.Services.GetRequiredService<WorkflowRunWorker>().RunOnceAsync(Ct));
        await s.Cast.As(s.Operator); var blocked = await ReadRun(c, run.Id); Assert.Equal(("BLOCKED", "DECIDED_EARLY"), (blocked.State, blocked.BlockCode)); Assert.DoesNotContain(blocked.Tasks, t => t.State == "OPEN"); Assert.Null(blocked.Events.First(e => e.Kind == "BLOCKED").ActorId);
        var cancelled = await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{run.Id}/cancel", new DefinitionReasonCommand(blocked.Version, "FICTIONAL decided outside the run"))); Assert.Equal("CANCELLED", cancelled.State);
        await using var db = Db(); Assert.Equal("APPROVED", await db.RiskAssessments.Where(r => r.Id == risk.Id).Select(r => r.State).SingleAsync(Ct));
        var written = await db.AuditEvents.Where(e => e.ActorId == WorkflowRunWorker.ActorId).Select(e => e.EntityType).Distinct().ToArrayAsync(Ct); Assert.NotEmpty(written); Assert.All(written, t => Assert.StartsWith("Workflow", t, StringComparison.Ordinal));
    }

    // Without the reading right of the module a run does not exist; the assigned person learns only that a task waits. A cancelled run may be started again.
    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task A_run_is_as_visible_as_its_record_and_a_missing_person_blocks_it()
    {
        await using var host = Host(); using var c = Client(host); var s = await PublishedRunStage(host, c, "workflow.read", "workflow.task.decide"); var risk = await WaitingRiskAssessment(c, s.Cast, s.Author, s.Method); var blind = s.Escalation;
        s.Cast.Remove(s.Extra); await s.Cast.As(s.Operator); var start = new WorkflowStartCommand(Guid.NewGuid(), SeedVessel.CompanyId, "RISK_ASSESSMENT", risk.Id); var run = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, start));
        Assert.Equal(("BLOCKED", "APPROVER_UNAVAILABLE"), (run.State, run.BlockCode)); Assert.Empty(run.Tasks);
        // Only people whom the company named in its approved texts can fill the gap.
        Assert.True(run.CanAssign); var options = Assert.Single(run.Assignable); Assert.Contains(blind, options.Additional); Assert.Contains(s.Decider, options.Additional); Assert.Contains(s.Deputy, options.People); Assert.DoesNotContain(s.Deputy, options.Additional);
        await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/assign", new WorkflowAssignCommand(run.Version, "extra", s.Deputy, "FICTIONAL not named")), HttpStatusCode.UnprocessableEntity, "person_unavailable");
        var assigned = await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{run.Id}/assign", new WorkflowAssignCommand(run.Version, "extra", blind, "FICTIONAL only person on duty"))); Assert.Equal(("RUNNING", (string?)null), (assigned.State, assigned.BlockCode)); Assert.Contains(assigned.Events, e => e.Kind == "UNBLOCKED");

        await s.Cast.As(blind); await AssertCode(await c.GetAsync($"/api/v1/{RunRoute}/{run.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found"); Assert.Empty((await c.GetFromJsonAsync<WorkflowRunPageDto>("/api/v1/" + RunRoute, Ct))!.Items);
        var hidden = Assert.Single((await c.GetFromJsonAsync<WorkflowMyTasksDto>("/api/v1/workflows/tasks", Ct))!.Items); Assert.Equal((false, (string?)null, (string?)null), (hidden.Readable, hidden.Reference, hidden.Href)); await AssertCode(await VoteRun(c, assigned, OpenTask(assigned)), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await Send(c, RunRoute, start with { Id = Guid.NewGuid() }), HttpStatusCode.Forbidden, "permission_denied");

        await s.Cast.As(s.Operator); await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{run.Id}/cancel", new DefinitionReasonCommand(assigned.Version, "FICTIONAL wrong person"))); var again = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, start with { Id = Guid.NewGuid() })); Assert.NotEqual(run.Id, again.Id);
        // Somebody refuses: the run is finished for this submission and is not repeated until somebody agrees. The record still waits for its module.
        var given = await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{again.Id}/assign", new WorkflowAssignCommand(again.Version, "extra", s.Decider, "FICTIONAL decider on duty"))); await s.Cast.As(s.Decider); Assert.Equal("REJECTED", (await RiskOk<WorkflowRunDto>(await VoteRun(c, given, OpenTask(given), "REJECT"))).State);
        await s.Cast.As(s.Operator); await AssertCode(await Send(c, RunRoute, start with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "workflow_already_finished");
        await using var db = Db(); Assert.Equal("IN_REVIEW", await db.RiskAssessments.Where(r => r.Id == risk.Id).Select(r => r.State).SingleAsync(Ct));
    }

    // The author of a record does not steer who decides about it, and a given vote is not wiped out by a new run or by the database.
    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task An_operator_who_wrote_the_record_steers_nothing_and_a_vote_stays_the_word_about_its_submission()
    {
        await using var host = Host(); using var c = Client(host); var s = await PublishedRunStage(host, c); var writer = s.Cast.Add([.. RiskPermissions, "workflow.read", "workflow.operate"]);
        var risk = await WaitingRiskAssessment(c, s.Cast, writer, s.Method); await s.Cast.As(s.Operator); var start = new WorkflowStartCommand(Guid.NewGuid(), SeedVessel.CompanyId, "RISK_ASSESSMENT", risk.Id); var run = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, start));
        var task = OpenTask(run); var cancel = new DefinitionReasonCommand(run.Version, "FICTIONAL cancelled run"); Assert.True(run.CanCancel);
        await s.Cast.As(writer); var own = await ReadRun(c, run.Id); Assert.Equal((false, false, false), (own.CanCancel, own.CanAssign, OpenTask(own).CanReassign));
        await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/cancel", cancel), HttpStatusCode.Forbidden, "separation_of_duties"); await AssertCode(await HandOver(c, run, task, s.Deputy), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/assign", new WorkflowAssignCommand(run.Version, "extra", s.Decider, "FICTIONAL own choice")), HttpStatusCode.Forbidden, "separation_of_duties");

        await s.Cast.As(s.Extra); var voted = await RiskOk<WorkflowRunDto>(await VoteRun(c, run, task)); await s.Cast.As(s.Operator);
        Assert.Equal("CANCELLED", (await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{run.Id}/cancel", cancel with { ExpectedVersion = voted.Version }))).State);
        await AssertCode(await Send(c, RunRoute, start with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "workflow_cancelled_after_vote");
        // Raw SQL on purpose: the guards hold without the application.
        await using var db = Db(); var (id, vote) = (run.Id, task.Id);
        Assert.Equal("55000", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE workflow."Tasks" SET "Outcome"='REJECT' WHERE "Id"={vote}""", Ct))).SqlState);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""DELETE FROM workflow."Tasks" WHERE "Id"={vote}""", Ct));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""DELETE FROM workflow."InstanceEvents" WHERE "InstanceId"={id}""", Ct));
    }

    [Fact]
    [Trait("Requirement", "OPEN-AUTOMATION")]
    public async Task Workflow_setting_fixtures_are_fictional_drafts_without_people()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) { await WorkflowFixtures.AddMissingSettingsAsync(db, seed.Companies, Ct); await WorkflowFixtures.AddMissingSettingsAsync(db, seed.Companies, Ct); await tx.CommitAsync(Ct); }
        await using var check = Db(); var rows = await check.WorkflowSettings.AsNoTracking().ToArrayAsync(Ct); Assert.Equal(2 * seed.Companies.Count(x => x.TenantId == seed.Tenants[0].Id), rows.Length);
        Assert.All(rows, r => { Assert.Equal(("DRAFT", "SyntheticUnverified", 1L), (r.State, r.Provenance, r.Revision)); Assert.Contains("FICTIONAL", r.ContentJson, StringComparison.Ordinal); }); Assert.False(await check.WorkflowSettingDecisions.AnyAsync(Ct));
        await using var host = Host(); using var c = Client(host); await WorkflowActor(host, c, Guid.NewGuid(), WorkflowEverything);
        var approvers = (await c.GetFromJsonAsync<WorkflowCompanySettingDto>($"/api/v1/{RunSettingRoute}/{WorkflowFixtures.SettingId(SeedVessel.CompanyId, "APPROVERS")}", Ct))!; Assert.Equal(["step_people:DECISION"], approvers.Missing); Assert.False(approvers.CanSubmit);
        Assert.Equal(2, (await c.GetFromJsonAsync<WorkflowCompanySettingsDto>("/api/v1/" + RunSettingRoute, Ct))!.Items.Length);
    }
}
