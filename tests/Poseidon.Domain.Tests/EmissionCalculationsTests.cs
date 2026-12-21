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
    // ---- QA findings (NP-05) ------------------------------------------------------------------------------------------------------------------
    private static EmissionLeg Span(DateTimeOffset from, DateTimeOffset to, bool verified = true, string scope = "INTRA_EU_VOYAGE", string fuel = "HFO") =>
        new(Guid.NewGuid(), verified, from, to, scope, 1000, 5000, [new(fuel, 100)]);
    private static EmissionYear Year(int year, DateTimeOffset now, params EmissionLeg[] legs) =>
        EmissionCalculations.Year(Bulker, year, legs, EmissionReportPolicy.Covered(year, legs, now), Fuels, Reference, Reduction, Ets, FuelEu);
    private static readonly DateTimeOffset Y2025 = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), Later = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_finished_year_with_only_its_first_quarter_reported_is_unknown_with_a_coverage_gap()
    {
        // The QA example: 2025, one report 01.01-31.03. The tail 31.03-31.12 is a gap; CII, ETS and FuelEU say UNKNOWN with COVERAGE_GAP.
        var year = Year(2025, Later, Span(Y2025, new(2025, 4, 1, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal(EmissionCalculations.Unknown, year.Finality); Assert.Contains(EmissionCalculations.CoverageGap, year.FinalityReasons);
        Assert.Null(year.Cii.Rating); Assert.Equal(EmissionCalculations.Unknown, year.Cii.Attained.State); Assert.Contains("COVERAGE_GAP", year.Cii.Attained.Reasons);
        Assert.Equal(EmissionCalculations.Unknown, year.Ets.Emissions.State); Assert.Contains("COVERAGE_GAP", year.Ets.Emissions.Reasons);
        Assert.Equal(EmissionCalculations.Unknown, year.FuelEu.Balance.State); Assert.Contains("COVERAGE_GAP", year.FuelEu.Balance.Reasons);
        var covered = EmissionReportPolicy.Covered(2025, [Span(Y2025, new(2025, 4, 1, 0, 0, 0, TimeSpan.Zero))], Later);
        Assert.True(covered.Finished); Assert.Null(covered.Tail); Assert.Equal((new DateTimeOffset(2025, 4, 1, 0, 0, 0, TimeSpan.Zero), Y2025.AddYears(1)), Assert.Single(covered.Gaps));
    }

    [Fact]
    public void A_gap_at_the_start_or_between_reports_of_a_finished_year_is_unknown_too()
    {
        var late = Year(2025, Later, Span(Y2025.AddDays(3), Y2025.AddYears(1)));
        var between = Year(2025, Later, Span(Y2025, Y2025.AddDays(100)), Span(Y2025.AddDays(101), Y2025.AddYears(1)));
        Assert.All(new[] { late, between }, y => { Assert.Equal(EmissionCalculations.Unknown, y.Finality); Assert.Null(y.Cii.Rating); Assert.Equal(EmissionCalculations.Unknown, y.Ets.Emissions.State); });
    }

    [Fact]
    public void The_current_year_is_provisional_year_to_date_and_never_rated()
    {
        var now = new DateTimeOffset(2025, 7, 1, 0, 0, 0, TimeSpan.Zero);
        var year = Year(2025, now, Span(Y2025, now.AddDays(-2)));
        var covered = EmissionReportPolicy.Covered(2025, [Span(Y2025, now.AddDays(-2))], now);
        Assert.False(covered.Finished); Assert.Empty(covered.Gaps); Assert.NotNull(covered.Tail);
        Assert.Equal(EmissionCalculations.Provisional, year.Finality); Assert.Contains(EmissionCalculations.YearToDate, year.FinalityReasons);
        Assert.Null(year.Cii.Rating); Assert.Contains("RATING_NEEDS_FINAL_YEAR", year.Cii.Reasons);
        Assert.Equal(EmissionCalculations.Provisional, year.Cii.Attained.State); Assert.NotNull(year.Cii.Attained.Value);
        Assert.Equal(EmissionCalculations.Provisional, year.Ets.Emissions.State); Assert.Equal(EmissionCalculations.Provisional, year.Totals.Co2.State);
        // What comes from the approved sets is not provisional.
        Assert.Equal(EmissionCalculations.Known, year.Cii.Required.State);
    }

    [Fact]
    public void A_finished_year_is_final_and_rated_only_when_every_report_is_verified()
    {
        var submitted = Year(2025, Later, Span(Y2025, Y2025.AddDays(200)), Span(Y2025.AddDays(200), Y2025.AddYears(1), verified: false));
        Assert.Equal(EmissionCalculations.Provisional, submitted.Finality); Assert.Equal([EmissionCalculations.UnverifiedReports], submitted.FinalityReasons);
        Assert.Null(submitted.Cii.Rating); Assert.Equal(EmissionCalculations.Provisional, submitted.FuelEu.Intensity.State);
        var final = Year(2025, Later, Span(Y2025, Y2025.AddYears(1)));
        Assert.Equal(EmissionCalculations.Final, final.Finality); Assert.NotNull(final.Cii.Rating); Assert.Equal(EmissionCalculations.Known, final.Cii.Attained.State);
    }

    [Fact]
    public void From_2026_the_ets_co2e_of_lng_counts_the_methane_slip_or_is_unknown_without_an_approved_slip()
    {
        var lng = Span(Jan, Jan.AddDays(1), fuel: "LNG");
        var noSlip = Fuels with { Fuels = [.. Fuels.Fuels.Select(f => f.Fuel == "LNG" ? f with { Slip = null } : f)] };
        var unknown = EmissionCalculations.Ets(Bulker, 2026, [lng], noSlip, Ets, []);
        Assert.Equal(EmissionCalculations.Unknown, unknown.Emissions.State); Assert.Contains("METHANE_SLIP_FACTOR_MISSING", unknown.Emissions.Reasons);
        // 100 t LNG, slip 3.1 %: (1 - 0.031) × (2.750 + 0 × 28 + 0.00011 × 265) + 0.031 × 28 = 3.559 t CO2e per t; 100 % intra-EU, 2026 share 100 %.
        var with = EmissionCalculations.Ets(Bulker, 2026, [lng], Fuels, Ets, []);
        Assert.Equal(Math.Round(100m * ((1 - 0.031m) * (2.750m + 0.00011m * 265m) + 0.031m * 28m), 1), Math.Round(with.Emissions.Value!.Value, 1));
        // Before 2026 only CO2 counts, so no slip is needed.
        Assert.Equal(EmissionCalculations.Known, EmissionCalculations.Ets(Bulker, 2025, [lng], noSlip, Ets, []).Emissions.State);
    }

    [Theory]
    [InlineData("HIGH_SPEED_CRAFT")]
    [InlineData("HSC")]
    [InlineData("HIGH_SPEED_PASSENGER_CRAFT")]
    public void A_high_speed_craft_reaches_its_reference_line(string type)
    {
        Assert.Equal("HIGH_SPEED_CRAFT", EmissionCalculations.CiiType(type));
        // QA re-check (NP-05): the registry name passes the applicability synonyms first.
        Assert.Equal("HIGH_SPEED_CRAFT", EmissionApplicability.NormalizeShipType(type));
    }

    [Fact]
    public void The_lng_carrier_line_below_65000_dwt_is_left_for_the_approver()
    {
        var band = Reference.Bands.Single(b => b.ShipType == "LNG_CARRIER" && b.To == 65000);
        Assert.Null(band.A); Assert.Contains(Reference.Sources, s => s.Key == "INTERTANKO82"); Assert.Contains("14479E10", Reference.Note);
        Assert.Contains("band_values", EmissionFactorPolicy.Missing(EmissionFactorPolicy.CiiReference, Reference));
    }

    [Fact]
    public void The_second_person_is_a_linked_person_and_never_any_account_of_the_writer()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), person = Guid.NewGuid(), other = Guid.NewGuid();
        // A and B are two accounts of one person: B never decides about the work of A.
        Assert.Equal("separation_of_duties", EmissionSecondPerson.Check(b, true, [person], new Dictionary<Guid, Guid[]> { [a] = [person] }));
        Assert.Equal("separation_of_duties", EmissionSecondPerson.Check(a, true, [person], new Dictionary<Guid, Guid[]> { [a] = [person] }));
        // The decider has no link, or a writer has none.
        Assert.Equal("person_link_required_to_decide", EmissionSecondPerson.Check(b, false, [], new Dictionary<Guid, Guid[]> { [a] = [person] }));
        Assert.Equal("writer_person_link_required", EmissionSecondPerson.Check(b, true, [other], new Dictionary<Guid, Guid[]> { [a] = [] }));
        // Linked to different persons: allowed. An ended earlier link of the decider to the writer's person still counts.
        Assert.Null(EmissionSecondPerson.Check(b, true, [other], new Dictionary<Guid, Guid[]> { [a] = [person] }));
        Assert.Equal("separation_of_duties", EmissionSecondPerson.Check(b, true, [other, person], new Dictionary<Guid, Guid[]> { [a] = [person] }));
    }
}
