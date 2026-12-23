namespace Poseidon.Domain;

public sealed record EmissionFuelMass(string Fuel, decimal? Mass);
// One counted report: tonnes of fuel, nautical miles, tonnes of cargo. Null: not known.
public sealed record EmissionLeg(Guid Id, bool Verified, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Scope, decimal? DistanceNm, decimal? CargoTonnes, EmissionFuelMass[] Fuels);
// State KNOWN (Value set), UNKNOWN (Reasons say why) or NOT_APPLICABLE (Reasons say why). An UNKNOWN is never shown as a zero.
public sealed record EmissionFigure(string State, decimal? Value, string[] Reasons)
{
    public static EmissionFigure Of(decimal value) => new(EmissionCalculations.Known, value, []);
    public static EmissionFigure Gap(params string[] reasons) => new(EmissionCalculations.Unknown, null, [.. reasons.Distinct().Order(StringComparer.Ordinal)]);
    public static EmissionFigure None(string reason) => new(EmissionCalculations.NotApplicable, null, [reason]);
}
// The vessel facts the figures need, as the registry and the regulatory profile declare them (unverified). Kind SHIP or TUG.
public sealed record EmissionVesselFacts(string Kind, string? ShipType, decimal? GrossTonnage, decimal? Deadweight);
public sealed record CiiResult(string Applicability, string[] ApplicabilityReasons, EmissionFigure Attained, EmissionFigure Reference, EmissionFigure ReductionFactor, EmissionFigure Required,
    string? Rating, decimal[]? Boundaries, decimal? Capacity, string? Metric, string[] Reasons);
public sealed record EtsResult(string Applicability, string[] ApplicabilityReasons, EmissionFigure Emissions, EmissionFigure SurrenderShare, EmissionFigure Surrender, bool NonCo2Included);
public sealed record FuelEuResult(string Applicability, string[] ApplicabilityReasons, EmissionFigure Energy, EmissionFigure Intensity, EmissionFigure Target, EmissionFigure Balance, EmissionFigure Penalty);
public sealed record EmissionFuelTotal(string Fuel, EmissionFigure Mass);
public sealed record EmissionTotals(EmissionFuelTotal[] Fuels, EmissionFigure Co2, EmissionFigure Distance, EmissionFigure TransportWork);
// The figures of one year with their finality: FINAL only for a finished year without a gap whose counted reports are all verified; PROVISIONAL for the current
// year (year to date) or when a counted report is only submitted; UNKNOWN when the year has a gap. A CII rating is given only to FINAL figures.
public sealed record EmissionYear(EmissionTotals Totals, CiiResult Cii, EmissionFigure Eeoi, EtsResult Ets, FuelEuResult FuelEu, string Finality, string[] FinalityReasons);

// NP-05. The arithmetic of the figures, with the numbers of the approved company sets only. Simplifications (named in the result and the phase report):
// no CII correction factors or voyage adjustments (MEPC.355(78)), no FuelEU RFNBO multiplier, wind reward, shore power, pooling or banking, no EU ETS
// offshore or ice-class derogations. Every figure says UNKNOWN when one of its inputs is missing.
public static class EmissionCalculations
{
    public const string Known = "KNOWN", Unknown = "UNKNOWN", NotApplicable = "NOT_APPLICABLE", Applicable = "APPLICABLE", Provisional = "PROVISIONAL", Final = "FINAL";
    public const string CoverageGap = "COVERAGE_GAP", YearToDate = "YEAR_TO_DATE", UnverifiedReports = "UNVERIFIED_REPORTS";

