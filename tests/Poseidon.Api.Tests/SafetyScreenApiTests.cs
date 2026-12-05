using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// 13.05 "Emniyet, Risk ve Acil Durum": shared safety reads (61.01, 61.03, 64.01) and management of change (50.01 Rev3 §14-15).
// Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED to the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] MocPermissions = [MocPolicy.ReadPermission, MocPolicy.WritePermission, MocPolicy.ReviewPermission, MocPolicy.ApprovePermission];
    private static readonly string[] ControlStatusPermissions = ["regulatory.draft.read", "control.read", "evidence.read", "file.read", "applicability.read"];
    // Every module right these tests depend on is exactly what the call names; the directory rights of the fixture stay.
    private static void HseActor(IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        string[] modules = ["hse.", "defect.", "equipment.", "regulatory.", "control.", "evidence.", "file.", "applicability.", "departure."];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human",
            Permissions = [.. m.Permissions.Where(p => !modules.Any(x => p.StartsWith(x, StringComparison.Ordinal))), .. permissions] };
    }
    private string HsePath(string route, Guid? vessel = null) => $"/api/v1/hse/{route}?vesselId={vessel ?? SeedVessel.Id}";
    private static string HsePeriod(DateTimeOffset now) => $"?periodFrom={now.AddDays(-30):yyyy-MM-dd}T00:00:00Z&periodTo={now.AddDays(1):yyyy-MM-dd}T00:00:00Z";
    private string MocPath(string suffix = "") => "hse/mocs" + suffix + "?vesselId=" + SeedVessel.Id;

    // One full report: triage, approved investigation with a barrier, and an action that its owner completed.
    private async Task<SafetyEventDto> TrackedSafetyEvent(HttpClient c, IServiceProvider services, string mode, Guid reporter, Guid lead, Guid reviewer, Guid owner)
    {
        SafetyActor(services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var draft = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), mode, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)),
            mode == SafetyEventPolicy.Confidential ? "IN_APP_FOLLOW_UP" : null)));
        var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
        SafetyActor(services, lead, SafetyPermissions); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "HIGH", "YES", "FICTIONAL potential for serious injury")));
        var factor = Guid.NewGuid(); var cause = Guid.NewGuid(); var barrier = Guid.NewGuid();
        var opened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(0, SafetyInvestigationContent(factor, cause, barrier)), update: true));
        var review = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/submit"), new SafetyInvestigationSubmitCommand(opened.Investigation!.Version, opened.Investigation.Hash)));
        SafetyActor(services, reviewer, SafetyPermissions); SafetyMember(services, owner); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"),
            new SafetyInvestigationReviewCommand(review.Investigation!.Version, review.Investigation.Hash, "APPROVE", "FICTIONAL findings supported by the records")));
        var action = Guid.NewGuid();
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/actions"), new SafetyActionCreateCommand(action, "CORRECTIVE", "FICTIONAL inspect lines",
            "FICTIONAL inspect and retire mooring lines", owner, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)), [cause], [barrier])));
        var settings = services.GetRequiredService<FederationSettings>(); settings.Memberships = [settings.Memberships[0]];
        SafetyActor(services, owner, SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ActionWritePermission); await Token(c);
        return await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/actions/{action}/steps"), new SafetyActionStepCommand(1, "COMPLETE", null, "FICTIONAL lines inspected")));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Confidential_reports_change_no_shared_read_not_even_for_their_reporter_or_as_a_single_record()
    {
        await using var host = Host(); using var c = Client(host); var now = DateTimeOffset.UtcNow;
        var reporter = Guid.NewGuid(); var lead = Guid.NewGuid(); var reviewer = Guid.NewGuid(); var owner = Guid.NewGuid(); var privacy = Guid.NewGuid();
        string[] everything = [.. SafetyPermissions, SafetyEventPolicy.IdentityPermission, "hse.risk.read", MocPolicy.ReadPermission, .. ControlStatusPermissions];
        (Guid Actor, string[] Permissions)[] viewers = [(reporter, [SafetyEventPolicy.ReportPermission, "hse.risk.read", .. ControlStatusPermissions]), (lead, everything), (owner, everything), (privacy, everything)];
        string[] reads = [HsePath("safety-work"), HsePath("safety-controls"), "/api/v1/hse/fleet-safety" + HsePeriod(now), HsePath("control-status"), "/api/v1/hse/my-safety-impact" + HsePeriod(now)];
        // The whole response of every read for every viewer; only the read time may differ between two snapshots.
        async Task<string[]> Snapshot()
        {
            var bodies = new List<string>();
            foreach (var (actor, permissions) in viewers)
            {
                HseActor(host.Services, actor, permissions); await Token(c);
                foreach (var read in reads)
                {
                    using var response = await c.GetAsync(read, Ct); var body = await response.Content.ReadAsStringAsync(Ct);
                    if (response.IsSuccessStatusCode) { var json = JsonNode.Parse(body)!.AsObject(); Assert.True(json.Remove("asOf")); body = json.ToJsonString(); }
                    // A refusal carries a correlation id; only its status belongs to the comparison.
                    else { Assert.Equal((HttpStatusCode.Forbidden, reporter), (response.StatusCode, actor)); body = "403"; }
                    bodies.Add(body);
                }
            }
            return [.. bodies];
        }

        // No report at all, then exactly one confidential report: a size of one must not be visible either.
        var before = await Snapshot();
        var hidden = await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Confidential, reporter, lead, reviewer, owner);
        Assert.Equal(before, await Snapshot());

        // The same steps on a NAMED report do appear, so the comparison above is not empty.
        var named = await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Named, reporter, lead, reviewer, owner);
        var visible = await Snapshot(); var all = string.Join("\n", visible);
        Assert.Contains(named.EventNo, all); Assert.DoesNotContain(hidden.EventNo, all); Assert.DoesNotContain(hidden.Id.ToString(), all); Assert.DoesNotContain(hidden.Actions[0].Id.ToString(), all);
        foreach (var person in new[] { reporter, lead, reviewer, owner }) Assert.DoesNotContain(person.ToString(), all); // no read returns a person
        await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Confidential, reporter, lead, reviewer, owner);
        Assert.Equal(visible, await Snapshot());

        // The record itself stays available on its own screen.
        HseActor(host.Services, lead, SafetyPermissions); await Token(c);
        Assert.Equal(hidden.Id, (await SafetyView(c, hidden.Id)).Id);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Safety_reads_gate_each_source_by_its_own_permission_and_never_claim_a_result()
    {
        await using var host = Host(); using var c = Client(host); var now = DateTimeOffset.UtcNow; var reader = Guid.NewGuid();
        HseActor(host.Services, reader, "hse.risk.read"); await Token(c);
        var work = (await c.GetFromJsonAsync<SafetyWorkView>(HsePath("safety-work"), Ct))!;
        Assert.Equal(["SAFETY_EVENT:ACCESS_REQUIRED", "SAFETY_ACTION:ACCESS_REQUIRED", "RISK_ASSESSMENT:AVAILABLE", "CHANGE:ACCESS_REQUIRED", "DEFECT:ACCESS_REQUIRED", "DEPARTURE_DECISION:ACCESS_REQUIRED"],
            work.Sources.Select(s => s.Owner + ":" + s.State).ToArray());
        Assert.All(work.Items, i => Assert.Equal("RISK_ASSESSMENT", i.Owner)); Assert.Equal("UNCONFIRMED", work.MasterDuty); Assert.Equal(["VESSEL_IMO", "VOYAGE"], work.NotRecorded);
        var controls = (await c.GetFromJsonAsync<SafetyControlsView>(HsePath("safety-controls"), Ct))!;
        Assert.Equal(("AVAILABLE", "ACCESS_REQUIRED", "ACCESS_REQUIRED"), (controls.RiskState, controls.EventState, controls.DefectState)); Assert.All(controls.Barriers, b => Assert.Equal("UNKNOWN", b.Condition));
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/hse/fleet-safety" + HsePeriod(now), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(HsePath("control-status"), Ct)).StatusCode);

        // A vessel outside the scope, an extra parameter, a person parameter and an unbounded period are refused.
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(HsePath("safety-work", Guid.NewGuid()), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(HsePath("safety-work") + "&tenantId=" + Guid.NewGuid(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/my-safety-impact" + HsePeriod(now) + "&actorId=" + Guid.NewGuid(), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/my-safety-impact", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/my-safety-impact?periodFrom=2024-01-01T00:00:00Z&periodTo=2026-01-01T00:00:00Z", Ct)).StatusCode);

        HseActor(host.Services, reader); await Token(c);
        foreach (var route in new[] { "safety-work", "safety-controls", "control-status", "mocs" }) Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(HsePath(route), Ct)).StatusCode);

        HseActor(host.Services, reader, SafetyEventPolicy.ReadPermission); await Token(c);
        var fleet = (await c.GetFromJsonAsync<FleetSafetyView>("/api/v1/hse/fleet-safety" + HsePeriod(now), Ct))!;
        Assert.Equal("PRIVACY_POLICY_UNCONFIGURED", fleet.MetricState);
        await using var db = Db();
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "SafetyWorkRead" && e.Result == "Success" && e.ResourceId == SeedVessel.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Fleet_read_returns_only_the_vessels_of_the_reader()
    {
        await using var host = Host(); using var c = Client(host); var now = DateTimeOffset.UtcNow;
        var named = await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Named, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var other = seed.Vessels.First(v => v.TenantId == seed.Tenants[0].Id && v.Id != SeedVessel.Id);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        HseActor(host.Services, Guid.NewGuid(), SafetyEventPolicy.ReadPermission);
        var full = settings.Memberships[0]; await Token(c);
        var seen = Assert.Single((await c.GetFromJsonAsync<FleetSafetyView>("/api/v1/hse/fleet-safety" + HsePeriod(now), Ct))!.Items, i => i.EventId == named.Id);
        Assert.True(seen.InvestigationApproved); Assert.Equal("BAR-1", Assert.Single(seen.Barriers).Reference); Assert.Equal("COMPLETED", Assert.Single(seen.Actions).State);
        Assert.Null(seen.Actions[0].VerifiedAt); Assert.Null(seen.Actions[0].Review); Assert.Empty(seen.Actions[0].VerifierRoles); Assert.False(seen.HasEvidence); Assert.True(seen.OccurredAt != null || seen.OccurredOn != null);
        settings.Memberships[0] = full with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(other.Id)] }; await Token(c);
        Assert.DoesNotContain((await c.GetFromJsonAsync<FleetSafetyView>("/api/v1/hse/fleet-safety" + HsePeriod(now), Ct))!.Items, i => i.VesselId == SeedVessel.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(HsePath("safety-controls"), Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Safety_menu_follows_the_read_permission_of_each_screen()
    {
        await using var host = Host(); using var c = Client(host);
        string[] all = ["safety-inbox", "safety-workspace", "safety-command", "dpa-bridge", "masters-command", "management-of-change", "emergency-readiness", "safety-barrier-health", "safety-intelligence",
            "safety-performance", "fleet-control-tower", "fleet-risk-clusters", "fleet-learning", "my-safety-impact"];
        async Task<string[]> Keys(params string[] permissions)
        {
            HseActor(host.Services, Guid.NewGuid(), permissions); await Token(c);
            var workspace = JsonNode.Parse(await c.GetStringAsync("/api/v1/workspace", Ct))!;
            return [.. workspace["destinations"]!.AsArray().Select(d => (string)d!["key"]!).Intersect(all).Order(StringComparer.Ordinal)];
        }
        Assert.Empty(await Keys());
        Assert.Equal(all.Order(StringComparer.Ordinal).ToArray(), await Keys([SafetyEventPolicy.ReadPermission, MocPolicy.ReadPermission, "equipment.read", .. ControlStatusPermissions]));
        Assert.Equal(new[] { "fleet-control-tower", "safety-intelligence" }, await Keys(ControlStatusPermissions));
        Assert.Equal(new[] { "dpa-bridge", "masters-command", "my-safety-impact", "safety-barrier-health", "safety-command", "safety-inbox", "safety-workspace" }, await Keys("hse.risk.read"));
        Assert.Equal(new[] { "dpa-bridge", "management-of-change", "masters-command", "safety-command", "safety-inbox", "safety-workspace" }, await Keys(MocPolicy.ReadPermission));
    }

    // An approved assessment of the lead vessel with one required control on barrier BAR-1.
    private async Task<(RiskAssessmentDto Risk, RiskAssessmentContent Content)> ApprovedRisk(HttpClient c, IServiceProvider services, Guid author, Guid approver)
    {
        var method = await PublishedRiskMethod(c, services, author, approver);
        var content = new RiskAssessmentContent("FICTIONAL pump replacement", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", method.Id,
            [new(Guid.NewGuid(), "Lift pump", "FICTIONAL dropped load", ["Injury"], new("L2", "S2", "FICTIONAL rationale"), [new(Guid.NewGuid(), "FICTIONAL tag lines", "EXISTING", "Bosun", true, ["BAR-1"])], ["BAR-1"],
                new("L1", "S2", "FICTIONAL rationale"))], true, [new(Guid.NewGuid(), "FICTIONAL swell above limit")], [new(author, "PREPARER")]);
        RiskActor(services, author, RiskPermissions); await Token(c);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], content, [])));
        var submitted = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/submit"), new RiskAssessmentSubmitCommand(draft.Version, draft.Hash)));
        RiskActor(services, approver, RiskPermissions); await Token(c);
        return (await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/review"), new RiskAssessmentReviewCommand(submitted.Version, submitted.Hash, "APPROVE", "FICTIONAL human review record"))), content);
    }
    private MocContent MocPlan(Guid? risk) => new("EQUIPMENT", "FICTIONAL pump change", "FICTIONAL description", "FICTIONAL justification", "Chief Engineer", [SeedVessel.Id], [], ["FICTIONAL-SRC-1"],
        new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero), false, null, ["FICTIONAL-BASE-1"], ["FICTIONAL-TARGET-1"], risk, "FICTIONAL rollback",
        ["FICTIONAL flow test"], "FICTIONAL toolbox talk", []);
    // This test host replaces the source to exercise the review and approval code behind it; OpenGovernanceApiTests use the real one.
    private sealed class SyntheticMocImpact : IMocImpactSource
    {
        internal MocImpact Value { get; set; } = MocImpact.Complete;
        public Task<MocImpact> StateAsync(PoseidonDbContext db, MocRecord record, CancellationToken ct) => Task.FromResult(Value);
    }
    private WebApplicationFactory<Program> MocHost(SyntheticMocImpact impact) => Host().WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IMocImpactSource>(impact)));
    private static string MocNumber() => "FICTIONAL-MOC-" + Guid.NewGuid().ToString("N")[..6];

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Management_of_change_needs_three_reviewers_and_an_approver_other_than_the_preparer()
    {
        var impact = new SyntheticMocImpact(); await using var host = MocHost(impact); using var c = Client(host);
        var author = Guid.NewGuid(); var approver = Guid.NewGuid(); string[] permissions = [.. RiskPermissions, .. MocPermissions]; const string why = "FICTIONAL recorded reason";
        var (risk, riskContent) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        async Task As(Guid actor) { HseActor(host.Services, actor, permissions); await Token(c); }
        Task<HttpResponseMessage> Review(MocDto m, string type, string decision = "APPROVE") => Send(c, MocPath($"/{m.Id}/reviews"), new MocReviewCommand(m.Version, m.Hash, type, decision, why));
        Task<HttpResponseMessage> Approve(MocDto m) => Send(c, MocPath($"/{m.Id}/approve"), new MocApproveCommand(m.Version, m.Hash, why));

        // An incomplete draft is storable; submission is blocked with the open answers. A replay creates nothing.
        await As(author); var key = Guid.NewGuid().ToString();
        var empty = new MocContent(null, null, null, null, null, [SeedVessel.Id], [], [], null, null, null, null, [], [], null, null, [], null, []);
        var create = new MocCreateCommand(Guid.NewGuid(), MocNumber(), empty);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), create, key));
        Assert.Equal(("DRAFT", 1L, "NOT_APPROVED", "COMPLETE"), (draft.State, draft.Revision, draft.CurrentUse, draft.ImpactState)); Assert.Contains("temporary", draft.Missing); Assert.False(draft.CanSubmit);
        Assert.Equal(1L, (await RiskOk<MocDto>(await Send(c, MocPath(), create, key))).Revision);
        await AssertCode(await Send(c, MocPath(), create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "duplicate_code");
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(draft.Version, draft.Hash, why)), HttpStatusCode.UnprocessableEntity, "moc_incomplete");
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/draft"), new MocUpdateCommand(draft.Version, MocPlan(Guid.NewGuid())), update: true), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        var planned = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/draft"), new MocUpdateCommand(draft.Version, MocPlan(risk.Id)), update: true)); Assert.Empty(planned.Missing);
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/draft"), new MocUpdateCommand(draft.Version, empty), update: true), HttpStatusCode.Conflict, "version_conflict");
        var submitted = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(planned.Version, planned.Hash, why)));
        Assert.Equal(("IN_REVIEW", risk.ApprovedRevision), (submitted.State, submitted.Risk!.PinnedRevision)); Assert.False(submitted.CanReview); Assert.False(submitted.CanApprove);
        await AssertCode(await Review(submitted, "SAFETY"), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Approve(submitted), HttpStatusCode.Forbidden, "separation_of_duties");

        // Three types, three people. One person cannot give two reviews and the approval waits for all of them.
        var current = submitted;
        foreach (var type in MocPolicy.ReviewTypes)
        {
            var reviewer = Guid.NewGuid(); await As(reviewer);
            if (type == "TECHNICAL") await AssertCode(await Approve(current), HttpStatusCode.UnprocessableEntity, "moc_reviews_incomplete");
            var reviewed = await RiskOk<MocDto>(await Review(current, type)); Assert.Equal("IN_REVIEW", reviewed.State);
            if (type != "OPERATIONS") await AssertCode(await Review(reviewed, "OPERATIONS"), HttpStatusCode.Forbidden, "separation_of_duties");
            await AssertCode(await Review(current, type), HttpStatusCode.Conflict, "version_conflict"); current = reviewed;
        }
        Assert.Empty(current.PendingReviews);
        // An automation or AI membership cannot approve, whatever permissions it holds.
        await As(approver); var settings = host.Services.GetRequiredService<FederationSettings>(); var person = settings.Memberships[0];
        settings.Memberships[0] = person with { ActorKind = "AI" }; await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await Approve(current)).StatusCode);
        settings.Memberships[0] = person; await Token(c);
        // The impact must still be complete at the approval.
        impact.Value = MocImpact.Unknown; await AssertCode(await Approve(current), HttpStatusCode.UnprocessableEntity, "moc_incomplete");
        var closed = (await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct))!;
        Assert.Equal(("IN_REVIEW", "UNKNOWN", false), (closed.State, closed.ImpactState, closed.CanApprove)); Assert.Equal(["impact_snapshot"], closed.Missing);
        impact.Value = MocImpact.Complete;
        var approved = await RiskOk<MocDto>(await Approve(current));
        Assert.Equal(("APPROVED", "APPROVED_NOT_APPLIED"), (approved.State, approved.CurrentUse)); Assert.Equal(4, approved.Decisions.Count(d => d.Current)); Assert.Equal(4, approved.Decisions.Select(d => d.ActorId).Distinct().Count());

        // A newer risk revision makes the approval a matter for a new review; nothing is withdrawn or applied automatically.
        RiskActor(host.Services, riskContent.Participants[0].ActorId, RiskPermissions); await Token(c);
        await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{risk.Id}/amend"), new RiskAssessmentAmendCommand(risk.Version, "FICTIONAL changed lifting plan")));
        await As(author); var stale = (await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct))!;
        Assert.Equal(("APPROVED", "REVIEW_REQUIRED", "STALE"), (stale.State, stale.CurrentUse, stale.Risk!.Currency));
        var revised = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/revise"), new MocReasonCommand(stale.Version, why)));
        Assert.Equal("DRAFT", revised.State); Assert.All(revised.Decisions, d => Assert.False(d.Current)); Assert.Contains("risk_assessment_not_approved", revised.Missing);

        await using var db = Db();
        Assert.Equal(4, await db.MocDecisions.CountAsync(d => d.MocId == draft.Id, Ct)); Assert.Equal(revised.Revision, await db.MocRevisions.CountAsync(r => r.MocId == draft.Id, Ct));
        var audit = await db.AuditEvents.Where(e => e.ResourceId == draft.Id).ToArrayAsync(Ct);
        Assert.NotEmpty(audit); Assert.DoesNotContain(audit, e => e.ChangeSummary?.Contains("FICTIONAL", StringComparison.Ordinal) == true);
    }

    // F5: A writes, B submits without an edit, a reviewer returns it, A edits and C submits. B still cannot review; a further person can.
    [Fact]
    [Trait("Requirement", "SCREENS-MOC")]
    public async Task An_earlier_submitter_of_a_change_does_not_review_it_in_a_later_cycle()
    {
        await using var host = MocHost(new()); using var c = Client(host); string[] permissions = [.. RiskPermissions, .. MocPermissions]; const string why = "FICTIONAL recorded reason";
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid()); Guid a = Guid.NewGuid(), b = Guid.NewGuid(), later = Guid.NewGuid();
        async Task As(Guid actor) { HseActor(host.Services, actor, permissions); await Token(c); }
        Task<HttpResponseMessage> Submit(MocDto m) => Send(c, MocPath($"/{m.Id}/submit"), new MocSubmitCommand(m.Version, m.Hash, why));
        Task<HttpResponseMessage> Review(MocDto m, string decision) => Send(c, MocPath($"/{m.Id}/reviews"), new MocReviewCommand(m.Version, m.Hash, "SAFETY", decision, why));
        await As(a); var current = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(risk.Id))));
        await As(b); current = await RiskOk<MocDto>(await Submit(current)); await As(Guid.NewGuid()); current = await RiskOk<MocDto>(await Review(current, "RETURN"));
        await As(a); current = await RiskOk<MocDto>(await Send(c, MocPath($"/{current.Id}/draft"), new MocUpdateCommand(current.Version, MocPlan(risk.Id)), update: true));
        await As(later); current = await RiskOk<MocDto>(await Submit(current));
        foreach (var excluded in new[] { a, b, later }) {
            await As(excluded); Assert.False((await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{current.Id}"), Ct))!.CanReview);
            await AssertCode(await Review(current, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        }
        await As(Guid.NewGuid()); Assert.Equal("IN_REVIEW", (await RiskOk<MocDto>(await Review(current, "APPROVE"))).State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MOC")]
    public async Task Without_an_approved_method_submission_stays_closed_and_no_request_can_open_it()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); const string why = "FICTIONAL recorded reason";
        Assert.IsType<RecordedMocImpactSource>(host.Services.GetRequiredService<IMocImpactSource>());
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        HseActor(host.Services, author, [.. RiskPermissions, .. MocPermissions]); await Token(c);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(risk.Id))));
        Assert.Equal(("DRAFT", "UNKNOWN", true, false, true), (draft.State, draft.ImpactState, draft.CanEdit, draft.CanSubmit, draft.CanCancel)); Assert.Equal(["impact_snapshot"], draft.Missing);
        using (var refused = await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(draft.Version, draft.Hash, why)))
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode); var body = (await refused.Content.ReadFromJsonAsync<RiskFailure>(Ct))!;
            Assert.Equal("moc_incomplete", body.Code); Assert.Equal(["impact_snapshot"], body.Missing);
        }
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/submit"), new { expectedVersion = draft.Version, contentHash = draft.Hash, reason = why, impactState = "COMPLETE" }), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/submit") + "&impactState=COMPLETE", new MocSubmitCommand(draft.Version, draft.Hash, why)), HttpStatusCode.BadRequest, "invalid_query");
        // The finished draft waits for the calculation: it is not shown as a step of its author.
        var row = (await c.GetFromJsonAsync<SafetyWorkView>(HsePath("safety-work"), Ct))!.Items.Single(i => i.Owner == "CHANGE" && i.Id == draft.Id); Assert.Equal(("AWAIT_IMPACT", false), (row.NextAction, row.Mine));
        var edited = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/draft"), new MocUpdateCommand(draft.Version, MocPlan(risk.Id) with { Title = "FICTIONAL changed title" }), update: true)); Assert.Equal("DRAFT", edited.State);
        Assert.Equal("CANCELLED", (await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/cancel"), new MocReasonCommand(edited.Version, why)))).State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Change_approval_refuses_a_risk_revision_that_moved_and_an_actor_without_the_whole_vessel_scope()
    {
        await using var host = MocHost(new()); using var c = Client(host);
        var author = Guid.NewGuid(); string[] permissions = [.. RiskPermissions, .. MocPermissions]; const string why = "FICTIONAL recorded reason";
        var (risk, riskContent) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        var other = seed.Vessels.First(v => v.TenantId == seed.Tenants[0].Id && v.Id != SeedVessel.Id); var settings = host.Services.GetRequiredService<FederationSettings>();
        async Task As(Guid actor) { HseActor(host.Services, actor, permissions); await Token(c); }
        await As(author);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(risk.Id) with { VesselIds = [SeedVessel.Id, other.Id] })));
        var current = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/submit"), new MocSubmitCommand(draft.Version, draft.Hash, why)));

        // The second vessel is hidden from this reviewer: no identifier or number is returned and no decision is possible.
        await As(Guid.NewGuid()); var whole = settings.Memberships[0];
        settings.Memberships[0] = whole with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(SeedVessel.Id, true)] }; await Token(c);
        var partial = (await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct))!;
        Assert.Equal("SCOPE_INCOMPLETE", partial.ScopeState); Assert.Equal(SeedVessel.Id, Assert.Single(partial.Content.VesselIds)); Assert.False(partial.CanReview);
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/reviews"), new MocReviewCommand(current.Version, current.Hash, "SAFETY", "APPROVE", why)), HttpStatusCode.UnprocessableEntity, "scope_incomplete");
        settings.Memberships[0] = whole;

        foreach (var type in MocPolicy.ReviewTypes) { await As(Guid.NewGuid()); current = await RiskOk<MocDto>(await Send(c, MocPath($"/{draft.Id}/reviews"), new MocReviewCommand(current.Version, current.Hash, type, "APPROVE", why))); }
        RiskActor(host.Services, riskContent.Participants[0].ActorId, RiskPermissions); await Token(c);
        await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{risk.Id}/amend"), new RiskAssessmentAmendCommand(risk.Version, "FICTIONAL changed lifting plan")));
        await As(Guid.NewGuid());
        await AssertCode(await Send(c, MocPath($"/{draft.Id}/approve"), new MocApproveCommand(current.Version, current.Hash, why)), HttpStatusCode.Conflict, "risk_assessment_changed");
        Assert.Equal("IN_REVIEW", (await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{draft.Id}"), Ct))!.State);

        HseActor(host.Services, Guid.NewGuid(), MocPolicy.ReadPermission); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(null)))).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Safety_work_lists_a_change_for_every_affected_vessel_and_only_to_readers_of_its_lead_vessel()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); string[] permissions = [.. MocPermissions];
        var other = seed.Vessels.First(v => v.TenantId == seed.Tenants[0].Id && v.Id != SeedVessel.Id); var settings = host.Services.GetRequiredService<FederationSettings>();
        HseActor(host.Services, author, permissions); await Token(c);
        var draft = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(null) with { VesselIds = [SeedVessel.Id, other.Id] })));
        async Task<SafetyWorkRow?> Row(Guid vessel) =>
            (await c.GetFromJsonAsync<SafetyWorkView>("/api/v1/hse/safety-work?vesselId=" + vessel, Ct))!.Items.SingleOrDefault(i => i.Owner == "CHANGE" && i.Id == draft.Id);
        foreach (var vessel in new[] { SeedVessel.Id, other.Id })
        {
            var row = (await Row(vessel))!; Assert.Equal((SeedVessel.Id, "PREPARE_CHANGE", true), (row.VesselId, row.NextAction, row.Mine));
        }
        // With only the lead vessel in scope the author cannot act; with only the affected vessel the change is not listed.
        var whole = settings.Memberships[0];
        settings.Memberships[0] = whole with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(SeedVessel.Id, true)] };
        Assert.False((await Row(SeedVessel.Id))!.Mine);
        settings.Memberships[0] = whole with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(other.Id, true)] };
        Assert.Null(await Row(other.Id));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task A_synthetic_change_draft_can_be_cancelled_and_stays_labelled_synthetic()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) { await MocFixtures.AddMissingAsync(db, seed.Vessels, Ct); await tx.CommitAsync(Ct); }
        await using var host = Host(); using var c = Client(host); HseActor(host.Services, Guid.NewGuid(), [.. MocPermissions]); await Token(c);
        var id = MocFixtures.MocId(SeedVessel.Id); var draft = (await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{id}"), Ct))!;
        Assert.Equal(("DRAFT", "SyntheticUnverified"), (draft.State, draft.Provenance));
        var cancelled = await RiskOk<MocDto>(await Send(c, MocPath($"/{id}/cancel"), new MocReasonCommand(draft.Version, "FICTIONAL recorded reason")));
        Assert.Equal(("CANCELLED", "SyntheticUnverified", "NOT_APPROVED"), (cancelled.State, cancelled.Provenance, cancelled.CurrentUse));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Change_fixture_is_opt_in_idempotent_fictional_and_seeds_no_decision()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) {
            await MocFixtures.AddMissingAsync(db, seed.Vessels, Ct); await MocFixtures.AddMissingAsync(db, seed.Vessels, Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db();
        var ids = seed.Vessels.Where(v => v.TenantId == seed.Tenants[0].Id).Select(v => MocFixtures.MocId(v.Id)).ToArray();
        var rows = await check.MocRecords.Where(r => ids.Contains(r.Id)).ToArrayAsync(Ct); Assert.Equal(ids.Length, rows.Length);
        Assert.All(rows, r => Assert.Equal(("DRAFT", "SyntheticUnverified", (Guid?)null, (long?)null), (r.State, r.Provenance, r.SubmittedBy, r.ApprovedRevision)));
        Assert.False(await check.MocDecisions.AnyAsync(d => ids.Contains(d.MocId), Ct)); Assert.Equal(ids.Length, await check.MocRevisions.CountAsync(r => ids.Contains(r.MocId), Ct));
    }
}
