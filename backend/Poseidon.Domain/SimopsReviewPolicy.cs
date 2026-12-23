using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// SIMOPS review record (50.01 Rev3 paragraphs 175-177 "13 Eşzamanlı işler SIMOPS", N29 paragraph 463, SIM-01 paragraph 639 and the permission
// rows 831-838). One review per permit (its subject) covers the permits whose window overlaps it on the same vessel. The server freezes that
// membership and its hash when the review is submitted (paragraph 176: "caller listed permits tüm kapsam kabul edilmez, örtüşen kaynaklar server
// sorgulanır"); an independent coordinator approves, returns or rejects it (paragraph 177). APPROVED holds only for the reviewed scope: any change of
// the overlap set (new operation, longer window, other place or equipment) makes it REVIEW_REQUIRED, and a revision never copies the old approval.
// The product records what people declared and decided; it never decides that two jobs may run together.

// A coordination measure for one overlapping permit (paragraph 176 conflicts[].mitigationRefs): free text written by people, never a product verdict.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsMeasure([property: JsonRequired] Guid PermitId, [property: JsonRequired] string Controls)
{ public override string ToString() => nameof(SimopsMeasure); }

// SimopsReviewDraft (paragraph 176), reduced to what the product can hold today: the on-site coordinator (coordinatorAssignmentRef as a named role or
// person, free text), the communication arrangement, the common controls and one measure per overlapping permit. Drafts may be incomplete (POL-DEFAULT-01).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SimopsReviewContent(string? Coordinator, string? Communication, string? Controls, [property: JsonRequired] SimopsMeasure[] Measures)
{
    public static readonly SimopsReviewContent Empty = new(null, null, null, []);
    public override string ToString() => nameof(SimopsReviewContent);
}

// One permit of the frozen membership (the subject's overlap set at submission), with why it is listed.
public sealed record SimopsParticipant(Guid PermitId, string PermitNo, string? WorkType, string State, DateTimeOffset PlannedFrom, DateTimeOffset PlannedTo, string? Location, string[] Matches);

public sealed record SimopsReviewTransition(string? ToState, string? Failure)
{
    public static SimopsReviewTransition To(string state) => new(state, null);
    public static SimopsReviewTransition Fail(string failure) => new(null, failure);
}

public static class SimopsReviewPolicy
{
    public const string SourceVersion = "50.01-Rev3:6eee8e317f011b1f9b4a98301230fb422e37a05e83d407fe216594eed7c83507:p175-177,455,463,639,831-838";

    // Paragraphs 831-838: one right per command; the review decision has its own right per decision.
    public const string CreatePermission = "hse.simops.create", UpdatePermission = "hse.simops.update", SubmitPermission = "hse.simops.submit",
        ApprovePermission = "hse.simops.review.approve", ReturnPermission = "hse.simops.review.return", RejectPermission = "hse.simops.review.reject",
        RevisePermission = "hse.simops.revise", WithdrawPermission = "hse.simops.withdraw";
    public static readonly string[] Permissions = [CreatePermission, UpdatePermission, SubmitPermission, ApprovePermission, ReturnPermission, RejectPermission, RevisePermission, WithdrawPermission];
    public static readonly string[] DecisionPermissions = [ApprovePermission, ReturnPermission, RejectPermission];

    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Returned = "RETURNED", Approved = "APPROVED", Rejected = "REJECTED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, InReview, Returned, Approved, Rejected, Withdrawn];
    public const string Create = "CREATE", Edit = "EDIT", Submit = "SUBMIT", Approve = "APPROVE", Return = "RETURN", Reject = "REJECT", Revise = "REVISE", Withdraw = "WITHDRAW";
    public static readonly string[] Decisions = [Approve, Return, Reject];
    public static readonly string[] Actions = [Create, Edit, Submit, Approve, Return, Reject, Revise, Withdraw];
    // Every step after the draft carries the reason of a person (paragraphs 176-177: submit, review, revise and withdraw take {reason}).
    public static readonly string[] ReasonActions = [Submit, Approve, Return, Reject, Revise, Withdraw];
    // Current use of the review for the gate: CURRENT only for an APPROVED review whose frozen set still equals the live set.
    public static readonly string[] Uses = ["NOT_APPROVED", "CURRENT", "REVIEW_REQUIRED", "WITHDRAWN"];
    public const int MaxMeasures = 100;

