using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-012 emission applicability without a database: the closed fleet query vocabulary, the registered audit vocabulary of the read
// and its refusals, the read predicate and the response contract that never carries a computed emission.
public sealed class EmissionApplicabilityContractTests
{
    private static IQueryCollection Q(params (string Key, string[] Values)[] pairs) =>
        new QueryCollection(pairs.ToDictionary(p => p.Key, p => new StringValues(p.Values)));

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public void Fleet_query_accepts_only_the_closed_filters()
    {
        Assert.True(EmissionApplicabilityEndpoints.ValidFleetQuery(Q(), out _, out _, out _, out var offset));
        Assert.Equal(0, offset);
        Assert.True(EmissionApplicabilityEndpoints.ValidFleetQuery(Q(("regime", ["IMO_CII"]), ("outcome", ["UNKNOWN"]), ("kind", ["TUG"]), ("offset", ["25"])),
            out var regime, out var outcome, out var kind, out offset));
        Assert.Equal(("IMO_CII", "UNKNOWN", "TUG", 25), (regime, outcome, kind, offset));
        foreach (var bad in new[] {
            Q(("regime", ["CO2_TAX"])), Q(("outcome", ["NOT_APPLICABLE"])), Q(("outcome", ["No"])), Q(("kind", ["ship"])),
            Q(("offset", ["-1"])), Q(("offset", ["x"])), Q(("vesselId", [Guid.NewGuid().ToString()])), Q(("regime", ["EU_ETS", "EU_MRV"])) })
            Assert.False(EmissionApplicabilityEndpoints.ValidFleetQuery(bad, out _, out _, out _, out _));
    }

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public void Read_action_and_every_refusal_code_are_registered()
    {
        foreach (var code in new[] { "Success", "permission_denied", "invalid_query", "resource_not_found", "Denied", "Unauthenticated" })
            Assert.True(SecurityEventCodes.Allows(EmissionApplicabilityEndpoints.ReadAction, code), code);
    }

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public void Read_requires_the_regulatory_applicability_reader()
    {
        var reader = new TrustedActor(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", "regulatory.draft.read", "applicability.read"], true, false, []) { RoleContext = "r" };
        Assert.True(EmissionApplicabilityEndpoints.CanRead(reader));
        Assert.False(EmissionApplicabilityEndpoints.CanRead(reader with { Permissions = ["directory.read", "regulatory.draft.read"] }));
        // A vessel-only grant is no regulatory reader (tenant-local capability).
        Assert.False(EmissionApplicabilityEndpoints.CanRead(reader with { TenantWideRead = false, VesselGrants = [new(Guid.NewGuid())] }));
    }

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public void Contract_has_no_computed_emission_or_cost_member()
    {
        foreach (var type in new[] { typeof(EmissionFleetDto), typeof(EmissionRowDto), typeof(EmissionVesselDetailDto), typeof(EmissionRegimeResult) })
            Assert.DoesNotContain(type.GetProperties(), p => p.Name.Contains("Co2", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Cost", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Contains("Penalty", StringComparison.OrdinalIgnoreCase) || p.Name.Contains("Allowance", StringComparison.OrdinalIgnoreCase));
        Assert.False(new EmissionFleetDto(DateTimeOffset.UnixEpoch, [], [], [], 0, 25, false).Computed);
        Assert.Equal(["APPLIES", "DOES_NOT_APPLY", "UNKNOWN"], EmissionApplicability.Outcomes);
    }
}
