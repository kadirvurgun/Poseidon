using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// OP-01 (docs/analysis/product-ux-gap-20261211.md §2.2): the optional vessel filter of an all-vessel operation list. Pure parsing, no host.
public sealed class OperationVesselListTests
{
    private static QueryCollection Query(params (string Key, string[] Values)[] pairs) =>
        new(pairs.ToDictionary(p => p.Key, p => new StringValues(p.Values)));

    [Fact]
    [Trait("Requirement", "OP-01")]
    public void An_absent_vessel_filter_means_every_vessel_in_scope()
    {
        Assert.True(OperationVesselList.OptionalVessel(Query(), out var vessel));
        Assert.Null(vessel);
        Assert.True(OperationVesselList.OptionalVessel(Query(("offset", ["25"])), out vessel));
        Assert.Null(vessel);
    }

    [Fact]
    [Trait("Requirement", "OP-01")]
    public void A_given_vessel_filter_is_one_canonical_non_empty_guid()
    {
        var id = Guid.NewGuid();
        Assert.True(OperationVesselList.OptionalVessel(Query(("vesselId", [id.ToString("D")])), out var vessel));
        Assert.Equal(id, vessel);
        foreach (var bad in new[] { "", "not-a-guid", Guid.Empty.ToString("D"), id.ToString("N"), id.ToString("B") })
            Assert.False(OperationVesselList.OptionalVessel(Query(("vesselId", [bad])), out _), bad);
        Assert.False(OperationVesselList.OptionalVessel(Query(("vesselId", [id.ToString("D"), id.ToString("D")])), out _));
    }

    [Fact]
    [Trait("Requirement", "OP-01")]
    public void Query_keys_stay_closed_and_single_valued()
    {
        Assert.True(OperationVesselList.KnownKeys(Query(), "offset"));
        Assert.True(OperationVesselList.KnownKeys(Query(("vesselId", ["x"]), ("offset", ["1"])), "offset"));
        Assert.False(OperationVesselList.KnownKeys(Query(("tenantId", ["x"])), "offset"));
        Assert.False(OperationVesselList.KnownKeys(Query(("offset", ["1", "2"])), "offset"));
        Assert.False(OperationVesselList.KnownKeys(Query(("offset", ["1"]))));
    }
}
