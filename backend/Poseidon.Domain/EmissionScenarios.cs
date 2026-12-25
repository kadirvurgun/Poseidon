using System.Globalization;

namespace Poseidon.Domain;

// RAD-013 / RAD-014 (PO 10.12.2026 L206–L226, "Environmental Compliance Intelligence"): the commercial side of the figures of NP-05.
// A scenario reads the same approved sets and the same counted reports as the summary, then
//  - prices the EU ETS surrender with an EUA price the user types (an assumption, never stored as a market fact),
//  - adds the FuelEU penalty of the approved set,
//  - replaces a share of one fuel with another at the same energy (LCV of the approved fuel set) and computes the year again,
//  - splits each cost between owner and charterer by the contract shares the user types.
// It is decision support: no figure is a verified report, a surrender, a pooling decision or a charter-party interpretation. A missing input stays
// UNKNOWN with its reason; nothing is filled with zero. Fuel prices are not part of it (FUEL_COST_NOT_INCLUDED).
public sealed record EmissionFuelSwitch(string From, string To, decimal Percent);
public sealed record EmissionScenarioInput(EmissionFuelSwitch[] Switches, decimal? EuaPriceEur, decimal? ChartererEtsPct, decimal? ChartererFuelEuPct);
public sealed record EmissionCostFigures(EmissionFigure EtsSurrender, EmissionFigure EtsCost, EmissionFigure FuelEuIntensity, EmissionFigure FuelEuBalance, EmissionFigure FuelEuPenalty,
    EmissionFigure Total, EmissionFigure Co2, EmissionFigure CiiAttained, string? CiiRating);
public sealed record EmissionCostDelta(EmissionFigure EtsCost, EmissionFigure FuelEuPenalty, EmissionFigure Total, EmissionFigure Co2, EmissionFigure FuelEuBalance);
public sealed record EmissionAllocation(EmissionFigure OwnerEts, EmissionFigure ChartererEts, EmissionFigure OwnerFuelEu, EmissionFigure ChartererFuelEu, EmissionFigure OwnerTotal, EmissionFigure ChartererTotal);
public sealed record EmissionScenarioResult(EmissionCostFigures Baseline, EmissionCostFigures Scenario, EmissionCostDelta Delta, EmissionAllocation BaselineAllocation,
    EmissionAllocation ScenarioAllocation, string[] Hints, string[] Assumptions);

public static class EmissionScenarios
{
    public const int MaxSwitches = 5;
    public const decimal MaxEuaPrice = 1000m;
    public const string PriceNotGiven = "EUA_PRICE_NOT_GIVEN", ShareNotGiven = "CONTRACT_SHARE_NOT_GIVEN", LcvMissing = "SCENARIO_FUEL_LCV_MISSING", NoEuRegime = "NO_EU_REGIME_APPLIES";
    public const string FuelCostNotIncluded = "FUEL_COST_NOT_INCLUDED", PriceAssumed = "EUA_PRICE_ASSUMED", EnergyEquivalent = "FUEL_SWITCH_ENERGY_EQUIVALENT", ShareAssumed = "CONTRACT_SHARE_ASSUMED",
        NoSwitch = "NO_FUEL_SWITCH";
    public const string Surplus = "FUELEU_SURPLUS_MAY_BE_BANKED", Deficit = "FUELEU_DEFICIT_POOLING_OR_BORROWING_MAY_APPLY", Lowers = "SCENARIO_LOWERS_COST", Raises = "SCENARIO_RAISES_COST",
        Same = "SCENARIO_SAME_COST", ImprovesCii = "SCENARIO_IMPROVES_CII_RATING", WorsensCii = "SCENARIO_WORSENS_CII_RATING", NoContract = "NO_CONTRACT_SHARE_GIVEN", CostUnknown = "COST_COMPARISON_UNKNOWN";

