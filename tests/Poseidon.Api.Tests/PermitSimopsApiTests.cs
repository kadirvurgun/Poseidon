using System.Net;
using System.Net.Http.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT3 B-03 (UAT-PTW-07 / GAP-V6-PTW-01): overlapping permits of one vessel (SIMOPS, 50.01 Rev3 paragraphs 175-177, N21, N29, SIM-01).
// Real host, antiforgery and owned PostgreSQL; FICTIONAL content only. The product never decides that two jobs may run together:
// a person with the approval right reviews the exact overlap set with a reason, and any change of the set makes that review stale.
public sealed partial class DirectoryWorkspaceTests
{
    private const string SimopsWhy = "FICTIONAL SIMOPS review record";

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public async Task An_overlapping_permit_needs_a_human_simops_review_before_approval_and_activation()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var approver = Guid.NewGuid();
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        await OpenRule(c, host.Services, CompanyRulePolicy.PtwWorkTypes);
        async Task As(Guid actor, params string[] permissions) { HseActor(host.Services, actor, [.. RiskPermissions, .. permissions]); await Token(c); }
        Task<HttpResponseMessage> Step(PermitDto p, string action, string? reason = null) => Send(c, PtwPath($"/{p.Id}/steps"), new PermitStepCommand(p.Version, p.Hash, action, reason, null));
        Task<HttpResponseMessage> Review(PermitDto p, string? hash = null, string reason = SimopsWhy) => Send(c, PtwPath($"/{p.Id}/simops-reviews"), new PermitSimopsReviewCommand(p.Version, hash ?? p.Simops.Hash, reason));
        async Task<PermitDto> Read(Guid id) => (await c.GetFromJsonAsync<PermitDto>($"/api/v1/hse/permits/{id}?vesselId={SeedVessel.Id}", Ct))!;
        var now = DateTimeOffset.UtcNow;
        PermitContent Job(string? location, DateTimeOffset from, DateTimeOffset to) => new("HOT_WORK", "FICTIONAL job", location, null, "FICTIONAL scope", from, to, risk.Id,
            [new(author, "PERFORMER"), new(author, "SUPERVISOR")], "NO", "NO", [new(Guid.NewGuid(), "FICTIONAL hazard", null, [new(Guid.NewGuid(), "FICTIONAL control", true, "YES")])]);
        async Task<PermitDto> Submitted(PermitContent content)
        {
            await As(author, PtwPermissions);
            var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-SIM-" + Guid.NewGuid().ToString("N")[..6], content)));
            return await RiskOk<PermitDto>(await Step(draft, "SUBMIT"));
        }

        // A: alone on the vessel, the SIMOPS row is OK and the permit is issued.
        var a = await Submitted(Job("FICTIONAL engine room", now.AddMinutes(-30), now.AddHours(6)));
        Assert.Equal("OK", a.Gate.Single(g => g.Key == "simops").State);
        Assert.Empty(a.Simops.Conflicts);
        await As(approver, PtwDecisionPermissions);
        var issuedA = await RiskOk<PermitDto>(await Step(await Read(a.Id), "APPROVE", SimopsWhy));
        Assert.Equal("ISSUED", issuedA.State);

        // B: same place, overlapping window. The gate names A and stays UNKNOWN; the approval is refused with the reason.
        var b = await Submitted(Job(" fictional ENGINE room", now.AddHours(1), now.AddHours(3)));
        await As(approver, PtwDecisionPermissions);
        var seen = await Read(b.Id);
        var row = seen.Gate.Single(g => g.Key == "simops");
        Assert.Equal("UNKNOWN", row.State); Assert.Equal(["simops_review_required"], row.Reasons);
        var conflict = Assert.Single(seen.Simops.Conflicts);
        Assert.Equal((a.Id, a.PermitNo, "HOT_WORK"), (conflict.PermitId, conflict.PermitNo, conflict.WorkType));
        Assert.Equal(["SAME_LOCATION"], conflict.Matches);
        Assert.True(seen.Simops.CanReview); Assert.False(seen.Simops.Reviewed);
        await AssertCode(await Step(seen, "APPROVE", SimopsWhy), HttpStatusCode.UnprocessableEntity, "permit_prerequisites_open");

        // Only a person with the approval right reviews, with a reason, for the set shown to them.
        await As(author, PtwPermissions);
        await AssertCode(await Review(seen), HttpStatusCode.Forbidden, "permission_denied");
        await As(approver, PtwDecisionPermissions);
        await AssertCode(await Review(seen, reason: "short"), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Review(seen, hash: new string('0', 64)), HttpStatusCode.Conflict, "simops_changed");
        var reviewed = await RiskOk<PermitDto>(await Review(seen));
        Assert.True(reviewed.Simops.Reviewed); Assert.True(reviewed.Simops.ReviewedByYou); Assert.False(reviewed.Simops.CanReview);
        Assert.Equal(["simops_reviewed"], reviewed.Gate.Single(g => g.Key == "simops").Reasons);
        Assert.Contains(reviewed.Events, e => e.Action == PermitToWorkPolicy.SimopsReview && e.Reason == SimopsWhy);
        var issuedB = await RiskOk<PermitDto>(await Step(reviewed, "APPROVE", SimopsWhy));
        Assert.Equal("ISSUED", issuedB.State);

        // SIM-01: A now overlaps B, which it was not reviewed for; its activation is refused until a person reviews it.
        await As(author, PtwPermissions);
        var currentA = await Read(a.Id);
        Assert.Equal(["simops_review_required"], currentA.Gate.Single(g => g.Key == "simops").Reasons);
        await AssertCode(await Step(currentA, "ACTIVATE"), HttpStatusCode.UnprocessableEntity, "permit_prerequisites_open");

        // A new overlapping draft (another place) changes B's set: the earlier review is stale, never silently carried over.
        await As(author, PtwPermissions);
        await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-SIM-C", Job("FICTIONAL bridge", now.AddHours(2), now.AddHours(4)))));
        await As(approver, PtwDecisionPermissions);
        var stale = await Read(b.Id);
        Assert.Equal(2, stale.Simops.Conflicts.Length);
        Assert.Contains(stale.Simops.Conflicts, x => x.Matches.SequenceEqual(["SAME_VESSEL_WINDOW"]));
        Assert.True(stale.Simops.Stale); Assert.False(stale.Simops.Reviewed);
        Assert.Equal(["simops_review_stale"], stale.Gate.Single(g => g.Key == "simops").Reasons);
    }

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public async Task A_permit_without_place_or_window_has_an_unknown_simops_row_and_cannot_be_reviewed()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid();
        HseActor(host.Services, author, [.. RiskPermissions, .. PtwPermissions]); await Token(c);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-SIM-EMPTY", PermitContent.Empty)));
        Assert.Equal(["simops_window_unknown"], draft.Gate.Single(g => g.Key == "simops").Reasons);
        var now = DateTimeOffset.UtcNow;
        var windowed = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"),
            new PermitUpdateCommand(draft.Version, PermitContent.Empty with { PlannedFrom = now.AddHours(1), PlannedTo = now.AddHours(2) }), update: true));
        var row = windowed.Gate.Single(g => g.Key == "simops");
        Assert.Equal("UNKNOWN", row.State); Assert.Equal(["simops_location_unknown"], row.Reasons);
        HseActor(host.Services, Guid.NewGuid(), [.. RiskPermissions, .. PtwDecisionPermissions]); await Token(c);
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/simops-reviews"), new PermitSimopsReviewCommand(windowed.Version, windowed.Simops.Hash, SimopsWhy)),
            HttpStatusCode.UnprocessableEntity, "simops_scope_unknown");
    }
}
