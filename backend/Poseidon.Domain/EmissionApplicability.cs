using System.Text.Json;

namespace Poseidon.Domain;

// RAD-012 (docs/requirements/po-rad-20261210.md; PO 10.12.2026 L192-L228, L227: "Her gemiye bütün emisyon düzenlemeleri otomatik
// uygulanmamalı; gemi tipi, tonaj, operasyon bölgesi, sefer ve ilgili muafiyetler üzerinden mevzuat uygulanabilirlik motoru").
// No parallel engine: every regime is an ordinary LA-01..06 ApplicabilityRule evaluated by ApplicabilityEngine.Preview.
//
// The five regimes ship ONLY as candidate rules: lifecycle DRAFT, PublicationStatus DRAFT, ExampleOnly, SourceVerificationStatus
// PENDING. Their thresholds (5000 GT, ship type lists, EU port call) and effective dates are unverified candidates taken from
// general regulatory knowledge, not from an attached primary IMO/EU text; each carries its intended primary locator marked
// UNVERIFIED. A regime becomes mandatory only when the tenant's own rule with the same ruleId has been carried to IN_FORCE through
// the RAD-015 qualification chain (second person + PRIMARY source); this catalog never does that by itself.
//
// Missing GT / type / voyage data stays Unknown and the regime reads UNKNOWN + review required (POL-DEFAULT-01), never
// "does not apply". No emission quantity or cost is computed here (RAD-013/014, ledger NO_COMPUTED_EMISSIONS).
public sealed record EmissionRegime(string Code, string TitleTr, string TitleEn, ApplicabilityRule CandidateRule);
public sealed record EmissionCriterion(string Field, string Operator, JsonElement? Value, string Verification);
public sealed record EmissionRegimeResult(string Regime, string RuleId, int RuleVersion, string Outcome, string Status, string Lifecycle,
    bool ReviewRequired, bool MandatoryControl, string[] UnknownInputs, string[] UnverifiedInputs, string[] Blockers, PredicateReason Reason,
    EmissionCriterion[] Criteria, string SourceId, string SourceLocator, string SourceVerificationStatus, bool ExampleOnly);

public static class EmissionApplicability
{
    public const string Applies = "APPLIES", DoesNotApply = "DOES_NOT_APPLY", Unknown = "UNKNOWN";
    public const string Candidate = "CANDIDATE", InForce = "IN_FORCE";
    public static readonly string[] Outcomes = [Applies, DoesNotApply, Unknown];
    public static readonly string[] Statuses = [Candidate, InForce];
    // The inputs the emission view reads; shown on the per-vessel page with their knowledge state.
    public static readonly string[] InputFields = ["context.mode", "vessel.type", "vessel.gt", "voyage.euPortCall"];

