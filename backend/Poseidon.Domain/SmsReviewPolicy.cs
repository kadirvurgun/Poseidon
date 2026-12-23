using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-11. ISM Code 5.1.5: the Master reviews the safety management system and reports its deficiencies ashore (60.03 Rev4 paragraph:1733). The content is the
// Master's own declaration; nothing here rates the system, and a missing company interval is shown as "no interval set", never as "in time".
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewSection([property: JsonRequired] string Code, string? Result, string? CompanyReference, string? Remarks) { public override string ToString() => nameof(SmsReviewSection); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewFinding([property: JsonRequired] Guid Id, [property: JsonRequired] string Section, string? Text) { public override string ToString() => nameof(SmsReviewFinding); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewRecommendation([property: JsonRequired] Guid Id, [property: JsonRequired] string Section, string? Text, Guid? FindingId, Guid? DocumentId) { public override string ToString() => nameof(SmsReviewRecommendation); }
// Revision is pinned by the server when the link is made; a value sent by a client is ignored.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewEvidence([property: JsonRequired] string Kind, [property: JsonRequired] Guid Id, string? Section, long? Revision) { public override string ToString() => nameof(SmsReviewEvidence); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SmsReviewContent(DateOnly? PeriodFrom, DateOnly? PeriodTo, [property: JsonRequired] SmsReviewSection[] Sections, [property: JsonRequired] SmsReviewFinding[] Findings,
    [property: JsonRequired] SmsReviewRecommendation[] Recommendations, [property: JsonRequired] SmsReviewEvidence[] Evidence, string? Conclusion)
{
    public static readonly SmsReviewContent Empty = new(null, null, [], [], [], [], null);
    public override string ToString() => nameof(SmsReviewContent);
}
public sealed record SmsReviewStep(string From, string Action, string To, string Right, bool Reason = false);
public sealed record SmsReviewDue(string State, DateOnly? Date);

public static class SmsReviewPolicy
{
    // The right to write needs a current appointment as Master of the vessel as well; DpaPermission belongs to the DPA role like the acknowledgement of a departure.
    public const string ReadPermission = "hse.sms_review.read", WritePermission = "hse.sms_review.write", DpaPermission = "hse.sms_review.dpa.respond", VerifyPermission = "hse.sms_review.verify";
    public const string Master = "MASTER", Dpa = "DPA", Owner = "OWNER", Verifier = "VERIFIER";
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Acknowledged = "ACKNOWLEDGED", Returned = "RETURNED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Submitted, Acknowledged, Returned, Withdrawn], Actions = ["CREATE", "SAVE", "SUBMIT", "ACKNOWLEDGE", "RETURN", "REVISE", "WITHDRAW"], AuthorActions = ["CREATE", "SAVE", "SUBMIT", "REVISE"];
    // The parts of the ISM Code a safety management system covers: 1 general to 12 company verification.
    public static readonly string[] Sections = ["ISM_1", "ISM_2", "ISM_3", "ISM_4", "ISM_5", "ISM_6", "ISM_7", "ISM_8", "ISM_9", "ISM_10", "ISM_11", "ISM_12"];
    public static readonly string[] Results = ["EFFECTIVE", "DEFICIENT", "NOT_REVIEWED"], EvidenceKinds = ["DRILL", "INSPECTION", "FINDING", "SAFETY_EVENT", "CHANGE", "WORK_REST"];
    public const int MaxRows = 100, MaxEvidence = 100, MaxText = 4000;

    public static readonly SmsReviewStep[] Steps = [
        new(Draft, "SUBMIT", Submitted, Master), new(Draft, "WITHDRAW", Withdrawn, Master, true), new(Submitted, "ACKNOWLEDGE", Acknowledged, Dpa), new(Submitted, "RETURN", Returned, Dpa, true),
        new(Submitted, "REVISE", Draft, Master, true), new(Returned, "REVISE", Draft, Master, true), new(Acknowledged, "REVISE", Draft, Master, true)];
    public static SmsReviewStep? Step(string state, string action) => Steps.SingleOrDefault(s => s.From == state && s.Action == action);

    // Recommendations: the DPA answers, the owner reports, another person verifies.
    public const string Awaiting = "AWAITING", Accepted = "ACCEPTED", Declined = "DECLINED", Reported = "COMPLETION_REPORTED", Closed = "CLOSED";
    public static readonly string[] ActionStates = [Awaiting, Returned, Declined, Accepted, Reported, Closed, Withdrawn],
        ActionSteps = ["OPEN", "REOPEN", "ACCEPT", "RETURN", "DECLINE", "REASSIGN", "REPORT", "VERIFY", "REJECT", "WITHDRAW"],
        // A recommendation the company decided about stays as the Master wrote it.
        Decided = [Declined, Accepted, Reported, Closed], Agenda = [Accepted, Reported, Closed];
    public static readonly SmsReviewStep[] RecommendationSteps = [
        new(Awaiting, "ACCEPT", Accepted, Dpa, true), new(Awaiting, "RETURN", Returned, Dpa, true), new(Awaiting, "DECLINE", Declined, Dpa, true), new(Accepted, "REASSIGN", Accepted, Dpa, true),
        new(Accepted, "REPORT", Reported, Owner, true), new(Reported, "VERIFY", Closed, Verifier, true), new(Reported, "REJECT", Accepted, Verifier, true)];
    public static SmsReviewStep? RecommendationStep(string state, string action) => RecommendationSteps.SingleOrDefault(s => s.From == state && s.Action == action);
    public static bool Assigns(string action) => action is "ACCEPT" or "REASSIGN";

    private static bool Text(string? value) => value == null || SafetyEventPolicy.Text(value, 1, MaxText);
    private static bool Unique<T>(IEnumerable<T> values) { var all = values.ToArray(); return all.Distinct().Count() == all.Length; }

    // Shape only: a draft may be incomplete (POL-DEFAULT-01).
    public static bool Valid(SmsReviewContent? c) => c is { Sections: not null, Findings: not null, Recommendations: not null, Evidence: not null } && (c.PeriodFrom == null || c.PeriodTo == null || c.PeriodTo >= c.PeriodFrom) && Text(c.Conclusion) &&
        c.Sections.Length <= Sections.Length && c.Sections.All(s => s != null && Sections.Contains(s.Code) && (s.Result == null || Results.Contains(s.Result)) && (s.CompanyReference == null || RiskPolicy.TextShort(s.CompanyReference)) && Text(s.Remarks)) && Unique(c.Sections.Select(s => s.Code)) &&
        c.Findings.Length <= MaxRows && c.Findings.All(f => f != null && f.Id != Guid.Empty && Sections.Contains(f.Section) && Text(f.Text)) && Unique(c.Findings.Select(f => f.Id)) &&
        c.Recommendations.Length <= MaxRows && c.Recommendations.All(r => r != null && r.Id != Guid.Empty && Sections.Contains(r.Section) && Text(r.Text) && r.DocumentId != Guid.Empty && (r.FindingId == null || c.Findings.Any(f => f.Id == r.FindingId))) && Unique(c.Recommendations.Select(r => r.Id)) &&
        c.Evidence.Length <= MaxEvidence && c.Evidence.All(e => e != null && EvidenceKinds.Contains(e.Kind) && e.Id != Guid.Empty && (e.Section == null || Sections.Contains(e.Section))) && Unique(c.Evidence.Select(e => (e.Kind, e.Id)));

    // What the submission still needs. "Not reviewed" is an answer, and it is explained; a section without an answer stays open.
    public static string[] Missing(SmsReviewContent c, DateOnly today)
    {
        var missing = new List<string>(); void Need(bool there, string field) { if (!there) missing.Add(field); }
        Need(c is { PeriodFrom: not null, PeriodTo: not null }, "period"); Need(c.PeriodTo == null || c.PeriodTo <= today, "period_not_over");
        Need(Sections.All(code => c.Sections.Any(s => s.Code == code && s.Result != null)), "sections");
        Need(c.Sections.All(s => s.Result is null or "EFFECTIVE" || s.Remarks != null), "section_remarks");
        Need(c.Sections.Any(s => s.Result is "EFFECTIVE" or "DEFICIENT"), "reviewed_section");
        Need(c.Sections.Where(s => s.Result == "DEFICIENT").All(s => c.Findings.Any(f => f.Section == s.Code)), "deficiency_finding");
        Need(c.Findings.All(f => f.Text != null), "findings"); Need(c.Recommendations.All(r => r.Text != null), "recommendations"); Need(c.Conclusion != null, "conclusion");
        return [.. missing];
    }

    // A correction never rewrites or removes a recommendation that the company already decided about.
    public static bool Keeps(SmsReviewContent before, SmsReviewContent after, IReadOnlyCollection<Guid> decided) =>
        before.Recommendations.Where(r => decided.Contains(r.Id)).All(r => after.Recommendations.Contains(r) && (r.FindingId == null || before.Findings.Single(f => f.Id == r.FindingId) == after.Findings.SingleOrDefault(f => f.Id == r.FindingId)));

    // The people rules of a step. authors: everybody who wrote the review. deciders: who accepted the recommendation or gave it to its owner.
    public static string? Take(SmsReviewStep step, string? reason, Guid actor, IReadOnlyCollection<Guid> authors) =>
        step.Reason && !RiskPolicy.Reason(reason) ? "invalid_reason" : actor == Guid.Empty || step.Right == Dpa && authors.Contains(actor) ? "separation_of_duties" : null;
    public static string? Take(SmsReviewStep step, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, Guid? owner, Guid? reporter, IReadOnlyCollection<Guid> deciders) =>
        Take(step, reason, actor, authors) ?? (step.Right == Owner && actor != owner ? "permission_denied" : step.Right == Verifier && (actor == owner || actor == reporter || deciders.Contains(actor)) ? "separation_of_duties" : null);

    // NO_INTERVAL: the company set no interval, so nobody can say that the review is in time.
    public static SmsReviewDue Due(DateOnly? last, int? intervalDays, DateOnly today) => intervalDays is not { } days ? new("NO_INTERVAL", null) : last is not { } day ? new("NEVER_REVIEWED", null) :
        day.AddDays(days) is var due && due < today ? new("OVERDUE", due) : new("NOT_DUE", due);
}
