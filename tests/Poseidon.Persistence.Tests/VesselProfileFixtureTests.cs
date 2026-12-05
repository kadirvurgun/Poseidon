using System.Globalization;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// U-13 (UAT 05.12.2026): FICTIONAL vessel particulars with different flag, type and GT profiles; never a verified fact.
public sealed class VesselProfileFixtureTests
{
    private static SeedData Fleet() => SeedData.Load(Path.Combine(AppContext.BaseDirectory, "synthetic-fleet.json"));

    [Fact]
    public void Fleet_seed_adds_four_more_vessels_to_tenant_A_with_a_tug_and_keeps_the_demo_seed_unchanged()
    {
        var fleet = Fleet();
        Assert.Equal(4, fleet.Vessels.Length);
        Assert.Single(fleet.TugProfiles);
        Assert.All(fleet.Vessels, v => Assert.Equal(Guid.Parse("10000000-0000-0000-0000-000000000001"), v.TenantId));
        // Same tenant and company identities as the demo seed: importing both adds only the new vessels.
        var demo = SeedValidationTests.Demo();
        Assert.Contains(demo.Tenants, t => t.Id == fleet.Tenants.Single().Id && t.Code == fleet.Tenants.Single().Code);
        Assert.Contains(demo.Companies, c => c.Id == fleet.Companies.Single().Id && c.Code == fleet.Companies.Single().Code);
        Assert.Empty(fleet.Vessels.Select(v => v.Id).Intersect(demo.Vessels.Select(v => v.Id)));
        Assert.Equal(3, demo.Vessels.Length);
    }

    [Fact]
    public void Every_synthetic_vessel_has_a_fictional_profile_that_the_profile_policy_accepts()
    {
        var vessels = SeedValidationTests.Demo().Vessels.Concat(Fleet().Vessels).ToArray();
        Assert.All(vessels, v => Assert.True(VesselProfileFixtures.Profiles.ContainsKey(v.Id), v.Code));
        foreach (var profile in VesselProfileFixtures.Profiles.Values)
        {
            var (content, errors) = RegulatoryDraftPolicy.Normalize(VesselProfileFixtures.Content(profile));
            Assert.Empty(errors);
            Assert.Contains("FICTIONAL", content.Declaration.Value, StringComparison.Ordinal);
            Assert.Contains("KURGUSAL", content.SourceReference.Value, StringComparison.Ordinal);
            // No observation time: the source is never presented as fresh.
            Assert.Equal("Unknown", content.SourceObservedAt.State);
            Assert.Equal("Missing", content.ContractForConstructionDate.State);
        }
    }

    [Fact]
    public void Fictional_imo_numbers_are_unique_carry_a_valid_check_digit_and_stay_outside_the_ship_series()
    {
        var imos = VesselProfileFixtures.Profiles.Values.Select(p => p.Imo).ToArray();
        Assert.Equal(imos.Length, imos.Distinct().Count());
        Assert.All(imos, imo =>
        {
            Assert.Matches("^1000[0-9]{3}$", imo);
            var sum = imo.Take(6).Select((c, i) => (c - '0') * (7 - i)).Sum();
            Assert.Equal(sum % 10, imo[6] - '0');
        });
    }

    [Fact]
    public void Profiles_spread_over_the_gt_500_and_3000_thresholds_flags_types_and_trading_areas()
    {
        var gts = VesselProfileFixtures.Profiles.Values.Select(p => decimal.Parse(p.Gt, CultureInfo.InvariantCulture)).ToArray();
        Assert.Contains(gts, g => g < 500);
        Assert.Contains(gts, g => g >= 500 && g < 3000);
        Assert.Contains(gts, g => g >= 3000);
        Assert.True(VesselProfileFixtures.Profiles.Values.Select(p => p.Flag).Distinct().Count() >= 4);
        Assert.True(VesselProfileFixtures.Profiles.Values.Select(p => p.ShipType).Distinct().Count() >= 5);
        Assert.Contains(VesselProfileFixtures.Profiles.Values, p => p.TradingArea.Contains("International", StringComparison.Ordinal));
        Assert.Contains(VesselProfileFixtures.Profiles.Values, p => p.TradingArea.Contains("omestic", StringComparison.Ordinal));
    }
}
