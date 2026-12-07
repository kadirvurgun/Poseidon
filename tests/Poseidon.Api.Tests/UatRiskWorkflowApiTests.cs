using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT-RISK-02 / UAT-RISK-03 (50.01 Rev3 §5 paragraphs 38, 71, 73, 431; §7 paragraphs 101-102), UAT-WF-02 (54.03 Rev4 §4 and §8 paragraphs 194,
// 311) and AUD-11 (13.06 "Süreç Master"). Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only.
// AUTHORED; execution DEFERRED to CI (no Docker in this package).
public sealed partial class DirectoryWorkspaceTests
{
    // A control names its barrier type, a stated effectiveness and evidence that must be one of the assessment's own Evidence links; the residual
    // result comes from the published method lookup and says what it rests on.
    [Fact]
    [Trait("Requirement", "UAT-RISK-02")]
    [Trait("Requirement", "UAT-RISK-03")]
    public async Task Risk_controls_carry_barrier_effectiveness_and_linked_evidence_and_the_residual_states_its_basis()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid();
        var method = await PublishedRiskMethod(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        GraphPermissionsForTest(host.Services); RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var pin = new RequirementPin(RegulatoryRegisterFixtures.RequirementId(seed.Tenants[0].Id), 1, RegulatoryRegisterFixtures.SourceId(seed.Tenants[0].Id), 1);
        var control = await GraphSave(c, "controls", GraphCommand() with { Requirements = [pin] });
        var evidence = await GraphSave(c, "evidence", GraphCommand() with { Requirements = [pin], Links = [new("Control", control.Id, control.Revision, control.Version)] });

        RiskControl Barrier(string? effect, params Guid[] refs) => new(Guid.NewGuid(), "FICTIONAL harness", "EXISTING", "Bosun", true, ["BAR-1"], "PREVENTIVE", effect, refs);
        RiskAssessmentContent With(params RiskControl[] controls) => new("FICTIONAL mast work", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", method.Id,
            [new(Guid.NewGuid(), "Rig staging", "FICTIONAL fall from height", ["Injury"], new("L2", "S2", "FICTIONAL rationale"), controls, ["BAR-1"], new("L1", "S2", "FICTIONAL rationale"))],
            true, [new(Guid.NewGuid(), "FICTIONAL wind above limit")], [new(author, "PREPARER")]);
        RiskAssessmentCreateCommand New(RiskAssessmentContent x, params RiskLinkRequest[] links) => new(Guid.NewGuid(), "FICTIONAL-BAR-" + Guid.NewGuid().ToString("N")[..6], x, links);
        var link = new RiskLinkRequest("Evidence", evidence.Id);

        // Evidence that is not an Evidence link of this assessment is refused, even when the record exists.
        using (var refused = await Send(c, RiskPath(), New(With(Barrier("PASS", evidence.Id)))))
        {
            var body = (await refused.Content.ReadFromJsonAsync<RiskFailure>(Ct))!; Assert.Equal((HttpStatusCode.BadRequest, "linked_resource_unavailable"), (refused.StatusCode, body.Code)); Assert.Equal("evidence_ref", Assert.Single(body.Missing));
        }
        await AssertCode(await Send(c, RiskPath(), New(With(Barrier("EFFECTIVE")), link)), HttpStatusCode.BadRequest, "invalid_request");

        // UNKNOWN stays a storable value and keeps the residual REVIEW_REQUIRED; nothing defaults to effective.
        var unknown = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), New(With(Barrier(null)), link)));
        var first = Assert.Single(unknown.Results); Assert.Equal(("ASSESSED", "R-B", "CONTROL_EFFECTIVENESS_UNKNOWN", true), (first.Residual.State, first.Residual.Result, first.ResidualBasis, first.ResidualReviewRequired));
        Assert.Null(Assert.Single(Assert.Single(unknown.Content.Hazards).Controls).Effectiveness);

        // A stated PASS without evidence is stored as a draft but blocks submission.
        var claimed = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), New(With(Barrier("PASS")), link)));
        Assert.Contains("control_effectiveness_evidence_missing", claimed.Blockers); Assert.Equal("CONTROL_EVIDENCE_MISSING", Assert.Single(claimed.Results).ResidualBasis);
        await AssertCode(await Send(c, RiskPath($"/{claimed.Id}/submit"), new RiskAssessmentSubmitCommand(claimed.Version, claimed.Hash)), HttpStatusCode.UnprocessableEntity, "risk_record_incomplete");

        var evidenced = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), New(With(Barrier("PASS", evidence.Id)), link)));
        Assert.Equal(("CONTROLS_EVIDENCED", false), (Assert.Single(evidenced.Results).ResidualBasis, Assert.Single(evidenced.Results).ResidualReviewRequired));
        Assert.Equal([evidence.Id], Assert.Single(Assert.Single(evidenced.Content.Hazards).Controls).EvidenceRefs!);
        Assert.DoesNotContain("control_effectiveness_evidence_missing", evidenced.Blockers);
        // An update keeps the same rule: dropping the Evidence link while a control still names it is refused.
        await AssertCode(await Send(c, RiskPath($"/{evidenced.Id}"), new RiskAssessmentUpdateCommand(evidenced.Version, evidenced.Content, []), update: true), HttpStatusCode.BadRequest, "linked_resource_unavailable");
        await using var db = Db(); Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == evidenced.Id).ToArrayAsync(Ct)), StringComparison.Ordinal);
    }

    // An approved deputy rule lets the deputy decide in the principal's slot inside its window; the task keeps its owner, the decision is flagged,
    // and the event names both. The run pins the residual rank of the record as a fact for risk-based routing.
    [Fact]
    [Trait("Requirement", "UAT-WF-02")]
    [Trait("Requirement", "AUD-11")]
    public async Task An_approved_deputy_decides_in_the_principals_slot_and_the_run_pins_the_residual_rank()
    {
        var now = DateTimeOffset.UtcNow; runDeputies = (extra, deputy) => [new(extra, deputy, now.AddHours(-1), now.AddDays(7))];
        await using var host = Host(); using var c = Client(host); var s = await PublishedRunStage(host, c); var risk = await WaitingRiskAssessment(c, s.Cast, s.Author, s.Method);
        Assert.Equal(["P-14", "P-09"], s.Published.Processes.Select(p => p.ProcessId)); Assert.All(s.Published.Processes, p => Assert.Equal("REVIEW_REQUIRED", p.State));
        await s.Cast.As(s.Operator); var run = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, new WorkflowStartCommand(Guid.NewGuid(), SeedVessel.CompanyId, "RISK_ASSESSMENT", risk.Id)));
        await using (var db = Db()) Assert.Contains("\"residual_risk_rank\":\"1\"", await db.WorkflowInstances.Where(i => i.Id == run.Id).Select(i => i.FactsJson).SingleAsync(Ct), StringComparison.Ordinal);
        var task = OpenTask(run); Assert.Equal(s.Extra, task.AssigneeId);

        // Somebody without a deputy rule for this person is refused, and the deputy must say that the vote is a deputy vote.
        await s.Cast.As(s.Decider); await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/tasks/{task.Id}/vote", new WorkflowVoteCommand(run.Version, "APPROVE", "FICTIONAL second look", true)), HttpStatusCode.Forbidden, "deputy_not_effective");
        await s.Cast.As(s.Deputy); var seen = await ReadRun(c, run.Id); var offered = OpenTask(seen); Assert.True(offered.AsDeputy); Assert.Contains("APPROVE", offered.Votes);
        Assert.Equal("DEPUTY", Assert.Single((await c.GetFromJsonAsync<WorkflowMyTasksDto>("/api/v1/workflows/tasks", Ct))!.Items, t => t.Id == task.Id).Role);
        await AssertCode(await VoteRun(c, seen, offered), HttpStatusCode.Forbidden, "permission_denied");
        // The principal cannot use the deputy flag for an own task.
        await s.Cast.As(s.Extra); await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/tasks/{task.Id}/vote", new WorkflowVoteCommand(seen.Version, "APPROVE", "FICTIONAL second look", true)), HttpStatusCode.Forbidden, "permission_denied");

        await s.Cast.As(s.Deputy); var voted = await RiskOk<WorkflowRunDto>(await Send(c, $"{RunRoute}/{run.Id}/tasks/{task.Id}/vote", new WorkflowVoteCommand(seen.Version, "APPROVE", "FICTIONAL second look", true)));
        var done = voted.Tasks.Single(t => t.Id == task.Id); Assert.Equal((s.Extra, (Guid?)s.Deputy, true, "DONE"), (done.AssigneeId, done.DecidedBy, done.DecidedAsDeputy, done.State));
        var vote = voted.Events.Single(e => e.Kind == "VOTED"); Assert.Equal(((Guid?)s.Extra, (Guid?)s.Deputy), (vote.PersonId, vote.ActorId));
        Assert.Equal("DECISION", OpenTask(voted).Step);
        await using var check = Db(); Assert.True(await check.WorkflowTasks.Where(t => t.Id == task.Id).Select(t => t.DecidedAsDeputy).SingleAsync(Ct));
        Assert.Contains(await check.AuditEvents.Where(e => e.EntityType == "WorkflowTask" && e.ResourceId == task.Id).Select(e => e.ChangeSummary).ToArrayAsync(Ct), x => x != null && x.Contains("DecidedAsDeputy", StringComparison.Ordinal));
    }

    // Without an approved rule, or outside its window, a deputy vote is refused and nothing is written.
    [Fact]
    [Trait("Requirement", "UAT-WF-02")]
    public async Task A_deputy_rule_outside_its_window_gives_no_vote()
    {
        var now = DateTimeOffset.UtcNow; runDeputies = (extra, deputy) => [new(extra, deputy, now.AddDays(2), now.AddDays(9))];
        await using var host = Host(); using var c = Client(host); var s = await PublishedRunStage(host, c); var risk = await WaitingRiskAssessment(c, s.Cast, s.Author, s.Method);
        await s.Cast.As(s.Operator); var run = await RiskOk<WorkflowRunDto>(await Send(c, RunRoute, new WorkflowStartCommand(Guid.NewGuid(), SeedVessel.CompanyId, "RISK_ASSESSMENT", risk.Id))); var task = OpenTask(run);
        await s.Cast.As(s.Deputy); var seen = await ReadRun(c, run.Id); Assert.False(OpenTask(seen).AsDeputy); Assert.Empty(OpenTask(seen).Votes);
        Assert.DoesNotContain((await c.GetFromJsonAsync<WorkflowMyTasksDto>("/api/v1/workflows/tasks", Ct))!.Items, t => t.Id == task.Id);
        await AssertCode(await Send(c, $"{RunRoute}/{run.Id}/tasks/{task.Id}/vote", new WorkflowVoteCommand(seen.Version, "APPROVE", "FICTIONAL second look", true)), HttpStatusCode.Forbidden, "deputy_not_effective");
        await using var db = Db(); Assert.Equal("OPEN", await db.WorkflowTasks.Where(t => t.Id == task.Id).Select(t => t.State).SingleAsync(Ct));
    }
}
