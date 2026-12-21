using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-01/02 safety QA7: the database-free parts of findings 1, 2 and 7.
[Trait("Requirement", "NP-01")]
[Trait("Requirement", "NP-02")]
public sealed class ReadinessQa7PolicyTests
{
    private static readonly Dictionary<string, string> LowNotBlocking = new() { ["LOW"] = SafetyEventSeverityPolicy.NotBlocking, ["MEDIUM"] = SafetyEventSeverityPolicy.Review, ["HIGH"] = SafetyEventSeverityPolicy.Blocking, ["CRITICAL"] = SafetyEventSeverityPolicy.Blocking };

    // Finding 1: a LOW event closed by one person alone is not quiet; it stays a review item. A lowered severity of an open event keeps its earlier reading.
    [Fact]
    public void A_closure_waiting_for_a_second_person_is_always_a_readiness_item()
    {
        Assert.Equal([null, SafetyEventPolicy.ClosureWaitingReason], SafetyEventPolicy.WaitingReasons(SafetyEventPolicy.Closed, ["LOW"], LowNotBlocking));
        Assert.Equal([SafetyEventSeverityPolicy.BlockingReason, SafetyEventPolicy.ClosureWaitingReason], SafetyEventPolicy.WaitingReasons(SafetyEventPolicy.Closed, ["HIGH"], LowNotBlocking));
        Assert.False(SafetyEventPolicy.Blocking(SafetyEventPolicy.ClosureWaitingReason));
        Assert.Equal([SafetyEventSeverityPolicy.BlockingReason], SafetyEventPolicy.WaitingReasons(SafetyEventPolicy.Triaged, ["CRITICAL"], LowNotBlocking));
        // Without a policy the closure still waits.
        Assert.Contains(SafetyEventPolicy.ClosureWaitingReason, SafetyEventPolicy.WaitingReasons(SafetyEventPolicy.Closed, ["LOW"]));
        // The departure engine reads a non-blocking item as UNKNOWN, never PASS.
        var checks = DepartureReadinessEngine.SafetyChecks("REVIEW_REQUIRED", [new DepartureSafetyItem(Guid.NewGuid(), SafetyEventPolicy.ClosureWaitingReason, false)]);
        Assert.DoesNotContain(checks, c => c.Result == "PASS");
    }

    // Finding 7: the operator bootstrap of the first links.
    [Fact]
    public void The_operator_bootstrap_approves_at_most_two_proposed_links_before_any_api_approval()
    {
        Guid account = Guid.NewGuid(), proposer = Guid.NewGuid(); string[] authors = [proposer.ToString()];
        const string reason = "FICTIONAL identity checked against the employment record in person";
        var op = HrLinkBootstrapPolicy.Approver("ops.lead");
        Assert.Null(HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, true, true, []));
        Assert.Null(HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, true, true, [("Active", op)]));
        Assert.Equal("bootstrap_cap_reached", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, true, true, [("Active", op), ("Ended", op)]));
        Assert.Equal("bootstrap_closed", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, true, true, [("Active", proposer.ToString())]));
        Assert.Equal("bootstrap_closed", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, true, true, [("Ended", "synthetic-approver")]));
        Assert.Equal("identity_check_reason_required", HrLinkBootstrapPolicy.Refusal("ops.lead", "checked", "Proposed", authors, account, true, true, []));
        Assert.Equal("identity_check_reason_required", HrLinkBootstrapPolicy.Refusal("ops.lead", null, "Proposed", authors, account, true, true, []));
        Assert.Equal("invalid_operator", HrLinkBootstrapPolicy.Refusal(proposer.ToString(), reason, "Proposed", authors, account, true, true, []));
        Assert.Equal("invalid_operator", HrLinkBootstrapPolicy.Refusal("Ops Lead", reason, "Proposed", authors, account, true, true, []));
        Assert.Equal("invalid_transition", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Active", authors, account, true, true, []));
        Assert.Equal("hr_employment_not_active", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, false, true, []));
        // QA8 finding 4: the linked account must be a human account of the tenant, as the API asks (HumanAccounts).
        Assert.Equal("human_account_required", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", authors, account, true, false, []));
        Assert.Equal("proposer_required", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", [account.ToString()], account, true, true, []));
        Assert.Equal("proposer_required", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", ["synthetic-test"], account, true, true, []));
        Assert.Equal("proposer_required", HrLinkBootstrapPolicy.Refusal("ops.lead", reason, "Proposed", [], account, true, true, []));
        Assert.True(HrLinkBootstrapPolicy.ByOperator(op)); Assert.False(HrLinkBootstrapPolicy.ByOperator(proposer.ToString())); Assert.False(Guid.TryParse(op, out _));
    }
}
