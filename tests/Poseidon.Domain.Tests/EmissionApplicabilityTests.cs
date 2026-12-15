using System.Globalization;
using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-012 (docs/analysis/rad-012-emission-applicability-20261214.md; PO 10.12.2026 L192-L228). FICTIONAL vessel facts only.
public sealed class EmissionApplicabilityTests
{
    private static readonly DateTimeOffset Clock = DateTimeOffset.Parse("2026-12-14T00:00:00Z", CultureInfo.InvariantCulture);
    private static readonly JsonElement None = JsonSerializer.SerializeToElement<object?>(null);

    // The shared context as ApplicabilityContextResolver builds it: every catalog field Unknown, then the server mode and declared
    // (Unverified) profile values.
    private static Dictionary<string, ContextFact> Context(string mode, string? type = null, string? gt = null, bool? euPortCall = null, string knowledge = "Unverified")
    {
        var facts = ApplicabilityEngine.Fields.ToDictionary(f => f.Key, f => new ContextFact(f.Value, "Unknown", None, "AdapterUnavailable", ApplicabilityEngine.AdapterVersion), StringComparer.Ordinal);
        facts["context.mode"] = new(RuleFieldType.Text, "Known", JsonSerializer.SerializeToElement(mode), "ServerVessel", "1");
        if (type != null) facts["vessel.type"] = new(RuleFieldType.Text, knowledge, JsonSerializer.SerializeToElement(type), "FICTIONAL profile", "1");
        if (gt != null) facts["vessel.gt"] = new(RuleFieldType.Decimal, knowledge, JsonSerializer.SerializeToElement(gt), "FICTIONAL profile", "1");
        if (euPortCall != null) facts["voyage.euPortCall"] = new(RuleFieldType.Boolean, "Known", JsonSerializer.SerializeToElement(euPortCall.Value), "FICTIONAL voyage", "1");
        return facts;
    }
    private static EmissionRegime R(string code) => EmissionApplicability.Regime(code)!;
    private static EmissionRegimeResult Eval(string code, Dictionary<string, ContextFact> context, ApplicabilityRule? inForce = null, decimal? registryGt = null) =>
        EmissionApplicability.Evaluate(R(code), EmissionApplicability.Facts(context, registryGt, "7"), Clock, inForce);

    [Fact]
    public void Catalog_has_the_five_regimes_only_as_unverified_draft_example_candidates()
    {
        Assert.Equal(["FUELEU_MARITIME", "EU_ETS", "EU_MRV", "IMO_DCS", "IMO_CII"], EmissionApplicability.RegimeCodes);
        foreach (var regime in EmissionApplicability.Regimes)
        {
            var rule = regime.CandidateRule;
            Assert.Equal(("DRAFT", "DRAFT", "PENDING", true, "REVIEW_REQUIRED"), (rule.Lifecycle.State, rule.PublicationStatus, rule.SourceVerificationStatus, rule.ExampleOnly, rule.UnknownPolicy));
            Assert.False(rule.Source.Mandatory);
            Assert.Contains("UNVERIFIED", rule.Source.Locator);
            Assert.Contains("L192-L228", rule.Source.Locator);
            Assert.All(EmissionApplicability.Criteria(rule), c => Assert.Equal("UNVERIFIED", c.Verification));
            // Round-trips through the controlled parser (the same bytes a tenant rule would be authored with).
            Assert.Equal(rule.RuleId, ApplicabilityEngine.Parse(JsonSerializer.Serialize(rule, new JsonSerializerOptions(JsonSerializerDefaults.Web))).RuleId);
        }
    }