    // QA (NP-05): one entry point for the year. A gap anywhere in a finished year (start, between, end) makes every report-based figure UNKNOWN with
    // COVERAGE_GAP; the current year gives year-to-date figures that are PROVISIONAL; a submitted but unverified report makes them PROVISIONAL too.
    public static EmissionYear Year(EmissionVesselFacts v, int year, IReadOnlyCollection<EmissionLeg> legs, EmissionReportPolicy.Coverage coverage, EmissionFactorContent? fuels,
        EmissionFactorContent? reference, EmissionFactorContent? reduction, EmissionFactorContent? ets, EmissionFactorContent? fuelEu)
    {
        string[] gaps = coverage.Gaps.Length > 0 ? [CoverageGap] : [];
        var provisional = new List<string>(); if (!coverage.Finished) provisional.Add(YearToDate); if (legs.Any(l => !l.Verified)) provisional.Add(UnverifiedReports);
        var totals = Totals(legs, fuels, gaps); var cii = Cii(v, year, legs, fuels, reference, reduction, gaps); var eeoi = Eeoi(legs, fuels, gaps);
        var e = Ets(v, year, legs, fuels, ets, gaps); var f = FuelEu(v, year, legs, fuels, fuelEu, gaps);
        var finality = gaps.Length > 0 ? Unknown : provisional.Count > 0 ? Provisional : Final;
        if (provisional.Count == 0) return new(totals, cii, eeoi, e, f, finality, [.. gaps]);
        string[] why = [.. provisional];
        EmissionFigure P(EmissionFigure x) => x.State == Known ? new(Provisional, x.Value, why) : x;
        totals = new([.. totals.Fuels.Select(x => x with { Mass = P(x.Mass) })], P(totals.Co2), P(totals.Distance), P(totals.TransportWork));
        // Reference, reduction factor, required value and boundaries come from the approved sets, not from the reports: they stay as they are.
        cii = cii with { Attained = P(cii.Attained), Rating = null, Reasons = cii.Applicability == Applicable && cii.Attained.State == Known ? [.. cii.Reasons.Append("RATING_NEEDS_FINAL_YEAR").Distinct().Order(StringComparer.Ordinal)] : cii.Reasons };
        e = e with { Emissions = P(e.Emissions), Surrender = P(e.Surrender) };
        f = f with { Energy = P(f.Energy), Intensity = P(f.Intensity), Balance = P(f.Balance), Penalty = P(f.Penalty) };
        return new(totals, cii, P(eeoi), e, f, finality, [.. gaps, .. why]);
    }
    private const decimal Grams = 1_000_000m;

    // ---- Applicability ------------------------------------------------------------------------------------------------------------------------
    // MARPOL Annex VI Reg. 28.1: ships of 5,000 GT and above of the types listed in Reg. 2.2 (the types of MEPC.353(78) Table 1). A tug is none of them.
    public static string? CiiType(string? shipType) => shipType switch
    {
        "OIL_TANKER" or "CHEMICAL_TANKER" or "TANKER" => "TANKER",
        // QA (NP-05): the registry names it HSC or HIGH_SPEED_PASSENGER_CRAFT as well; MEPC.353(78) rates the SOLAS chapter X ro-ro passenger craft.
        "HSC" or "HIGH_SPEED_PASSENGER_CRAFT" or "HIGH_SPEED_CRAFT" => "HIGH_SPEED_CRAFT",
        { } t when EmissionFactorPolicy.CiiShipTypes.Contains(t) => t,
        _ => null
    };
    public static (string State, string[] Reasons) CiiApplies(EmissionVesselFacts v)
    {
        if (v.Kind == "TUG") return (NotApplicable, ["TUG_NOT_CII_SHIP_TYPE"]);
        if (v.ShipType == null) return (Unknown, ["SHIP_TYPE_UNKNOWN"]);
        if (CiiType(v.ShipType) == null) return (NotApplicable, ["SHIP_TYPE_NOT_RATED"]);
        if (v.GrossTonnage == null) return (Unknown, ["GT_UNKNOWN"]);
        return v.GrossTonnage < 5000 ? (NotApplicable, ["BELOW_5000_GT"]) : (Applicable, []);
    }
    // Directive 2003/87/EC Art. 3ga / Regulation (EU) 2023/1805 Art. 2: ships of 5,000 GT and above transporting cargo or passengers; offshore ships of 5,000 GT
    // and above in the EU ETS from 2027. A tug transports neither.
    private static readonly string[] CargoPassenger = [.. EmissionApplicability.ShipTypeSynonyms.Values.Distinct().Where(t => t is not ("TUG" or "OFFSHORE_SUPPORT" or "FISHING_VESSEL" or "DREDGER" or "RESEARCH_VESSEL" or "YACHT"))];
    public static (string State, string[] Reasons) EuApplies(EmissionVesselFacts v, int year, bool ets)
    {
        if (v.Kind == "TUG") return (NotApplicable, ["NOT_CARGO_OR_PASSENGER_SHIP"]);
        if (v.ShipType == null) return (Unknown, ["SHIP_TYPE_UNKNOWN"]);
        var offshore = ets && year >= 2027 && v.ShipType == "OFFSHORE_SUPPORT";
        if (!CargoPassenger.Contains(v.ShipType) && !offshore) return (NotApplicable, ["NOT_CARGO_OR_PASSENGER_SHIP"]);
        if (v.GrossTonnage == null) return (Unknown, ["GT_UNKNOWN"]);
        return v.GrossTonnage < 5000 ? (NotApplicable, ["BELOW_5000_GT"]) : (Applicable, []);
    }

