using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Hosts of tests about other modules declare an onboard presence only as their setup. They replace the RAD-004 gate
// with this one; the gate itself is tested below against the real reader.
internal sealed class SetupOnlySuitabilityGate : ICrewAssignmentSuitability
{
    public Task<CrewAssignmentSuitabilityView> EvaluateAsync(CrewAssignment assignment, DateTimeOffset now, CancellationToken ct) =>
        Task.FromResult(new CrewAssignmentSuitabilityView(assignment.VesselId, assignment.Id, assignment.PositionId, null, null, CrewEligibilityStates.Eligible,
            [], [], now, true, CrewSuitabilityPolicy.Authority, CrewSuitabilityPolicy.Qualifications));
}

// RAD-004 on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private string Suitability(Guid vessel, Guid assignment) => $"/api/v1/vessels/{vessel}/crew/{assignment}/suitability";

    [Fact]
    [Trait("Requirement", "RAD-004")]
    public async Task Suitability_shows_six_factors_and_unknown_rest_hours_is_never_eligible()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, "crew.eligibility.read"); await Token(client);
        var view = (await client.GetFromJsonAsync<CrewAssignmentSuitabilityView>(Suitability(SeedVessel.Id, SeedVessel.Id), Ct))!;
        Assert.Equal(CrewSuitabilityFactors.All, view.Factors.Select(f => f.Code));
        Assert.NotEqual(CrewEligibilityStates.Eligible, view.Result);
        Assert.True(view.DecisionRequired); Assert.Equal(CrewSuitabilityPolicy.Authority, view.Authority);
        // No approved rest-hour rule is configured: the factor is unknown with a reason, never PASS.
        var rest = view.Factors.Single(f => f.Code == CrewSuitabilityFactors.RestHours);
        Assert.Equal(CrewSuitabilityStates.Unknown, rest.State); Assert.NotEmpty(rest.Reasons);
        Assert.All(view.Factors, f => Assert.True(f.State != CrewSuitabilityStates.Pass || f.Sources.Length > 0 || f.Code == CrewSuitabilityFactors.RestHours));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Suitability(SeedVessel.Id, SeedVessel.Id) + "?x=1", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Suitability(SeedVessel.Id, Guid.NewGuid()), Ct)).StatusCode);
        // Without the eligibility right nothing is shown.
        CrewPlanningActor(host.Services, actorId); await Token(client);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Suitability(SeedVessel.Id, SeedVessel.Id), Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "RAD-004")]
    public async Task Suitability_never_crosses_the_tenant_or_vessel_scope()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, "crew.eligibility.read"); await Token(client);
        var other = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        await using var foreign = Db(other.TenantId);
        var hidden = await foreign.CrewAssignments.AsNoTracking().Where(a => a.VesselId == other.Id).Select(a => a.Id).FirstOrDefaultAsync(Ct);
        var target = hidden == Guid.Empty ? other.Id : hidden;
        foreach (var path in new[] { Suitability(other.Id, target), Suitability(SeedVessel.Id, target) }) {
            using var response = await client.GetAsync(path, Ct);
            Assert.Contains(response.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
            Assert.DoesNotContain("factors", await response.Content.ReadAsStringAsync(Ct));
        }
    }

    [Fact]
    [Trait("Requirement", "RAD-004")]
    public async Task Onboard_declaration_is_refused_unless_eligible_while_a_planned_draft_is_saved()
    {
        using var host = RosterDeclarationHost(gate: true); using var client = Client(host); await Token(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var planned = NewCrew() with { From = today, To = today.AddDays(2), PositionId = SeedVessel.Id, PositionPolicyVersion = "synthetic-position-v1",
            DeclaredStatus = "SyntheticPlanned", AssignmentPolicyVersion = "synthetic-presence-v1", SourceObservedAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        // POL-DEFAULT-01: an incomplete (planned) assignment may be saved.
        var saved = (await (await Send(client, CrewUrl, planned)).Content.ReadFromJsonAsync<CrewSavedDto>(Ct))!;
        await using (var db = Db()) Assert.Equal("SyntheticPlanned", (await db.CrewAssignments.AsNoTracking().SingleAsync(a => a.Id == planned.Id, Ct)).Status);
        var profile = (await client.GetFromJsonAsync<CrewProfile>($"/api/v1/{CrewUrl}/{planned.Id}", Ct))!;
        // Completing it (an onboard declaration) is refused: rest hours and records are unknown or missing.
        var onboard = planned with { PersonId = profile.Assignment.PersonId, BaseVersion = saved.Version, DeclaredStatus = "SyntheticOnboard" };
        using (var refused = await Send(client, CrewUrl, onboard)) {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Contains(CrewAssignmentSuitabilityEndpoints.NotEligible, await refused.Content.ReadAsStringAsync(Ct));
        }
        // A brand-new onboard declaration is refused too, and nothing is written.
        var direct = planned with { Id = Guid.NewGuid(), From = today.AddDays(10), To = today.AddDays(12), DeclaredStatus = "SyntheticOnboard" };
        using (var refused = await Send(client, CrewUrl, direct)) Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        await using (var db = Db()) {
            Assert.Equal("SyntheticPlanned", (await db.CrewAssignments.AsNoTracking().SingleAsync(a => a.Id == planned.Id, Ct)).Status);
            Assert.False(await db.CrewAssignments.AsNoTracking().AnyAsync(a => a.Id == direct.Id, Ct));
        }
        // The planned assignment can still be corrected as a draft.
        using (var draft = await Send(client, CrewUrl, onboard with { DeclaredStatus = "Draft" })) Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
    }
    // QA finding 1: no approved rest-hour rule exists, so REST_HOURS is always UNKNOWN. A deployment may run the gate as Advisory:
    // the declaration is saved, the result is still evaluated and audited, and nothing is shown as eligible. Enforced (the default,
    // and any unrecognised value) refuses.
    [Theory]
    [Trait("Requirement", "RAD-004")]
    [InlineData("Advisory", true)]
    [InlineData("Enforced", false)]
    [InlineData("advisory", false)]
    [InlineData(null, false)]
    public async Task Advisory_gate_saves_and_audits_the_non_eligible_declaration_while_enforced_refuses(string? mode, bool saved)
    {
        using var host = RosterDeclarationHost(gate: true, suitabilityGate: mode); using var client = Client(host);
        CrewPlanningActor(host.Services, actorId, "crew.eligibility.read"); await Token(client);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var onboard = NewCrew() with { From = today, To = today.AddDays(2), PositionId = SeedVessel.Id, PositionPolicyVersion = "synthetic-position-v1",
            DeclaredStatus = "SyntheticOnboard", AssignmentPolicyVersion = "synthetic-presence-v1", SourceObservedAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        using (var response = await Send(client, CrewUrl, onboard)) {
            Assert.Equal(saved ? HttpStatusCode.OK : HttpStatusCode.Conflict, response.StatusCode);
            if (!saved) Assert.Contains(CrewAssignmentSuitabilityEndpoints.NotEligible, await response.Content.ReadAsStringAsync(Ct));
        }
        await using (var db = Db()) {
            Assert.Equal(saved, await db.CrewAssignments.AsNoTracking().AnyAsync(a => a.Id == onboard.Id && a.Status == "SyntheticOnboard", Ct));
            var results = await db.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == "CrewSave").Select(e => e.Result).ToArrayAsync(Ct);
            Assert.Equal(saved, results.Contains("crew_assignment_not_eligible_advisory"));
            Assert.Equal(!saved, results.Contains(CrewAssignmentSuitabilityEndpoints.NotEligible));
        }
        if (!saved) return;
        var view = (await client.GetFromJsonAsync<CrewAssignmentSuitabilityView>(Suitability(SeedVessel.Id, onboard.Id), Ct))!;
        Assert.Equal(CrewSuitabilityEnforcement.Advisory, view.Enforcement);
        Assert.NotEqual(CrewEligibilityStates.Eligible, view.Result);
        // Clearing the position of the onboard assignment is refused in Enforced mode with its own code (finding 5c).
        using var enforced = RosterDeclarationHost(gate: true); using var other = Client(enforced); await Token(other);
        var profile = (await other.GetFromJsonAsync<CrewProfile>($"/api/v1/{CrewUrl}/{onboard.Id}", Ct))!;
        using var cleared = await Send(other, CrewUrl, onboard with { PersonId = profile.Assignment.PersonId, BaseVersion = profile.Assignment.Version, PositionId = null,
            DeclaredStatus = null, AssignmentPolicyVersion = null });
        Assert.Equal(HttpStatusCode.Conflict, cleared.StatusCode);
        Assert.Contains(CrewAssignmentSuitabilityEndpoints.PositionRequired, await cleared.Content.ReadAsStringAsync(Ct));
    }
}