    [Theory]
    [InlineData("IMO_DCS", "4999.9", "UNKNOWN")]
    [InlineData("IMO_DCS", "5000", "APPLIES")]
    [InlineData("IMO_DCS", "81000", "APPLIES")]
    [InlineData("IMO_CII", "4000", "UNKNOWN")]
    [InlineData("IMO_CII", "6000", "APPLIES")]
    public void Threshold_below_and_above_with_a_declared_type(string regime, string gt, string expected)
    {
        // POL-DEFAULT-01: below the threshold on a declared (unverified) tonnage alone is UNKNOWN + review, never DOES_NOT_APPLY.
        var result = Eval(regime, Context("SHIP", "Bulk carrier", gt));
        Assert.Equal(expected, result.Outcome);
        Assert.Equal("CANDIDATE", result.Status);
        Assert.True(result.ReviewRequired);
        Assert.False(result.MandatoryControl);
        // Only the inputs the regime's rule reads are named (IMO DCS reads tonnage only).
        Assert.Equal(regime == "IMO_DCS" ? ["vessel.gt"] : ["vessel.gt", "vessel.type"], result.UnverifiedInputs);
        Assert.Contains("INPUT_UNVERIFIED", result.Blockers);
        Assert.Empty(result.UnknownInputs);
    }

    [Theory]
    [InlineData("IMO_DCS", "4999.9")]
    [InlineData("IMO_CII", "4000")]
    public void Threshold_below_on_a_known_tonnage_does_not_apply(string regime, string gt)
    {
        var result = Eval(regime, Context("SHIP", "Bulk carrier", gt, knowledge: "Known"));
        Assert.Equal(("DOES_NOT_APPLY", "CANDIDATE", true, false), (result.Outcome, result.Status, result.ReviewRequired, result.MandatoryControl));
        Assert.Empty(result.UnverifiedInputs);
    }

    [Fact]
    public void A_false_is_kept_when_a_known_input_establishes_it_even_with_declared_inputs_beside_it()
    {
        // CII on a known 4000 GT with a declared type: the known tonnage alone makes the conjunction False.
        var facts = Context("SHIP", "Bulk carrier", "4000");
        facts["vessel.gt"] = facts["vessel.gt"] with { Knowledge = "Known" };
        var result = Eval("IMO_CII", facts);
        Assert.Equal("DOES_NOT_APPLY", result.Outcome);
        Assert.Equal(["vessel.type"], result.UnverifiedInputs);
        // Known type outside the CII list but declared tonnage above it: False rests on the known type.
        var tug = Context("SHIP", "Tug", "9000");
        tug["vessel.type"] = tug["vessel.type"] with { Knowledge = "Known" };
        Assert.Equal("DOES_NOT_APPLY", Eval("IMO_CII", tug).Outcome);
        // Declared type outside the list and declared tonnage: nothing verified establishes False.
        Assert.Equal("UNKNOWN", Eval("IMO_CII", Context("SHIP", "Tug", "9000")).Outcome);
    }

    [Fact]
    public void Missing_gt_or_type_is_unknown_and_review_required_never_does_not_apply()
    {
        foreach (var regime in EmissionApplicability.RegimeCodes)
        {
            var result = Eval(regime, Context("SHIP"));
            Assert.Equal("UNKNOWN", result.Outcome);
            Assert.True(result.ReviewRequired);
            Assert.Contains("INPUT_UNKNOWN", result.Blockers);
            Assert.Contains("vessel.gt", result.UnknownInputs);
        }
        // Type unknown but GT known above threshold: CII stays Unknown.
        var cii = Eval("IMO_CII", Context("SHIP", gt: "9000"));
        Assert.Equal(("UNKNOWN", true), (cii.Outcome, cii.ReviewRequired));
        Assert.Equal(["vessel.type"], cii.UnknownInputs);
    }