    // ---- Factors ------------------------------------------------------------------------------------------------------------------------------
    private static EmissionFuelFactor? Factor(EmissionFactorContent? fuels, string fuel) => fuels?.Fuels.SingleOrDefault(f => f.Fuel == fuel);
    private static decimal? Parameter(EmissionFactorContent? set, string key) => set?.Parameters.SingleOrDefault(p => p.Key == key)?.Value;
    // The value of a year; stepped: the latest listed year at or before it (a value applies until the next listed one).
    public static decimal? YearValue(EmissionFactorContent? set, int year, bool stepped) =>
        set == null ? null : stepped ? set.Years.Where(y => y.Year <= year).OrderByDescending(y => y.Year).FirstOrDefault()?.Value : set.Years.SingleOrDefault(y => y.Year == year)?.Value;
    private static decimal ScopeShare(EmissionFactorContent set, string scope) => scope switch
    {
        EmissionReportPolicy.IntraEu => Parameter(set, EmissionFactorPolicy.IntraEu)!.Value,
        EmissionReportPolicy.ExtraEu => Parameter(set, EmissionFactorPolicy.ExtraEu)!.Value,
        EmissionReportPolicy.EuBerth => Parameter(set, EmissionFactorPolicy.Berth)!.Value,
        _ => 0m
    } / 100m;

    // Tonnes of CO2 of one leg: Σ FC_j × CF_j (MEPC.352(78) 4.1). Null with the reasons when a mass or a factor is missing.
    private static decimal? Co2(EmissionLeg l, EmissionFactorContent? fuels, List<string> reasons)
    {
        decimal sum = 0; var ok = true;
        foreach (var f in l.Fuels)
        {
            if (f.Mass == null) { reasons.Add("FUEL_MASS_UNKNOWN"); ok = false; continue; }
            if (Factor(fuels, f.Fuel)?.CfCo2 is not { } cf) { reasons.Add(fuels == null ? "NO_APPROVED_FUEL_FACTORS" : "FUEL_FACTOR_MISSING"); ok = false; continue; }
            sum += f.Mass.Value * cf;
        }
        return ok ? sum : null;
    }

