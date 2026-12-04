using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

[Trait("Requirement", "SCREENS-CARGO")]
public sealed class CargoRecordPolicyTests
{
    private static CargoContent Content(string form = CargoCasePolicy.Unknown) => new("FICTIONAL-1", "FICTIONAL cargo", form, "FICTIONAL shipper", null,
        new(null, null, null, [], CargoCasePolicy.Unknown, CargoCasePolicy.Unknown, null, null, null, null, null, null, [], [], [], []), new(null, null, []));

    [Fact]
    public void State_follows_the_allowed_steps_only()
    {
        Assert.Equal("SUBMITTED", CargoCasePolicy.Next("DRAFT", "SUBMIT")); Assert.Equal("DRAFT", CargoCasePolicy.Next("SUBMITTED", "CORRECT"));
        Assert.Equal("CLOSED", CargoCasePolicy.Next("SUBMITTED", "CLOSE")); Assert.Equal("SUBMITTED", CargoCasePolicy.Next("CLOSED", "REOPEN"));
        Assert.Equal("RETRACTED", CargoCasePolicy.Next("RETRACTION_REQUESTED", "ACCEPT_RETRACTION", "DRAFT"));
        Assert.Equal("DRAFT", CargoCasePolicy.Next("RETRACTION_REQUESTED", "REJECT_RETRACTION", "DRAFT")); Assert.Null(CargoCasePolicy.Next("RETRACTION_REQUESTED", "REJECT_RETRACTION"));
        Assert.Null(CargoCasePolicy.Next("DRAFT", "CLOSE")); Assert.Null(CargoCasePolicy.Next("CLOSED", "CORRECT"));
        Assert.All(CargoCasePolicy.RevisionActions, a => Assert.Null(CargoCasePolicy.Next("RETRACTED", a, "SUBMITTED")));
    }

    // The check digit of the published ISO 6346 example, not a real unit of a customer.
    [Theory]
    [InlineData("CSQU3054383", true)]
    [InlineData("CSQU3054384", false)]
    [InlineData("csqu3054383", false)]
    [InlineData("CSQX3054383", false)]
    [InlineData("CSQU305438", false)]
    [InlineData("CSQU3054383\n", false)]
    public void Container_number_needs_the_right_check_digit(string value, bool valid) => Assert.Equal(valid, CargoCasePolicy.ContainerNumber(value));

    [Theory]
    [InlineData("0", false, true)]
    [InlineData("12.500000", false, true)]
    [InlineData("-18.5", true, true)]
    [InlineData("-18.5", false, false)]
    [InlineData("1,5", true, false)]
    [InlineData("012", true, false)]
    [InlineData("1e3", true, false)]
    [InlineData("", true, false)]
    [InlineData(null, false, true)]
    public void Numbers_are_kept_as_decimal_text(string? value, bool signed, bool valid) => Assert.Equal(valid, CargoCasePolicy.IsDecimal(value, signed));

    [Theory]
    [InlineData("0001", true)]
    [InlineData("UN0001", false)]
    [InlineData("001", false)]
    [InlineData(null, true)]
    public void Un_number_is_checked_for_its_shape_only(string? value, bool valid) => Assert.Equal(valid, CargoCasePolicy.UnShape(value));

