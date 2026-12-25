using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-013 / RAD-014: cost, fuel-switch scenario and owner/charterer split on top of the NP-05 figures. The sets are the PROPOSED drafts used as if approved.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-013")]
public sealed class EmissionScenariosTests
{
    private static readonly EmissionFactorContent Fuels = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Fuel), Reference = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReference),
        Reduction = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReduction), Ets = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Ets), FuelEu = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.FuelEu);
    private static readonly DateTimeOffset Y2025 = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), Later = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly EmissionVesselFacts Bulker = new("SHIP", "BULK_CARRIER", 43000, 81000);

    private static EmissionLeg Leg(params (string Fuel, decimal? Mass)[] fuels) =>
        new(Guid.NewGuid(), true, Y2025, Y2025.AddYears(1), EmissionReportPolicy.IntraEu, 60000, 50000, [.. fuels.Select(f => new EmissionFuelMass(f.Fuel, f.Mass))]);
    private static EmissionScenarioResult Run(EmissionScenarioInput input, EmissionVesselFacts? v = null, DateTimeOffset? now = null, EmissionFactorContent? fuels = null, params EmissionLeg[] legs)
    {
        legs = legs.Length == 0 ? [Leg(("HFO", 1000))] : legs;
        return EmissionScenarios.Run(v ?? Bulker, 2025, legs, EmissionReportPolicy.Covered(2025, legs, now ?? Later), fuels ?? Fuels, Reference, Reduction, Ets, FuelEu, input);
    }
    private static EmissionScenarioInput Input(string? switches = null, decimal? price = null, decimal? ets = null, decimal? fuelEu = null) =>
        EmissionScenarios.Parse(switches, price?.ToString(System.Globalization.CultureInfo.InvariantCulture), ets?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            fuelEu?.ToString(System.Globalization.CultureInfo.InvariantCulture)).Input;

    [Fact]
    public void The_ets_cost_is_the_surrender_times_the_assumed_price_and_the_total_adds_the_fuel_eu_penalty()
    {
        var r = Run(Input(price: 80, ets: 100, fuelEu: 25));
        var year = EmissionCalculations.Year(Bulker, 2025, [Leg(("HFO", 1000))], EmissionReportPolicy.Covered(2025, [Leg(("HFO", 1000))], Later), Fuels, Reference, Reduction, Ets, FuelEu);
        var surrender = year.Ets.Surrender.Value!.Value;
        Assert.Equal(EmissionCalculations.Known, r.Baseline.EtsCost.State); Assert.Equal(decimal.Round(surrender * 80, 2), r.Baseline.EtsCost.Value);
        // NP-05 worked example: 1,000 t HFO intra-EU in 2025 is a FuelEU penalty of EUR 62,208.83.
        Assert.Equal(62208.83m, r.Baseline.FuelEuPenalty.Value);
        Assert.Equal(r.Baseline.EtsCost.Value + 62208.83m, r.Baseline.Total.Value);
        // Charterer pays the whole ETS cost and a quarter of the penalty; the owner the rest.
        var a = r.BaselineAllocation;
        Assert.Equal(r.Baseline.EtsCost.Value, a.ChartererEts.Value); Assert.Equal(0m, a.OwnerEts.Value);
        Assert.Equal(15552.21m, a.ChartererFuelEu.Value); Assert.Equal(46656.62m, a.OwnerFuelEu.Value);
        Assert.Equal(r.Baseline.Total.Value, a.OwnerTotal.Value + a.ChartererTotal.Value);
        Assert.Contains(EmissionScenarios.PriceAssumed, r.Assumptions); Assert.Contains(EmissionScenarios.ShareAssumed, r.Assumptions); Assert.Contains(EmissionScenarios.FuelCostNotIncluded, r.Assumptions);
        Assert.Contains(EmissionScenarios.Deficit, r.Hints); Assert.DoesNotContain(EmissionScenarios.NoContract, r.Hints);
    }

    [Fact]
    public void Without_a_price_or_a_contract_share_the_figures_are_unknown_never_zero()
    {
        var r = Run(Input());
        Assert.Equal(EmissionCalculations.Unknown, r.Baseline.EtsCost.State); Assert.Null(r.Baseline.EtsCost.Value); Assert.Contains(EmissionScenarios.PriceNotGiven, r.Baseline.EtsCost.Reasons);
        Assert.Equal(EmissionCalculations.Unknown, r.Baseline.Total.State); Assert.Contains(EmissionScenarios.PriceNotGiven, r.Baseline.Total.Reasons);
        Assert.Equal(EmissionCalculations.Known, r.Baseline.FuelEuPenalty.State);
        Assert.Equal(EmissionCalculations.Unknown, r.BaselineAllocation.OwnerFuelEu.State); Assert.Contains(EmissionScenarios.ShareNotGiven, r.BaselineAllocation.ChartererFuelEu.Reasons);
        Assert.Contains(EmissionScenarios.NoContract, r.Hints); Assert.Contains(EmissionScenarios.NoSwitch, r.Assumptions); Assert.DoesNotContain(EmissionScenarios.PriceAssumed, r.Assumptions);
        // No switch: the scenario is the baseline and the delta is zero.
        Assert.Equal(r.Baseline, r.Scenario); Assert.Equal(0m, r.Delta.FuelEuPenalty.Value);
    }

    [Fact]
    public void Switching_hfo_to_lng_at_the_same_energy_removes_the_penalty_and_lowers_the_cost()
    {
        var r = Run(Input("HFO>LNG:100", price: 80));
        // LNG (89.203 gCO2e/MJ) is below the 2025 target 89.3368: a surplus, no penalty; the energy stays the same.
        Assert.Equal(0m, r.Scenario.FuelEuPenalty.Value); Assert.True(r.Scenario.FuelEuBalance.Value > 0);
        Assert.Equal(-62208.83m, r.Delta.FuelEuPenalty.Value); Assert.True(r.Delta.Total.Value < 0); Assert.True(r.Delta.Co2.Value < 0);
        Assert.Contains(EmissionScenarios.Lowers, r.Hints); Assert.Contains(EmissionScenarios.Surplus, r.Hints); Assert.Contains(EmissionScenarios.EnergyEquivalent, r.Assumptions);
        // Energy equivalence: 1,000 t HFO (LCV 0.0405 MJ/g) becomes 1,000 × 0.0405 / 0.0491 t LNG.
        var (legs, gaps) = EmissionScenarios.Switch([Leg(("HFO", 1000))], Fuels, Input("HFO>LNG:100").Switches);
        Assert.Empty(gaps); var fuels = Assert.Single(legs).Fuels;
        Assert.Equal(0m, fuels.Single(f => f.Fuel == "HFO").Mass); Assert.Equal(1000m * 100m / 100m * (0.0405m / 0.0491m), fuels.Single(f => f.Fuel == "LNG").Mass);
    }

    [Fact]
    public void A_partial_switch_moves_only_its_share_and_switches_never_chain()
    {
        var (legs, _) = EmissionScenarios.Switch([Leg(("HFO", 1000), ("MDO_MGO", 200))], Fuels, Input("HFO>MDO_MGO:10,MDO_MGO>LNG:50").Switches);
        var f = Assert.Single(legs).Fuels;
        Assert.Equal(900m, f[0].Mass); Assert.Equal(100m, f[1].Mass);
        // The 100 t HFO became MGO at the same energy; that MGO is not switched to LNG again.
        Assert.Equal(1000m * 10m / 100m * (0.0405m / 0.0427m), f.Single(x => x.Fuel == "MDO_MGO" && x != f[1]).Mass);
        Assert.Equal(200m * 50m / 100m * (0.0427m / 0.0491m), f.Single(x => x.Fuel == "LNG").Mass);
        // A mass that is not known stays unknown.
        var (unknown, _) = EmissionScenarios.Switch([Leg(("HFO", null))], Fuels, Input("HFO>LNG:50").Switches);
        Assert.Null(Assert.Single(Assert.Single(unknown).Fuels).Mass);
    }

    [Fact]
    public void A_switch_to_a_fuel_without_an_approved_lcv_makes_the_scenario_unknown_and_leaves_the_baseline()
    {
        var noLng = Fuels with { Fuels = [.. Fuels.Fuels.Select(f => f.Fuel == "LNG" ? f with { Lcv = null } : f)] };
        var r = Run(Input("HFO>LNG:50", price: 80), fuels: noLng);
        Assert.Equal(EmissionCalculations.Unknown, r.Scenario.Total.State); Assert.Contains($"{EmissionScenarios.LcvMissing}:LNG", r.Scenario.FuelEuPenalty.Reasons);
        Assert.Null(r.Scenario.CiiRating); Assert.Equal(EmissionCalculations.Known, r.Baseline.FuelEuPenalty.State);
        Assert.Contains(EmissionScenarios.CostUnknown, r.Hints);
    }

    [Fact]
    public void A_tug_is_outside_both_eu_regimes_and_pays_nothing_by_them()
    {
        var r = Run(Input(price: 80, ets: 50, fuelEu: 50), v: new("TUG", "TUG", 400, null));
        Assert.Equal(EmissionCalculations.NotApplicable, r.Baseline.EtsCost.State); Assert.Equal(EmissionCalculations.NotApplicable, r.Baseline.FuelEuPenalty.State);
        Assert.Equal(EmissionCalculations.NotApplicable, r.Baseline.Total.State); Assert.Equal([EmissionScenarios.NoEuRegime], r.Baseline.Total.Reasons);
        Assert.Equal(EmissionCalculations.NotApplicable, r.BaselineAllocation.ChartererTotal.State);
    }

    [Fact]
    public void Year_to_date_figures_give_provisional_costs()
    {
        var now = new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
        var leg = new EmissionLeg(Guid.NewGuid(), true, Y2025, now.AddDays(-1), EmissionReportPolicy.IntraEu, 1000, 1000, [new("HFO", 500)]);
        var r = Run(Input(price: 80, ets: 50, fuelEu: 50), now: now, legs: leg);
        Assert.Equal(EmissionCalculations.Provisional, r.Baseline.EtsCost.State); Assert.Equal(EmissionCalculations.Provisional, r.Baseline.Total.State);
        Assert.Contains(EmissionCalculations.YearToDate, r.Baseline.Total.Reasons); Assert.Equal(EmissionCalculations.Provisional, r.BaselineAllocation.OwnerTotal.State);
    }

    [Theory]
    [InlineData("HFO>LNG", null, null, null, "switches")]
    [InlineData("HFO>HFO:10", null, null, null, "switches")]
    [InlineData("HFO>BIO:10", null, null, null, "switches")]
    [InlineData("HFO>LNG:0", null, null, null, "switches")]
    [InlineData("HFO>LNG:101", null, null, null, "switches")]
    [InlineData("HFO>LNG:10,HFO>MDO_MGO:10", null, null, null, "switches")]
    [InlineData("HFO>LNG:10,LFO>LNG:1,MDO_MGO>LNG:1,ETHANE>LNG:1,METHANOL>LNG:1,ETHANOL>LNG:1", null, null, null, "switches")]
    [InlineData(null, "-1", null, null, "euaPrice")]
    [InlineData(null, "1000.01", null, null, "euaPrice")]
    [InlineData(null, "80,5", null, null, "euaPrice")]
    [InlineData(null, null, "101", null, "chartererEts")]
    [InlineData(null, null, null, "abc", "chartererFuelEu")]
    public void Invalid_scenario_input_is_refused_by_its_key(string? switches, string? price, string? ets, string? fuelEu, string key)
    {
        var (_, invalid) = EmissionScenarios.Parse(switches, price, ets, fuelEu);
        Assert.Equal([key], invalid);
    }

    [Fact]
    public void Valid_scenario_input_parses()
    {
        var (input, invalid) = EmissionScenarios.Parse("HFO>LNG:20, MDO_MGO>METHANOL:12.5", "75.25", "100", "0");
        Assert.Empty(invalid);
        Assert.Equal([new EmissionFuelSwitch("HFO", "LNG", 20), new EmissionFuelSwitch("MDO_MGO", "METHANOL", 12.5m)], input.Switches);
        Assert.Equal(75.25m, input.EuaPriceEur); Assert.Equal(100m, input.ChartererEtsPct); Assert.Equal(0m, input.ChartererFuelEuPct);
    }
}