    public static EmissionTotals Totals(IReadOnlyCollection<EmissionLeg> legs, EmissionFactorContent? fuels, string[] coverageGaps)
    {
        var byFuel = legs.SelectMany(l => l.Fuels).GroupBy(f => f.Fuel).OrderBy(g => Array.IndexOf(EmissionFactorPolicy.Fuels, g.Key))
            .Select(g => new EmissionFuelTotal(g.Key, coverageGaps.Length > 0 ? EmissionFigure.Gap(coverageGaps) : g.Any(f => f.Mass == null) ? EmissionFigure.Gap("FUEL_MASS_UNKNOWN") : EmissionFigure.Of(g.Sum(f => f.Mass!.Value)))).ToArray();
        var reasons = new List<string>(coverageGaps); decimal co2 = 0;
        foreach (var l in legs) co2 += Co2(l, fuels, reasons) ?? 0;
        if (legs.Count == 0) reasons.Add("NO_REPORTS");
        var distance = legs.Count == 0 ? EmissionFigure.Gap("NO_REPORTS") : coverageGaps.Length > 0 ? EmissionFigure.Gap(coverageGaps) : legs.Any(l => l.DistanceNm == null) ? EmissionFigure.Gap("DISTANCE_UNKNOWN") : EmissionFigure.Of(legs.Sum(l => l.DistanceNm!.Value));
        var work = legs.Count == 0 ? EmissionFigure.Gap("NO_REPORTS") : coverageGaps.Length > 0 ? EmissionFigure.Gap(coverageGaps) : legs.Any(l => l.DistanceNm == null || l.CargoTonnes == null) ? EmissionFigure.Gap("TRANSPORT_WORK_UNKNOWN") : EmissionFigure.Of(legs.Sum(l => l.DistanceNm!.Value * l.CargoTonnes!.Value));
        return new(byFuel, reasons.Count > 0 ? EmissionFigure.Gap([.. reasons]) : EmissionFigure.Of(Round(co2)), distance, work);
    }

    // ---- CII (MEPC.352(78), MEPC.353(78), MEPC.354(78), MEPC.338(76) / MEPC.400(83)) --------------------------------------------------------
    public static EmissionCiiBand? Band(EmissionFactorContent? reference, string shipType, string metric, decimal capacity) =>
        reference?.Bands.Where(b => b.ShipType == shipType && b.Metric == metric).SingleOrDefault(b => (b.From == null || capacity >= b.From) && (b.To == null || capacity < b.To));
    public static string Rate(decimal attained, decimal[] boundaries) =>
        attained < boundaries[0] ? "A" : attained < boundaries[1] ? "B" : attained < boundaries[2] ? "C" : attained < boundaries[3] ? "D" : "E";

