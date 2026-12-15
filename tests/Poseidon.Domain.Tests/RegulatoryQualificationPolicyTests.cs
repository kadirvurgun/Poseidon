using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

public sealed class RegulatoryQualificationPolicyTests
{
    private static readonly TransitionEvidence Evidence = new("synthetic/evidence-locator", "FICTIONAL transition note");
    private static QualificationContent Complete() => new(Convert.ToBase64String("FICTIONAL source bytes"u8.ToArray()), "FICTIONAL publisher", "1", Guid.NewGuid(), Guid.NewGuid(), "FICTIONAL review",
        [new("vessel.flag", "Declared"), new("vessel.gt", "HumanAttested", 24)], new(Guid.NewGuid(), "FICTIONAL frequency", "FICTIONAL evidence", "FICTIONAL verifier", 24, false, false, "synthetic/only"),
        ImpactReview: "FICTIONAL impact review", PrimarySource: new("FICTIONAL issuer", "FICTIONAL instrument", "synthetic/primary-text", "PRIMARY"));
    private static string? Step(string? prior, string next, QualificationContent c, bool independent = true, bool secondPerson = true, TransitionEvidence? evidence = null, RuleLifecycle? lifecycle = null) =>
        RegulatoryQualificationPolicy.Transition(prior, next, c, independent, secondPerson, evidence ?? Evidence, new DateOnly(2026, 11, 2), lifecycle ?? new RuleLifecycle("DRAFT", "2026-01-01"));

    [Fact]
    public void Draft_can_be_incomplete_but_review_and_qualification_cannot_be_manufactured()
    {
        Assert.Null(RegulatoryQualificationPolicy.Transition(null, "DRAFT", new(), false, false, null, new(2026, 11, 2), new RuleLifecycle("DRAFT", "2026-01-01")));
        Assert.NotEmpty(RegulatoryQualificationPolicy.Missing(new()));
        var partial = Complete() with { Control = new(null, "FICTIONAL frequency", null, null, null, null, null, null) };
        RegulatoryQualificationPolicy.Validate(partial);
        Assert.Contains("CONTROL_POLICY_MISSING", RegulatoryQualificationPolicy.Missing(partial));
        Assert.Equal("incomplete_qualification", Step("DRAFT", "IN_REVIEW", new()));
        Assert.Equal("independent_reviewer_required", Step("IN_REVIEW", "IN_PRINCIPLE", Complete(), independent: false));
        Assert.Null(Step("IN_REVIEW", "IN_PRINCIPLE", Complete()));
    }

    [Fact]
    public void The_RAD_015_order_is_one_step_forward_and_a_correction_always_returns_to_draft()
    {
        var c = Complete(); var effective = new RuleLifecycle("FUTURE_EFFECTIVE", "2026-01-01");
        Assert.Null(Step("DRAFT", "IN_REVIEW", c));
        Assert.Null(Step("IN_REVIEW", "IN_PRINCIPLE", c));
        Assert.Null(Step("IN_PRINCIPLE", "ADOPTED", c));
        Assert.Null(Step("ADOPTED", "FUTURE_EFFECTIVE", c));
        Assert.Null(Step("ADOPTED", "AWAITING", c with { Trigger = "FICTIONAL acceptance trigger" }));
        Assert.Null(Step("AWAITING", "FUTURE_EFFECTIVE", c));
        Assert.Null(Step("FUTURE_EFFECTIVE", "IN_FORCE", c, lifecycle: effective));
        Assert.Null(Step("IN_FORCE", "SUPERSEDED", c with { SupersedingRuleId = Guid.NewGuid(), SupersedingRuleRevision = 1 }));
        // Skipping a step, going back without DRAFT, or superseding a non-in-force rule is refused.
        foreach (var (prior, next) in new[] { ("IN_REVIEW", "IN_FORCE"), ("IN_REVIEW", "ADOPTED"), ("DRAFT", "IN_PRINCIPLE"), ("IN_PRINCIPLE", "FUTURE_EFFECTIVE"),
            ("ADOPTED", "IN_FORCE"), ("AWAITING", "IN_FORCE"), ("IN_FORCE", "ADOPTED"), ("ADOPTED", "IN_PRINCIPLE"), ("ADOPTED", "SUPERSEDED"), ((string?)null, "IN_REVIEW"), ("SUPERSEDED", "IN_FORCE") })
            Assert.Equal("invalid_qualification_transition", Step(prior, next, c, lifecycle: effective));
        // A correction of a rule that admits nothing is free; withdrawing an admitted rule needs a second person and evidence (QA 13.12.2026).
        foreach (var prior in new[] { "IN_REVIEW", "IN_PRINCIPLE", "SUPERSEDED" })
            Assert.Null(RegulatoryQualificationPolicy.Transition(prior, "DRAFT", new(), false, false, null, new(2026, 11, 2), effective));
        foreach (var prior in new[] { "ADOPTED", "AWAITING", "FUTURE_EFFECTIVE", "IN_FORCE" })
            Assert.Null(RegulatoryQualificationPolicy.Transition(prior, "DRAFT", new(), false, true, Evidence, new(2026, 11, 2), effective));
        Assert.Equal(new[] { "IN_REVIEW" }, RegulatoryQualificationPolicy.Next("DRAFT"));
        Assert.Equal(new[] { "AWAITING", "FUTURE_EFFECTIVE" }, RegulatoryQualificationPolicy.Next("ADOPTED"));
        Assert.Empty(RegulatoryQualificationPolicy.Next("SUPERSEDED"));
    }

