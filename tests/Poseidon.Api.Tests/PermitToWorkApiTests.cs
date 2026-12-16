using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// PTW (50.01 Rev3 paragraphs 152, 468-668, 856, N19-N39, PF01-PF05). Real host, antiforgery and owned PostgreSQL; synthetic people and
// FICTIONAL content only. AUTHORED; execution DEFERRED to the bundle gate (no Docker in this session).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] PtwPermissions = [PermitToWorkPolicy.ReadPermission, PermitToWorkPolicy.WritePermission, PermitToWorkPolicy.GasRecordPermission];
    private static readonly string[] PtwDecisionPermissions = [PermitToWorkPolicy.ReadPermission, PermitToWorkPolicy.ApprovePermission, PermitToWorkPolicy.IsolationVerifyPermission, PermitToWorkPolicy.ClosePermission];
    private string PtwPath(string suffix = "") => "hse/permits" + suffix + "?vesselId=" + SeedVessel.Id;

    [Fact]
    [Trait("Requirement", "PTW-50.01-N19-N39")]
    public async Task A_permit_is_approved_only_by_another_person_when_every_prerequisite_holds_and_closes_only_after_handback()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var approver = Guid.NewGuid(); var verifier = Guid.NewGuid(); const string why = "FICTIONAL recorded reason";
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        async Task As(Guid actor, params string[] permissions) { HseActor(host.Services, actor, [.. RiskPermissions, .. permissions]); await Token(c); }
        Task<HttpResponseMessage> Step(PermitDto p, string action, string? reason = null, PermitHandback? handback = null) =>
            Send(c, PtwPath($"/{p.Id}/steps"), new PermitStepCommand(p.Version, p.Hash, action, reason, handback));

        // An incomplete draft is storable; the gate names what is unknown and submission is blocked with the missing fields.
        await As(author, PtwPermissions);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        Assert.Equal(("DRAFT", "APPLICATION", "UNCONFIRMED"), (draft.State, draft.Stage, draft.Authorization));
        await AssertCode(await Step(draft, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        // UX-OPS-GRID: the register offers edit and cancel only while the permit is open.
        async Task<(bool, bool)> Offered() { var row = Assert.Single((await c.GetFromJsonAsync<PermitPageDto>($"/api/v1/hse/permits?vesselId={SeedVessel.Id}", Ct))!.Items, p => p.Id == draft.Id); return (row.CanEdit, row.CanCancel); }
        Assert.Equal((true, true), await Offered());
        var now = DateTimeOffset.UtcNow;
        // B-04: without an approved work type list no code is stored; the field stays missing and the gate row UNKNOWN.
        var content = new PermitContent(null, "FICTIONAL welding", "FICTIONAL engine room", null, "FICTIONAL weld a bracket", now.AddMinutes(-30), now.AddHours(6), risk.Id,
            [new(author, "PERFORMER"), new(author, "SUPERVISOR")], "YES", "YES", [new(Guid.NewGuid(), "FICTIONAL fire", null, [new(Guid.NewGuid(), "FICTIONAL fire watch", true, "YES")])]);
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(draft.Version, content with { WorkType = "HOT_WORK_FAKE" }), update: true),
            HttpStatusCode.UnprocessableEntity, "work_type_not_in_lookup");
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(draft.Version, content with { WorkType = "HOT_WORK" }), update: true),
            HttpStatusCode.UnprocessableEntity, "work_type_not_in_lookup");
        var filled = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(draft.Version, content), update: true));
        Assert.Equal(["work_type"], filled.Missing);
        Assert.Equal(["work_type_rule_missing"], filled.Gate.Single(g => g.Key == "work_type").Reasons);
        Assert.Equal("UNKNOWN", filled.Gate.Single(g => g.Key == "work_type").State);
        Assert.DoesNotContain("SUBMIT", filled.Actions);
        Assert.Equal(["gas_limits_rule_missing"], filled.Gate.Single(g => g.Key == "gas").Reasons);

        // Isolation: added and applied by the author; verification by the same person is refused.
        var point = Guid.NewGuid();
        var added = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/isolations"), new PermitIsolationCommand(filled.Version, point, "ADD", "FICTIONAL breaker 3", "FICTIONAL lock 12")));
        var applied = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/isolations"), new PermitIsolationCommand(added.Version, point, "APPLY", null, null)));
        await As(author, [.. PtwPermissions, PermitToWorkPolicy.IsolationVerifyPermission]);
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/isolations"), new PermitIsolationCommand(applied.Version, point, "VERIFY", null, null)), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(verifier, PtwDecisionPermissions);
        var verified = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/isolations"), new PermitIsolationCommand(applied.Version, point, "VERIFY", null, null)));
        Assert.Equal("OK", verified.Gate.Single(g => g.Key == "isolation").State);

        // Company rules approved by two other people; then an outside reading blocks and a good one opens the gas row.
        await OpenRule(c, host.Services, CompanyRulePolicy.PtwWorkTypes); await OpenRule(c, host.Services, CompanyRulePolicy.PtwGasLimits);
        await As(author, PtwPermissions);
        // With the approved list a code outside it is refused (422, field work_type); a listed code fills the field.
        using var refused = await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(verified.Version, content with { WorkType = "HOT_WORK_FAKE" }), update: true);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        var failure = (await refused.Content.ReadFromJsonAsync<RiskFailure>(Ct))!;
        Assert.Equal("work_type_not_in_lookup", failure.Code); Assert.Equal(["work_type"], failure.Missing);
        var typed = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(verified.Version, content with { WorkType = "HOT_WORK" }), update: true));
        Assert.Empty(typed.Missing);
        Assert.Equal("OK", typed.Gate.Single(g => g.Key == "work_type").State);
        var outside = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/gas-readings"), new PermitGasCommand(typed.Version, Guid.NewGuid(), now.AddMinutes(-5), "FICTIONAL tank top",
            17.5m, 0m, 0m, 0m, "FICTIONAL meter", DateOnly.FromDateTime(now.UtcDateTime).AddDays(30))));
        Assert.Equal("BLOCKED", outside.Gate.Single(g => g.Key == "gas").State);
        var within = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/gas-readings"), new PermitGasCommand(outside.Version, Guid.NewGuid(), now.AddMinutes(-1), "FICTIONAL tank top",
            20.9m, 0m, 0m, 0m, "FICTIONAL meter", DateOnly.FromDateTime(now.UtcDateTime).AddDays(30))));
        Assert.Equal("OK", within.Gate.Single(g => g.Key == "gas").State);
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/gas-readings"), new PermitGasCommand(within.Version, Guid.NewGuid(), now.AddDays(-2), "FICTIONAL tank top",
            20.9m, null, null, null, "FICTIONAL meter", null)), HttpStatusCode.UnprocessableEntity, "gas_reading_time_invalid");
        var submitted = await RiskOk<PermitDto>(await Step(within, "SUBMIT"));
        Assert.Equal("SUBMITTED", submitted.State); Assert.Equal((false, true), await Offered());

        // The author (also in the team) cannot decide; the approver can, with a reason; the permit is then issued, not active.
        await As(author, [.. PtwPermissions, PermitToWorkPolicy.ApprovePermission]);
        await AssertCode(await Step(submitted, "APPROVE", why), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(approver, PtwDecisionPermissions);
        await AssertCode(await Step(submitted, "APPROVE"), HttpStatusCode.BadRequest, "invalid_request");
        var issued = await RiskOk<PermitDto>(await Step(submitted, "APPROVE", why));
        Assert.Equal(("ISSUED", "UNCONFIRMED"), (issued.State, issued.Authorization));

        // Work starts (writer), is handed back, the isolation is removed, and another person closes it.
        await As(author, PtwPermissions);
        Assert.Equal((false, false), await Offered());
        var active = await RiskOk<PermitDto>(await Step(issued, "ACTIVATE"));
        Assert.Equal(("ACTIVE", "VALID"), (active.State, active.Authorization));
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/isolations"), new PermitIsolationCommand(active.Version, point, "REMOVE", null, null)), HttpStatusCode.Conflict, "isolation_needed_by_permit");
        var handed = await RiskOk<PermitDto>(await Step(active, "HANDBACK", null, new("YES", "YES", "YES", null)));
        await As(approver, PtwDecisionPermissions);
        await AssertCode(await Step(handed, "CLOSE", why), HttpStatusCode.UnprocessableEntity, "isolation_in_place");
        await As(author, PtwPermissions);
        var removed = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/isolations"), new PermitIsolationCommand(handed.Version, point, "REMOVE", null, null)));
        await AssertCode(await Step(removed, "CLOSE", why), HttpStatusCode.Forbidden, "permission_denied");
        await As(approver, PtwDecisionPermissions);
        var closed = await RiskOk<PermitDto>(await Step(removed, "CLOSE", why));
        Assert.Equal(("CLOSED", "CLOSED"), (closed.State, closed.Authorization));

        // The high-risk work view now shows the permit of the assessment instead of a fixed UNKNOWN.
        HseActor(host.Services, approver, [.. RiskPermissions, PermitToWorkPolicy.ReadPermission, "hse.high_risk_work.read"]); await Token(c);
        var page = (await c.GetFromJsonAsync<HighRiskWorkPage>($"/api/v1/hse/high-risk-work?vesselId={SeedVessel.Id}", Ct))!;
        Assert.DoesNotContain("PermitsRequirePtwRead", page.Coverage);
    }

    [Fact]
    [Trait("Requirement", "PTW-50.01-N19-N39")]
    public async Task The_register_is_read_only_inside_the_reader_scope_and_needs_the_ptw_read_right()
    {
        await using var host = Host(); using var c = Client(host);
        HseActor(host.Services, Guid.NewGuid(), RiskPermissions); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/hse/permits", Ct)).StatusCode);
        HseActor(host.Services, Guid.NewGuid(), PermitToWorkPolicy.ReadPermission); await Token(c);
        var page = (await c.GetFromJsonAsync<PermitPageDto>("/api/v1/hse/permits", Ct))!;
        Assert.Contains("WorkTypeRuleNotApproved", page.Coverage);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/permits?stage=READY", Ct)).StatusCode);
        // B-14: a foreign or unknown vessel filter is 404 like the other permit endpoints, with the same body for both.
        await AssertCode(await c.GetAsync($"/api/v1/hse/permits?vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/api/v1/hse/permits?vesselId={SeedVessel.Id}", Ct)).StatusCode);
        await AssertCode(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-RO", PermitContent.Empty)), HttpStatusCode.Forbidden, "permission_denied");
    }
}
