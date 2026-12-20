using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-05. Worked examples of the regulations and guidelines; the factor sets are the PROPOSED drafts, used here as if a person had approved them.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-05")]
public sealed class EmissionCalculationsTests
{
    private static readonly EmissionFactorContent Fuels = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Fuel), Reference = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReference),
        Reduction = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReduction), Ets = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Ets), FuelEu = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.FuelEu);
    private static readonly DateTimeOffset Jan = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static EmissionLeg Leg(string? scope, decimal? distance, decimal? cargo, params (string Fuel, decimal? Mass)[] fuels) =>
        new(Guid.NewGuid(), true, Jan, Jan.AddDays(1), scope, distance, cargo, [.. fuels.Select(f => new EmissionFuelMass(f.Fuel, f.Mass))]);
    private static readonly EmissionVesselFacts Bulker = new("SHIP", "BULK_CARRIER", 43000, 81000);

    [Fact]
    public void Eeoi_matches_the_worked_example_of_MEPC_1_Circ_684_with_a_ballast_voyage()
    {
        // MEPC.1/Circ.684 Appendix, section 8: four voyages (one in ballast), HFO and LFO; 383.873 t CO2 over 28,500,000 t·nm = 13.47 g CO2 per t·nm.
        var legs = new[] { Leg(null, 300, 25000, ("HFO", 20), ("LFO", 5)), Leg(null, 300, 0, ("HFO", 20), ("LFO", 5)), Leg(null, 750, 25000, ("HFO", 50), ("LFO", 10)), Leg(null, 150, 15000, ("HFO", 10), ("LFO", 3)) };
        var eeoi = EmissionCalculations.Eeoi(legs, Fuels, []);
        Assert.Equal(EmissionCalculations.Known, eeoi.State); Assert.Equal(13.4692m, eeoi.Value);
        Assert.Equal(383.873m, EmissionCalculations.Totals(legs, Fuels, []).Co2.Value);
    }

    [Fact]
    public void Cii_rating_follows_the_boundaries_of_MEPC_354_78()
    {
        // MEPC.354(78) worked example: bulk carrier, required CII 10, boundaries 8.6 / 9.4 / 10.6 / 11.8; attained 9 is rated B.
        decimal[] bounds = [8.6m, 9.4m, 10.6m, 11.8m];
        Assert.Equal("B", EmissionCalculations.Rate(9m, bounds)); Assert.Equal("A", EmissionCalculations.Rate(8.59m, bounds)); Assert.Equal("B", EmissionCalculations.Rate(8.6m, bounds));
        Assert.Equal("C", EmissionCalculations.Rate(9.4m, bounds)); Assert.Equal("D", EmissionCalculations.Rate(10.6m, bounds)); Assert.Equal("E", EmissionCalculations.Rate(11.8m, bounds));
    }

    [Fact]
    public void Cii_of_a_bulk_carrier_uses_the_reference_line_the_reduction_factor_and_the_dd_vector()
    {
        // 81,000 DWT: reference 4745 × 81000^-0.622 = 4.1991; 2026 Z = 11 % gives 3.7372; 5,500 t HFO over 60,000 nm gives 3.5241, rating C.
        var cii = EmissionCalculations.Cii(Bulker, 2026, [Leg(null, 60000, null, ("HFO", 5500))], Fuels, Reference, Reduction, []);
        Assert.Equal(EmissionCalculations.Applicable, cii.Applicability);
        Assert.Equal(4.1991m, cii.Reference.Value); Assert.Equal(11m, cii.ReductionFactor.Value); Assert.Equal(3.7372m, cii.Required.Value); Assert.Equal(3.5241m, cii.Attained.Value);
        Assert.Equal([3.2140m, 3.5130m, 3.9614m, 4.4099m], cii.Boundaries!); Assert.Equal("C", cii.Rating); Assert.Equal(81000m, cii.Capacity); Assert.Equal("DWT", cii.Metric);
        // Above 279,000 DWT the capacity is capped.
        Assert.Equal(279000m, EmissionCalculations.Cii(Bulker with { Deadweight = 300000 }, 2026, [Leg(null, 1, null, ("HFO", 1))], Fuels, Reference, Reduction, []).Capacity);
        // 2027 reads the factor of MEPC.400(83).
        Assert.Equal(13.625m, EmissionCalculations.Cii(Bulker, 2027, [], Fuels, Reference, Reduction, []).ReductionFactor.Value);
    }

    [Theory]
    [InlineData("TUG", "TUG", "6000", "TUG_NOT_CII_SHIP_TYPE")]
    [InlineData("TUG", "BULK_CARRIER", "6000", "TUG_NOT_CII_SHIP_TYPE")]
    [InlineData("SHIP", "BULK_CARRIER", "4999", "BELOW_5000_GT")]
    [InlineData("SHIP", "OFFSHORE_SUPPORT", "8000", "SHIP_TYPE_NOT_RATED")]
    public void A_tug_a_small_ship_or_an_unrated_type_is_not_applicable_with_its_reason(string kind, string type, string gt, string reason)
    {
        var cii = EmissionCalculations.Cii(new(kind, type, decimal.Parse(gt), 9000), 2026, [Leg(null, 100, null, ("MDO_MGO", 2))], Fuels, Reference, Reduction, []);
        Assert.Equal(EmissionCalculations.NotApplicable, cii.Applicability); Assert.Equal([reason], cii.ApplicabilityReasons);
        Assert.Null(cii.Rating); Assert.Equal(EmissionCalculations.NotApplicable, cii.Attained.State); Assert.Null(cii.Attained.Value);
    }

    [Fact]
    public void Missing_data_or_a_missing_approved_set_is_unknown_never_zero()
    {
        var unknownGt = EmissionCalculations.Cii(Bulker with { GrossTonnage = null }, 2026, [], Fuels, Reference, Reduction, []);
        Assert.Equal(EmissionCalculations.Unknown, unknownGt.Applicability); Assert.Equal(["GT_UNKNOWN"], unknownGt.ApplicabilityReasons);
        var noMass = EmissionCalculations.Cii(Bulker, 2026, [Leg(null, 100, null, ("HFO", null))], Fuels, Reference, Reduction, []);
        Assert.Equal(EmissionCalculations.Unknown, noMass.Attained.State); Assert.Null(noMass.Attained.Value); Assert.Contains("FUEL_MASS_UNKNOWN", noMass.Attained.Reasons); Assert.Null(noMass.Rating);
        var noSet = EmissionCalculations.Cii(Bulker, 2026, [Leg(null, 100, null, ("HFO", 10))], null, null, null, []);
        Assert.Contains("NO_APPROVED_FUEL_FACTORS", noSet.Attained.Reasons); Assert.Contains("NO_APPROVED_CII_REFERENCE", noSet.Reasons); Assert.Contains("NO_APPROVED_REDUCTION_FACTORS", noSet.ReductionFactor.Reasons);
        var gap = EmissionCalculations.Totals([Leg(null, 100, 10, ("HFO", 10))], Fuels, ["COVERAGE_GAP"]);
        Assert.Equal(EmissionCalculations.Unknown, gap.Co2.State); Assert.Equal(EmissionCalculations.Unknown, gap.Fuels[0].Mass.State);
        Assert.Equal(["NO_REPORTS"], EmissionCalculations.Totals([], Fuels, []).Co2.Reasons);
        Assert.Equal(["NO_TRANSPORT_WORK"], EmissionCalculations.Eeoi([Leg(null, 300, 0, ("HFO", 1))], Fuels, []).Reasons);
    }

    [Fact]
    public void Eu_ets_counts_half_of_extra_eu_voyages_the_year_share_and_from_2026_methane_and_nitrous_oxide()
    {
        // 2025: 1,000 t HFO on a voyage to a third country: 3,114 t CO2 × 50 % = 1,557 t in scope; 70 % to surrender = 1,089.9 t.
        var y2025 = EmissionCalculations.Ets(Bulker, 2025, [Leg(EmissionReportPolicy.ExtraEu, 100, 1, ("HFO", 1000))], Fuels, Ets, []);
        Assert.Equal(1557m, y2025.Emissions.Value); Assert.Equal(70m, y2025.SurrenderShare.Value); Assert.Equal(1089.9m, y2025.Surrender.Value); Assert.False(y2025.NonCo2Included);
        // 2026: intra-EU, CO2e with the MRV potentials (CH4 28, N2O 265): 3.114 + 0.00005 × 28 + 0.00018 × 265 = 3.1631 t per t; 100 %.
        var y2026 = EmissionCalculations.Ets(Bulker, 2026, [Leg(EmissionReportPolicy.IntraEu, 100, 1, ("HFO", 1000)), Leg(EmissionReportPolicy.NonEu, 100, 1, ("HFO", 500))], Fuels, Ets, []);
        Assert.Equal(3163.1m, y2026.Emissions.Value); Assert.Equal(3163.1m, y2026.Surrender.Value); Assert.True(y2026.NonCo2Included);
        var unknownScope = EmissionCalculations.Ets(Bulker, 2026, [Leg(null, 100, 1, ("HFO", 1000))], Fuels, Ets, []);
        Assert.Equal(EmissionCalculations.Unknown, unknownScope.Emissions.State); Assert.Contains("SCOPE_UNKNOWN", unknownScope.Emissions.Reasons);
        var tug = EmissionCalculations.Ets(new("TUG", "TUG", 400, null), 2026, [], Fuels, Ets, []);
        Assert.Equal(EmissionCalculations.NotApplicable, tug.Applicability); Assert.Equal(["NOT_CARGO_OR_PASSENGER_SHIP"], tug.ApplicabilityReasons);
        // Offshore ships of 5,000 GT and above enter the EU ETS in 2027 (Directive 2003/87/EC Art. 3ga as amended).
        Assert.Equal(EmissionCalculations.NotApplicable, EmissionCalculations.EuApplies(new("SHIP", "OFFSHORE_SUPPORT", 6000, null), 2026, true).State);
        Assert.Equal(EmissionCalculations.Applicable, EmissionCalculations.EuApplies(new("SHIP", "OFFSHORE_SUPPORT", 6000, null), 2027, true).State);
    }

    [Fact]
    public void FuelEu_intensities_match_the_default_values_of_Annex_II_and_the_penalty_of_Annex_IV()
    {
        decimal I(string fuel) => decimal.Round(EmissionCalculations.Intensity(Fuels.Fuels.Single(f => f.Fuel == fuel), 25, 298)!.Value, 3);
        // Well-to-wake: HFO 91.744, MDO/MGO 90.767, LNG Otto dual fuel medium speed (slip 3.1 %) 89.203 gCO2e/MJ.
        Assert.Equal(91.744m, I("HFO")); Assert.Equal(90.767m, I("MDO_MGO")); Assert.Equal(89.203m, I("LNG"));
        // 2025: 1,000 t HFO intra-EU: 40,500,000 MJ; target 91.16 × 0.98 = 89.3368; balance (89.3368 − 91.7442) × 40,500,000 = −97,499,700 gCO2e;
        // penalty 97,499,700 / (91.7442 × 41,000) × 2,400 = EUR 62,208.83.
        var r = EmissionCalculations.FuelEu(Bulker, 2025, [Leg(EmissionReportPolicy.IntraEu, 100, 1, ("HFO", 1000))], Fuels, FuelEu, []);
        Assert.Equal(40500000m, r.Energy.Value); Assert.Equal(91.7442m, r.Intensity.Value); Assert.Equal(89.3368m, r.Target.Value); Assert.Equal(-97499700m, r.Balance.Value); Assert.Equal(62208.83m, r.Penalty.Value);
        // Half of the energy of a voyage to a third country; a surplus has no penalty.
        var lng = EmissionCalculations.FuelEu(Bulker, 2025, [Leg(EmissionReportPolicy.ExtraEu, 100, 1, ("LNG", 1000))], Fuels, FuelEu, []);
        Assert.Equal(24550000m, lng.Energy.Value); Assert.True(lng.Balance.Value > 0); Assert.Equal(0m, lng.Penalty.Value);
        // 2030 reads the 6 % step; no approved set is UNKNOWN.
        Assert.Equal(85.6904m, EmissionCalculations.FuelEu(Bulker, 2031, [], Fuels, FuelEu, []).Target.Value);
        Assert.Contains("NO_APPROVED_FUELEU_SET", EmissionCalculations.FuelEu(Bulker, 2025, [Leg(EmissionReportPolicy.IntraEu, 1, 1, ("HFO", 1))], Fuels, null, []).Intensity.Reasons);
    }
}