    public static CiiResult Cii(EmissionVesselFacts v, int year, IReadOnlyCollection<EmissionLeg> legs, EmissionFactorContent? fuels, EmissionFactorContent? reference, EmissionFactorContent? reduction, string[] coverageGaps)
    {
        var (applies, why) = CiiApplies(v);
        var none = new CiiResult(applies, why, EmissionFigure.None(why.FirstOrDefault() ?? "UNKNOWN"), EmissionFigure.None(why.FirstOrDefault() ?? "UNKNOWN"), EmissionFigure.None(why.FirstOrDefault() ?? "UNKNOWN"), EmissionFigure.None(why.FirstOrDefault() ?? "UNKNOWN"), null, null, null, null, why);
        if (applies == NotApplicable) return none;
        if (applies == Unknown) { var gap = EmissionFigure.Gap(why); return new(applies, why, gap, gap, gap, gap, null, null, null, null, why); }
        var type = CiiType(v.ShipType)!; var reasons = new List<string>();
        var metric = reference?.Bands.FirstOrDefault(b => b.ShipType == type)?.Metric;
        if (reference == null) reasons.Add("NO_APPROVED_CII_REFERENCE");
        else if (metric == null) reasons.Add("NO_REFERENCE_LINE_FOR_TYPE");
        var declared = metric == EmissionFactorPolicy.Gt ? v.GrossTonnage : metric == EmissionFactorPolicy.Dwt ? v.Deadweight : null;
        if (metric != null && declared == null) reasons.Add("CAPACITY_UNKNOWN");
        EmissionCiiBand? band = metric != null && declared != null ? Band(reference, type, metric, declared.Value) : null;
        if (metric != null && declared != null && band == null) reasons.Add("NO_REFERENCE_BAND");
        // A band without its values (never in an approved set; possible in a draft read for comparison) gives no reference.
        if (band is { } incomplete && new[] { incomplete.A, incomplete.C, incomplete.D1, incomplete.D2, incomplete.D3, incomplete.D4 }.Any(x => x == null)) { reasons.Add("NO_REFERENCE_BAND"); band = null; }
        decimal? capacity = band == null ? null : Math.Min(band.Cap ?? decimal.MaxValue, Math.Max(band.Floor ?? 0, declared!.Value));
        EmissionFigure referenceFigure = band != null ? EmissionFigure.Of(Round((decimal)((double)band.A!.Value * Math.Pow((double)capacity!.Value, -(double)band.C!.Value)), 4)) : EmissionFigure.Gap([.. reasons]);
        var z = YearValue(reduction, year, stepped: false);
        var zFigure = z is { } zz ? EmissionFigure.Of(zz) : EmissionFigure.Gap(reduction == null ? "NO_APPROVED_REDUCTION_FACTORS" : "NO_REDUCTION_FACTOR_FOR_YEAR");
        var required = referenceFigure.Value is { } r && z is { } zv ? EmissionFigure.Of(Round(r * (1 - zv / 100m), 4)) : EmissionFigure.Gap([.. referenceFigure.Reasons, .. zFigure.Reasons]);
        // Attained CII = Σ(FC_j × CF_j) / (C × D_t) in gCO2 per capacity-nautical mile.
        var totals = Totals(legs, fuels, coverageGaps); var attainedReasons = new List<string>([.. totals.Co2.Reasons, .. totals.Distance.Reasons]);
        if (capacity == null) attainedReasons.Add(reasons.FirstOrDefault() ?? "CAPACITY_UNKNOWN");
        if (totals.Distance.Value == 0) attainedReasons.Add("NO_DISTANCE");
        var attained = attainedReasons.Count == 0 ? EmissionFigure.Of(Round(totals.Co2.Value!.Value * Grams / (capacity!.Value * totals.Distance.Value!.Value), 4)) : EmissionFigure.Gap([.. attainedReasons]);
        decimal[]? bounds = required.Value is { } req && band != null ? [Round(band.D1!.Value * req, 4), Round(band.D2!.Value * req, 4), Round(band.D3!.Value * req, 4), Round(band.D4!.Value * req, 4)] : null;
        var rating = attained.Value is { } att && bounds != null ? Rate(att, bounds) : null;
        return new(applies, [], attained, referenceFigure, zFigure, required, rating, bounds, capacity, metric, [.. reasons.Concat(attainedReasons).Distinct().Order(StringComparer.Ordinal)]);
    }

    // ---- EEOI (MEPC.1/Circ.684): Σ_i Σ_j FC_ij × CF_j / Σ_i m_cargo,i × D_i, in gCO2 per tonne-nautical mile. A ballast leg adds CO2 and no transport work.
    public static EmissionFigure Eeoi(IReadOnlyCollection<EmissionLeg> legs, EmissionFactorContent? fuels, string[] coverageGaps)
    {
        var totals = Totals(legs, fuels, coverageGaps);
        if (totals.Co2.State != Known || totals.TransportWork.State != Known) return EmissionFigure.Gap([.. totals.Co2.Reasons, .. totals.TransportWork.Reasons]);
        return totals.TransportWork.Value == 0 ? EmissionFigure.Gap("NO_TRANSPORT_WORK") : EmissionFigure.Of(Round(totals.Co2.Value!.Value * Grams / totals.TransportWork.Value!.Value, 4));
    }