    [Fact]
    public void Eu_regimes_without_the_voyage_input_stay_unknown_even_for_a_large_cargo_ship()
    {
        foreach (var regime in new[] { "FUELEU_MARITIME", "EU_ETS", "EU_MRV" })
        {
            var result = Eval(regime, Context("SHIP", "Container ship", "60000"));
            Assert.Equal("UNKNOWN", result.Outcome);
            Assert.Equal(["voyage.euPortCall"], result.UnknownInputs);
            // Only with a recorded EU port call does the candidate read APPLIES (still a candidate).
            var known = Eval(regime, Context("SHIP", "Container ship", "60000", euPortCall: true));
            Assert.Equal(("APPLIES", "CANDIDATE", false), (known.Outcome, known.Status, known.MandatoryControl));
        }
        // Below a known threshold the conjunction is false whatever the voyage (Kleene FALSE AND UNKNOWN), still review-flagged.
        var small = Eval("FUELEU_MARITIME", Context("SHIP", "General cargo", "3000", knowledge: "Known"));
        Assert.Equal(("DOES_NOT_APPLY", true), (small.Outcome, small.ReviewRequired));
        // On a declared tonnage only it stays UNKNOWN (POL-DEFAULT-01).
        Assert.Equal("UNKNOWN", Eval("FUELEU_MARITIME", Context("SHIP", "General cargo", "3000")).Outcome);
    }

    [Fact]
    public void Unmapped_free_text_type_is_unknown_not_outside_the_list()
    {
        Assert.Null(EmissionApplicability.NormalizeShipType("Dökme yük gemisi"));
        Assert.Equal("RO_RO_PASSENGER_SHIP", EmissionApplicability.NormalizeShipType(" ro-pax "));
        Assert.Equal("BULK_CARRIER", EmissionApplicability.NormalizeShipType("Bulk Carrier"));
        var result = Eval("IMO_CII", Context("SHIP", "Dökme yük gemisi", "30000"));
        Assert.Equal("UNKNOWN", result.Outcome);
        Assert.Equal(["vessel.type"], result.UnknownInputs);
    }

    [Fact]
    public void Draft_candidate_never_produces_a_mandatory_control_or_activation()
    {
        var facts = EmissionApplicability.Facts(Context("SHIP", "Bulk carrier", "50000"), null, "1");
        var result = EmissionApplicability.Evaluate(R("IMO_DCS"), facts, Clock);
        Assert.Equal(("APPLIES", "CANDIDATE", false), (result.Outcome, result.Status, result.MandatoryControl));
        Assert.Contains("CANDIDATE_NOT_IN_FORCE", result.Blockers);
        Assert.Contains("SOURCE_UNVERIFIED", result.Blockers);
        var preview = ApplicabilityEngine.Preview(R("IMO_DCS").CandidateRule, facts.ToDictionary(x => x.Key, x => x.Value with { Knowledge = x.Value.Knowledge == "Unverified" ? "Known" : x.Value.Knowledge }), Clock);
        Assert.Equal("NOT_CURRENT", preview.Result);
        Assert.Empty(preview.PredictedActivations);
    }

    private static ApplicabilityRule InForceDcs(string effectiveFrom = "2019-01-01") => ApplicabilityEngine.Parse($$"""
        {"ruleId":"RAD012-IMO-DCS","version":2,"source":{"sourceId":"FICTIONAL-PRIMARY","locator":"FICTIONAL/qualified","authorityLayer":"INTERNATIONAL","mandatory":true},
         "lifecycle":{"state":"IN_FORCE","effectiveFrom":"{{effectiveFrom}}"},"scope":{},"when":{"field":"vessel.gt","operator":"GTE","value":5000},
         "then":{"result":"APPLICABLE","activate":[{"type":"CONTROL","id":"FICTIONAL-DCS"}]},"unknownPolicy":"REVIEW_REQUIRED","sourceVerificationStatus":"VERIFIED"}
        """);

    [Fact]
    public void Only_an_in_force_qualified_rule_yields_a_mandatory_control_and_unknown_still_does_not()
    {
        var applies = Eval("IMO_DCS", Context("SHIP", gt: "50000", knowledge: "Known"), InForceDcs());
        Assert.Equal(("APPLIES", "IN_FORCE", true, false), (applies.Outcome, applies.Status, applies.MandatoryControl, applies.ReviewRequired));
        var unknown = Eval("IMO_DCS", Context("SHIP"), InForceDcs());
        Assert.Equal(("UNKNOWN", "IN_FORCE", false, true), (unknown.Outcome, unknown.Status, unknown.MandatoryControl, unknown.ReviewRequired));
        var below = Eval("IMO_DCS", Context("SHIP", gt: "400", knowledge: "Known"), InForceDcs());
        Assert.Equal(("DOES_NOT_APPLY", false), (below.Outcome, below.MandatoryControl));
        // A qualified rule not yet effective on the evaluation day is not in force.
        var future = Eval("IMO_DCS", Context("SHIP", gt: "50000", knowledge: "Known"), InForceDcs("2027-06-01"));
        Assert.Equal(("CANDIDATE", false), (future.Status, future.MandatoryControl));
        Assert.Throws<ArgumentException>(() => Eval("IMO_CII", Context("SHIP"), InForceDcs()));
    }

