using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-11, ISM Code 5.1.5. FICTIONAL content only.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-11")]
public sealed class SmsReviewPolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);
    private const string Why = "FICTIONAL reason of a tester";
    private static SmsReviewContent Full() => new(new(2026, 1, 1), new(2026, 6, 30), [.. SmsReviewPolicy.Sections.Select(s => new SmsReviewSection(s, "EFFECTIVE", null, null))], [], [], [], "FICTIONAL conclusion");
    private static SmsReviewContent With(string section, string? result, string? remarks = null) { var c = Full(); return c with { Sections = [.. c.Sections.Select(s => s.Code == section ? s with { Result = result, Remarks = remarks } : s)] }; }

    [Fact]
    public void A_draft_may_be_empty_and_a_submission_names_everything_that_is_open()
    {
        Assert.True(SmsReviewPolicy.Valid(SmsReviewContent.Empty)); Assert.Empty(SmsReviewPolicy.Missing(Full(), Today));
        Assert.Equal(["period", "sections", "reviewed_section", "conclusion"], SmsReviewPolicy.Missing(SmsReviewContent.Empty, Today));
        Assert.Equal(["period_not_over"], SmsReviewPolicy.Missing(Full() with { PeriodTo = Today.AddDays(1) }, Today));
        Assert.Equal(["sections"], SmsReviewPolicy.Missing(With("ISM_7", null), Today));
        // Not reviewed is an answer with a reason; a deficiency needs a finding.
        Assert.Equal(["section_remarks"], SmsReviewPolicy.Missing(With("ISM_7", "NOT_REVIEWED"), Today)); Assert.Empty(SmsReviewPolicy.Missing(With("ISM_7", "NOT_REVIEWED", "FICTIONAL not in this period"), Today));
        var deficient = With("ISM_8", "DEFICIENT", "FICTIONAL contact list is old"); Assert.Equal(["deficiency_finding"], SmsReviewPolicy.Missing(deficient, Today));
        Assert.Empty(SmsReviewPolicy.Missing(deficient with { Findings = [new(Guid.NewGuid(), "ISM_8", "FICTIONAL finding")] }, Today));
    }

    [Fact]
    public void Unknown_values_double_rows_and_foreign_findings_are_refused()
    {
        var c = Full(); var id = Guid.NewGuid();
        Assert.False(SmsReviewPolicy.Valid(With("ISM_7", "READY"))); Assert.False(SmsReviewPolicy.Valid(c with { PeriodTo = new(2025, 1, 1) })); Assert.False(SmsReviewPolicy.Valid(c with { Sections = [c.Sections[0], c.Sections[0]] }));
        Assert.False(SmsReviewPolicy.Valid(c with { Evidence = [new("COMPLAINT", id, null, null)] })); Assert.False(SmsReviewPolicy.Valid(c with { Evidence = [new("DRILL", id, null, null), new("DRILL", id, "ISM_8", 2)] }));
        Assert.False(SmsReviewPolicy.Valid(c with { Recommendations = [new(id, "ISM_8", "FICTIONAL", Guid.NewGuid(), null)] }));
    }

    [Fact]
    public void Without_a_company_interval_nothing_is_in_time()
    {
        Assert.Equal(new SmsReviewDue("NO_INTERVAL", null), SmsReviewPolicy.Due(Today, null, Today)); Assert.Equal(new SmsReviewDue("NO_INTERVAL", null), SmsReviewPolicy.Due(null, null, Today));
        Assert.Equal(new SmsReviewDue("NEVER_REVIEWED", null), SmsReviewPolicy.Due(null, 365, Today));
        Assert.Equal(new SmsReviewDue("NOT_DUE", Today), SmsReviewPolicy.Due(Today.AddDays(-30), 30, Today)); Assert.Equal(new SmsReviewDue("OVERDUE", Today.AddDays(-1)), SmsReviewPolicy.Due(Today.AddDays(-31), 30, Today));
    }

    [Fact]
    public void The_writer_never_answers_and_the_owner_never_verifies()
    {
        var master = Guid.NewGuid(); var dpa = Guid.NewGuid(); var owner = Guid.NewGuid(); var other = Guid.NewGuid();
        var acknowledge = SmsReviewPolicy.Step("SUBMITTED", "ACKNOWLEDGE")!; Assert.Equal("separation_of_duties", SmsReviewPolicy.Take(acknowledge, null, master, [master])); Assert.Null(SmsReviewPolicy.Take(acknowledge, null, dpa, [master]));
        Assert.Equal("invalid_reason", SmsReviewPolicy.Take(SmsReviewPolicy.Step("SUBMITTED", "RETURN")!, "short", dpa, [master]));
        var report = SmsReviewPolicy.RecommendationStep("ACCEPTED", "REPORT")!; Assert.Equal("permission_denied", SmsReviewPolicy.Take(report, Why, other, [master], owner, null, [dpa])); Assert.Null(SmsReviewPolicy.Take(report, Why, owner, [master], owner, null, [dpa]));
        var verify = SmsReviewPolicy.RecommendationStep("COMPLETION_REPORTED", "VERIFY")!; Assert.Equal("separation_of_duties", SmsReviewPolicy.Take(verify, Why, owner, [master], owner, owner, [dpa])); Assert.Null(SmsReviewPolicy.Take(verify, Why, other, [master], owner, owner, [dpa])); Assert.Equal("separation_of_duties", SmsReviewPolicy.Take(verify, Why, dpa, [master], owner, owner, [dpa]));
        Assert.Null(SmsReviewPolicy.RecommendationStep("AWAITING", "VERIFY")); Assert.Null(SmsReviewPolicy.Step("SUBMITTED", "SAVE")); Assert.Null(SmsReviewPolicy.Step("WITHDRAWN", "REVISE"));
    }

    [Fact]
    public void A_correction_keeps_the_recommendations_the_company_decided_about()
    {
        var finding = new SmsReviewFinding(Guid.NewGuid(), "ISM_8", "FICTIONAL finding"); var one = new SmsReviewRecommendation(Guid.NewGuid(), "ISM_8", "FICTIONAL one", finding.Id, null); var two = one with { Id = Guid.NewGuid(), FindingId = null };
        var before = Full() with { Findings = [finding], Recommendations = [one, two] };
        Assert.True(SmsReviewPolicy.Keeps(before, before with { Recommendations = [one] }, [one.Id])); Assert.False(SmsReviewPolicy.Keeps(before, before with { Recommendations = [two] }, [one.Id]));
        Assert.False(SmsReviewPolicy.Keeps(before, before with { Recommendations = [one with { Text = "FICTIONAL changed" }, two] }, [one.Id])); Assert.False(SmsReviewPolicy.Keeps(before, before with { Findings = [finding with { Text = "FICTIONAL changed" }] }, [one.Id]));
    }

    [Fact]
    public void The_interval_rule_has_exactly_one_entry_with_days()
    {
        const string kind = CompanyRulePolicy.SmsReview; var rule = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL basis" }; var item = new RuleItem("REVIEW", "FICTIONAL review", null, null, null, IntervalDays: 365);
        Assert.Contains("items", CompanyRulePolicy.Missing(kind, rule)); Assert.Equal(["item_incomplete"], CompanyRulePolicy.Missing(kind, rule with { Items = [item with { IntervalDays = null }] })); Assert.Empty(CompanyRulePolicy.Missing(kind, rule with { Items = [item] }));
        Assert.True(CompanyRulePolicy.ValidDraft(kind, rule with { Items = [item] })); Assert.False(CompanyRulePolicy.ValidDraft(kind, rule with { Items = [item, item with { Key = "SECOND" }] })); Assert.False(CompanyRulePolicy.ValidDraft(kind, rule with { Items = [item with { IntervalDays = 0 }] }));
    }

    [Fact]
    public void Only_the_roles_of_the_vessel_write_and_only_the_dpa_role_answers()
    {
        foreach (var bundle in MembershipRoleBundles.All.Where(b => !b.CatalogResolved)) {
            Assert.Equal(bundle.Code is "master" or "tug-master", bundle.Permissions.Contains(SmsReviewPolicy.WritePermission)); Assert.Equal(bundle.Code == "dpa-hseq", bundle.Permissions.Contains(SmsReviewPolicy.DpaPermission));
            Assert.DoesNotContain(SmsReviewPolicy.VerifyPermission, bundle.Permissions);
        }
    }
}
