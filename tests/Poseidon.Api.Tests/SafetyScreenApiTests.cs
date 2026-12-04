using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// 13.05 "Emniyet, Risk ve Acil Durum": shared safety reads (61.01, 61.03, 64.01).
// Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED to the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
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
        string[] everything = [.. SafetyPermissions, SafetyEventPolicy.IdentityPermission, "hse.risk.read", .. ControlStatusPermissions];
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
        Assert.Equal(["SAFETY_EVENT:ACCESS_REQUIRED", "SAFETY_ACTION:ACCESS_REQUIRED", "RISK_ASSESSMENT:AVAILABLE", "DEFECT:ACCESS_REQUIRED", "DEPARTURE_DECISION:ACCESS_REQUIRED"],
            work.Sources.Select(s => s.Owner + ":" + s.State).ToArray());
        Assert.All(work.Items, i => Assert.Equal("RISK_ASSESSMENT", i.Owner)); Assert.Equal("UNCONFIRMED", work.MasterDuty); Assert.Contains("DPA_ACK", work.NotRecorded); Assert.Contains("MANAGEMENT_OF_CHANGE", work.NotRecorded);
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
        foreach (var route in new[] { "safety-work", "safety-controls", "control-status" }) Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(HsePath(route), Ct)).StatusCode);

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
        settings.Memberships[0] = full with { TenantWideManage = false, TenantWideRead = false, VesselGrants = [new(other.Id)] }; await Token(c);
        Assert.DoesNotContain((await c.GetFromJsonAsync<FleetSafetyView>("/api/v1/hse/fleet-safety" + HsePeriod(now), Ct))!.Items, i => i.VesselId == SeedVessel.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(HsePath("safety-controls"), Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY")]
    public async Task Safety_menu_follows_the_read_permission_of_each_screen()
    {
        await using var host = Host(); using var c = Client(host);
        string[] all = ["safety-inbox", "safety-workspace", "safety-command", "dpa-bridge", "masters-command", "emergency-readiness", "safety-barrier-health", "safety-intelligence",
            "safety-performance", "fleet-control-tower", "fleet-risk-clusters", "fleet-learning", "my-safety-impact"];
        async Task<string[]> Keys(params string[] permissions)
        {
            HseActor(host.Services, Guid.NewGuid(), permissions); await Token(c);
            var workspace = JsonNode.Parse(await c.GetStringAsync("/api/v1/workspace", Ct))!;
            return [.. workspace["destinations"]!.AsArray().Select(d => (string)d!["key"]!).Intersect(all).Order(StringComparer.Ordinal)];
        }
        Assert.Empty(await Keys());
        Assert.Equal(all.Order(StringComparer.Ordinal).ToArray(), await Keys([SafetyEventPolicy.ReadPermission, "equipment.read", .. ControlStatusPermissions]));
        Assert.Equal(new[] { "fleet-control-tower", "safety-intelligence" }, await Keys(ControlStatusPermissions));
        Assert.Equal(new[] { "dpa-bridge", "masters-command", "my-safety-impact", "safety-barrier-health", "safety-command", "safety-inbox", "safety-workspace" }, await Keys("hse.risk.read"));
    }
}