    [Fact]
    public void In_force_rule_with_a_declared_unverified_tonnage_is_never_a_mandatory_control()
    {
        // B1: the canonical qualified facts leave vessel.gt Unverified (no current attestation / provider): no promotion for an IN_FORCE rule.
        var result = Eval("IMO_DCS", Context("SHIP", gt: "50000"), InForceDcs());
        Assert.Equal(("UNKNOWN", "IN_FORCE", false, true), (result.Outcome, result.Status, result.MandatoryControl, result.ReviewRequired));
        Assert.Equal(["vessel.gt"], result.UnverifiedInputs);
        Assert.Contains("INPUT_UNVERIFIED", result.Blockers);
        // A registry tonnage filling a missing profile value is declared too.
        var registry = Eval("IMO_DCS", Context("SHIP"), InForceDcs(), registryGt: 60000m);
        Assert.Equal(("UNKNOWN", false, true), (registry.Outcome, registry.MandatoryControl, registry.ReviewRequired));
    }

    [Fact]
    public void Qualification_state_overrides_the_rule_json_lifecycle_and_the_regime_status_agrees()
    {
        // M2: a tenant rule authored as DRAFT JSON but carried to IN_FORCE by RAD-015 is in force (canonical override).
        var draftJson = InForceDcs() with { Lifecycle = new RuleLifecycle("DRAFT", "2019-01-01") };
        var qualified = EmissionApplicability.QualifiedLifecycle(draftJson, "IN_FORCE", null, null);
        Assert.Equal("IN_FORCE", qualified.Lifecycle.State);
        var result = Eval("IMO_DCS", Context("SHIP", gt: "50000", knowledge: "Known"), qualified);
        Assert.Equal(("APPLIES", "IN_FORCE", "IN_FORCE", true), (result.Outcome, result.Status, result.Lifecycle, result.MandatoryControl));
        var status = EmissionApplicability.RegimeStatus(R("IMO_DCS"), Clock, qualified);
        Assert.Equal((result.Status, true), (status.Status, status.InForce));
        // The effective date of the rule still bounds currency.
        var future = EmissionApplicability.QualifiedLifecycle(draftJson with { Lifecycle = new RuleLifecycle("DRAFT", "2027-06-01") }, "IN_FORCE", null, null);
        Assert.Equal("CANDIDATE", EmissionApplicability.RegimeStatus(R("IMO_DCS"), Clock, future).Status);
        var notYet = Eval("IMO_DCS", Context("SHIP", gt: "50000", knowledge: "Known"), future);
        Assert.Equal(("CANDIDATE", false), (notYet.Status, notYet.MandatoryControl));
        // The superseding reference follows the canonical format.
        var superseding = Guid.Parse("10000000-0000-4000-8000-000000000123");
        Assert.Equal($"{superseding:D}/3", EmissionApplicability.QualifiedLifecycle(draftJson, "IN_FORCE", superseding, 3).Lifecycle.Supersedes);
    }

    [Fact]
    public void Two_in_force_heads_for_one_regime_are_a_visible_source_conflict()
    {
        var result = EmissionApplicability.Evaluate(R("IMO_DCS"), EmissionApplicability.Facts(Context("SHIP", gt: "50000", knowledge: "Known"), null, "1"), Clock, InForceDcs(), sourceConflict: true);
        Assert.Equal(("CANDIDATE", false, true), (result.Status, result.MandatoryControl, result.ReviewRequired));
        Assert.Contains("SOURCE_CONFLICT", result.Blockers);
        Assert.Equal(1, result.RuleVersion);
        var status = EmissionApplicability.RegimeStatus(R("IMO_DCS"), Clock, null, sourceConflict: true);
        Assert.Equal(("CANDIDATE", false), (status.Status, status.InForce));
        Assert.Contains("SOURCE_CONFLICT", status.Blockers);
    }

