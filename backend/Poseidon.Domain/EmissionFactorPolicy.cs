using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-05. Every number an emission figure is computed with (carbon factors, calorific values, well-to-tank values, global warming potentials,
// CII reference lines, rating vectors, reduction factors, EU ETS shares, FuelEU targets) is a company setting: SOURCED (every row names its
// source), VERSIONED (a new version replaces the approved one, the old one stays readable) and APPROVED by a second person. The product
// computes nothing with a number nobody approved: without an approved set of a kind the figure that needs it is UNKNOWN.
// The proposed drafts below carry the values and locators of the regulations as read for NP-05 (docs/phases/NP-05.md). They are drafts:
// a person compares them with the text in force and approves them, or corrects them first.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionSource([property: JsonRequired] string Key, string? Document, string? Locator, string? Url, DateOnly? RetrievedOn)
{ public override string ToString() => nameof(EmissionSource); }
// One fuel. Mass factors in g of gas per g of fuel, LCV in MJ per g, WtT in gCO2e per MJ, slip in percent of the fuel mass.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionFuelFactor([property: JsonRequired] string Fuel, decimal? CfCo2, decimal? CfCh4, decimal? CfN2o, decimal? Lcv, decimal? Wtt, decimal? Slip, string? Source)
{ public override string ToString() => nameof(EmissionFuelFactor); }
// One band of a CII reference line (MEPC.353(78) Table 1) with its rating vector (MEPC.354(78) Table 1). From inclusive, To exclusive, both in the unit of
// the metric; Floor and Cap bound the capacity that is used. D1-D4 are exp(d1)..exp(d4).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionCiiBand([property: JsonRequired] string ShipType, string? Metric, decimal? From, decimal? To, decimal? Floor, decimal? Cap, decimal? A, decimal? C,
    decimal? D1, decimal? D2, decimal? D3, decimal? D4, string? Source)
{ public override string ToString() => nameof(EmissionCiiBand); }
// A value of a year: the CII reduction factor, the EU ETS surrender share, or the FuelEU reduction that applies from this year until the next listed year.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionYearValue([property: JsonRequired] int Year, decimal? Value, string? Source)
{ public override string ToString() => nameof(EmissionYearValue); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionParameter([property: JsonRequired] string Key, decimal? Value, string? Source)
{ public override string ToString() => nameof(EmissionParameter); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EmissionFactorContent(string? Title, string? Note, [property: JsonRequired] EmissionSource[] Sources, [property: JsonRequired] EmissionFuelFactor[] Fuels,
    [property: JsonRequired] EmissionCiiBand[] Bands, [property: JsonRequired] EmissionYearValue[] Years, [property: JsonRequired] EmissionParameter[] Parameters)
{
    public static readonly EmissionFactorContent Empty = new(null, null, [], [], [], [], []);
    public override string ToString() => nameof(EmissionFactorContent);
}

public static class EmissionFactorPolicy
{
    public const string Fuel = "FUEL_FACTORS", CiiReference = "CII_REFERENCE", CiiReduction = "CII_REDUCTION", Ets = "EU_ETS", FuelEu = "FUELEU";
    public static readonly string[] Kinds = [Fuel, CiiReference, CiiReduction, Ets, FuelEu];
    public const string Draft = "DRAFT", Approved = "APPROVED", Superseded = "SUPERSEDED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Approved, Superseded, Withdrawn];
    public const string Approve = "APPROVE", Withdraw = "WITHDRAW";
    public static readonly string[] Steps = [Approve, Withdraw];
    // The company settings rights: one person drafts, another approves (config.draft / config.approve).
    public const string ReadPermission = "config.read", DraftPermission = "config.draft", ApprovePermission = "config.approve";

    // Fuel codes of MEPC.352(78) / MEPC.364(79) Table and FuelEU Annex II. A fuel outside the list is not computed.
    public const string Hfo = "HFO", Lfo = "LFO", Mgo = "MDO_MGO", Lng = "LNG", Propane = "LPG_PROPANE", Butane = "LPG_BUTANE", Ethane = "ETHANE", Methanol = "METHANOL", Ethanol = "ETHANOL";
    public static readonly string[] Fuels = [Hfo, Lfo, Mgo, Lng, Propane, Butane, Ethane, Methanol, Ethanol];
    public const string Dwt = "DWT", Gt = "GT";
    public static readonly string[] Metrics = [Dwt, Gt];
    // The ship types that MEPC.353(78) Table 1 lists. Tugs, offshore, fishing and other vessels have no reference line.
    public static readonly string[] CiiShipTypes = ["BULK_CARRIER", "GAS_CARRIER", "TANKER", "CONTAINER_SHIP", "GENERAL_CARGO_SHIP", "REFRIGERATED_CARGO_CARRIER", "COMBINATION_CARRIER",
        "LNG_CARRIER", "VEHICLE_CARRIER", "RO_RO_CARGO_SHIP", "RO_RO_PASSENGER_SHIP", "HIGH_SPEED_CRAFT", "CRUISE_PASSENGER_SHIP"];
    public const string GwpCh4 = "GWP_CH4", GwpN2o = "GWP_N2O", IntraEu = "INTRA_EU_PCT", ExtraEu = "EXTRA_EU_PCT", Berth = "BERTH_PCT", NonCo2From = "NON_CO2_FROM_YEAR",
        Reference = "REFERENCE_GHG_INTENSITY", PenaltyEur = "PENALTY_EUR_PER_T", VlsfoMj = "VLSFO_MJ_PER_T";
    public static string[] ParameterKeys(string kind) => kind switch
    {
        // The two regimes count methane and nitrous oxide with different potentials: EU MRV/ETS AR5 (Delegated Regulation (EU) 2020/1044 Annex, via (EU) 2023/2776),
        // FuelEU those of Directive (EU) 2018/2001 Annex V Part C point 4 (FuelEU Annex I). Each set carries its own.
        Ets => [IntraEu, ExtraEu, Berth, NonCo2From, GwpCh4, GwpN2o],
        FuelEu => [Reference, IntraEu, ExtraEu, Berth, PenaltyEur, VlsfoMj, GwpCh4, GwpN2o],
        _ => []
    };
    private static bool HasYears(string kind) => kind is CiiReduction or Ets or FuelEu;
    public const int MaxSources = 20, MaxRows = 60, MaxText = 200, MaxNote = 4000;
    private static bool Line(string? s, int max) => s is { Length: > 0 } && s.Length <= max && s == s.Trim() && !s.Any(char.IsControl);
    private static bool Key(string? s) => s is { Length: >= 1 and <= 40 } && s.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '.');
    private static bool Unique<T>(IEnumerable<T> values) { var all = values.ToArray(); return all.Distinct().Count() == all.Length; }
    private static bool NonNegative(params decimal?[] values) => values.All(v => v == null || v >= 0 && v <= 1_000_000_000_000_000m);

    // A draft may have gaps; what it says must be readable. Returns the parts to check; none: the draft can be kept.
    public static string[] Invalid(string kind, EmissionFactorContent? c)
    {
        if (!Kinds.Contains(kind) || c is not { Sources: not null, Fuels: not null, Bands: not null, Years: not null, Parameters: not null }) return ["content"];
        var bad = new SortedSet<string>(StringComparer.Ordinal);
        if (c.Title != null && !Line(c.Title, MaxText) || c.Note != null && !(c.Note.Length <= MaxNote && c.Note.Trim().Length > 0 && !c.Note.Any(ch => char.IsControl(ch) && ch is not ('\n' or '\r' or '\t')))) bad.Add("title");
        if (c.Sources.Length > MaxSources || c.Sources.Any(s => s == null || !Key(s.Key) || s.Document != null && !Line(s.Document, MaxText) || s.Locator != null && !Line(s.Locator, MaxText) ||
            s.Url != null && !(Line(s.Url, 500) && Uri.TryCreate(s.Url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps)) || !Unique(c.Sources.Select(s => s?.Key))) bad.Add("sources");
        if (c.Fuels.Length > (kind == Fuel ? Fuels.Length : 0) || c.Fuels.Any(f => f == null || !Fuels.Contains(f.Fuel) || !NonNegative(f.CfCo2, f.CfCh4, f.CfN2o, f.Lcv, f.Wtt) || f.Slip is < 0 or > 100 || f.Source != null && !Key(f.Source)) ||
            !Unique(c.Fuels.Select(f => f?.Fuel))) bad.Add("fuels");
        if (c.Bands.Length > (kind == CiiReference ? MaxRows : 0) || c.Bands.Any(b => b == null || !CiiShipTypes.Contains(b.ShipType) || b.Metric != null && !Metrics.Contains(b.Metric) ||
            !NonNegative(b.From, b.To, b.Floor, b.Cap, b.A, b.C, b.D1, b.D2, b.D3, b.D4) || b.From != null && b.To != null && b.To <= b.From || b.Source != null && !Key(b.Source))) bad.Add("bands");
        if (c.Years.Length > (HasYears(kind) ? MaxRows : 0) || c.Years.Any(y => y == null || y.Year is < 2018 or > 2100 || y.Value is < 0 or > 100 || y.Source != null && !Key(y.Source)) || !Unique(c.Years.Select(y => y?.Year))) bad.Add("years");
        if (c.Parameters.Length > ParameterKeys(kind).Length || c.Parameters.Any(p => p == null || !ParameterKeys(kind).Contains(p.Key) || !NonNegative(p.Value) || p.Source != null && !Key(p.Source)) ||
            !Unique(c.Parameters.Select(p => p?.Key))) bad.Add("parameters");
        return [.. bad];
    }

    // What an approval still needs. Nothing has a default: an empty value stays empty and the set is not approved.
    public static string[] Missing(string kind, EmissionFactorContent c)
    {
        var missing = new List<string>();
        if (c.Title == null) missing.Add("title");
        if (c.Sources.Length == 0 || c.Sources.Any(s => s.Document == null || s.Locator == null)) missing.Add("source_citation");
        var keys = c.Sources.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var cited = c.Fuels.Select(f => f.Source).Concat(c.Bands.Select(b => b.Source)).Concat(c.Years.Select(y => y.Source)).Concat(c.Parameters.Select(p => p.Source)).ToArray();
        if (cited.Any(s => s == null || !keys.Contains(s))) missing.Add("row_source");
        switch (kind)
        {
            case Fuel:
                if (c.Fuels.Length == 0) missing.Add("fuels");
                if (c.Fuels.Any(f => f.CfCo2 == null || f.Lcv == null || f.Lcv == 0 || f.CfCh4 == null || f.CfN2o == null || f.Wtt == null || f.Slip == null)) missing.Add("fuel_values");
                break;
            case CiiReference:
                if (c.Bands.Length == 0) missing.Add("bands");
                if (c.Bands.Any(b => b.Metric == null || b.A == null || b.C == null || b.D1 == null || b.D2 == null || b.D3 == null || b.D4 == null)) missing.Add("band_values");
                // The four boundaries rise: superior < lower < upper < inferior.
                if (c.Bands.Any(b => b.D1 >= b.D2 || b.D2 >= b.D3 || b.D3 >= b.D4)) missing.Add("band_order");
                // One band per capacity of a ship type: two bands that share a capacity would make the line ambiguous.
                if (c.Bands.GroupBy(b => b.ShipType).Any(g => g.Select(b => b.Metric).Distinct().Count() > 1 || Overlap([.. g]))) missing.Add("band_overlap");
                break;
            default:
                if (HasYears(kind) && (c.Years.Length == 0 || c.Years.Any(y => y.Value == null))) missing.Add("years");
                break;
        }
        if (ParameterKeys(kind).Any(k => c.Parameters.SingleOrDefault(p => p.Key == k)?.Value == null)) missing.Add("parameters");
        return [.. missing];
    }
    private static bool Overlap(EmissionCiiBand[] bands)
    {
        var ordered = bands.OrderBy(b => b.From ?? 0).ToArray();
        for (var i = 1; i < ordered.Length; i++) if ((ordered[i - 1].To ?? decimal.MaxValue) > (ordered[i].From ?? 0)) return true;
        return false;
    }

    // The person who approves never wrote the draft. WITHDRAW ends a draft, or an approved set (figures then read UNKNOWN until another is approved).
    public static string? Decide(string state, string step, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, string[] missing) =>
        !Steps.Contains(step) || !RiskPolicy.Reason(reason) ? "invalid_request" : step == Withdraw ? state is Draft or Approved ? null : "invalid_state" :
        state != Draft ? "invalid_state" : actor == Guid.Empty || authors.Contains(actor) ? "separation_of_duties" : missing.Length > 0 ? "emission_factor_incomplete" : null;

    // ---- Proposed drafts --------------------------------------------------------------------------------------------------------------------
    private static readonly DateOnly Read = new(2026, 12, 21);
    private static EmissionSource S(string key, string document, string locator, string url) => new(key, document, locator, url, Read);
    public static EmissionFactorContent Proposal(string kind) => kind switch
    {
        Fuel => new("Proposed fuel factors (to be checked against the texts in force)", "PROPOSED DRAFT. CO2 factors and LCV of MEPC.364(79); CH4, N2O, WtT and slip of FuelEU Annex II. A person compares every value with the text in force before approval.",
            [S("MEPC364", "IMO Resolution MEPC.364(79), 2022 Guidelines on the method of calculation of the attained EEDI", "Section 2.2.1, table of CF and LCV", "https://wwwcdn.imo.org/localresources/en/KnowledgeCentre/IndexofIMOResolutions/MEPCDocuments/MEPC.364(79).pdf"),
             S("FUELEU-II", "Regulation (EU) 2023/1805 (FuelEU Maritime)", "Annex II, default emission factors", "https://eur-lex.europa.eu/eli/reg/2023/1805/oj")],
            [new(Hfo, 3.114m, 0.00005m, 0.00018m, 0.0405m, 13.5m, 0m, "FUELEU-II"), new(Lfo, 3.151m, 0.00005m, 0.00018m, 0.041m, 13.2m, 0m, "FUELEU-II"),
             new(Mgo, 3.206m, 0.00005m, 0.00018m, 0.0427m, 14.4m, 0m, "FUELEU-II"), new(Lng, 2.750m, 0m, 0.00011m, 0.0491m, 18.5m, 3.1m, "FUELEU-II"),
             new(Propane, 3.000m, null, null, 0.0463m, null, null, "MEPC364"), new(Butane, 3.030m, null, null, 0.0457m, null, null, "MEPC364"), new(Ethane, 2.927m, null, null, 0.0464m, null, null, "MEPC364"),
             new(Methanol, 1.375m, null, null, 0.0199m, null, null, "MEPC364"), new(Ethanol, 1.913m, null, null, 0.0268m, null, null, "MEPC364")],
            [], [], []),
        CiiReference => new("Proposed CII reference lines and rating vectors (to be checked against the texts in force)", "PROPOSED DRAFT. a, c and capacity of MEPC.353(78) Table 1; dd vectors of MEPC.354(78) Table 1. The a of LNG carriers below 65,000 DWT is EMPTY: MEPC.353(78) reads 14779E10, the INTERTANKO figures to MEPC 82 imply 14479E10; the approver decides.",
            [S("MEPC353", "IMO Resolution MEPC.353(78), 2022 Guidelines on the reference lines for use with operational carbon intensity indicators (CII reference lines guidelines, G2)", "Table 1", "https://wwwcdn.imo.org/localresources/en/KnowledgeCentre/IndexofIMOResolutions/MEPCDocuments/MEPC.353(78).pdf"),
             S("MEPC354", "IMO Resolution MEPC.354(78), 2022 Guidelines on the operational carbon intensity rating of ships (CII rating guidelines, G4)", "Table 1 (dd vectors)", "https://wwwcdn.imo.org/localresources/en/KnowledgeCentre/IndexofIMOResolutions/MEPCDocuments/MEPC.354(78).pdf"),
             S("INTERTANKO82", "INTERTANKO submission to MEPC 82 on the CII reference line of LNG carriers below 65,000 DWT (to be located and read by the approver)", "a of LNG carriers < 65,000 DWT: 14479E10 implied, against 14779E10 in MEPC.353(78) Table 1", "https://www.imo.org/en/MediaCentre/MeetingSummaries/Pages/MEPC-82nd-session.aspx")],
            [], [
                Band("BULK_CARRIER", Dwt, 279000, null, null, 279000, 4745, 0.622m, 0.86m, 0.94m, 1.06m, 1.18m), Band("BULK_CARRIER", Dwt, null, 279000, null, null, 4745, 0.622m, 0.86m, 0.94m, 1.06m, 1.18m),
                Band("GAS_CARRIER", Dwt, 65000, null, null, null, 144050000000m, 2.071m, 0.81m, 0.91m, 1.12m, 1.44m), Band("GAS_CARRIER", Dwt, null, 65000, null, null, 8104, 0.639m, 0.85m, 0.95m, 1.06m, 1.25m),
                Band("TANKER", Dwt, null, null, null, null, 5247, 0.610m, 0.82m, 0.93m, 1.08m, 1.28m), Band("CONTAINER_SHIP", Dwt, null, null, null, null, 1984, 0.489m, 0.83m, 0.94m, 1.07m, 1.19m),
                Band("GENERAL_CARGO_SHIP", Dwt, 20000, null, null, null, 31948, 0.792m, 0.83m, 0.94m, 1.06m, 1.19m), Band("GENERAL_CARGO_SHIP", Dwt, null, 20000, null, null, 588, 0.3885m, 0.83m, 0.94m, 1.06m, 1.19m),
                Band("REFRIGERATED_CARGO_CARRIER", Dwt, null, null, null, null, 4600, 0.557m, 0.78m, 0.91m, 1.07m, 1.20m), Band("COMBINATION_CARRIER", Dwt, null, null, null, null, 5119, 0.622m, 0.87m, 0.96m, 1.06m, 1.14m),
                Band("LNG_CARRIER", Dwt, 100000, null, null, null, 9.827m, 0m, 0.89m, 0.98m, 1.06m, 1.13m), Band("LNG_CARRIER", Dwt, 65000, 100000, null, null, 144790000000000m, 2.673m, 0.78m, 0.92m, 1.10m, 1.37m),
                // QA (NP-05): the resolution text reads a = 14779E10 for < 65,000 DWT, but that curve does not meet the 65,000-100,000 line, and the INTERTANKO figures to
                // MEPC 82 imply 14479E10. The value is left EMPTY on purpose: the approver reads both sources and decides (an empty value blocks approval).
                Band("LNG_CARRIER", Dwt, null, 65000, 65000, null, null, 2.673m, 0.78m, 0.92m, 1.10m, 1.37m) with { Source = "INTERTANKO82" },
                Band("VEHICLE_CARRIER", Gt, 57700, null, null, 57700, 3627, 0.590m, 0.86m, 0.94m, 1.06m, 1.16m), Band("VEHICLE_CARRIER", Gt, 30000, 57700, null, null, 3627, 0.590m, 0.86m, 0.94m, 1.06m, 1.16m),
                Band("VEHICLE_CARRIER", Gt, null, 30000, null, null, 330, 0.329m, 0.86m, 0.94m, 1.06m, 1.16m), Band("RO_RO_CARGO_SHIP", Gt, null, null, null, null, 1967, 0.485m, 0.76m, 0.89m, 1.08m, 1.27m),
                Band("RO_RO_PASSENGER_SHIP", Gt, null, null, null, null, 2023, 0.460m, 0.76m, 0.92m, 1.14m, 1.30m), Band("CRUISE_PASSENGER_SHIP", Gt, null, null, null, null, 930, 0.383m, 0.87m, 0.95m, 1.06m, 1.16m),
                // MEPC.353(78) Table 1: ro-ro passenger ship, high-speed craft designed to SOLAS chapter X; the rating vector is that of the ro-ro passenger ship.
                Band("HIGH_SPEED_CRAFT", Gt, null, null, null, null, 4196, 0.460m, 0.76m, 0.92m, 1.14m, 1.30m)],
            [], []),
        CiiReduction => new("Proposed CII reduction factors Z (to be checked against the texts in force)", "PROPOSED DRAFT. Z relative to the 2019 reference line.",
            [S("MEPC338", "IMO Resolution MEPC.338(76), 2021 Guidelines on the operational carbon intensity reduction factors relative to reference lines (G3)", "Table 1, 2023-2026", "https://wwwcdn.imo.org/localresources/en/KnowledgeCentre/IndexofIMOResolutions/MEPCDocuments/MEPC.338(76).pdf"),
             S("MEPC400", "IMO Resolution MEPC.400(83), amendments to the G3 guidelines (reduction factors 2027-2030)", "MEPC 83/17/Add.1 Annex 4, Table 1", "https://wwwcdn.imo.org/localresources/en/OurWork/Environment/Documents/MEPC%2083-17-Add.1%20-%20Annex%204.pdf")],
            [], [], [new(2023, 5m, "MEPC338"), new(2024, 7m, "MEPC338"), new(2025, 9m, "MEPC338"), new(2026, 11m, "MEPC338"),
                new(2027, 13.625m, "MEPC400"), new(2028, 16.25m, "MEPC400"), new(2029, 18.875m, "MEPC400"), new(2030, 21.5m, "MEPC400")], []),
        Ets => new("Proposed EU ETS maritime shares (to be checked against the texts in force)", "PROPOSED DRAFT. Year = emission year; value = share of the verified emissions to surrender.",
            [S("ETS-3GA", "Directive 2003/87/EC as amended by Directive (EU) 2023/959", "Article 3ga(1) scope (50 % extra-EU voyages, 100 % intra-EU and at berth); Article 3gb phase-in", "https://eur-lex.europa.eu/eli/dir/2023/959/oj"),
             S("MRV-957", "Regulation (EU) 2015/757 as amended by Regulation (EU) 2023/957", "Article 2 and Annex I (CH4 and N2O from 1 January 2026)", "https://eur-lex.europa.eu/eli/reg/2023/957/oj"),
             S("GWP-AR5", "Delegated Regulation (EU) 2020/1044 Annex, applied to MRV by Delegated Regulation (EU) 2023/2776", "GWP100: CH4 28, N2O 265", "https://eur-lex.europa.eu/eli/reg_del/2023/2776/oj")],
            [], [], [new(2024, 40m, "ETS-3GA"), new(2025, 70m, "ETS-3GA"), new(2026, 100m, "ETS-3GA")],
            [new(IntraEu, 100m, "ETS-3GA"), new(ExtraEu, 50m, "ETS-3GA"), new(Berth, 100m, "ETS-3GA"), new(NonCo2From, 2026m, "MRV-957"), new(GwpCh4, 28m, "GWP-AR5"), new(GwpN2o, 265m, "GWP-AR5")]),
        FuelEu => new("Proposed FuelEU Maritime targets (to be checked against the texts in force)", "PROPOSED DRAFT. Year = first year of the reduction; it applies until the next listed year.",
            [S("FUELEU-4", "Regulation (EU) 2023/1805 (FuelEU Maritime)", "Article 4(2), reference value and reductions", "https://eur-lex.europa.eu/eli/reg/2023/1805/oj"),
             S("FUELEU-2", "Regulation (EU) 2023/1805 (FuelEU Maritime)", "Article 2(1), energy in scope (50 % to or from a third-country port)", "https://eur-lex.europa.eu/eli/reg/2023/1805/oj"),
             S("FUELEU-IV", "Regulation (EU) 2023/1805 (FuelEU Maritime)", "Annex IV Part B, FuelEU penalty", "https://eur-lex.europa.eu/eli/reg/2023/1805/oj"),
             S("RED-V-C4", "Directive (EU) 2018/2001 (referred to by Regulation (EU) 2023/1805 Annex I)", "Annex V Part C point 4, GWP: CH4 25, N2O 298 (to be checked: text not opened for NP-05)", "https://eur-lex.europa.eu/eli/dir/2018/2001/oj")],
            [], [], [new(2025, 2m, "FUELEU-4"), new(2030, 6m, "FUELEU-4"), new(2035, 14.5m, "FUELEU-4"), new(2040, 31m, "FUELEU-4"), new(2045, 62m, "FUELEU-4"), new(2050, 80m, "FUELEU-4")],
            [new(Reference, 91.16m, "FUELEU-4"), new(IntraEu, 100m, "FUELEU-2"), new(ExtraEu, 50m, "FUELEU-2"), new(Berth, 100m, "FUELEU-2"), new(PenaltyEur, 2400m, "FUELEU-IV"), new(VlsfoMj, 41000m, "FUELEU-IV"),
             new(GwpCh4, 25m, "RED-V-C4"), new(GwpN2o, 298m, "RED-V-C4")]),
        _ => EmissionFactorContent.Empty
    };
    // The row cites the reference line; the rating vector of the same row is MEPC.354(78) Table 1 (second source of the set).
    private static EmissionCiiBand Band(string type, string metric, decimal? from, decimal? to, decimal? floor, decimal? cap, decimal? a, decimal c, decimal d1, decimal d2, decimal d3, decimal d4) =>
        new(type, metric, from, to, floor, cap, a, c, d1, d2, d3, d4, "MEPC353");
}

// NP-05 QA: the second person is a PERSON, not an account. Two accounts of one human are told apart only through approved account-person links
// (ended links count for the writers). The person who decides needs an active approved link; every writer needs an approved link; nobody decides
// about work that any account of the same person wrote. The same rule is enforced again by env.emission_authority() in the database.
public static class EmissionSecondPerson
{
    public const string DeciderUnlinked = "person_link_required_to_decide", WriterUnlinked = "writer_person_link_required", Same = "separation_of_duties";
    /// <param name="writers">Every writer account with the persons of its approved links (empty: no link).</param>
    public static string? Check(Guid decider, bool deciderLinked, IReadOnlyCollection<Guid> deciderPersons, IReadOnlyDictionary<Guid, Guid[]> writers)
    {
        if (writers.ContainsKey(decider)) return Same;
        if (!deciderLinked || deciderPersons.Count == 0) return DeciderUnlinked;
        if (writers.Values.Any(p => p.Length == 0)) return WriterUnlinked;
        return writers.Values.Any(p => p.Intersect(deciderPersons).Any()) ? Same : null;
    }
}