    [Fact]
    public void Gaps_stay_visible_and_follow_the_rights_of_the_reader()
    {
        var packaged = CargoCasePolicy.Missing(Content(CargoCasePolicy.Packaged), true, true);
        Assert.Contains("unNumber", packaged); Assert.Contains("marinePollutant", packaged); Assert.Contains("DOCUMENT_PACKING_CERTIFICATE", packaged); Assert.Contains("units", packaged); Assert.DoesNotContain("bulkSchedule", packaged);
        Assert.Contains("DOCUMENT_TML_SOURCE", CargoCasePolicy.Missing(Content(CargoCasePolicy.SolidBulk), true, true));
        Assert.Equal(["form", "declaredAt"], CargoCasePolicy.Missing(Content(), false, false));
        // A declaration is not a packing certificate: one paper never fills the place of another.
        var paper = Content(CargoCasePolicy.Packaged); paper = paper with { Details = paper.Details with { Documents = [new("DECLARATION", "FICTIONAL-DGD", null, null, null, null, null, null, null, null, null, null)] } };
        var missing = CargoCasePolicy.Missing(paper, true, true); Assert.DoesNotContain("DOCUMENT_DECLARATION", missing); Assert.Contains("DOCUMENT_PACKING_CERTIFICATE", missing);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid RuleId = Guid.Parse("00000000-0000-4000-8000-0000000a6204");
    private static CargoReadinessPolicy.Rule Rule(Func<CompanyRuleContent, CompanyRuleContent>? change = null)
    {
        var c = CompanyRuleContent.Empty with { Title = "FICTIONAL rules", Basis = "FICTIONAL basis", ValidityMinutes = 1440, AcceptableAreas = ["PACKAGED"], RequiredInputs = ["DECLARATION"],
            Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.CargoApprovals)], Items = [.. CompanyRulePolicy.CargoAreas.Select(a => new RuleItem(a, "FICTIONAL question", a, a is "CLASSIFICATION" or "SEGREGATION" or "GRAIN_PLAN", a == "GRAIN_PLAN"))] };
        return new(RuleId, change == null ? c : change(c));
    }
    private static CargoReadinessPolicy.Observation Seen(string kind, string? review, long version = 1, Guid? supersedes = null, Guid? rule = null, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), supersedes, version, kind, review, Now.AddHours(-2), review is "PASS" or "NOT_APPLICABLE" ? rule ?? RuleId : null);
    private static readonly CargoDocument Paper = new("DECLARATION", "FICTIONAL-DGD", null, null, null, new DateOnly(2026, 12, 10), null, null, null, null, null, null);
    private static readonly CargoReadinessPolicy.Facts Good = new("SUBMITTED", 1, "PACKAGED", false, [Paper], true, [new(1, "VERIFIED", Now.AddHours(-1), RuleId)], [Seen("SEGREGATION", "PASS"), Seen("GRAIN_PLAN", "NOT_APPLICABLE")]);

    [Fact]
    public void Ready_needs_every_point_of_the_company_rule_and_ends_with_the_first_of_them()
    {
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Cargo, Rule().Content)); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Cargo, Rule().Content));
        var ready = CargoReadinessPolicy.Assess(Good, Rule(), Now); Assert.Equal(("READY", "APPLICABLE", Now.AddHours(22)), (ready.Result, ready.Applicability, ready.ValidUntil)); Assert.Empty(ready.Reasons);
        void Unknown(CargoReadinessPolicy.Facts f, string reason, CargoReadinessPolicy.Rule? rule = null, DateTimeOffset? now = null) {
            var a = CargoReadinessPolicy.Assess(f, rule ?? Rule(), now ?? Now); Assert.Equal("UNKNOWN", a.Result); Assert.Contains(reason, a.Reasons); Assert.Null(a.ValidUntil); }
        Assert.Equal(["CARGO_RULE_SET_MISSING"], CargoReadinessPolicy.Assess(Good, null, Now).Reasons); Assert.Equal("UNRESOLVED", CargoReadinessPolicy.Assess(Good, null, Now).Applicability);
        Unknown(Good with { State = "DRAFT" }, "DECLARATION_NOT_SUBMITTED"); Unknown(Good with { State = "CLOSED" }, "DECLARATION_CLOSED"); Unknown(Good with { State = "RETRACTION_REQUESTED" }, "RETRACTION_OPEN"); Unknown(Good with { Gaps = true }, "DECLARATION_INCOMPLETE");
        Unknown(Good with { Form = "UNKNOWN" }, "CARGO_FORM_NOT_COVERED"); Unknown(Good with { Documents = [] }, "REQUIRED_PAPER_MISSING"); Unknown(Good with { VoyageCurrent = false }, "VOYAGE_NOT_CONFIRMED");
        Unknown(Good with { Documents = [Paper with { ValidUntil = new DateOnly(2026, 12, 3) }] }, "RESULT_EXPIRED"); Unknown(Good, "RESULT_EXPIRED", null, Now.AddHours(22));
        Unknown(Good with { Classifications = [] }, "CLASSIFICATION_NOT_CONFIRMED"); Unknown(Good with { Classifications = [new(1, "INCONCLUSIVE", Now, null)] }, "CLASSIFICATION_NOT_CONFIRMED");
        // A newer rule version invalidates the decisions of the old one.
        Unknown(Good, "CARGO_RULE_CHANGED", Rule() with { Id = Guid.NewGuid() });
        // Missing, unreviewed, unknown and additional unreviewed checks stay open.
        foreach (var rest in new CargoReadinessPolicy.Observation[][] { [], [Seen("SEGREGATION", null)], [Seen("SEGREGATION", "UNKNOWN")], [Seen("SEGREGATION", "PASS"), Seen("SEGREGATION", null)] }) Unknown(Good with { Observations = [.. rest, Seen("GRAIN_PLAN", "NOT_APPLICABLE")] }, "CONTROL_NOT_ACCEPTED");
        // A correction of a passed check takes the pass away until it was reviewed.
        var passed = Seen("SEGREGATION", "PASS"); Unknown(Good with { Observations = [passed, Seen("SEGREGATION", null, supersedes: passed.Id), Seen("GRAIN_PLAN", "NOT_APPLICABLE")] }, "CONTROL_NOT_ACCEPTED");
    }

    [Fact]
    public void A_known_failure_counts_until_the_same_point_was_reviewed_again()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(); var failed = Seen("MARKING", "FAIL", id: a); var correction = Seen("MARKING", null, supersedes: a, id: b);
        Assert.True(CargoReadinessPolicy.Failed([failed], 1)); Assert.True(CargoReadinessPolicy.Failed([failed, correction], 1));
        Assert.False(CargoReadinessPolicy.Failed([failed, correction with { Review = "UNKNOWN" }], 1)); Assert.True(CargoReadinessPolicy.Failed([failed, correction with { Review = "FAIL" }], 1)); Assert.False(CargoReadinessPolicy.Failed([failed with { Review = null }], 1));
        // The author cannot remove a failure or a rejection with a corrected and newly submitted declaration, and not while it is a draft either.
        Assert.True(CargoReadinessPolicy.Failed([failed], 2)); Assert.True(CargoReadinessPolicy.Failed([failed, Seen("SEGREGATION", "PASS", 2)], 2)); Assert.False(CargoReadinessPolicy.Failed([failed, Seen("MARKING", "UNKNOWN", 2)], 2));
        foreach (var state in new[] { "DRAFT", "SUBMITTED", "CLOSED" }) foreach (var rule in new[] { null, Rule() }) {
            Assert.Equal("NOT_READY", CargoReadinessPolicy.Assess(Good with { State = state, Version = 2, Observations = [failed] }, rule, Now).Result);
            Assert.Equal("NOT_READY", CargoReadinessPolicy.Assess(Good with { State = state, Version = 2, Classifications = [new(1, "REJECTED", Now, null)] }, rule, Now).Result);
        }
        Assert.Equal("UNKNOWN", CargoReadinessPolicy.Assess(Good with { Version = 2, Classifications = [new(1, "REJECTED", Now, null), new(2, "INCONCLUSIVE", Now, null)] }, Rule(), Now).Result);
    }

    [Fact]
    public void A_classification_is_confirmed_again_only_when_it_is_out_of_date_and_can_always_be_rejected()
    {
        bool may(CargoReadinessPolicy.Classification? last, string result, CargoReadinessPolicy.Rule? rule, int hours = 0) => CargoReadinessPolicy.MayReview(last, 1, result, rule, Now.AddHours(hours)); CargoReadinessPolicy.Classification verified = new(1, "VERIFIED", Now, RuleId);
        Assert.True(may(null, "VERIFIED", Rule())); Assert.False(may(verified, "VERIFIED", Rule())); Assert.True(may(verified, "REJECTED", Rule())); Assert.True(may(verified, "VERIFIED", Rule(), 24)); Assert.True(may(verified, "VERIFIED", Rule() with { Id = Guid.NewGuid() }));
        Assert.True(may(verified, "INCONCLUSIVE", null)); Assert.False(may(new(1, "REJECTED", Now, null), "VERIFIED", Rule())); Assert.False(may(new(1, "INCONCLUSIVE", Now, null), "VERIFIED", Rule())); Assert.True(may(new(0, "REJECTED", Now, null), "VERIFIED", Rule()));
    }

    [Fact]
    public void A_positive_decision_needs_a_good_answer_to_every_required_question()
    {
        var rule = Rule(c => c with { Items = [.. c.Items, new("SEG-2", "FICTIONAL question", "SEGREGATION", false, false)] }).Content;
        string? pass(params (string Key, string Answer)[] answers) => CargoReadinessPolicy.Refusal(rule, "SEGREGATION", "PASS", [.. answers.Select(a => new RuleAnswer(a.Key, a.Answer, a.Answer == "YES" ? null : "FICTIONAL note"))]);
        Assert.Null(pass(("SEGREGATION", "YES"), ("SEG-2", "UNKNOWN"))); Assert.Equal("cargo_questions_open", pass(("SEGREGATION", "UNKNOWN"), ("SEG-2", "YES"))); Assert.Equal("cargo_questions_open", pass(("SEGREGATION", "NO"), ("SEG-2", "YES")));
        Assert.Equal("invalid_request", pass(("SEGREGATION", "YES"))); Assert.Equal("invalid_request", pass(("SEGREGATION", "NOT_APPLICABLE"), ("SEG-2", "YES"))); Assert.Equal("invalid_request", CargoReadinessPolicy.Refusal(rule, "SEGREGATION", "PASS", null));
        Assert.Null(CargoReadinessPolicy.Refusal(rule, "GRAIN_PLAN", "NOT_APPLICABLE", [new("GRAIN_PLAN", "NOT_APPLICABLE", "FICTIONAL note")])); Assert.Equal("cargo_questions_open", CargoReadinessPolicy.Refusal(rule, "GRAIN_PLAN", "NOT_APPLICABLE", [new("GRAIN_PLAN", "YES", null)]));
        // Every answer "not applicable" is no passed check.
        Assert.Equal("cargo_questions_open", CargoReadinessPolicy.Refusal(rule, "GRAIN_PLAN", "PASS", [new("GRAIN_PLAN", "NOT_APPLICABLE", "FICTIONAL note")]));
    }

    [Fact]
    public void Reported_outcomes_follow_the_rule_and_only_a_good_report_can_be_accepted()
    {
        Assert.Equal(["UNKNOWN", "ATTENTION", "INCORRECT", "CORRECT"], CargoObservationPolicy.Offered("MARKING", null));
        Assert.All(CargoObservationPolicy.Kinds.Except(["SEGREGATION", "MARKING", "COMPATIBILITY"]), k => Assert.Equal(["UNKNOWN"], CargoObservationPolicy.Offered(k, null)));
        Assert.Equal(["UNKNOWN", "ATTENTION", "FAIL", "PASS"], CargoObservationPolicy.Offered("EQUIPMENT", Rule().Content)); Assert.Contains("NOT_APPLICABLE", CargoObservationPolicy.Offered("GRAIN_PLAN", Rule().Content));
        foreach (var bad in new[] { "UNKNOWN", "ATTENTION", "REVIEW", "FAIL", "INCORRECT", "NOT_APPLICABLE" }) Assert.False(CargoObservationPolicy.Supports(bad, "PASS")); Assert.True(CargoObservationPolicy.Supports("CORRECT", "PASS"));
        Assert.False(CargoObservationPolicy.Supports("UNKNOWN", "NOT_APPLICABLE")); Assert.True(CargoObservationPolicy.Supports("PASS", "FAIL"));
    }
}