    public static string PermissionFor(string decision) => decision switch { Approve => ApprovePermission, Return => ReturnPermission, Reject => RejectPermission, _ => "" };
    public static string? DecisionState(string decision) => decision switch { Approve => Approved, Return => Returned, Reject => Rejected, _ => null };
    public static bool Editable(string state) => state is Draft or Returned;
    public static bool Live(string state) => state != Withdrawn;

    private static bool Short(string? value) => value == null || value.Length is >= 1 and <= 200 && value.Trim().Length > 0 && !value.Any(char.IsControl);

    // Structural bounds of a storable draft; completeness is the separate submit check.
    public static bool ValidDraft(SimopsReviewContent? c)
    {
        if (c?.Measures == null || !Short(c.Coordinator) || c.Communication != null && !RiskPolicy.TextLong(c.Communication) || c.Controls != null && !RiskPolicy.TextLong(c.Controls)) return false;
        if (c.Measures.Length > MaxMeasures || c.Measures.Any(m => m == null || m.PermitId == Guid.Empty || !RiskPolicy.TextLong(m.Controls))) return false;
        return c.Measures.Select(m => m.PermitId).Distinct().Count() == c.Measures.Length;
    }

    // POL-DEFAULT-01: a submission needs the coordinator, the communication, the common controls and a measure for every permit of the live overlap set.
    public static string[] SubmitMissing(SimopsReviewContent c, IEnumerable<Guid> overlapping)
    {
        var missing = new List<string>();
        if (c.Coordinator == null) missing.Add("simops_coordinator");
        if (c.Communication == null) missing.Add("simops_communication");
        if (c.Controls == null) missing.Add("simops_controls");
        if (overlapping.Any(id => c.Measures.All(m => m.PermitId != id))) missing.Add("simops_measures");
        return [.. missing];
    }

    // Lifecycle (paragraphs 176-177). REVISE opens a new DRAFT revision of an APPROVED or REJECTED review without its decision; WITHDRAWN is final.
    public static SimopsReviewTransition Next(string state, string action) => action switch
    {
        Edit => Editable(state) ? SimopsReviewTransition.To(state) : SimopsReviewTransition.Fail("invalid_state"),
        Submit => Editable(state) ? SimopsReviewTransition.To(InReview) : SimopsReviewTransition.Fail("invalid_state"),
        Approve or Return or Reject => state == InReview ? SimopsReviewTransition.To(DecisionState(action)!) : SimopsReviewTransition.Fail("invalid_state"),
        Revise => state is Approved or Rejected ? SimopsReviewTransition.To(Draft) : SimopsReviewTransition.Fail("invalid_state"),
        Withdraw => Live(state) ? SimopsReviewTransition.To(Withdrawn) : SimopsReviewTransition.Fail("invalid_state"),
        _ => SimopsReviewTransition.Fail("invalid_request")
    };

    // Four eyes (paragraph 177 "bağımsız coordinator", 50.01 paragraph 856): the deciding coordinator wrote, edited, submitted or revised none of the
    // review, and neither wrote nor works under any permit of the reviewed set (the subject and every overlapping permit).
    public static PermitCheck IndependenceCheck(Guid decider, IReadOnlyCollection<Guid> reviewAuthors, IReadOnlyCollection<Guid> workPeople) =>
        reviewAuthors.Contains(decider) ? new("simops_independence", "BLOCKED", ["decider_is_author"]) :
        workPeople.Contains(decider) ? new("simops_independence", "BLOCKED", ["decider_in_work"]) : new("simops_independence", "OK", []);

    // The hash that counts in the permit gate: only an APPROVED review gives one.
    public static string? Credit(string state, string? membershipHash) => state == Approved ? membershipHash : null;

    public static string Use(string state, string? membershipHash, string currentHash) => state switch
    {
        Withdrawn => "WITHDRAWN",
        Approved => membershipHash == currentHash ? "CURRENT" : "REVIEW_REQUIRED",
        _ => "NOT_APPROVED"
    };
}
