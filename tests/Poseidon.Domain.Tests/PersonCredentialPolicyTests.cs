using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// STCW-01 acceptance (PO-20261219-02 "Kabul kriterleri"; 53.01 §11, §26).
public sealed class PersonCredentialPolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    private static PersonCredentialDraft Complete() => new("STCW-II-1-COC", "TR 12/345-a", null, "Liman Başkanlığı", "TR",
        new(2024, 3, 1), PersonCredentialExpiryKinds.Dated, new(2029, 3, 1), null, null, null, "STCW II/1", null, null, null);

    [Fact]
    public void An_empty_draft_is_a_valid_capture_but_cannot_be_submitted()
    {
        var empty = new PersonCredentialDraft(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        Assert.Empty(PersonCredentialPolicy.DraftErrors(empty));
        var errors = PersonCredentialPolicy.SubmitErrors(empty, Today);
        Assert.Equal(["required"], errors["typeCode"]);
        Assert.Equal(["number_or_absent_reason_required"], errors["number"]);
        Assert.Equal(["required"], errors["issuer"]);
        Assert.Equal(["required"], errors["issueDate"]);
        Assert.Equal(["required"], errors["expiryKind"]);
    }

    [Fact]
    public void A_complete_dated_document_submits()
    {
        Assert.Empty(PersonCredentialPolicy.SubmitErrors(Complete(), Today));
    }

    [Fact]
    public void Reversed_or_future_dates_are_refused_not_only_noted()
    {
        Assert.Equal(["expiry_before_issue"], PersonCredentialPolicy.SubmitErrors(Complete() with { ExpiryDate = new(2024, 2, 1) }, Today)["expiryDate"]);
        Assert.Equal(["issue_date_in_future"], PersonCredentialPolicy.SubmitErrors(Complete() with { IssueDate = Today.AddDays(1) }, Today)["issueDate"]);
        Assert.Equal(["required"], PersonCredentialPolicy.SubmitErrors(Complete() with { ExpiryDate = null }, Today)["expiryDate"]);
    }

    [Fact]
    public void Unknown_expiry_is_never_submitted_and_no_expiry_needs_a_type_that_allows_it()
    {
        Assert.Equal(["expiry_unknown_not_submittable"], PersonCredentialPolicy.SubmitErrors(Complete() with { ExpiryKind = PersonCredentialExpiryKinds.Unknown }, Today)["expiryKind"]);
        var noExpiry = Complete() with { ExpiryKind = PersonCredentialExpiryKinds.NoStatedExpiry, ExpiryDate = null, NoExpiryReason = "Süresiz düzenlenmiş" };
        Assert.Equal(["type_requires_expiry"], PersonCredentialPolicy.SubmitErrors(noExpiry, Today)["expiryKind"]);
        Assert.Empty(PersonCredentialPolicy.SubmitErrors(noExpiry, Today, typeAllowsNoExpiry: true));
    }

    [Fact]
    public void Endorsement_cannot_outlive_the_main_document_and_is_required_when_the_type_says_so()
    {
        Assert.Equal(["endorsement_after_main_expiry"], PersonCredentialPolicy.SubmitErrors(Complete() with { EndorsementNumber = "E1", EndorsementExpiry = new(2030, 1, 1) }, Today)["endorsementExpiry"]);
        var errors = PersonCredentialPolicy.SubmitErrors(Complete(), Today, typeRequiresEndorsement: true);
        Assert.Equal(["required"], errors["endorsementNumber"]);
        Assert.Equal(["required"], errors["endorsementExpiry"]);
    }

    [Fact]
    public void A_number_absent_reason_replaces_the_number()
    {
        Assert.Empty(PersonCredentialPolicy.SubmitErrors(Complete() with { Number = null, NumberAbsentReason = "Belge üzerinde numara yok" }, Today));
    }

    [Theory]
    [InlineData("TR 12/345-a", "TR12345A")]
    [InlineData("tr12345A", "TR12345A")]
    [InlineData("  ", null)]
    [InlineData("--", null)]
    public void Document_numbers_are_compared_without_spaces_and_punctuation(string input, string? expected)
    {
        Assert.Equal(expected, PersonCredentialPolicy.NormalizeNumber(input));
    }

    [Theory]
    [InlineData(120, "NONE", null, "OK")]
    [InlineData(90, "DUE_SOON", 90, "RENEWAL_DUE")]
    [InlineData(61, "DUE_SOON", 90, "RENEWAL_DUE")]
    [InlineData(60, "DUE_SOON", 60, "RENEWAL_DUE")]
    [InlineData(30, "DUE_SOON", 30, "CRITICAL")]
    [InlineData(7, "DUE_SOON", 7, "CRITICAL")]
    [InlineData(1, "DUE_SOON", 7, "CRITICAL")]
    [InlineData(0, "EXPIRED", 0, "EXPIRED")]
    [InlineData(-5, "EXPIRED", 0, "EXPIRED")]
    public void Notice_tiers_are_90_60_30_7_0_and_the_badge_turns_critical_at_30_days(int daysLeft, string state, int? tier, string badge)
    {
        var alert = PersonCredentialPolicy.Alert(PersonCredentialStates.Verified, PersonCredentialExpiryKinds.Dated, Today.AddDays(daysLeft), null, Today);
        Assert.Equal(state, alert.State);
        Assert.Equal(tier, alert.Tier);
        Assert.Equal(badge, PersonCredentialPolicy.Badge(alert));
    }

    [Fact]
    public void An_unverified_document_keeps_its_time_state_first()
    {
        var alert = PersonCredentialPolicy.Alert(PersonCredentialStates.Submitted, PersonCredentialExpiryKinds.Dated, Today.AddDays(20), null, Today);
        Assert.Equal(PersonCredentialAlertStates.DueSoon, alert.State);
        Assert.Contains("CREDENTIAL_UNVERIFIED", alert.Reasons);
        Assert.Equal("CRITICAL", PersonCredentialPolicy.Badge(alert));
    }

    [Fact]
    public void The_earlier_of_document_and_endorsement_expiry_drives_the_alert()
    {
        var alert = PersonCredentialPolicy.Alert(PersonCredentialStates.Verified, PersonCredentialExpiryKinds.Dated, Today.AddDays(400), Today.AddDays(10), Today);
        Assert.Equal(10, alert.DaysLeft);
        Assert.Equal(PersonCredentialAlertStates.DueSoon, alert.State);
    }

    [Fact]
    public void Unknown_expiry_is_review_required_never_none_and_rejection_blocks()
    {
        Assert.Equal(PersonCredentialAlertStates.ReviewRequired, PersonCredentialPolicy.Alert(PersonCredentialStates.Draft, null, null, null, Today).State);
        Assert.Equal(PersonCredentialAlertStates.Blocking, PersonCredentialPolicy.Alert(PersonCredentialStates.Rejected, PersonCredentialExpiryKinds.Dated, Today.AddDays(400), null, Today).State);
        Assert.Equal(PersonCredentialAlertStates.ReviewRequired, PersonCredentialPolicy.Alert(PersonCredentialStates.Verified, PersonCredentialExpiryKinds.Dated, Today.AddDays(400), null, Today, duplicateReview: true).State);
    }

    [Fact]
    public void Superseded_and_cancelled_records_raise_no_alert()
    {
        Assert.Equal(PersonCredentialAlertStates.None, PersonCredentialPolicy.Alert(PersonCredentialStates.Superseded, PersonCredentialExpiryKinds.Dated, Today.AddDays(-30), null, Today).State);
        Assert.Equal(PersonCredentialAlertStates.None, PersonCredentialPolicy.Alert(PersonCredentialStates.Cancelled, null, null, null, Today).State);
    }

    [Fact]
    public void A_tenant_tier_list_replaces_the_defaults()
    {
        var alert = PersonCredentialPolicy.Alert(PersonCredentialStates.Verified, PersonCredentialExpiryKinds.Dated, Today.AddDays(100), null, Today, [120, 45]);
        Assert.Equal(120, alert.Tier);
    }

    [Fact]
    public void Expiry_inside_a_planned_or_running_assignment_is_flagged_whatever_the_tier()
    {
        Assert.True(PersonCredentialPolicy.ExpiresDuringAssignment(Today.AddDays(200), Today.AddDays(210), Today));
        Assert.False(PersonCredentialPolicy.ExpiresDuringAssignment(Today.AddDays(200), Today.AddDays(150), Today));
        Assert.False(PersonCredentialPolicy.ExpiresDuringAssignment(Today.AddDays(5), Today.AddDays(-1), Today));
        Assert.False(PersonCredentialPolicy.ExpiresDuringAssignment(Today.AddDays(5), null, Today));
    }

    [Fact]
    public void Eligibility_matches_the_requirement_reference_case_insensitively_and_honours_no_stated_expiry()
    {
        var requirement = new CrewRequirementFact(Guid.NewGuid(), CrewRequirementTypes.Certificate, "stcw-ii-1-coc", true, null, null, null, null, null);
        var credential = new CrewCredentialFact(Guid.NewGuid(), "STCW-II-1-COC", null, false, null, CrewEligibilityPolicy.Verified, true) { NoStatedExpiry = true };
        var input = new CrewEligibilityInputs(Guid.NewGuid(), Guid.NewGuid(), "OnboardDeclaration", new(Today, Today.AddDays(30)), Today, Today.AddDays(30),
            [requirement], [credential], [], new(CrewWorkRestStates.Compliant, "FICTIONAL_SOURCE"));
        var result = CrewEligibilityPolicy.Evaluate(input);
        Assert.DoesNotContain(result.Reasons, r => r.Code is "CREDENTIAL_MISSING" or "CREDENTIAL_EXPIRY_UNKNOWN");
        Assert.Equal("VERIFIED_CURRENT", CrewEligibilityPolicy.CredentialStatus(credential, Today));
    }
}
