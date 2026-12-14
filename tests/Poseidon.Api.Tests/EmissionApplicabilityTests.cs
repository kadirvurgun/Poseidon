using System.Net;
using System.Net.Http.Json;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-012 emission applicability over the real host and owned PostgreSQL with the synthetic seed: candidate regimes only (no
// tenant rule is qualified IN_FORCE here), so no row is mandatory and every row stays review-required; scope, filters and the
// closed query. AUTHORED; execution DEFERRED when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "RAD-012")]
    public async Task Emission_applicability_lists_candidate_regimes_per_vessel_without_mandatory_controls()
    {
        await using var host = Host(regulatoryRead: true, applicabilityRead: true); using var client = Client(host); await Token(client);
        var fleet = (await client.GetFromJsonAsync<EmissionFleetDto>("/api/v1/emission-applicability", Ct))!;
        Assert.Equal(["FUELEU_MARITIME", "EU_ETS", "EU_MRV", "IMO_DCS", "IMO_CII"], fleet.Regimes.Select(r => r.Code));
        Assert.All(fleet.Regimes, r => Assert.Equal(("CANDIDATE", "DRAFT", "PENDING", true), (r.Status, r.Lifecycle, r.SourceVerificationStatus, r.ExampleOnly)));
        Assert.NotEmpty(fleet.Vessels);
        Assert.Equal(fleet.Vessels.Length * 5, fleet.Items.Length);
        Assert.All(fleet.Items, row => Assert.True(row.ReviewRequired && !row.MandatoryControl && row.Status == "CANDIDATE"));
        // No recorded voyage input: the EU regimes are never "does not apply" for a ship merely because data is missing.
        Assert.All(fleet.Items.Where(r => r.Regime is "FUELEU_MARITIME" or "EU_ETS" or "EU_MRV" && r.Kind == "SHIP" && r.Outcome != "DOES_NOT_APPLY"),
            row => Assert.Equal("UNKNOWN", row.Outcome));
        Assert.False(fleet.Computed);

        var regime = (await client.GetFromJsonAsync<EmissionFleetDto>("/api/v1/emission-applicability?regime=IMO_DCS&outcome=UNKNOWN", Ct))!;
        Assert.All(regime.Items, row => Assert.Equal(("IMO_DCS", "UNKNOWN"), (row.Regime, row.Outcome)));
        var tugs = (await client.GetFromJsonAsync<EmissionFleetDto>("/api/v1/emission-applicability?kind=TUG", Ct))!;
        Assert.All(tugs.Vessels, v => Assert.Equal("TUG", v.Kind));

        var detail = (await client.GetFromJsonAsync<EmissionVesselDetailDto>($"/api/v1/emission-applicability/vessels/{SeedVessel.Id}", Ct))!;
        Assert.Equal(SeedVessel.Id, detail.Vessel.Id);
        Assert.Equal(5, detail.Results.Length);
        Assert.Equal(("Unknown", "AdapterUnavailable"), (detail.Inputs.Single(i => i.Field == "voyage.euPortCall").Knowledge, detail.Inputs.Single(i => i.Field == "voyage.euPortCall").Provenance));
        Assert.All(detail.Results, r => Assert.False(r.MandatoryControl));

        foreach (var refused in new[] { "?regime=CO2", "?outcome=No", "?kind=ship", "?vesselId=" + SeedVessel.Id, "?offset=-1" })
        {
            using var bad = await client.GetAsync("/api/v1/emission-applicability" + refused, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
        using (var missing = await client.GetAsync($"/api/v1/emission-applicability/vessels/{Guid.NewGuid()}", Ct)) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public async Task Emission_applicability_requires_the_regulatory_applicability_reader()
    {
        await using var host = Host(regulatoryRead: true, applicabilityRead: false); using var client = Client(host); await Token(client);
        using var fleet = await client.GetAsync("/api/v1/emission-applicability", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, fleet.StatusCode);
        using var vessel = await client.GetAsync($"/api/v1/emission-applicability/vessels/{SeedVessel.Id}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, vessel.StatusCode);
    }
}
