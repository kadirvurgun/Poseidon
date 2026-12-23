namespace Poseidon.Domain;

public sealed record RecommendationMove(string? ToState, string? Failure)
{
    internal static RecommendationMove To(string state) => new(state, null);
    internal static RecommendationMove No(string failure) => new(null, failure);
}

// 13.05 recommendation-inbox; 17.01 §34. The follow-up of a recommendation that a person wrote: take it over, postpone it, close it with
// a reason. Closing one is neither an approval of the recommendation nor proof that it was carried out.
public static class RecommendationPolicy
{
    public const string SourceVersion = "17.01:s34", ReadPermission = "recommendation.read", WritePermission = "recommendation.write";
    public const string ServiceReport = "SERVICE_REPORT", Person = "PERSON";
    public const string Open = "OPEN", InReview = "IN_REVIEW", Deferred = "DEFERRED", Closed = "CLOSED", Cancelled = "CANCELLED";
    public const string None = "NONE";
    public static readonly string[] Origins = [ServiceReport, Person];
    public static readonly string[] States = [Open, InReview, Deferred, Closed, Cancelled];
    public static readonly string[] Domains = ["OPERATIONS", "TECHNICAL", "SAFETY", "CREW", "COMPLIANCE"];
    public static readonly string[] Priorities = ["LOW", "NORMAL", "HIGH"];
    // TRANSFERRED_TO_DRAFT of the source is not offered: no module takes a draft over from here.
    public static readonly string[] Dispositions = ["ACKNOWLEDGED", "DISMISSED", "DUPLICATE"];
    public static readonly string[] Steps = ["BEGIN", "DEFER", "RESUME", "CLOSE", "CANCEL", "REOPEN"];
    public static readonly string[] ReasonCodes = ["CREATE", "PLAN", .. Steps];
    public const int MaxDeferDays = 365;

    public static bool Text(string? value, int min, int max) => value != null && value.Length >= min && value.Length <= max && value.Trim() == value && !value.Any(c => char.IsControl(c) && c is not ('\n' or '\t'));
    public static bool Reason(string? value) => Text(value, 10, 1000);
    public static bool NeedsReason(string step) => step is not ("BEGIN" or "RESUME");
    // A cancellation stays possible when the source changed; every other step needs the text that was read.
    public static bool NeedsSource(string step) => step != "CANCEL";
    public static bool OwnerStep(string step) => step is "BEGIN" or "DEFER" or "RESUME" or "CLOSE";

    public static RecommendationMove Move(string state, string? step, string? reason, string? disposition, DateOnly? resumeOn, DateOnly today)
    {
        if (step == null || !Steps.Contains(step) || NeedsReason(step) != (reason != null) || reason != null && !Reason(reason) ||
            (step == "CLOSE") != (disposition != null) || disposition != null && !Dispositions.Contains(disposition) || (step == "DEFER") != (resumeOn != null)) return RecommendationMove.No("invalid_request");
        if (resumeOn != null && (resumeOn <= today || resumeOn > today.AddDays(MaxDeferDays))) return RecommendationMove.No("invalid_due_date");
        return (step, state) switch
        {
            ("BEGIN", Open) or ("RESUME", Deferred) => RecommendationMove.To(InReview),
            ("DEFER", InReview) => RecommendationMove.To(Deferred),
            ("CLOSE", InReview) => RecommendationMove.To(Closed),
            ("CANCEL", Open or InReview or Deferred) => RecommendationMove.To(Cancelled),
            // The source revision can be followed only once, so a mistaken cancellation must not end it for good.
            ("REOPEN", Closed or Cancelled) => RecommendationMove.To(Open),
            _ => RecommendationMove.No("invalid_state")
        };
    }
    // Another person starts from the beginning; a date or a priority alone changes no state.
    public static RecommendationMove Plan(string state, bool ownerChanged) => state is not (Open or InReview or Deferred) ? RecommendationMove.No("invalid_state")
        : RecommendationMove.To(ownerChanged ? Open : state);
    // Overdue only after the day itself has passed, and only while somebody still has to act.
    public static bool Overdue(string state, DateOnly? due, DateOnly today) => state is Open or InReview or Deferred && due < today;
}
