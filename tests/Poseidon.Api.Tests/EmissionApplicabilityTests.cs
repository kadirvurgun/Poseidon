using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-012 emission applicability over the real host and owned PostgreSQL with the synthetic seed: candidate regimes (no row is
// mandatory, every row review-required), scope, filters and the closed query; then a tenant rule qualified IN_FORCE through the
// synthetic RAD-015 chain (qualification state over JSON lifecycle, unverified input never mandatory, no cross-tenant leak) and
// two IN_FORCE heads for one regime (SOURCE_CONFLICT). AUTHORED; execution DEFERRED when Docker is unavailable.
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

    // RAD-012 x RAD-015: a tenant's own RAD012-IMO-DCS rule authored as a DRAFT JSON document (the only lifecycle the author route
    // admits) and carried to IN_FORCE by the synthetic two-person qualification chain. vessel.gt is HumanAttested in the input
    // policy and no attestation is recorded, so the declared/registry tonnage stays unverified. FICTIONAL source; no real regime.
    private static JsonElement EmissionTenantRule() => JsonSerializer.SerializeToElement(new {
        ruleId = "RAD012-IMO-DCS", version = 1,
        source = new { sourceId = "FICTIONAL-QUALIFIED-RAD012", locator = "synthetic/rad012-qualified", authorityLayer = "INTERNATIONAL" },
        lifecycle = new { state = "DRAFT", effectiveFrom = "2019-01-01" }, scope = new { },
        when = new { field = "vessel.gt", @operator = "GTE", value = 5000 },
        then = new { result = "APPLICABLE", activate = new[] { new { type = "CONTROL", id = "FICTIONAL-RAD012-DCS" } } },
        unknownPolicy = "REVIEW_REQUIRED"
    });
    private async Task<(RuleDraftDto Rule, QualificationDto Qualification)> EmissionRuleInForce(HttpClient c, IServiceProvider services)
    {
        GraphPermissionsForTest(services);
        var settings = services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { Permissions = [..GraphPermissions, "rules.write", "applicability.evaluate"] };
        var (rule, source, _) = await AdmissionInputs(c, EmissionTenantRule());
        var author = Guid.NewGuid(); RegulatoryHuman(services, rule.Current.Id, source.Current.Id, source.Current.Revision, author); await Token(c);
        var content = new QualificationContent(Convert.ToBase64String("FICTIONAL source bytes, no maritime authority"u8.ToArray()), "FICTIONAL publisher", "1", author, ReviewRole,
            "FICTIONAL software review", [new("vessel.gt", "HumanAttested", 24)], new(ReviewRole, "FICTIONAL frequency", "FICTIONAL evidence policy", "FICTIONAL independent review", 24, false, false, "synthetic/policy"),
            ImpactReview: "FICTIONAL impact review", PrimarySource: SyntheticPrimarySource);
        var draft = await Qualify(c, services, rule, "DRAFT", content);
        var owner = settings.Memberships[0] with { Subject = "synthetic-non-session-owner" };
        settings.Memberships = [settings.Memberships[0], owner];
        var qualified = await Advance(c, services, rule, source, draft, "IN_FORCE", Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal("IN_FORCE", qualified.State);
        return (rule, qualified);
    }

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public async Task Emission_regime_is_in_force_only_through_the_tenant_qualification_and_never_mandatory_on_an_unverified_input()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        await EmissionRuleInForce(c, host.Services);
        var fleet = (await c.GetFromJsonAsync<EmissionFleetDto>("/api/v1/emission-applicability?regime=IMO_DCS", Ct))!;
        var dcs = fleet.Regimes.Single(r => r.Code == "IMO_DCS");
        // M2: the qualification state governs over the DRAFT lifecycle in the rule JSON; the regime list and every row agree.
        Assert.Equal(("IN_FORCE", "IN_FORCE", "FICTIONAL-QUALIFIED-RAD012"), (dcs.Status, dcs.Lifecycle, dcs.SourceId));
        Assert.DoesNotContain("CANDIDATE_NOT_IN_FORCE", dcs.Blockers);
        Assert.All(fleet.Regimes.Where(r => r.Code != "IMO_DCS"), r => Assert.Equal("CANDIDATE", r.Status));
        Assert.NotEmpty(fleet.Items);
        Assert.All(fleet.Items, row => Assert.Equal(dcs.Status, row.Status));
        // B1: no current attestation for vessel.gt, so no tonnage is verified: no mandatory control, review required, never DOES_NOT_APPLY.
        Assert.All(fleet.Items, row => Assert.True(!row.MandatoryControl && row.ReviewRequired && row.Outcome == "UNKNOWN"));
        var detail = (await c.GetFromJsonAsync<EmissionVesselDetailDto>($"/api/v1/emission-applicability/vessels/{SeedVessel.Id}", Ct))!;
        var result = detail.Results.Single(r => r.Regime == "IMO_DCS");
        Assert.Equal(("IN_FORCE", "IN_FORCE", false, true, "UNKNOWN"), (result.Status, result.Lifecycle, result.MandatoryControl, result.ReviewRequired, result.Outcome));
        Assert.Equal(detail.Regimes.Single(r => r.Code == "IMO_DCS").Status, result.Status);

        // Another tenant never sees this tenant's RAD012-* rule: its regime stays the catalog candidate.
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { TenantId = seed.Tenants[1].Id };
        await Token(c);
        var foreign = (await c.GetFromJsonAsync<EmissionFleetDto>("/api/v1/emission-applicability", Ct))!;
        var foreignDcs = foreign.Regimes.Single(r => r.Code == "IMO_DCS");
        Assert.Equal(("CANDIDATE", "DRAFT", "IMO-MARPOL-ANNEX-VI"), (foreignDcs.Status, foreignDcs.Lifecycle, foreignDcs.SourceId));
        Assert.All(foreign.Items, row => Assert.True(row.Status == "CANDIDATE" && !row.MandatoryControl));
    }

    [Fact]
    [Trait("Requirement", "RAD-012")]
    public async Task Two_in_force_tenant_rules_for_one_regime_show_a_source_conflict_not_a_silent_candidate()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        await EmissionRuleInForce(c, host.Services);
        await EmissionRuleInForce(c, host.Services);
        var fleet = (await c.GetFromJsonAsync<EmissionFleetDto>("/api/v1/emission-applicability?regime=IMO_DCS", Ct))!;
        var dcs = fleet.Regimes.Single(r => r.Code == "IMO_DCS");
        Assert.Equal("CANDIDATE", dcs.Status);
        Assert.Contains("SOURCE_CONFLICT", dcs.Blockers);
        Assert.All(fleet.Items, row => Assert.True(row.Status == "CANDIDATE" && row.ReviewRequired && !row.MandatoryControl && row.Blockers.Contains("SOURCE_CONFLICT")));
    }
}
