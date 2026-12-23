using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-06 crew self-service and NP-09 starter risk matrices. FICTIONAL people (random ids) only.
public sealed class CrewSelfServicePolicyTests
{
    private static readonly Guid Holder = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string Why = "FICTIONAL checked against the original";

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void One_person_behind_the_account_is_linked_none_or_two_is_not()
    {
        Assert.Equal(CrewSelfServicePolicy.NotLinked, CrewSelfServicePolicy.LinkState([]));
        Assert.Equal(CrewSelfServicePolicy.Linked, CrewSelfServicePolicy.LinkState([Holder, Holder]));
        Assert.Equal(CrewSelfServicePolicy.Ambiguous, CrewSelfServicePolicy.LinkState([Holder, Other]));
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void A_draft_needs_a_type_and_an_expiry_not_before_the_issue()
    {
        var day = new DateOnly(2026, 1, 1);
        Assert.True(CrewSelfServicePolicy.ValidDraft("FICTIONAL STCW II/1", null, null, null, null));
        Assert.True(CrewSelfServicePolicy.ValidDraft("FICTIONAL", "N-1", "FICTIONAL issuer", day, day));
        Assert.False(CrewSelfServicePolicy.ValidDraft(null, null, null, null, null));
        Assert.False(CrewSelfServicePolicy.ValidDraft(" padded ", null, null, null, null));
        Assert.False(CrewSelfServicePolicy.ValidDraft("FICTIONAL", null, null, day, day.AddDays(-1)));
        Assert.False(CrewSelfServicePolicy.ValidDraft("FICTIONAL", new string('9', 65), null, null, null));
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void Only_another_known_person_verifies_and_only_a_scanned_document()
    {
        string? Review(string decision, Guid[] reviewer, bool active = true, bool clean = true, string state = CrewSelfServicePolicy.Draft, string? reason = Why) =>
            CrewSelfServicePolicy.Review(state, decision, reason, Holder, reviewer, active, clean);
        Assert.Null(Review("VERIFY", [Other]));
        Assert.Null(Review("REJECT", [Other], clean: false));
        // An ended link of the reviewer to the holder still makes the reviewer the holder.
        Assert.Equal("separation_of_duties", Review("VERIFY", [Other, Holder]));
        Assert.Equal("reviewer_person_required", Review("VERIFY", [], active: false));
        Assert.Equal("credential_file_missing", Review("VERIFY", [Other], clean: false));
        Assert.Equal("invalid_state", Review("VERIFY", [Other], state: CrewSelfServicePolicy.Withdrawn));
        Assert.Equal("invalid_reason", Review("VERIFY", [Other], reason: "short"));
        Assert.Equal("invalid_reason", Review("ACCEPT", [Other]));
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void The_holder_withdraws_only_the_own_open_draft()
    {
        Assert.Null(CrewSelfServicePolicy.Withdraw(CrewSelfServicePolicy.Draft, true));
        Assert.Equal("permission_denied", CrewSelfServicePolicy.Withdraw(CrewSelfServicePolicy.Draft, false));
        Assert.Equal("invalid_state", CrewSelfServicePolicy.Withdraw(CrewSelfServicePolicy.Verified, true));
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void A_correction_is_a_request_that_somebody_else_answers()
    {
        Assert.True(CrewSelfServicePolicy.ValidRequest("EMAIL", "FICTIONAL new address"));
        Assert.False(CrewSelfServicePolicy.ValidRequest("SALARY", "FICTIONAL"));
        Assert.False(CrewSelfServicePolicy.ValidRequest("EMAIL", "ab"));
        Assert.Null(CrewSelfServicePolicy.Decide(CrewSelfServicePolicy.Open, "DONE", Why, Holder, [Other]));
        Assert.Equal("separation_of_duties", CrewSelfServicePolicy.Decide(CrewSelfServicePolicy.Open, "DECLINED", Why, Holder, [Holder]));
        Assert.Equal("invalid_state", CrewSelfServicePolicy.Decide(CrewSelfServicePolicy.Done, "DONE", Why, Holder, [Other]));
        Assert.Equal("invalid_reason", CrewSelfServicePolicy.Decide(CrewSelfServicePolicy.Open, "EDIT", Why, Holder, [Other]));
    }

    [Fact]
    [Trait("Requirement", "NP-06")]
    public void A_draft_never_counts_and_a_missing_expiry_is_unknown()
    {
        var today = new DateOnly(2026, 12, 21);
        Assert.Equal(CrewSelfServicePolicy.NotVerified, CrewSelfServicePolicy.Expiry(false, today.AddYears(3), today));
        Assert.Equal(CrewSelfServicePolicy.Unknown, CrewSelfServicePolicy.Expiry(true, null, today));
        Assert.Equal(CrewSelfServicePolicy.Expired, CrewSelfServicePolicy.Expiry(true, today.AddDays(-1), today));
        Assert.Equal(CrewSelfServicePolicy.Current, CrewSelfServicePolicy.Expiry(true, today, today));
        Assert.Equal(-1, CrewSelfServicePolicy.DaysLeft(today.AddDays(-1), today)); Assert.Null(CrewSelfServicePolicy.DaysLeft(null, today));
    }

    [Theory]
    [Trait("Requirement", "NP-09")]
    [InlineData("RM-STARTER-5X5", 5)]
    [InlineData("RM-STARTER-4X4", 4)]
    public void A_matrix_starter_is_a_complete_valid_method_with_its_source_noted(string code, int size)
    {
        var content = RiskStarterCatalog.MethodContent(code, "TENANT-RM");
        Assert.Null(RiskPolicy.MethodFailure(content));
        Assert.Equal(size * size, content.Cells.Length);
        Assert.Contains(RiskStarterCatalog.ProposalNote, content.SourceRefs);
        // The lowest corner is the lowest band and the highest corner the highest; a band never falls when either axis grows.
        Assert.Equal(("LOW", 0), (content.Cells[0].Result, content.Cells[0].Rank)); Assert.Equal(("VERY_HIGH", 3), (content.Cells[^1].Result, content.Cells[^1].Rank));
        for (var l = 1; l <= size; l++) for (var s = 1; s < size; s++) Assert.True(RiskStarterCatalog.Band(l, s, size) <= RiskStarterCatalog.Band(l, s + 1, size));
    }

    [Fact]
    [Trait("Requirement", "NP-09")]
    public void A_template_starter_is_a_valid_draft_that_cannot_be_submitted_before_the_company_names_its_owner()
    {
        foreach (var starter in RiskStarterCatalog.All.Where(s => s.Kind == RiskStarterCatalog.Template))
        {
            var content = RiskStarterCatalog.TemplateContent(starter.Code, Guid.NewGuid);
            Assert.True(RiskPolicy.ValidTemplateDraft(content), starter.Code);
            Assert.Equal(["approval_owner_missing"], RiskPolicy.TemplateBlockers(content, 1));
            Assert.Contains(RiskStarterCatalog.ProposalNote, content.SourceRefs); Assert.True(starter.SourceNotes.Length >= 2);
            Assert.All(content.Hazards.SelectMany(h => h.DefaultControls), c => Assert.Equal("PROPOSED", c.Kind));
        }
        Assert.Equal(6, RiskStarterCatalog.All.Length); Assert.Null(RiskStarterCatalog.Find("UNKNOWN"));
        Assert.Equal(RiskStarterCatalog.All.Length, RiskStarterCatalog.All.Select(s => s.Code).Distinct().Count());
    }
}
