using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// 63.04 §4-14. One company management review record; management-review and management-governance are two views of it.
// Every field of a draft may be empty (POL-DEFAULT-01); submission lists what is missing. Nothing has a default answer.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewInputRef([property: JsonRequired] string Kind, [property: JsonRequired] Guid Id);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewAgendaItem([property: JsonRequired] string Key, string? Title, Guid? OwnerId, string? ExpectedOutput, [property: JsonRequired] ReviewInputRef[] Inputs)
{ public override string ToString() => nameof(ReviewAgendaItem); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewPlanContent(DateTimeOffset? MeetingFrom, DateTimeOffset? MeetingTo, Guid? ChairId, [property: JsonRequired] Guid[] ParticipantIds, [property: JsonRequired] ReviewAgendaItem[] Agenda)
{ public override string ToString() => nameof(ReviewPlanContent); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewMinutesContent(string? Conclusion, string? Summary, string? Limitations, string? NoDecisionReason)
{ public override string ToString() => nameof(ReviewMinutesContent); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewCommitmentSpec([property: JsonRequired] string Key, string? Category, string? Deliverable, Guid? OwnerId, DateOnly? DueDate, string? Criterion, Guid? EvaluatorId,
    DateOnly? EffectiveFrom, DateOnly? EffectiveTo)
{ public override string ToString() => nameof(ReviewCommitmentSpec); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReviewDecisionContent(string? Kind, string? AgendaKey, string? Statement, [property: JsonRequired] ReviewCommitmentSpec[] Commitments)
{ public override string ToString() => nameof(ReviewDecisionContent); }

public sealed record ReviewFact(Guid Id, Guid SessionId, string Kind, DateTimeOffset? OccurredAt, Guid? PersonId, string? Disposition, Guid? SupersedesId);
public sealed record ReviewStep(string? ToState, string? Failure, string[] Missing)
{
    internal static ReviewStep To(string state) => new(state, null, []);
    internal static ReviewStep Fail(string code, params string[] missing) => new(null, code, missing);
}

// What the product can do today: plan, record what happened, prepare minutes, decisions and commitment proposals.
// 63.04 §23 keeps submission, approval, commitment opening and closing disabled while the governance policy (cycle, required agenda
// and inputs, quorum, mandate, independence, closing) has no registered source. No such source exists here, so those steps have no
// operation at all and PolicyMissing is always among the open points. No input, person or configuration value can remove it.
public static partial class ManagementReviewPolicy
{
    public const string SourceVersion = "63.04-1.0:s4-s10";
    public const string Draft = "DRAFT", InProgress = "IN_PROGRESS", Cancelled = "CANCELLED";
    public const string Plan = "PLAN", Minutes = "MINUTES", Decision = "DECISION";
    public const string PolicyMissing = "governance_policy";
    public static readonly string[] States = [Draft, InProgress, Cancelled];
    public static readonly string[] Kinds = ["PERIODIC", "EXTRAORDINARY"];
    public static readonly string[] ItemKinds = [Plan, Minutes, Decision];
    // Safety reports, investigations and their actions are deliberately not an input kind: they reach neither screen, not even as a number.
    public static readonly string[] InputKinds = ["DOCUMENT", "INSPECTION", "FINDING", "RISK", "CHANGE"];
    public static readonly string[] Conclusions = ["SATISFACTORY_REVIEW", "GAPS_IDENTIFIED", "INCOMPLETE", "NO_CONCLUSION"];
    public static readonly string[] DecisionKinds = ["GOVERNANCE_DIRECTIVE", "RESOURCE_ALLOCATION", "CAPA_REFERRAL", "SOURCE_CHANGE_REQUEST", "NO_ACTION"];
    public static readonly string[] Categories = ["POLICY_PROPOSAL", "INFORMATION_DELIVERY", "RESOURCE_REVIEW", "GOVERNANCE_PROCESS"];
    public const string SessionStart = "SESSION_START", SessionFinish = "SESSION_FINISH", Attendance = "ATTENDANCE";
    // DISSENT is not offered: §8 needs a visibility policy for it, and none is registered.
    public static readonly string[] FactKinds = [SessionStart, SessionFinish, Attendance, "DISCUSSION", "DECISION_REPORTED", "GENERAL"];
    public static readonly string[] FinishDispositions = ["COMPLETED_REPORTED", "ADJOURNED_REPORTED", "ABORTED_REPORTED"];
    public static readonly string[] AttendanceDispositions = ["PRESENT_REPORTED", "ABSENT_REPORTED", "LEFT_REPORTED"];
    public static readonly string[] ReasonCodes = ["CREATE", "PLAN_SAVE", "MINUTES_SAVE", "DECISION_SAVE", "FACT", "FACT_CORRECTION", "CANCEL", "SYNTHETIC_INCOMPLETE_DRAFT"];
    public const string ReadPermission = "governance.read", AttendancePermission = "governance.attendance.read", WritePermission = "governance.review.write";
    public const int MaxAgenda = 100, MaxPeople = 200, MaxInputs = 50, MaxCommitments = 100, MaxFacts = 2000, MaxDecisions = 100;

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9_\-]{0,39}\z", RegexOptions.CultureInvariant)] private static partial Regex KeyPattern();
    public static bool Key(string? value) => value != null && KeyPattern().IsMatch(value);
    private static bool Short(string? value) => value == null || RiskPolicy.TextShort(value);
    private static bool Long(string? value) => value == null || RiskPolicy.TextLong(value);
    private static bool Person(Guid? id) => id != Guid.Empty;
    private static bool Unique<T>(IEnumerable<T> values) { var all = values.ToArray(); return all.Distinct().Count() == all.Length; }

    // ---- Storable drafts ---------------------------------------------------------------
    public static bool ValidInputs(ReviewInputRef[]? inputs) => inputs != null && inputs.Length <= MaxInputs && inputs.All(i => i != null && InputKinds.Contains(i.Kind) && i.Id != Guid.Empty) && Unique(inputs);
    public static bool ValidPlan(ReviewPlanContent? c) => c is { ParticipantIds: not null, Agenda: not null } && (c.MeetingFrom == null || c.MeetingTo == null || c.MeetingTo > c.MeetingFrom) && Person(c.ChairId) &&
        c.ParticipantIds.Length <= MaxPeople && !c.ParticipantIds.Contains(Guid.Empty) && Unique(c.ParticipantIds) && c.Agenda.Length <= MaxAgenda &&
        c.Agenda.All(a => a != null && Key(a.Key) && Short(a.Title) && Person(a.OwnerId) && Long(a.ExpectedOutput) && ValidInputs(a.Inputs)) && Unique(c.Agenda.Select(a => a.Key));
    public static bool ValidMinutes(ReviewMinutesContent? c) => c != null && (c.Conclusion == null || Conclusions.Contains(c.Conclusion)) && Long(c.Summary) && Long(c.Limitations) && Long(c.NoDecisionReason);
    // A referral, a request to another owner and "no action" carry no governance commitment (§10-11).
    public static bool Commits(string? kind) => kind is "GOVERNANCE_DIRECTIVE" or "RESOURCE_ALLOCATION";
    public static bool ValidDecision(ReviewDecisionContent? c) => c is { Commitments: not null } && (c.Kind == null || DecisionKinds.Contains(c.Kind)) && (c.AgendaKey == null || Key(c.AgendaKey)) && Long(c.Statement) &&
        c.Commitments.Length <= MaxCommitments && (c.Commitments.Length == 0 || Commits(c.Kind)) && Unique(c.Commitments.Select(s => s?.Key)) &&
        c.Commitments.All(s => s != null && Key(s.Key) && (s.Category == null || Categories.Contains(s.Category)) && Long(s.Deliverable) && Person(s.OwnerId) && Long(s.Criterion) && Person(s.EvaluatorId) &&
            (s.EffectiveFrom == null || s.EffectiveTo == null || s.EffectiveTo >= s.EffectiveFrom));

    // ---- What an approval still needs --------------------------------------------------
    public static string[] PlanMissing(ReviewPlanContent c)
    {
        var missing = new List<string>();
        if (c.MeetingFrom == null || c.MeetingTo == null) missing.Add("meeting_window");
        if (c.ChairId == null) missing.Add("chair");
        if (c.ParticipantIds.Length == 0) missing.Add("participants");
        if (c.Agenda.Length == 0) missing.Add("agenda");
        else if (c.Agenda.Any(a => a.Title == null || a.OwnerId == null || a.ExpectedOutput == null)) missing.Add("agenda_incomplete");
        return [.. missing, PolicyMissing];
    }
    public static string[] DecisionMissing(ReviewDecisionContent c)
    {
        var missing = new List<string>();
        if (c.Kind == null) missing.Add("decision_kind");
        if (c.AgendaKey == null) missing.Add("agenda_key");
        if (c.Statement == null) missing.Add("statement");
        if (c.Kind == "GOVERNANCE_DIRECTIVE" && c.Commitments.Length == 0) missing.Add("commitments");
        // The evaluator of the effect cannot be the owner of the work (§20).
        if (c.Commitments.Any(s => s.Category == null || s.Deliverable == null || s.OwnerId == null || s.DueDate == null || s.Criterion == null || s.EvaluatorId == null || s.EffectiveFrom == null || s.EffectiveTo == null ||
            s.EvaluatorId == s.OwnerId)) missing.Add("commitment_incomplete");
        return [.. missing, PolicyMissing];
    }
    public static string[] MinutesMissing(ReviewMinutesContent c, IReadOnlyCollection<ReviewFact> facts, bool planComplete, bool decisionProposed)
    {
        var missing = new List<string>(); var current = Effective(facts);
        if (c.Conclusion == null) missing.Add("conclusion");
        if (c.Summary == null) missing.Add("summary");
        if (!planComplete) missing.Add("plan_incomplete");
        if (!current.Any(f => f.Kind == SessionFinish)) missing.Add("finished_session");
        if (OpenSession(facts) != null) missing.Add("open_session");
        if (!current.Any(f => f.Kind == Attendance && f.Disposition == "PRESENT_REPORTED")) missing.Add("attendance");
        if (current.Any(f => f.OccurredAt == null)) missing.Add("clock_unresolved");
        if (!InOrder(current)) missing.Add("clock_order");
        if (!decisionProposed && c.NoDecisionReason == null) missing.Add("no_decision_reason");
        return [.. missing, PolicyMissing];
    }

    // ---- Meeting facts -----------------------------------------------------------------
    // A corrected fact stays in the history; only the newest correction counts.
    public static ReviewFact[] Effective(IEnumerable<ReviewFact> facts) { var all = facts.ToArray(); var old = all.Select(f => f.SupersedesId).OfType<Guid>().ToHashSet(); return [.. all.Where(f => !old.Contains(f.Id))]; }
    public static Guid? OpenSession(IEnumerable<ReviewFact> facts)
    {
        var all = Effective(facts);
        return all.Where(f => f.Kind == SessionStart && !all.Any(x => x.Kind == SessionFinish && x.SessionId == f.SessionId)).Select(f => (Guid?)f.SessionId).FirstOrDefault();
    }
    private static bool InOrder(IReadOnlyCollection<ReviewFact> current) => current.GroupBy(f => f.SessionId).All(session =>
    {
        var start = session.FirstOrDefault(f => f.Kind == SessionStart)?.OccurredAt; var finish = session.FirstOrDefault(f => f.Kind == SessionFinish)?.OccurredAt;
        return session.All(f => f.OccurredAt is not { } at || (start == null || at >= start) && (finish == null || at <= finish));
    });

    // §8: what really happened is kept even when the plan, the chair or the exact time is unknown; the missing part only closes the approval.
    // No plan can be approved here, so every meeting is an unplanned one for the source and says where and why it took place.
    public static ReviewStep RecordFact(string state, ReviewFact fact, string? text, string? correctionReason, IReadOnlyCollection<ReviewFact> facts, bool hasPerson, DateTimeOffset now)
    {
        if (!FactKinds.Contains(fact.Kind) || fact.Id == Guid.Empty || fact.SessionId == Guid.Empty || fact.PersonId == Guid.Empty || fact.OccurredAt > now || text != null && !RiskPolicy.TextLong(text)) return ReviewStep.Fail("invalid_request");
        if (fact.Kind switch { SessionFinish => !FinishDispositions.Contains(fact.Disposition), Attendance => !AttendanceDispositions.Contains(fact.Disposition) || !hasPerson, _ => fact.Disposition != null }) return ReviewStep.Fail("invalid_request");
        var needsExplanation = fact.Kind != Attendance || fact.OccurredAt == null;
        if (needsExplanation && text == null || (fact.SupersedesId == null ? correctionReason != null : !RiskPolicy.Reason(correctionReason))) return ReviewStep.Fail("invalid_request");
        if (facts.Count >= MaxFacts) return ReviewStep.Fail("record_limit_reached");
        var current = Effective(facts); var open = OpenSession(facts); var next = current;
        if (fact.SupersedesId is { } target)
        {
            if (state != InProgress) return ReviewStep.Fail("invalid_state");
            var old = current.SingleOrDefault(f => f.Id == target);
            if (old == null || old.Kind != fact.Kind || old.SessionId != fact.SessionId) return ReviewStep.Fail("linked_resource_unavailable");
            next = [.. current.Where(f => f.Id != target)];
        }
        else if (fact.Kind == SessionStart)
        {
            if (open != null) return ReviewStep.Fail("invalid_state");
            if (facts.Any(f => f.SessionId == fact.SessionId)) return ReviewStep.Fail("version_conflict");
        }
        else
        {
            if (state != InProgress || !current.Any(f => f.Kind == SessionStart && f.SessionId == fact.SessionId)) return ReviewStep.Fail("invalid_state");
            if (fact.Kind == SessionFinish && open != fact.SessionId) return ReviewStep.Fail("invalid_state");
        }
        return InOrder([.. next, fact]) ? ReviewStep.To(InProgress) : ReviewStep.Fail("fact_clock_invalid");
    }

    // ---- Drafts and the root -----------------------------------------------------------
    public static ReviewStep SaveDraft(string state, string kind, IReadOnlyCollection<ReviewFact> facts) => kind switch
    {
        // The plan of a cancelled review can be prepared again (§6); the cancellation stays in the history.
        Plan => ReviewStep.To(state),
        Decision => state == Cancelled ? ReviewStep.Fail("invalid_state") : ReviewStep.To(state),
        Minutes when state != InProgress => ReviewStep.Fail("invalid_state"),
        // §9: minutes describe a meeting that has ended.
        Minutes => OpenSession(facts) != null || !Effective(facts).Any(f => f.Kind == SessionFinish) ? ReviewStep.Fail("management_review_incomplete", "finished_session") : ReviewStep.To(state),
        _ => ReviewStep.Fail("invalid_request")
    };
    // §6: only before any real meeting. Facts are never removed by a cancellation.
    public static ReviewStep Cancel(string state, string? reason, bool hasFacts) => !RiskPolicy.Reason(reason) ? ReviewStep.Fail("invalid_request") :
        state != Draft || hasFacts ? ReviewStep.Fail("invalid_state") : ReviewStep.To(Cancelled);
}
