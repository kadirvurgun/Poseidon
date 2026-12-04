using System.Text.Json.Serialization;

namespace Poseidon.Domain;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionProgramContent(string? Name, DateOnly? PeriodStart, DateOnly? PeriodEnd, [property: JsonRequired] string[] Criteria);
// EvidenceReference names a record or a document in words. It is not a link, and nobody has verified it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecognitionNominationContent(string? ContributionType, string? ImpactCategory, string? Title, string? Description, DateOnly? OccurredOn, string? EvidenceReference)
{ public override string ToString() => nameof(RecognitionNominationContent); }
public sealed record RecognitionStep(string? ToState, string? Failure, string[] Missing)
{
    internal static RecognitionStep To(string state) => new(state, null, []);
    internal static RecognitionStep No(string failure, params string[] missing) => new(null, failure, missing);
}

// 13.05 recognition-review; 57.01. RECOGNITION_ONLY: a person is thanked for a contribution. There are no points, money, ranking, counted
// incidents or suggested results, and no value here may enter a performance or disciplinary record.
public static class RecognitionPolicy
{
    public const string SourceVersion = "57.01:recognition-only";
    public const string NominatePermission = "reward.nomination.create", ReviewPermission = "reward.review.decide", ManagePermission = "reward.program.manage", PublishPermission = "reward.program.publish";
    public const string Program = "PROGRAM", Nomination = "NOMINATION";
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Returned = "RETURNED", Published = "PUBLISHED", Closed = "CLOSED", Approved = "APPROVED", Rejected = "REJECTED", Withdrawn = "WITHDRAWN";
    public static readonly string[] Kinds = [Program, Nomination];
    public static readonly string[] ProgramStates = [Draft, InReview, Returned, Published, Closed];
    public static readonly string[] NominationStates = [Draft, InReview, Returned, Approved, Rejected, Withdrawn];
    public static readonly string[] States = [.. ProgramStates.Union(NominationStates)];
    public static readonly string[] ContributionTypes = ["NEAR_MISS", "SAFETY_OBSERVATION", "IMPROVEMENT", "LEARNING", "MENTORING"];
    public static readonly string[] ImpactCategories = ["REPORT", "PREVENT", "IMPROVE", "LEARN", "MENTOR"];
    public static readonly string[] Assessments = ["MET", "NOT_MET"];
    public static readonly string[] Decisions = ["APPROVE", "REJECT", "RETURN"];
    public static readonly string[] ReasonCodes = ["CREATE", "EDIT", "SUBMIT", .. Decisions, "CLOSE", "WITHDRAW"];
    public const int MaxCriteria = 10;

    private static bool Optional(string? value, int max) => value == null || RecommendationPolicy.Text(value, 1, max);
    public static bool Valid(RecognitionProgramContent? c) => c is { Criteria: not null } && Optional(c.Name, 200) && c.Criteria.Length <= MaxCriteria && c.Criteria.All(x => RecommendationPolicy.Text(x, 1, 500)) &&
        c.Criteria.Distinct(StringComparer.Ordinal).Count() == c.Criteria.Length && !(c.PeriodEnd < c.PeriodStart);
    public static bool Valid(RecognitionNominationContent? c) => c != null && (c.ContributionType == null || ContributionTypes.Contains(c.ContributionType)) && (c.ImpactCategory == null || ImpactCategories.Contains(c.ImpactCategory)) &&
        Optional(c.Title, 200) && Optional(c.Description, 4000) && Optional(c.EvidenceReference, 500);
    public static string[] Missing(RecognitionProgramContent c) => [.. new (string Name, bool Absent)[] { ("name", c.Name == null), ("period", c.PeriodStart == null || c.PeriodEnd == null), ("criteria", c.Criteria.Length == 0) }.Where(x => x.Absent).Select(x => x.Name)];
    public static string[] Missing(RecognitionNominationContent c, RecognitionProgramContent program, string programState, DateOnly today) => [.. new (string Name, bool Absent)[] {
        ("contribution_type", c.ContributionType == null), ("impact_category", c.ImpactCategory == null), ("title", c.Title == null), ("description", c.Description == null), ("evidence_reference", c.EvidenceReference == null),
        ("occurred_on", c.OccurredOn == null || c.OccurredOn > today || c.OccurredOn < program.PeriodStart || c.OccurredOn > program.PeriodEnd), ("program_open", programState != Published) }.Where(x => x.Absent).Select(x => x.Name)];

    public static RecognitionStep Edit(string state) => state is Draft or Returned ? RecognitionStep.To(Draft) : RecognitionStep.No("invalid_state");
    public static RecognitionStep Submit(string state, string[] missing) => state is not (Draft or Returned) ? RecognitionStep.No("invalid_state") : missing.Length > 0 ? RecognitionStep.No("recognition_incomplete", missing) : RecognitionStep.To(InReview);
    // Nobody decides on a text they wrote or sent, or on a nomination of themselves. A person answers every criterion and says that no
    // conflict of interest exists; nothing is counted from the answers.
    public static RecognitionStep Decide(string kind, string state, string? decision, string? reason, Guid actor, Guid[] authors, Guid? nominee, int criteria, string[]? assessment, bool noConflict)
    {
        if (decision == null || !Decisions.Contains(decision) || !RecommendationPolicy.Reason(reason)) return RecognitionStep.No("invalid_request");
        if (state != InReview) return RecognitionStep.No("invalid_state");
        if (authors.Contains(actor) || nominee == actor) return RecognitionStep.No("separation_of_duties");
        if (kind == Program) return assessment != null ? RecognitionStep.No("invalid_request") : RecognitionStep.To(decision == "APPROVE" ? Published : Returned);
        if (!noConflict) return RecognitionStep.No("recognition_conflict_declared");
        if (decision == "RETURN") return assessment != null ? RecognitionStep.No("invalid_request") : RecognitionStep.To(Returned);
        return assessment == null || assessment.Length != criteria || !assessment.All(Assessments.Contains) ? RecognitionStep.No("recognition_incomplete", "assessment") : RecognitionStep.To(decision == "APPROVE" ? Approved : Rejected);
    }
    public static RecognitionStep Close(string state, string? reason) => !RecommendationPolicy.Reason(reason) ? RecognitionStep.No("invalid_request") : state == Published ? RecognitionStep.To(Closed) : RecognitionStep.No("invalid_state");
    public static RecognitionStep Withdraw(string state, string? reason) => !RecommendationPolicy.Reason(reason) ? RecognitionStep.No("invalid_request") : state is Draft or Returned or InReview ? RecognitionStep.To(Withdrawn) : RecognitionStep.No("invalid_state");
    // Who may know that a nomination exists: its nominator, a reviewer who is not the nominee, and the nominee once it is approved.
    public static bool MayRead(bool reviewer, Guid actor, Guid nominator, Guid nominee, string state) => nominator == actor || nominee == actor && state == Approved || reviewer && nominee != actor;
}