    // ---- EU ETS (Directive 2003/87/EC Art. 3ga, 3ge; Regulation (EU) 2015/757 as amended) ---------------------------------------------------
    // Emissions in scope: 100 % of intra-EU voyages and EU berth stays, 50 % of voyages to or from a third country (shares of the approved set).
    // From the approved first year CH4 and N2O count as CO2e with the GWP of the ETS set (EU MRV potentials).
    public static EtsResult Ets(EmissionVesselFacts v, int year, IReadOnlyCollection<EmissionLeg> legs, EmissionFactorContent? fuels, EmissionFactorContent? ets, string[] coverageGaps)
    {
        var (applies, why) = EuApplies(v, year, ets: true);
        if (applies == NotApplicable) { var n = EmissionFigure.None(why[0]); return new(applies, why, n, n, n, false); }
        var reasons = new List<string>(coverageGaps); if (applies == Unknown) reasons.AddRange(why);
        if (ets == null) reasons.Add("NO_APPROVED_ETS_SET");
        if (legs.Count == 0) reasons.Add("NO_REPORTS");
        var from = Parameter(ets, EmissionFactorPolicy.NonCo2From); var nonCo2 = from != null && year >= from;
        decimal sum = 0;
        foreach (var l in legs)
        {
            if (l.Scope == null) { reasons.Add("SCOPE_UNKNOWN"); continue; }
            if (ets == null) continue;
            var share = ScopeShare(ets, l.Scope); if (share == 0) continue;
            foreach (var f in l.Fuels)
            {
                var factor = Factor(fuels, f.Fuel);
                if (f.Mass == null) { reasons.Add("FUEL_MASS_UNKNOWN"); continue; }
                if (factor?.CfCo2 == null) { reasons.Add(fuels == null ? "NO_APPROVED_FUEL_FACTORS" : "FUEL_FACTOR_MISSING"); continue; }
                var perTonne = factor.CfCo2.Value;
                if (nonCo2)
                {
                    if (factor.CfCh4 == null || factor.CfN2o == null || Parameter(ets, EmissionFactorPolicy.GwpCh4) is not { } gch4 || Parameter(ets, EmissionFactorPolicy.GwpN2o) is not { } gn2o) { reasons.Add("NON_CO2_FACTOR_MISSING"); continue; }
                    // Delegated Regulation (EU) 2023/2776: the methane slip of LNG counts from 2026. Without an approved slip factor the LNG part stays UNKNOWN.
                    if (f.Fuel == EmissionFactorPolicy.Lng && factor.Slip == null) { reasons.Add("METHANE_SLIP_FACTOR_MISSING"); continue; }
                    var slip = (factor.Slip ?? 0) / 100m;
                    perTonne = (1 - slip) * (factor.CfCo2.Value + factor.CfCh4.Value * gch4 + factor.CfN2o.Value * gn2o) + slip * gch4;
                }
                sum += f.Mass.Value * perTonne * share;
            }
        }
        var emissions = reasons.Count > 0 ? EmissionFigure.Gap([.. reasons]) : EmissionFigure.Of(Round(sum));
        var pct = YearValue(ets, year, stepped: true);
        var shareFigure = pct is { } p ? EmissionFigure.Of(p) : EmissionFigure.Gap(ets == null ? "NO_APPROVED_ETS_SET" : "NO_SURRENDER_SHARE_FOR_YEAR");
        var surrender = emissions.Value is { } e && pct is { } q ? EmissionFigure.Of(Round(e * q / 100m)) : EmissionFigure.Gap([.. emissions.Reasons, .. shareFigure.Reasons]);
        return new(applies, why, emissions, shareFigure, surrender, nonCo2);
    }

    // ---- FuelEU Maritime (Regulation (EU) 2023/1805 Art. 4, Annex I, Annex IV) --------------------------------------------------------------
    // GHG intensity (WtW) = Σ M_i × (WtT_i × LCV_i + TtW_i) / Σ M_i × LCV_i, with TtW_i = (1 − slip/100) × (CfCO2 + CfCH4 × GWP_CH4 + CfN2O × GWP_N2O) + slip/100 × GWP_CH4.
    // Compliance balance = (target − actual) × energy; penalty = |CB| / (actual × 41,000) × 2,400 EUR when the balance is negative (values of the approved set).
    public static decimal? TtwPerGram(EmissionFuelFactor f, decimal gwpCh4, decimal gwpN2o) => f.CfCo2 is { } co2 && f.CfCh4 is { } ch4 && f.CfN2o is { } n2o && f.Slip is { } slip
        ? (1 - slip / 100m) * (co2 + ch4 * gwpCh4 + n2o * gwpN2o) + slip / 100m * gwpCh4 : null;
    public static decimal? Intensity(EmissionFuelFactor f, decimal gwpCh4, decimal gwpN2o) => TtwPerGram(f, gwpCh4, gwpN2o) is { } ttw && f.Lcv is { } lcv and > 0 && f.Wtt is { } wtt ? wtt + ttw / lcv : null;