    // Controlled emission ship-type vocabulary. The regulatory profile's ShipType is declared free text: only an exact match (after
    // case/separator folding) of a code or listed synonym becomes a type; anything else is Unknown ("UnmappedShipType") so a
    // free-text spelling can never read as "not in the list" and silently exclude a ship.
    public static readonly IReadOnlyDictionary<string, string> ShipTypeSynonyms = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["BULK_CARRIER"] = "BULK_CARRIER", ["BULKER"] = "BULK_CARRIER",
        ["OIL_TANKER"] = "OIL_TANKER", ["CHEMICAL_TANKER"] = "CHEMICAL_TANKER", ["TANKER"] = "TANKER",
        ["GAS_CARRIER"] = "GAS_CARRIER", ["LPG_CARRIER"] = "GAS_CARRIER", ["LNG_CARRIER"] = "LNG_CARRIER",
        ["CONTAINER_SHIP"] = "CONTAINER_SHIP", ["CONTAINER"] = "CONTAINER_SHIP",
        ["GENERAL_CARGO_SHIP"] = "GENERAL_CARGO_SHIP", ["GENERAL_CARGO"] = "GENERAL_CARGO_SHIP",
        ["REFRIGERATED_CARGO_CARRIER"] = "REFRIGERATED_CARGO_CARRIER", ["REEFER"] = "REFRIGERATED_CARGO_CARRIER",
        ["COMBINATION_CARRIER"] = "COMBINATION_CARRIER",
        ["RO_RO_CARGO_SHIP"] = "RO_RO_CARGO_SHIP", ["RO_RO"] = "RO_RO_CARGO_SHIP",
        ["VEHICLE_CARRIER"] = "VEHICLE_CARRIER", ["PCTC"] = "VEHICLE_CARRIER",
        ["RO_RO_PASSENGER_SHIP"] = "RO_RO_PASSENGER_SHIP", ["RO_PAX"] = "RO_RO_PASSENGER_SHIP", ["ROPAX"] = "RO_RO_PASSENGER_SHIP",
        ["PASSENGER_SHIP"] = "PASSENGER_SHIP", ["PASSENGER"] = "PASSENGER_SHIP",
        ["HIGH_SPEED_CRAFT"] = "HIGH_SPEED_CRAFT", ["HSC"] = "HIGH_SPEED_CRAFT", ["HIGH_SPEED_PASSENGER_CRAFT"] = "HIGH_SPEED_CRAFT",
        ["CRUISE_PASSENGER_SHIP"] = "CRUISE_PASSENGER_SHIP", ["CRUISE"] = "CRUISE_PASSENGER_SHIP",
        ["TUG"] = "TUG", ["TUGBOAT"] = "TUG",
        ["OFFSHORE_SUPPORT"] = "OFFSHORE_SUPPORT", ["OFFSHORE"] = "OFFSHORE_SUPPORT", ["OSV"] = "OFFSHORE_SUPPORT",
        ["FISHING_VESSEL"] = "FISHING_VESSEL", ["FISHING"] = "FISHING_VESSEL",
        ["DREDGER"] = "DREDGER", ["RESEARCH_VESSEL"] = "RESEARCH_VESSEL", ["YACHT"] = "YACHT",
    };
    public static string? NormalizeShipType(string? declared)
    {
        if (string.IsNullOrWhiteSpace(declared) || declared.Length > 100) return null;
        var folded = new System.Text.StringBuilder();
        foreach (var ch in declared.Trim().ToUpperInvariant())
            if (char.IsAsciiLetterOrDigit(ch)) folded.Append(ch);
            else if (folded.Length > 0 && folded[^1] != '_') folded.Append('_');
        return ShipTypeSynonyms.GetValueOrDefault(folded.ToString().Trim('_'));
    }

    private const string CargoPassenger = """["BULK_CARRIER","OIL_TANKER","CHEMICAL_TANKER","TANKER","GAS_CARRIER","LNG_CARRIER","CONTAINER_SHIP","GENERAL_CARGO_SHIP","REFRIGERATED_CARGO_CARRIER","COMBINATION_CARRIER","RO_RO_CARGO_SHIP","VEHICLE_CARRIER","RO_RO_PASSENGER_SHIP","PASSENGER_SHIP","CRUISE_PASSENGER_SHIP"]""";
    private const string CiiTypes = """["BULK_CARRIER","OIL_TANKER","CHEMICAL_TANKER","TANKER","GAS_CARRIER","LNG_CARRIER","CONTAINER_SHIP","GENERAL_CARGO_SHIP","REFRIGERATED_CARGO_CARRIER","COMBINATION_CARRIER","RO_RO_CARGO_SHIP","VEHICLE_CARRIER","RO_RO_PASSENGER_SHIP","CRUISE_PASSENGER_SHIP"]""";
    private const string ProductSource = "product source PO 2026-12-10 rakip ürün fırsatları L192-L228";
    private static ApplicabilityRule Rule(string id, string sourceId, string locator, string effectiveFrom, string scope, string when, string tr, string en) =>
        ApplicabilityEngine.Parse($$"""
        {"ruleId":"{{id}}","version":1,
         "source":{"sourceId":"{{sourceId}}","locator":"{{locator}} - UNVERIFIED candidate, primary text not attached; {{ProductSource}}","authorityLayer":"INTERNATIONAL","mandatory":false},
         "lifecycle":{"state":"DRAFT","effectiveFrom":"{{effectiveFrom}}"},
         "scope":{{scope}},"when":{{when}},
         "then":{"result":"APPLICABLE","activate":[{"type":"REQUIREMENT","id":"RAD-012:{{id}}"}],"reasonCode":"EMISSION_REGIME_CANDIDATE"},
         "unknownPolicy":"REVIEW_REQUIRED","titleTr":"{{tr}}","titleEn":"{{en}}","requiresHumanReview":true,"tags":["RAD-012","EMISSION"],
         "exampleOnly":true,"publicationStatus":"DRAFT","sourceVerificationStatus":"PENDING"}
        """);
    private const string Gt5000 = """{"field":"vessel.gt","operator":"GTE","value":5000}""";
    private const string EuPortCall = """{"field":"voyage.euPortCall","operator":"IS_TRUE"}""";
    private static readonly string CargoPassengerType = $$"""{"field":"vessel.type","operator":"IN","value":{{CargoPassenger}}}""";
    private static readonly string EuShip = $$"""{"all":[{{Gt5000}},{{CargoPassengerType}},{{EuPortCall}}]}""";

    public static readonly EmissionRegime[] Regimes =
    [
        new("FUELEU_MARITIME", "FuelEU Maritime", "FuelEU Maritime",
            Rule("RAD012-FUELEU-MARITIME", "EU-REG-2023-1805", "Regulation (EU) 2023/1805 Art. 2 scope", "2025-01-01", """{"modes":["SHIP"]}""", EuShip,
                "FuelEU Maritime (aday kural)", "FuelEU Maritime (candidate rule)")),
        new("EU_ETS", "AB ETS (deniz taşımacılığı)", "EU ETS (maritime)",
            Rule("RAD012-EU-ETS", "EU-DIR-2003-87", "Directive 2003/87/EC as amended by Directive (EU) 2023/959, maritime scope", "2024-01-01", """{"modes":["SHIP"]}""", EuShip,
                "AB ETS deniz (aday kural)", "EU ETS maritime (candidate rule)")),
        new("EU_MRV", "AB MRV", "EU MRV",
            Rule("RAD012-EU-MRV", "EU-REG-2015-757", "Regulation (EU) 2015/757 Art. 2 scope as amended by Regulation (EU) 2023/957", "2018-01-01", """{"modes":["SHIP"]}""", EuShip,
                "AB MRV (aday kural)", "EU MRV (candidate rule)")),
        // IMO DCS and CII carry no mode scope: a large tug is evaluated on its own tonnage, never excluded by vessel kind.
        new("IMO_DCS", "IMO DCS", "IMO DCS",
            Rule("RAD012-IMO-DCS", "IMO-MARPOL-ANNEX-VI", "MARPOL Annex VI Reg. 27 (data collection system) application", "2019-01-01", "{}", Gt5000,
                "IMO DCS (aday kural)", "IMO DCS (candidate rule)")),
        new("IMO_CII", "IMO CII", "IMO CII",
            Rule("RAD012-IMO-CII", "IMO-MARPOL-ANNEX-VI", "MARPOL Annex VI Reg. 28 (operational carbon intensity) application", "2023-01-01", "{}",
                $$"""{"all":[{{Gt5000}},{"field":"vessel.type","operator":"IN","value":{{CiiTypes}}}]}""",
                "IMO CII (aday kural)", "IMO CII (candidate rule)")),
    ];
    public static readonly string[] RegimeCodes = Regimes.Select(r => r.Code).ToArray();
    public static EmissionRegime? Regime(string code) => Regimes.SingleOrDefault(r => r.Code == code);
    public static EmissionRegime? RegimeForRule(string ruleId) => Regimes.SingleOrDefault(r => r.CandidateRule.RuleId == ruleId);

    // Adapter from the shared applicability context (ApplicabilityContextResolver) to the emission inputs.
    // - vessel.type: the declared profile text through the controlled vocabulary; unmapped text is Unknown.
    // - vessel.gt: the regulatory profile first; the MD-01 registry gross tonnage only fills a missing profile value (still
    //   declared/unverified). Both present and different: Conflicting (Unknown, review).
    // - voyage.euPortCall: no owning adapter yet (voyage plan vs port call record is an open PO decision), stays Unknown.
    public static SortedDictionary<string, ContextFact> Facts(IReadOnlyDictionary<string, ContextFact> resolved, decimal? registryGrossTonnage, string registryRevision)
    {
        var facts = new SortedDictionary<string, ContextFact>(resolved.ToDictionary(x => x.Key, x => x.Value), StringComparer.Ordinal);
        var none = JsonSerializer.SerializeToElement<object?>(null);
        foreach (var field in InputFields.Where(f => !facts.ContainsKey(f)))
            facts[field] = new(ApplicabilityEngine.Fields[field], "Unknown", none, "AdapterUnavailable", ApplicabilityEngine.AdapterVersion);
        var type = facts["vessel.type"];
        if (type.Knowledge is "Known" or "Unverified") {
            var code = type.Value.ValueKind == JsonValueKind.String ? NormalizeShipType(type.Value.GetString()) : null;
            facts["vessel.type"] = code == null ? type with { Knowledge = "Unknown", Value = none, Provenance = "UnmappedShipType" } : type with { Value = JsonSerializer.SerializeToElement(code) };
        }
        var gt = facts["vessel.gt"];
        var registry = registryGrossTonnage?.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (registry != null) {
            if (gt.Knowledge is not ("Known" or "Unverified"))
                facts["vessel.gt"] = new(RuleFieldType.Decimal, "Unverified", JsonSerializer.SerializeToElement(registry), "VesselRegistryParticulars", registryRevision);
            else if (!(gt.Value.ValueKind == JsonValueKind.String && InvariantDecimal.TryNormalize(gt.Value.GetString(), out var declared) &&
                       InvariantDecimal.TryNormalize(registry, out var recorded) && decimal.Parse(declared!, System.Globalization.CultureInfo.InvariantCulture) == decimal.Parse(recorded!, System.Globalization.CultureInfo.InvariantCulture)))
                facts["vessel.gt"] = gt with { Knowledge = "Conflicting", Value = none, Provenance = "ProfileRegistryConflict" };
        }
        return facts;
    }

    public static EmissionCriterion[] Criteria(ApplicabilityRule rule)
    {
        var list = new List<EmissionCriterion>();
        var verification = rule.SourceVerificationStatus == "VERIFIED" ? "VERIFIED" : "UNVERIFIED";
        foreach (var scope in rule.Scope.EnumerateObject())
            list.Add(new(scope.Name == "modes" ? "context.mode" : scope.Name == "vesselTypes" ? "vessel.type" : "scope." + scope.Name, "IN", scope.Value.Clone(), verification));
        void Walk(JsonElement e) {
            foreach (var op in new[] { "all", "any" }) if (e.TryGetProperty(op, out var children)) { foreach (var c in children.EnumerateArray()) Walk(c); return; }
            if (e.TryGetProperty("not", out var inner)) { Walk(inner); return; }
            list.Add(new(e.GetProperty("field").GetString()!, e.GetProperty("operator").GetString()!, e.TryGetProperty("value", out var v) ? v.Clone() : null, verification));
        }
        Walk(rule.When);
        return list.ToArray();
    }

    // Regime-level status shared by the regime list and every per-vessel result, so one response never disagrees with itself.
    // qualified: the tenant's own rule (same ruleId) with a current RAD-015 IN_FORCE qualification, its lifecycle already carried
    // from the qualification (QualifiedLifecycle); null otherwise. sourceConflict: two current IN_FORCE heads claim this regime.
    public sealed record EmissionRegimeStatus(ApplicabilityRule Rule, bool InForce, string Status, string[] Blockers);
    public static EmissionRegimeStatus RegimeStatus(EmissionRegime regime, DateTimeOffset asOf, ApplicabilityRule? qualified = null, bool sourceConflict = false)
    {
        if (qualified != null && qualified.RuleId != regime.CandidateRule.RuleId) throw new ArgumentException("rule_mismatch", nameof(qualified));
        // Conflicting heads: neither becomes the regime's rule; the candidate stays shown with a visible source conflict.
        var rule = sourceConflict ? regime.CandidateRule : qualified ?? regime.CandidateRule;
        // In force only when the qualified rule is current on the evaluation day (Preview: anything else is NOT_CURRENT).
        var inForce = !sourceConflict && qualified != null &&
            ApplicabilityEngine.Preview(rule, new Dictionary<string, ContextFact>(StringComparer.Ordinal), asOf).Result != "NOT_CURRENT";
        var blockers = new List<string>();
        if (sourceConflict) blockers.Add("SOURCE_CONFLICT");
        if (!inForce) blockers.Add("CANDIDATE_NOT_IN_FORCE");
        if (rule.SourceVerificationStatus != "VERIFIED") blockers.Add("SOURCE_UNVERIFIED");
        if (rule.ExampleOnly) blockers.Add("EXAMPLE_ONLY");
        return new(rule, inForce, inForce ? InForce : Candidate, blockers.ToArray());
    }

    // The canonical RAD-015 lifecycle override (LifecycleApplicabilityEndpoints evaluate): the recorded qualification state and
    // superseding reference replace whatever lifecycle the rule JSON declares; the JSON effective dates still bound currency.
    public static ApplicabilityRule QualifiedLifecycle(ApplicabilityRule parsed, string state, Guid? supersedingRuleId, long? supersedingRuleRevision) =>
        parsed with { Lifecycle = parsed.Lifecycle with { State = state, Supersedes = supersedingRuleId == null ? parsed.Lifecycle.Supersedes : $"{supersedingRuleId:D}/{supersedingRuleRevision}" } };

    // Candidate (not in force): declared-but-unverified inputs are promoted to Known only to give an indication; the result names
    // them and stays review-required, and a False that rests only on such inputs reads UNKNOWN (POL-DEFAULT-01): the same rule
    // evaluated without the promotion must still be False for DOES_NOT_APPLY.
    // In force: the facts are the canonical qualified facts (CurrentRegulatoryContext.Facts: Declared / current HumanAttested /
    // ProviderVerified per the qualification input policy) and are never promoted here; an input still Unverified keeps the result
    // UNKNOWN + review and can never yield a mandatory control.
    // Unknown, Conflicting or Stale inputs stay Unknown in the three-valued evaluation.
    public static EmissionRegimeResult Evaluate(EmissionRegime regime, IReadOnlyDictionary<string, ContextFact> facts, DateTimeOffset asOf, ApplicabilityRule? qualifiedInForce = null, bool sourceConflict = false)
    {
        var status = RegimeStatus(regime, asOf, qualifiedInForce, sourceConflict);
        var rule = status.Rule;
        var criteria = Criteria(rule);
        var used = criteria.Select(c => c.Field).Append("context.mode").ToHashSet(StringComparer.Ordinal);
        var unverified = facts.Where(x => x.Value.Knowledge == "Unverified" && used.Contains(x.Key)).Select(x => x.Key).Order(StringComparer.Ordinal).ToArray();
        var strict = ApplicabilityEngine.Preview(rule, facts, asOf);
        var prediction = strict;
        if (!status.InForce && unverified.Length > 0) {
            var indicative = facts.ToDictionary(x => x.Key, x => unverified.Contains(x.Key) ? x.Value with { Knowledge = "Known" } : x.Value, StringComparer.Ordinal);
            var promoted = ApplicabilityEngine.Preview(rule, indicative, asOf);
            // A False that the verified inputs alone do not establish is not "does not apply".
            if (!(promoted.Reason.Truth == RuleTruth.False && strict.Reason.Truth != RuleTruth.False)) prediction = promoted;
        }
        var reason = prediction.Reason;
        IEnumerable<PredicateReason> Leaves(PredicateReason r) => r.Children.Length == 0 ? [r] : r.Children.SelectMany(Leaves);
        var unknown = Leaves(reason).Where(l => l.Truth == RuleTruth.Unknown && l.Field != null && !unverified.Contains(l.Field)).Select(l => l.Field!).Distinct().Order(StringComparer.Ordinal).ToArray();
        var outcome = reason.Truth == RuleTruth.True ? Applies : reason.Truth == RuleTruth.False ? DoesNotApply : Unknown;
        var blockers = status.Blockers.ToList();
        if (unknown.Length > 0) blockers.Add("INPUT_UNKNOWN");
        if (unverified.Length > 0) blockers.Add("INPUT_UNVERIFIED");
        var review = !status.InForce || outcome == Unknown || reason.ReviewRequired || unverified.Length > 0;
        // Only an IN_FORCE rule whose engine result is APPLICABLE on verified inputs yields a mandatory control; a DRAFT candidate or
        // a declared-only input never does, whatever the indicative outcome (RAD-015, POL-DEFAULT-01).
        var mandatory = status.InForce && unverified.Length == 0 && prediction.Result == "APPLICABLE" && prediction.PredictedActivations.Length > 0;
        return new(regime.Code, rule.RuleId, rule.Version, outcome, status.Status, rule.Lifecycle.State, review, mandatory,
            unknown, unverified, blockers.ToArray(), reason, criteria, rule.Source.SourceId, rule.Source.Locator,
            rule.SourceVerificationStatus, rule.ExampleOnly);
    }
}