    [Fact]
    public void Adapter_version_two_names_the_catalog_with_the_voyage_field()
    {
        Assert.Equal("controlled-input-catalog-v2", ApplicabilityEngine.AdapterVersion);
        Assert.Equal("controlled-input-catalog-v1", ApplicabilityEngine.AdapterVersionV1);
        Assert.Equal(24, ApplicabilityEngine.Fields.Count);
    }

    [Fact]
    public void Tug_is_kept_apart_by_rule_scope_not_by_hard_code()
    {
        // EU regimes carry scope.modes SHIP: a tug reads DOES_NOT_APPLY through the engine's scope predicate.
        var fuel = Eval("FUELEU_MARITIME", Context("TUG", "Tug", "450"));
        Assert.Equal("DOES_NOT_APPLY", fuel.Outcome);
        Assert.Contains(fuel.Reason.Children, c => c.Path == "scope.modes" && c.Truth == RuleTruth.False);
        // IMO DCS has no mode scope: a tug with unknown tonnage stays Unknown, a small tug does not apply on its tonnage.
        Assert.Equal("UNKNOWN", Eval("IMO_DCS", Context("TUG")).Outcome);
        Assert.Equal("UNKNOWN", Eval("IMO_DCS", Context("TUG", gt: "450")).Outcome);
        Assert.Equal("DOES_NOT_APPLY", Eval("IMO_DCS", Context("TUG", gt: "450", knowledge: "Known")).Outcome);
        Assert.Equal("APPLIES", Eval("IMO_DCS", Context("TUG", gt: "5200")).Outcome);
    }

    [Fact]
    public void Registry_gross_tonnage_fills_a_missing_profile_value_and_a_conflict_is_unknown()
    {
        var filled = Eval("IMO_DCS", Context("SHIP"), registryGt: 7000m);
        Assert.Equal("APPLIES", filled.Outcome);
        Assert.Contains("vessel.gt", filled.UnverifiedInputs);
        var facts = EmissionApplicability.Facts(Context("SHIP"), 7000m, "7");
        Assert.Equal("VesselRegistryParticulars", facts["vessel.gt"].Provenance);
        Assert.Equal("APPLIES", Eval("IMO_DCS", Context("SHIP", gt: "7000.0"), registryGt: 7000m).Outcome);
        var conflict = Eval("IMO_DCS", Context("SHIP", gt: "4000"), registryGt: 7000m);
        Assert.Equal(("UNKNOWN", true), (conflict.Outcome, conflict.ReviewRequired));
    }

    [Fact]
    public void Voyage_input_is_a_controlled_boolean_catalog_field_without_an_adapter()
    {
        Assert.Equal(RuleFieldType.Boolean, ApplicabilityEngine.Fields["voyage.euPortCall"]);
        var facts = EmissionApplicability.Facts(new Dictionary<string, ContextFact>(), null, "1");
        Assert.Equal(("Unknown", "AdapterUnavailable"), (facts["voyage.euPortCall"].Knowledge, facts["voyage.euPortCall"].Provenance));
        // Non-boolean literal for the new field is refused by the controlled parser.
        Assert.Throws<JsonException>(() => ApplicabilityEngine.Parse("""
            {"ruleId":"X","version":1,"source":{"sourceId":"S","locator":"L","authorityLayer":"PRODUCT_CONTROL"},"lifecycle":{"state":"DRAFT","effectiveFrom":"2026-01-01"},
             "scope":{},"when":{"field":"voyage.euPortCall","operator":"EQ","value":"yes"},"then":{"result":"APPLICABLE"},"unknownPolicy":"REVIEW_REQUIRED"}
            """));
    }
}