    public static FuelEuResult FuelEu(EmissionVesselFacts v, int year, IReadOnlyCollection<EmissionLeg> legs, EmissionFactorContent? fuels, EmissionFactorContent? set, string[] coverageGaps)
    {
        var (applies, why) = EuApplies(v, year, ets: false);
        if (applies == NotApplicable) { var n = EmissionFigure.None(why[0]); return new(applies, why, n, n, n, n, n); }
        var reasons = new List<string>(coverageGaps); if (applies == Unknown) reasons.AddRange(why);
        if (set == null) reasons.Add("NO_APPROVED_FUELEU_SET");
        if (legs.Count == 0) reasons.Add("NO_REPORTS");
        var gch4 = Parameter(set, EmissionFactorPolicy.GwpCh4); var gn2o = Parameter(set, EmissionFactorPolicy.GwpN2o);
        if (fuels == null) reasons.Add("NO_APPROVED_FUEL_FACTORS"); else if (set != null && (gch4 == null || gn2o == null)) reasons.Add("GWP_MISSING");
        decimal energy = 0, ghg = 0;
        foreach (var l in legs)
        {
            if (l.Scope == null) { reasons.Add("SCOPE_UNKNOWN"); continue; }
            if (set == null || fuels == null || gch4 == null || gn2o == null) continue;
            var share = ScopeShare(set, l.Scope); if (share == 0) continue;
            foreach (var f in l.Fuels)
            {
                if (f.Mass == null) { reasons.Add("FUEL_MASS_UNKNOWN"); continue; }
                var factor = Factor(fuels, f.Fuel);
                if (factor == null || Intensity(factor, gch4.Value, gn2o.Value) is not { } intensity) { reasons.Add("FUEL_FACTOR_MISSING"); continue; }
                var mj = f.Mass.Value * Grams * factor.Lcv!.Value * share;
                energy += mj; ghg += mj * intensity;
            }
        }
        var reduction = YearValue(set, year, stepped: true); var reference = Parameter(set, EmissionFactorPolicy.Reference);
        var target = reduction is { } red && reference is { } refv ? EmissionFigure.Of(Round(refv * (1 - red / 100m), 4)) : EmissionFigure.Gap(set == null ? "NO_APPROVED_FUELEU_SET" : "NO_TARGET_FOR_YEAR");
        if (reasons.Count > 0) { var gap = EmissionFigure.Gap([.. reasons]); return new(applies, why, gap, gap, target, EmissionFigure.Gap([.. reasons, .. target.Reasons]), EmissionFigure.Gap([.. reasons, .. target.Reasons])); }
        if (energy == 0) { var gap = EmissionFigure.Gap("NO_ENERGY_IN_SCOPE"); return new(applies, why, EmissionFigure.Of(0), gap, target, gap, gap); }
        var actual = Round(ghg / energy, 4);
        if (target.Value is not { } t) { var gap = EmissionFigure.Gap(target.Reasons); return new(applies, why, EmissionFigure.Of(Round(energy)), EmissionFigure.Of(actual), target, gap, gap); }
        var balance = Round((t - actual) * energy);
        var penalty = balance >= 0 ? EmissionFigure.Of(0) : Parameter(set, EmissionFactorPolicy.PenaltyEur) is { } eur && Parameter(set, EmissionFactorPolicy.VlsfoMj) is { } vlsfo
            ? EmissionFigure.Of(Round(Math.Abs(balance) / (actual * vlsfo) * eur, 2)) : EmissionFigure.Gap("PENALTY_PARAMETER_MISSING");
        return new(applies, why, EmissionFigure.Of(Round(energy)), EmissionFigure.Of(actual), target, EmissionFigure.Of(balance), penalty);
    }

    private static decimal Round(decimal v, int digits = 3) => decimal.Round(v, digits, MidpointRounding.AwayFromZero);
}
