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

    [Fact]
    [Trait("Requirement", "OP-02")]
    public void Only_a_page_without_a_vessel_filter_reports_the_vessel_bound()
    {
        Assert.Equal([OperationVesselList.VesselLimitExceeded], OperationVesselList.Coverage(true, null));
        Assert.Empty(OperationVesselList.Coverage(true, Guid.NewGuid()));
        Assert.Empty(OperationVesselList.Coverage(false, null));
        var reach = new OperationVesselReach(null, [], [], true);
        Assert.Equal([OperationVesselList.VesselLimitExceeded], reach.Coverage);
        Assert.Empty((reach with { Filter = Guid.NewGuid() }).Coverage);
    }

    [Fact]
    [Trait("Requirement", "OP-02")]
    public void Technical_list_query_keys_stay_closed_with_an_optional_vessel()
    {
        Assert.True(OperationVesselList.KnownKeys(Query(("assetId", ["x"]), ("workOrderId", ["y"]), ("offset", ["0"])), "offset", "assetId", "workOrderId"));
        Assert.False(OperationVesselList.KnownKeys(Query(("assetId", ["x"])), "offset"));
        Assert.False(OperationVesselList.KnownKeys(Query(("vesselId", ["a", "b"]))));
    }

    [Fact]
    [Trait("Requirement", "OP-04")]
    public void A_vessel_key_of_another_name_follows_the_same_rule_and_vesselId_is_then_unknown()
    {
        var id = Guid.NewGuid();
        Assert.True(OperationVesselList.OptionalVessel(Query(("vessel", [id.ToString("D")])), out var vessel, "vessel"));
        Assert.Equal(id, vessel);
        Assert.True(OperationVesselList.OptionalVessel(Query(("scope", ["SHIP"])), out vessel, "vessel"));
        Assert.Null(vessel);
        Assert.False(OperationVesselList.OptionalVessel(Query(("vessel", [Guid.Empty.ToString("D")])), out _, "vessel"));
        Assert.True(OperationVesselList.KnownKeysOf(Query(("vessel", ["x"]), ("scope", ["TUG"])), "vessel", "scope"));
        Assert.False(OperationVesselList.KnownKeysOf(Query(("vesselId", [id.ToString("D")])), "vessel", "scope"));
        Assert.False(OperationVesselList.KnownKeysOf(Query(("vessel", ["a", "b"])), "vessel", "scope"));
    }

    [Fact]
    [Trait("Requirement", "OP-04")]
    public void A_review_scope_reads_the_vessels_whose_kind_fits_it()
    {
        Assert.True(RegulatoryReviewEndpoints.Fits(Poseidon.Persistence.VesselKind.Ship, "SHIP"));
        Assert.True(RegulatoryReviewEndpoints.Fits(Poseidon.Persistence.VesselKind.Tug, "TUG"));
        Assert.False(RegulatoryReviewEndpoints.Fits(Poseidon.Persistence.VesselKind.Tug, "SHIP"));
        Assert.False(RegulatoryReviewEndpoints.Fits(Poseidon.Persistence.VesselKind.Ship, "TUG"));
        Assert.True(RegulatoryReviewEndpoints.Fits(Poseidon.Persistence.VesselKind.Tug, null));
    }
}