    // switches: "FROM>TO:PERCENT" separated by commas, e.g. "HFO>LNG:20,MDO_MGO>METHANOL:10". Returns the invalid query keys; none means the input is usable.
    public static (EmissionScenarioInput Input, string[] Invalid) Parse(string? switches, string? euaPrice, string? chartererEts, string? chartererFuelEu)
    {
        var invalid = new List<string>(); var list = new List<EmissionFuelSwitch>();
        if (!string.IsNullOrWhiteSpace(switches))
        {
            var parts = switches.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length > MaxSwitches) invalid.Add("switches");
            foreach (var p in parts)
            {
                var arrow = p.IndexOf('>'); var colon = p.LastIndexOf(':');
                if (arrow <= 0 || colon <= arrow + 1 || !Decimal(p[(colon + 1)..], out var pct) || pct <= 0 || pct > 100) { invalid.Add("switches"); continue; }
                var from = p[..arrow]; var to = p[(arrow + 1)..colon];
                if (!EmissionFactorPolicy.Fuels.Contains(from) || !EmissionFactorPolicy.Fuels.Contains(to) || from == to || list.Any(s => s.From == from)) { invalid.Add("switches"); continue; }
                list.Add(new(from, to, pct));
            }
        }
        decimal? price = null, ets = null, fuelEu = null;
        if (!string.IsNullOrWhiteSpace(euaPrice)) { if (Decimal(euaPrice, out var v) && v >= 0 && v <= MaxEuaPrice) price = v; else invalid.Add("euaPrice"); }
        if (!string.IsNullOrWhiteSpace(chartererEts)) { if (Decimal(chartererEts, out var v) && v >= 0 && v <= 100) ets = v; else invalid.Add("chartererEts"); }
        if (!string.IsNullOrWhiteSpace(chartererFuelEu)) { if (Decimal(chartererFuelEu, out var v) && v >= 0 && v <= 100) fuelEu = v; else invalid.Add("chartererFuelEu"); }
        return (new([.. list], price, ets, fuelEu), [.. invalid.Distinct().Order(StringComparer.Ordinal)]);
    }

    private static bool Decimal(string s, out decimal v) => decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out v) && decimal.Round(v, 4) == v;

    // Energy-equivalent replacement: Percent of the mass of From in every leg becomes To with the same energy (mass × LCV_from / LCV_to).
    // Each switch reads the masses of the reports, so "A>B" and "B>C" do not chain. A mass that is not known stays unknown.
    public static (EmissionLeg[] Legs, string[] Reasons) Switch(IReadOnlyCollection<EmissionLeg> legs, EmissionFactorContent? fuels, EmissionFuelSwitch[] switches)
    {
        if (switches.Length == 0) return ([.. legs], []);
        var reasons = new List<string>();
        decimal? Lcv(string fuel) => fuels?.Fuels.SingleOrDefault(f => f.Fuel == fuel)?.Lcv is { } l and > 0 ? l : null;
        foreach (var s in switches)
            foreach (var fuel in new[] { s.From, s.To }) if (Lcv(fuel) == null) reasons.Add($"{LcvMissing}:{fuel}");
        if (reasons.Count > 0) return ([.. legs], [.. reasons.Distinct().Order(StringComparer.Ordinal)]);
        var result = legs.Select(l =>
        {
            var masses = l.Fuels.ToList();
            foreach (var s in switches)
            {
                var ratio = Lcv(s.From)!.Value / Lcv(s.To)!.Value;
                // Only the entries of the report (the first ones) are read; the appended replacements are never switched again.
                for (var i = 0; i < l.Fuels.Length; i++)
                {
                    if (l.Fuels[i].Fuel != s.From || l.Fuels[i].Mass is not { } mass) continue;
                    var moved = mass * s.Percent / 100m;
                    masses[i] = masses[i] with { Mass = masses[i].Mass - moved };
                    masses.Add(new(s.To, moved * ratio));
                }
            }
            return l with { Fuels = [.. masses] };
        }).ToArray();
        return (result, []);
    }

    public static EmissionScenarioResult Run(EmissionVesselFacts v, int year, IReadOnlyCollection<EmissionLeg> legs, EmissionReportPolicy.Coverage coverage, EmissionFactorContent? fuels,
        EmissionFactorContent? reference, EmissionFactorContent? reduction, EmissionFactorContent? ets, EmissionFactorContent? fuelEu, EmissionScenarioInput input)
    {
        var baseYear = EmissionCalculations.Year(v, year, legs, coverage, fuels, reference, reduction, ets, fuelEu);
        var baseline = Costs(baseYear, input.EuaPriceEur, []);
        var (switched, switchGaps) = Switch(legs, fuels, input.Switches);
        var scenario = input.Switches.Length == 0 ? baseline : Costs(EmissionCalculations.Year(v, year, switched, coverage, fuels, reference, reduction, ets, fuelEu), input.EuaPriceEur, switchGaps);
        var delta = new EmissionCostDelta(Minus(scenario.EtsCost, baseline.EtsCost), Minus(scenario.FuelEuPenalty, baseline.FuelEuPenalty), Minus(scenario.Total, baseline.Total),
            Minus(scenario.Co2, baseline.Co2), Minus(scenario.FuelEuBalance, baseline.FuelEuBalance));
        var hints = new List<string>();
        var balance = (input.Switches.Length == 0 ? baseline : scenario).FuelEuBalance;
        if (balance.Value is { } b && balance.State != EmissionCalculations.Unknown) hints.Add(b > 0 ? Surplus : b < 0 ? Deficit : Same);
        if (input.Switches.Length > 0)
        {
            hints.Add(delta.Total.Value is { } d ? d < 0 ? Lowers : d > 0 ? Raises : Same : CostUnknown);
            if (baseline.CiiRating is { } r0 && scenario.CiiRating is { } r1 && r0 != r1) hints.Add(string.CompareOrdinal(r1, r0) < 0 ? ImprovesCii : WorsensCii);
        }
        if (input.ChartererEtsPct == null && input.ChartererFuelEuPct == null) hints.Add(NoContract);
        var assumptions = new List<string> { FuelCostNotIncluded };
        if (input.EuaPriceEur != null) assumptions.Add(PriceAssumed);
        assumptions.Add(input.Switches.Length > 0 ? EnergyEquivalent : NoSwitch);
        if (input.ChartererEtsPct != null || input.ChartererFuelEuPct != null) assumptions.Add(ShareAssumed);
        return new(baseline, scenario, delta, Allocate(baseline, input), Allocate(scenario, input), [.. hints.Distinct()], [.. assumptions]);
    }

    private static EmissionCostFigures Costs(EmissionYear y, decimal? price, string[] extraGaps)
    {
        EmissionFigure G(EmissionFigure f) => extraGaps.Length == 0 || f.State == EmissionCalculations.NotApplicable ? f : EmissionFigure.Gap([.. f.Reasons, .. extraGaps]);
        var surrender = G(y.Ets.Surrender);
        var etsCost = surrender.State == EmissionCalculations.NotApplicable ? surrender : price is not { } p ? EmissionFigure.Gap([.. surrender.Reasons, PriceNotGiven])
            : surrender.Value is { } s ? Like(surrender, Round(s * p)) : EmissionFigure.Gap(surrender.Reasons);
        var penalty = G(y.FuelEu.Penalty);
        var total = Sum(etsCost, penalty);
        return new(surrender, etsCost, G(y.FuelEu.Intensity), G(y.FuelEu.Balance), penalty, total, G(y.Totals.Co2), G(y.Cii.Attained), extraGaps.Length > 0 ? null : y.Cii.Rating);
    }

    private static EmissionAllocation Allocate(EmissionCostFigures c, EmissionScenarioInput input)
    {
        (EmissionFigure Owner, EmissionFigure Charterer) Split(EmissionFigure cost, decimal? pct)
        {
            if (cost.State == EmissionCalculations.NotApplicable) return (cost, cost);
            if (pct is not { } share) { var gap = EmissionFigure.Gap([.. cost.Reasons, ShareNotGiven]); return (gap, gap); }
            if (cost.Value is not { } value) return (cost, cost);
            var charterer = Round(value * share / 100m);
            return (Like(cost, value - charterer), Like(cost, charterer));
        }
        var (oe, ce) = Split(c.EtsCost, input.ChartererEtsPct); var (of, cf) = Split(c.FuelEuPenalty, input.ChartererFuelEuPct);
        return new(oe, ce, of, cf, Sum(oe, of), Sum(ce, cf));
    }

    // NOT_APPLICABLE counts as nothing to pay; both not applicable is NO_EU_REGIME_APPLIES; an unknown part makes the sum unknown.
    private static EmissionFigure Sum(EmissionFigure a, EmissionFigure b)
    {
        if (a.State == EmissionCalculations.NotApplicable && b.State == EmissionCalculations.NotApplicable) return EmissionFigure.None(NoEuRegime);
        if (a.State == EmissionCalculations.NotApplicable) return b;
        if (b.State == EmissionCalculations.NotApplicable) return a;
        if (a.Value is not { } x || b.Value is not { } y || a.State == EmissionCalculations.Unknown || b.State == EmissionCalculations.Unknown) return EmissionFigure.Gap([.. a.Reasons, .. b.Reasons]);
        return Worst(a, b, Round(x + y));
    }

    private static EmissionFigure Minus(EmissionFigure a, EmissionFigure b)
    {
        if (a.State == EmissionCalculations.NotApplicable && b.State == EmissionCalculations.NotApplicable) return a;
        if (a.Value is not { } x || b.Value is not { } y || a.State == EmissionCalculations.Unknown || b.State == EmissionCalculations.Unknown) return EmissionFigure.Gap([.. a.Reasons, .. b.Reasons]);
        return Worst(a, b, Round(x - y));
    }

    // A provisional input (year to date, unverified report) keeps the result provisional with the same reasons.
    private static EmissionFigure Like(EmissionFigure source, decimal value) => source.State == EmissionCalculations.Provisional ? new(EmissionCalculations.Provisional, value, source.Reasons) : EmissionFigure.Of(value);
    private static EmissionFigure Worst(EmissionFigure a, EmissionFigure b, decimal value) =>
        a.State == EmissionCalculations.Provisional || b.State == EmissionCalculations.Provisional
            ? new(EmissionCalculations.Provisional, value, [.. a.Reasons.Concat(b.Reasons).Distinct().Order(StringComparer.Ordinal)]) : EmissionFigure.Of(value);

    private static decimal Round(decimal v) => decimal.Round(v, 2, MidpointRounding.AwayFromZero);
}
