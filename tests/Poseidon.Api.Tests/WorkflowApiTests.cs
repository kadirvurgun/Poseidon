using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// 13.02 paragraph:111 workflow-engine; 54.03 Rev4. Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only.
// AUTHORED; execution DEFERRED to the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
    private const string WorkflowRoute = "workflows/definitions";
    private static readonly string[] WorkflowEverything = [WorkflowPolicy.ReadPermission, WorkflowPolicy.DraftPermission, WorkflowPolicy.ApprovePermission];
    private async Task WorkflowActor(WebApplicationFactory<Program> host, HttpClient c, Guid actor, string[] permissions, string kind = "Human")
    {
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = kind, Permissions = [.. m.Permissions.Where(p => !p.StartsWith("workflow.", StringComparison.Ordinal)), .. permissions] };
        await Token(c);
    }
    private WorkflowCreateCommand NewWorkflow(string subject = "RISK_ASSESSMENT") => new(Guid.NewGuid(), SeedVessel.CompanyId, "FICTIONAL_" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), subject, "FICTIONAL risk assessment steps");
    private Task<HttpResponseMessage> SaveWorkflow(HttpClient c, WorkflowDefinitionDto d, WorkflowContent content) => Send(c, $"{WorkflowRoute}/{d.Id}/draft", new WorkflowDraftCommand(d.Version, content), update: true);
    private Task<HttpResponseMessage> SubmitWorkflow(HttpClient c, WorkflowDefinitionDto d) => Send(c, $"{WorkflowRoute}/{d.Id}/submit", new DefinitionSubmitCommand(d.Version, d.ContentHash));
    private Task<HttpResponseMessage> DecideWorkflow(HttpClient c, WorkflowDefinitionDto d, string decision) => Send(c, $"{WorkflowRoute}/{d.Id}/decision", new DefinitionDecisionCommand(d.Version, d.ContentHash, decision, "FICTIONAL recorded reason"));
    private Task<HttpResponseMessage> StepWorkflow(HttpClient c, WorkflowDefinitionDto d, string step) => Send(c, $"{WorkflowRoute}/{d.Id}/{step}", new DefinitionReasonCommand(d.Version, "FICTIONAL recorded reason"));

    // Writer, submitter and approver are three people. Whoever opens a new version joins the authors for good. An approval puts nothing into use.
    [Fact]
    [Trait("Requirement", "SCREENS-WORKFLOW")]
    public async Task A_workflow_text_is_approved_by_a_third_person_and_is_not_published_by_that()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), submitter = Guid.NewGuid(), third = Guid.NewGuid(), owner = Guid.NewGuid(); var key = Guid.NewGuid().ToString();
        SafetyMember(host.Services, owner); await WorkflowActor(host, c, writer, WorkflowEverything);
        var create = NewWorkflow(); var draft = await RiskOk<WorkflowDefinitionDto>(await Send(c, WorkflowRoute, create, key));
        Assert.Equal(("DRAFT", 1L, "NOT_PUBLISHED"), (draft.State, draft.Revision, draft.RuntimeState)); Assert.Equal(["risk", "owner"], draft.Missing); Assert.Contains(draft.Content.Nodes, n => n.Step == "DECISION");
        Assert.Equal(1L, (await RiskOk<WorkflowDefinitionDto>(await Send(c, WorkflowRoute, create, key))).Revision);
        await AssertCode(await Send(c, WorkflowRoute, create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "duplicate_code");
        await AssertCode(await SubmitWorkflow(c, draft), HttpStatusCode.UnprocessableEntity, "workflow_incomplete");
        var content = draft.Content with { Risk = "HIGH", OwnerId = owner }; var saved = await RiskOk<WorkflowDefinitionDto>(await SaveWorkflow(c, draft, content)); Assert.Empty(saved.Missing); Assert.True(saved.CanSubmit);
        await AssertCode(await SubmitWorkflow(c, draft), HttpStatusCode.Conflict, "version_conflict");

        await WorkflowActor(host, c, submitter, WorkflowEverything); var sent = await RiskOk<WorkflowDefinitionDto>(await SubmitWorkflow(c, saved)); Assert.Equal("IN_REVIEW", sent.State); Assert.False(sent.CanDecide);
        foreach (var decision in IntegrationPolicy.Decisions) await AssertCode(await DecideWorkflow(c, sent, decision), HttpStatusCode.Forbidden, "separation_of_duties");
        await WorkflowActor(host, c, writer, WorkflowEverything); await AssertCode(await DecideWorkflow(c, sent, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await SaveWorkflow(c, sent, content), HttpStatusCode.Conflict, "invalid_state");
        // The waiting text is in the step view of a reader of definitions.
        var steps = (await c.GetFromJsonAsync<WorkflowStepsDto>("/api/v1/workflows/steps", Ct))!; var own = Assert.Single(steps.Subjects, s => s.Code == WorkflowCatalog.Definition);
        Assert.Equal(("AVAILABLE", (int?)1), (own.Waiting.State, own.Waiting.Total)); Assert.Equal($"/app/workflow-engine?id={draft.Id}", Assert.Single(own.Waiting.Rows).Href);

        await WorkflowActor(host, c, third, WorkflowEverything); Assert.True((await c.GetFromJsonAsync<WorkflowDefinitionDto>($"/api/v1/{WorkflowRoute}/{draft.Id}", Ct))!.CanDecide);
        var approved = await RiskOk<WorkflowDefinitionDto>(await DecideWorkflow(c, sent, "APPROVE")); Assert.Equal(("APPROVED", (int?)1, "NOT_PUBLISHED"), (approved.State, approved.ApprovedVersionNo, approved.RuntimeState)); Assert.Equal(["business_calendar", "approver_mapping"], approved.ActivationBlockers); Assert.False(approved.CanPublish);
        await AssertCode(await StepWorkflow(c, approved, "publish"), HttpStatusCode.Forbidden, "permission_denied");
        foreach (var missing in new[] { "start", "activate" }) Assert.Equal(HttpStatusCode.NotFound, (await Send(c, $"{WorkflowRoute}/{draft.Id}/{missing}", new DefinitionReasonCommand(approved.Version, "FICTIONAL recorded reason"))).StatusCode);

        var second = await RiskOk<WorkflowDefinitionDto>(await StepWorkflow(c, approved, "revise")); Assert.Equal(("DRAFT", 2, (int?)1), (second.State, second.VersionNo, second.ApprovedVersionNo)); Assert.Equal((1, "APPROVED"), (Assert.Single(second.OtherVersions).VersionNo, second.OtherVersions[0].State));
        await WorkflowActor(host, c, writer, WorkflowEverything); var again = await RiskOk<WorkflowDefinitionDto>(await SubmitWorkflow(c, second));
        foreach (var author in new[] { submitter, third }) { await WorkflowActor(host, c, author, WorkflowEverything); await AssertCode(await DecideWorkflow(c, again, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties"); }
        await using (var db = Db())
        {
            // The database holds the same rule when the command is bypassed.
            var row = await db.WorkflowDefinitions.SingleAsync(d => d.Id == draft.Id, Ct);
            db.WorkflowDefinitionDecisions.Add(new() { TenantId = row.TenantId, Id = Guid.NewGuid(), DefinitionId = row.Id, Revision = row.Revision, Decision = "APPROVE", ContentHash = row.Hash, Reason = "FICTIONAL recorded reason", AuthorsJson = row.AuthorsJson, SubmittedBy = writer, ActorId = third, DecidedAt = DateTimeOffset.UtcNow });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        }
        await WorkflowActor(host, c, Guid.NewGuid(), WorkflowEverything); var returned = await RiskOk<WorkflowDefinitionDto>(await DecideWorkflow(c, again, "RETURN")); Assert.Equal("RETURNED", returned.State);
        var retired = await RiskOk<WorkflowDefinitionDto>(await StepWorkflow(c, returned, "retire")); Assert.Equal("RETIRED", retired.State); await AssertCode(await StepWorkflow(c, retired, "revise"), HttpStatusCode.Conflict, "invalid_state");
        await using var check = Db(); Assert.Equal(retired.Revision, await check.WorkflowDefinitionRevisions.CountAsync(r => r.DefinitionId == draft.Id, Ct)); Assert.Equal(2, await check.WorkflowDefinitionDecisions.CountAsync(d => d.DefinitionId == draft.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-WORKFLOW")]
    public async Task A_text_without_the_modules_decision_is_stored_but_never_submitted_and_a_sample_is_never_stored()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); SafetyMember(host.Services, owner); await WorkflowActor(host, c, writer, WorkflowEverything);
        var draft = await RiskOk<WorkflowDefinitionDto>(await Send(c, WorkflowRoute, NewWorkflow())); var full = draft.Content with { Risk = "STANDARD", OwnerId = owner };
        var bare = full with { Nodes = [.. full.Nodes.Where(n => n.Step == null)], Edges = [.. full.Edges.Where(e => e.From != "step_decision" && e.To != "step_decision"), new("check", "approved", "PASS", null, null)] };
        var loose = await RiskOk<WorkflowDefinitionDto>(await SaveWorkflow(c, draft, bare)); Assert.Contains("step_missing:DECISION", loose.Missing); Assert.False(loose.CanSubmit); Assert.False(loose.CanSimulate);
        await AssertCode(await SubmitWorkflow(c, loose), HttpStatusCode.UnprocessableEntity, "workflow_incomplete");
        var sample = new WorkflowSample([], [new("check", true)], [new("step_decision", 731, "APPROVE")]);
        await AssertCode(await Send(c, $"{WorkflowRoute}/{draft.Id}/simulate", new WorkflowSimulateCommand(loose.Revision, sample)), HttpStatusCode.UnprocessableEntity, "workflow_incomplete");
        await AssertCode(await SaveWorkflow(c, loose, full with { Nodes = [.. full.Nodes, new("call", "COMMAND", null, null, null, [], null, null, null)] }), HttpStatusCode.UnprocessableEntity, "workflow_node_unsupported");
        await AssertCode(await SaveWorkflow(c, loose, full with { OwnerId = Guid.NewGuid() }), HttpStatusCode.UnprocessableEntity, "person_unavailable");
        await AssertCode(await SaveWorkflow(c, loose, full with { Notes = "password" + ": Fictional0Value1" }), HttpStatusCode.UnprocessableEntity, "secret_material_not_allowed");

        var saved = await RiskOk<WorkflowDefinitionDto>(await SaveWorkflow(c, loose, full)); var events = 0; await using (var db = Db()) events = await db.WorkflowDefinitionRevisions.CountAsync(Ct);
        var run = await RiskOk<WorkflowRun>(await Send(c, $"{WorkflowRoute}/{draft.Id}/simulate", new WorkflowSimulateCommand(saved.Revision, sample))); Assert.Equal("APPROVED", run.Outcome); Assert.Equal("approved", run.Trace[^1].NodeId);
        var self = await RiskOk<WorkflowRun>(await Send(c, $"{WorkflowRoute}/{draft.Id}/simulate", new WorkflowSimulateCommand(saved.Revision, sample with { Votes = [new("step_decision", 0, "APPROVE")] }))); Assert.Equal(("BLOCKED", "SEPARATION_OF_DUTIES"), (self.Outcome, self.Code));
        await AssertCode(await Send(c, $"{WorkflowRoute}/{draft.Id}/simulate", new WorkflowSimulateCommand(1, sample)), HttpStatusCode.Conflict, "version_conflict");
        await using var check = Db(); Assert.Equal(events, await check.WorkflowDefinitionRevisions.CountAsync(Ct)); Assert.Equal((saved.Revision, "DRAFT"), await check.WorkflowDefinitions.Where(d => d.Id == draft.Id).Select(d => new ValueTuple<long, string>(d.Revision, d.State)).SingleAsync(Ct));
        Assert.False(await check.RiskAssessmentDecisions.AnyAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-WORKFLOW")]
    public async Task Reading_writing_and_approving_a_text_are_separate_and_an_automation_or_another_company_is_refused()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); SafetyMember(host.Services, owner); await WorkflowActor(host, c, writer, WorkflowEverything);
        var draft = await RiskOk<WorkflowDefinitionDto>(await Send(c, WorkflowRoute, NewWorkflow())); var saved = await RiskOk<WorkflowDefinitionDto>(await SaveWorkflow(c, draft, draft.Content with { Risk = "STANDARD", OwnerId = owner })); var sent = await RiskOk<WorkflowDefinitionDto>(await SubmitWorkflow(c, saved));
        await AssertCode(await Send(c, WorkflowRoute, NewWorkflow() with { CompanyId = seed.Companies.First(x => x.TenantId != seed.Tenants[0].Id).Id }), HttpStatusCode.UnprocessableEntity, "company_unavailable");
        await AssertCode(await Send(c, WorkflowRoute, NewWorkflow(WorkflowCatalog.Definition)), HttpStatusCode.BadRequest, "invalid_request"); await AssertCode(await Send(c, WorkflowRoute, NewWorkflow("SAFETY_INVESTIGATION")), HttpStatusCode.BadRequest, "invalid_request");

        await WorkflowActor(host, c, Guid.NewGuid(), [WorkflowPolicy.ReadPermission]); var seen = (await c.GetFromJsonAsync<WorkflowDefinitionDto>($"/api/v1/{WorkflowRoute}/{draft.Id}", Ct))!; Assert.False(seen.CanEdit || seen.CanSubmit || seen.CanDecide || seen.CanRevise || seen.CanRetire || seen.CanSimulate);
        await AssertCode(await DecideWorkflow(c, sent, "RETURN"), HttpStatusCode.Forbidden, "permission_denied"); await AssertCode(await StepWorkflow(c, sent, "retire"), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync("/api/v1/workflows/definition-options", Ct), HttpStatusCode.Forbidden, "permission_denied"); await AssertCode(await c.GetAsync("/api/v1/workflows/steps?vesselId=" + SeedVessel.Id, Ct), HttpStatusCode.BadRequest, "invalid_query");
        await WorkflowActor(host, c, Guid.NewGuid(), WorkflowEverything, "AI"); await AssertCode(await DecideWorkflow(c, sent, "APPROVE"), HttpStatusCode.Forbidden, "permission_denied"); await AssertCode(await Send(c, WorkflowRoute, NewWorkflow()), HttpStatusCode.Forbidden, "permission_denied");

        // A person named in the text loses the account after the submission: nobody can approve the text any more.
        await WorkflowActor(host, c, Guid.NewGuid(), WorkflowEverything); var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships = [.. settings.Memberships.Where(m => m.ActorId != owner)];
        await AssertCode(await DecideWorkflow(c, sent, "APPROVE"), HttpStatusCode.UnprocessableEntity, "workflow_incomplete"); await RiskOk<WorkflowDefinitionDto>(await DecideWorkflow(c, sent, "REJECT"));

        // A vessel-only account keeps the step view and loses the definitions, in the list, in the detail and in the waiting items.
        settings.Memberships[0] = settings.Memberships[0] with { TenantWideRead = false, TenantWideManage = false };
        await AssertCode(await c.GetAsync("/api/v1/" + WorkflowRoute, Ct), HttpStatusCode.Forbidden, "permission_denied"); await AssertCode(await c.GetAsync($"/api/v1/{WorkflowRoute}/{draft.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        var steps = (await c.GetFromJsonAsync<WorkflowStepsDto>("/api/v1/workflows/steps", Ct))!; Assert.False(steps.CanReadDefinitions); Assert.DoesNotContain(steps.Subjects, s => s.Code == WorkflowCatalog.Definition);
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => p != WorkflowPolicy.ReadPermission)] }; await AssertCode(await c.GetAsync("/api/v1/workflows/steps", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    // The step view counts what the reader may see. People records need their own right, and an empty register is not a healthy zero.
    [Fact]
    [Trait("Requirement", "SCREENS-WORKFLOW")]
    public async Task The_step_view_follows_the_reading_right_of_every_module()
    {
        await using var host = Host(); using var c = Client(host); await WorkflowActor(host, c, Guid.NewGuid(), [WorkflowPolicy.ReadPermission]); var settings = host.Services.GetRequiredService<FederationSettings>();
        async Task<WorkflowStepsDto> Steps(params string[] extra) { settings.Memberships[0] = settings.Memberships[0] with { Permissions = ["directory.read", WorkflowPolicy.ReadPermission, .. extra] }; return (await c.GetFromJsonAsync<WorkflowStepsDto>("/api/v1/workflows/steps", Ct))!; }
        var none = await Steps(); Assert.Equal([WorkflowCatalog.Definition], none.Subjects.Select(s => s.Code)); Assert.Equal(["OTHER_SCREEN", "THIS_SCREEN", "THIS_SCREEN", "THIS_SCREEN"], none.Settings.Select(s => s.State));
        var change = Assert.Single((await Steps("hse.moc.read", "hse.moc.review")).Subjects, s => s.Code == "MANAGEMENT_OF_CHANGE"); Assert.Equal(("NOT_COLLECTED", (int?)null), (change.Waiting.State, change.Waiting.Total)); Assert.Equal([true, true, true, false], change.Steps.Select(s => s.Held));
        await using (var db = Db())
        {
            db.MocRecords.Add(new() { TenantId = SeedVessel.TenantId, VesselId = SeedVessel.Id, Id = Guid.NewGuid(), MocNo = "FICTIONAL-STEPS", SavedAt = DateTimeOffset.UtcNow }); await db.SaveChangesAsync(Ct);
        }
        change = Assert.Single((await Steps("hse.moc.read")).Subjects, s => s.Code == "MANAGEMENT_OF_CHANGE"); Assert.Equal(("AVAILABLE", (int?)0), (change.Waiting.State, change.Waiting.Total));
        // All rights about safety reports together add no type, no list and no number.
        var safety = await Steps("hse.safety_event.read", "hse.safety_event.report", "hse.safety_event.triage", "hse.safety_event.review"); Assert.Equal([WorkflowCatalog.Definition], safety.Subjects.Select(s => s.Code));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-WORKFLOW")]
    public async Task Workflow_fixture_is_opt_in_idempotent_fictional_and_stays_a_draft()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) {
            await WorkflowFixtures.AddMissingAsync(db, seed.Companies, Ct); await WorkflowFixtures.AddMissingAsync(db, seed.Companies, Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db(); var rows = await check.WorkflowDefinitions.AsNoTracking().ToArrayAsync(Ct); Assert.Equal(seed.Companies.Count(x => x.TenantId == seed.Tenants[0].Id), rows.Length);
        Assert.All(rows, r => { Assert.Equal(("DRAFT", "SyntheticUnverified", 1L), (r.State, r.Provenance, r.Revision)); Assert.StartsWith("FICTIONAL", r.Code); }); Assert.False(await check.WorkflowDefinitionDecisions.AnyAsync(Ct));
        await using var host = Host(); using var c = Client(host); await WorkflowActor(host, c, Guid.NewGuid(), WorkflowEverything);
        var draft = (await c.GetFromJsonAsync<WorkflowDefinitionDto>($"/api/v1/{WorkflowRoute}/{WorkflowFixtures.DefinitionId(SeedVessel.CompanyId)}", Ct))!; Assert.False(draft.CanSubmit); Assert.Contains("start_count", draft.Missing);
        Assert.Equal(("RETIRED", "SyntheticUnverified"), await RiskOk<WorkflowDefinitionDto>(await StepWorkflow(c, draft, "retire")) is var r2 ? (r2.State, r2.Provenance) : default);
    }
}