    [Fact]
    public void The_same_person_cannot_record_two_consecutive_transitions()
    {
        foreach (var (prior, next) in new[] { ("DRAFT", "IN_REVIEW"), ("IN_REVIEW", "IN_PRINCIPLE"), ("IN_PRINCIPLE", "ADOPTED"), ("ADOPTED", "FUTURE_EFFECTIVE") })
            Assert.Equal("second_person_required", Step(prior, next, Complete(), secondPerson: false));
    }

    [Fact]
    public void Every_transition_after_draft_needs_a_source_locator_and_a_note()
    {
        foreach (var missing in new TransitionEvidence?[] { null, new(null, "FICTIONAL note"), new("synthetic/locator", null) })
            Assert.Equal("transition_evidence_required", RegulatoryQualificationPolicy.Transition("IN_REVIEW", "IN_PRINCIPLE", Complete(), true, true, missing, new(2026, 11, 2), new RuleLifecycle("DRAFT", "2026-01-01")));
        RegulatoryQualificationPolicy.ValidateEvidence(new("synthetic/locator", "Line one\nline two"));
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.ValidateEvidence(new(" padded", "note")));
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.ValidateEvidence(new(new string('x', 2001), "note")));
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.ValidateEvidence(new("synthetic/locator", "tab\tnote")));
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.ValidateEvidence(new("", "note")));
    }

    [Fact]
    public void In_principle_needs_an_impact_review_but_not_the_exact_source_text()
    {
        // MEPC 85 style item: known from secondary reporting only, no primary text and no source bytes.
        var tracked = Complete() with { SourceBytesBase64 = null, PrimarySource = new("FICTIONAL issuer", "FICTIONAL instrument", "synthetic/press-report", "SECONDARY_UNVERIFIED") };
        Assert.Contains("EXACT_SOURCE_BYTES_MISSING", RegulatoryQualificationPolicy.Missing(tracked));
        Assert.Null(Step("DRAFT", "IN_REVIEW", tracked));
        Assert.Null(Step("IN_REVIEW", "IN_PRINCIPLE", tracked));
        Assert.Equal("impact_review_required", Step("IN_REVIEW", "IN_PRINCIPLE", tracked with { ImpactReview = null }));
        // ...but it can never go further while the text is missing.
        Assert.Equal("incomplete_qualification", Step("IN_PRINCIPLE", "ADOPTED", tracked));
        Assert.Equal("incomplete_qualification", Step("IN_REVIEW", "IN_PRINCIPLE", tracked with { Publisher = null }));
    }

    [Fact]
    public void Adopted_and_later_states_require_a_primary_source_with_a_locator()
    {
        var c = Complete(); var effective = new RuleLifecycle("FUTURE_EFFECTIVE", "2026-01-01");
        foreach (var source in new QualifiedPrimarySource?[] { null, new("FICTIONAL issuer", "FICTIONAL instrument", "synthetic/press", "SECONDARY_UNVERIFIED"),
            new("FICTIONAL issuer", "FICTIONAL instrument", null, "PRIMARY"), new("FICTIONAL issuer", "FICTIONAL instrument", "synthetic/primary", null) }) {
            Assert.Equal("primary_source_required", Step("IN_PRINCIPLE", "ADOPTED", c with { PrimarySource = source }));
            Assert.Equal("primary_source_required", Step("ADOPTED", "FUTURE_EFFECTIVE", c with { PrimarySource = source }));
            Assert.Equal("primary_source_required", Step("FUTURE_EFFECTIVE", "IN_FORCE", c with { PrimarySource = source }, lifecycle: effective));
            Assert.Null(Step("IN_REVIEW", "IN_PRINCIPLE", c with { PrimarySource = source }));
            // A legacy record without a primary source can always be retired.
            Assert.Null(Step("IN_FORCE", "SUPERSEDED", c with { PrimarySource = source, SupersedingRuleId = Guid.NewGuid(), SupersedingRuleRevision = 1 }));
        }
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.Validate(c with { PrimarySource = new("FICTIONAL issuer", null, "synthetic/primary", "OFFICIAL") }));
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.Validate(c with { PrimarySource = new(" padded", null, null, "PRIMARY") }));
    }

    [Fact]
    public void Future_lifecycle_never_becomes_in_force_by_time_and_current_date_is_guarded()
    {
        var c = Complete(); var later = new RuleLifecycle("FUTURE_EFFECTIVE", "2027-01-01");
        Assert.Equal("outside_effective_dates", Step("FUTURE_EFFECTIVE", "IN_FORCE", c, lifecycle: later));
        Assert.Equal("impact_review_required", Step("ADOPTED", "FUTURE_EFFECTIVE", c with { ImpactReview = null }, lifecycle: later));
        Assert.Equal("acceptance_trigger_required", Step("ADOPTED", "AWAITING", c, lifecycle: later));
        Assert.Equal("superseding_rule_required", Step("IN_FORCE", "SUPERSEDED", c, lifecycle: later));
    }

    [Fact]
    public void Verified_profile_policy_cannot_be_downgraded_to_declaration_and_source_bytes_have_exact_hash()
    {
        var c = Complete(); RegulatoryQualificationPolicy.Validate(c);
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.Validate(c with { Inputs = [new("vessel.gt", "Declared")] }));
        Assert.NotEqual(RegulatoryQualificationPolicy.SourceHash(c), RegulatoryQualificationPolicy.SourceHash(c with { SourceBytesBase64 = Convert.ToBase64String("FICTIONAL source bytes\n"u8.ToArray()) }));
        Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.Validate(c with { Inputs = [new("vessel.flag", "Declared"), new("vessel.flag", "HumanAttested")] }));
    }

    [Fact]
    public void A_legacy_content_without_primary_source_serializes_byte_identically()
    {
        var legacy = Complete() with { PrimarySource = null };
        var json = System.Text.Json.JsonSerializer.Serialize(legacy, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.DoesNotContain("primarySource", json);
    }

    // QA 13.12.2026: withdrawing an admitted rule to DRAFT drops its mandatory controls; it needs a second person and evidence.
    [Theory]
    [InlineData("ADOPTED")]
    [InlineData("AWAITING")]
    [InlineData("FUTURE_EFFECTIVE")]
    [InlineData("IN_FORCE")]
    public void Withdrawing_an_admitted_rule_to_draft_needs_a_second_person_and_evidence(string prior)
    {
        var none = RegulatoryQualificationPolicy.Transition(prior, "DRAFT", Complete(), true, true, null, new(2026, 11, 2), new RuleLifecycle("DRAFT", "2026-01-01"));
        Assert.Equal("transition_evidence_required", none);
        Assert.Equal("second_person_required", Step(prior, "DRAFT", Complete(), secondPerson: false));
        Assert.Null(Step(prior, "DRAFT", Complete()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("DRAFT")]
    [InlineData("IN_REVIEW")]
    [InlineData("IN_PRINCIPLE")]
    [InlineData("SUPERSEDED")]
    public void Correcting_a_rule_that_admits_nothing_stays_free(string? prior) =>
        Assert.Null(RegulatoryQualificationPolicy.Transition(prior, "DRAFT", new(), false, false, null, new(2026, 11, 2), new RuleLifecycle("DRAFT", "2026-01-01")));

    [Fact]
    public void Input_policy_bound_follows_the_controlled_catalog_including_the_RAD_012_voyage_field()
    {
        // RAD-012 added voyage.euPortCall: a policy naming every catalog field (24) is admitted, not cut at the old literal 23.
        var all = ApplicabilityEngine.Fields.Keys.Select(f => new QualifiedInputPolicy(f, "HumanAttested")).ToArray();
        Assert.Equal(24, all.Length);
        RegulatoryQualificationPolicy.Validate(Complete() with { Inputs = all });
        Assert.Equal("invalid_input_policy", Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.Validate(Complete() with { Inputs = [.. all, all[0]] })).Message);
        Assert.Equal("invalid_input_policy", Assert.Throws<ArgumentException>(() => RegulatoryQualificationPolicy.Validate(Complete() with { Inputs = [new("voyage.unknown", "HumanAttested")] })).Message);
    }
}
