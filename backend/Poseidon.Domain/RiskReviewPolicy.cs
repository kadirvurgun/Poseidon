namespace Poseidon.Domain;

// Periodic review of approved risk assessments (v6 coverage matrix RISK-06/07, PO UAT 05.12.2026 U-01 risk-periodic-review; 50.01 Rev3 §5-6
// approval workflow). The sources name no review interval: the company sets one per work type in its RISK_REVIEW_INTERVAL rule. A review is
// a human record: CONFIRM keeps the approved revision for one more interval, REVISE says that the assessment has to be amended and approved
// again through the normal review. Nobody who wrote the current revision reviews it, and the system never confirms anything by itself.
public sealed record RiskReviewStatus(string State, DateOnly? Basis, DateOnly? DueOn, int? IntervalDays);

public static class RiskReviewPolicy
{
    public const string SourceVersion = "v6:RISK-06,07;50.01-Rev3:s5-6;company-rule:RISK_REVIEW_INTERVAL";
    public const string Confirm = "CONFIRM", Revise = "REVISE";
    public static readonly string[] Decisions = [Confirm, Revise];
    // NOT_APPROVED: nothing approved to review. INTERVAL_UNSET: no approved company interval for the work type (UNKNOWN, never "current").
    public const string NotApproved = "NOT_APPROVED", IntervalUnset = "INTERVAL_UNSET", Current = "CURRENT", DueSoon = "DUE_SOON", Overdue = "OVERDUE", RevisionRequired = "REVISION_REQUIRED";
    public static readonly string[] States = [NotApproved, IntervalUnset, Current, DueSoon, Overdue, RevisionRequired];
    // Display grouping only: a review whose date falls within this many days is listed as coming up. It decides nothing.
    public const int DueSoonDays = 30;

    // basis = the later of the approval of the current revision and the last CONFIRM of it; revise = a REVISE after that approval.
    public static RiskReviewStatus Status(bool approved, DateOnly? approvedOn, DateOnly? lastConfirmOn, bool revisionRequired, int? intervalDays, DateOnly today)
    {
        if (!approved || approvedOn == null) return new(NotApproved, null, null, intervalDays);
        var basis = lastConfirmOn is { } c && c > approvedOn ? c : approvedOn.Value;
        if (revisionRequired) return new(RevisionRequired, basis, null, intervalDays);
        if (intervalDays is not ({ } days and > 0)) return new(IntervalUnset, basis, null, null);
        var due = basis.AddDays(days);
        return new(due < today ? Overdue : due <= today.AddDays(DueSoonDays) ? DueSoon : Current, basis, due, days);
    }

    public static string? Decide(string assessmentState, long? approvedRevision, long revision, string? decision, string? reason, Guid actor, Guid[] authors, int? intervalDays) =>
        decision == null || !Decisions.Contains(decision) || !RiskPolicy.Reason(reason) ? "invalid_request"
        : assessmentState != RiskPolicy.Approved || approvedRevision != revision ? "invalid_state"
        : actor == Guid.Empty || authors.Contains(actor) ? "separation_of_duties"
        // Confirming needs the company interval: without it a new due date would be invented.
        : decision == Confirm && intervalDays is not > 0 ? "review_interval_unset" : null;
}
