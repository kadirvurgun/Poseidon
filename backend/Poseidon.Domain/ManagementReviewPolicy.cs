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

// One revision of a text as the policy sees it. Key is the decision key, otherwise empty.
public sealed record ReviewItemHead(string Kind, string Key, long Revision, string Hash, Guid ActorId);
// One recorded step. Outcome is the result of a REVIEW, VERIFY or EVALUATE and the closed reason of a DECLINE or REOPEN.
public sealed record ReviewStepRecord(long Revision, string Target, string ItemKey, long ItemRevision, string CommitmentKey, string Action, string? Outcome, int CycleNo, Guid ActorId);
public sealed record ReviewStepInput(string Target, string ItemKey, string CommitmentKey, string Action, string? Outcome, string? Evidence, string? Reason);
// The three company rules a review works with. They are fixed at the first submission of a cycle.
public sealed record ReviewRules(CompanyRuleContent Review, CompanyRuleContent Mandate, CompanyRuleContent Independence);
public sealed record ReviewCommitment(string DecisionKey, long DecisionRevision, ReviewCommitmentSpec Spec, string State);
// Everything a step is judged by. Items holds every revision of every text (the authors), Contents only the newest one and the approved ones.
public sealed record ReviewStanding(string State, int CycleNo, IReadOnlyCollection<ReviewItemHead> Items, Func<ReviewItemHead, object> Content, IReadOnlyList<ReviewStepRecord> Steps, IReadOnlyCollection<ReviewFact> Facts,
    ReviewRules? Rules, string[] AgendaInputKinds, Guid Actor, IReadOnlyCollection<string> Roles, bool CanWrite, bool CanApprove, DateOnly Today)
{
    // Everybody who ever recorded or corrected who was present.
    public IReadOnlyCollection<Guid> AttendanceRecorders { get; init; } = [];
}

// Plan, what happened, minutes, decisions and commitments. 63.04 §23 keeps submission, approval, commitments and closing disabled until the
// company has a governance policy. The company enters it as three approved rules (review, mandate, independence); without all three
// PolicyMissing stays among the open points and none of those steps is possible.
public static partial class ManagementReviewPolicy
{
    public const string SourceVersion = "63.04-1.0:s4-s10";
    public const string Draft = "DRAFT", InProgress = "IN_PROGRESS", Cancelled = "CANCELLED",
        Planned = "PLANNED", RecordReview = "RECORD_REVIEW", Approved = "APPROVED", FollowUp = "FOLLOW_UP", Closed = "CLOSED";
    public const string Commitment = "COMMITMENT", Root = "REVIEW";
    public const string Plan = "PLAN", Minutes = "MINUTES", Decision = "DECISION";
    public const string PolicyMissing = "governance_policy";
    public static readonly string[] States = [Draft, Planned, InProgress, RecordReview, Approved, FollowUp, Closed, Cancelled];
    public static readonly string[] Kinds = ["PERIODIC", "EXTRAORDINARY"];
    public static readonly string[] ItemKinds = [Plan, Minutes, Decision];
    public static readonly string[] Targets = [Plan, Minutes, Decision, Commitment, Root];
    public static readonly string[] Actions = ["SUBMIT", "REVIEW", "ACCEPT", "DECLINE", "COMPLETE", "VERIFY", "EVALUATE", "CLOSE", "REOPEN", "CANCEL"];
    public static readonly string[] DeclineReasons = ["CAPACITY", "WRONG_OWNER", "SCOPE_CONFLICT"], Verifications = ["VALID", "INVALID", "INCONCLUSIVE"], Effects = ["EFFECTIVE", "NOT_EFFECTIVE", "INCONCLUSIVE"],
        ReviewReopenReasons = ["NEW_EVIDENCE", "SOURCE_INVALIDATED", "DECISION_REWORK", "CORRECTION_REQUIRED"], CommitmentReopenReasons = ["NEW_EVIDENCE", "SOURCE_CHANGED", "INEFFECTIVE"];
    public static readonly string[] CommitmentStates = ["ASSIGNED", "BLOCKED", "IN_PROGRESS", "VERIFICATION_PENDING", "EFFECTIVENESS_PENDING", "VERIFIED_EFFECTIVE", "REWORK_REQUIRED", "CLOSED", "CANCELLED"];
    public static string[] ReviewOutcomes(string target) => target switch { Plan => ["APPROVED", "RETURNED"], Minutes => ["APPROVED", "REJECTED", "INCONCLUSIVE"], Decision => ["APPROVED", "REJECTED", "DEFERRED"], _ => [] };
    public static readonly string[] Outcomes = ["APPROVED", "RETURNED", "REJECTED", "DEFERRED", "INCONCLUSIVE", "VALID", "INVALID", "EFFECTIVE", "NOT_EFFECTIVE", .. DeclineReasons,
        "NEW_EVIDENCE", "SOURCE_INVALIDATED", "DECISION_REWORK", "CORRECTION_REQUIRED", "SOURCE_CHANGED", "INEFFECTIVE"];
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
    public static readonly string[] ReasonCodes = ["CREATE", "PLAN_SAVE", "MINUTES_SAVE", "DECISION_SAVE", "FACT", "FACT_CORRECTION", "CANCEL", "STEP", "SYNTHETIC_INCOMPLETE_DRAFT"];
    public const string ReadPermission = "governance.read", AttendancePermission = "governance.attendance.read", WritePermission = "governance.review.write", ApprovePermission = "governance.review.approve";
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
    public static string[] PlanMissing(ReviewPlanContent c, ReviewRules? rules = null, string[]? inputKinds = null)
    {
        var missing = new List<string>();
        if (c.MeetingFrom == null || c.MeetingTo == null) missing.Add("meeting_window");
        if (c.ChairId == null) missing.Add("chair");
        if (c.ParticipantIds.Length == 0) missing.Add("participants");
        if (c.Agenda.Length == 0) missing.Add("agenda");
        else if (c.Agenda.Any(a => a.Title == null || a.OwnerId == null || a.ExpectedOutput == null)) missing.Add("agenda_incomplete");
        if (rules == null) return [.. missing, PolicyMissing];
        if (rules.Review.Items.Any(i => c.Agenda.All(a => a.Key != i.Key))) missing.Add("required_agenda");
        if (rules.Review.RequiredInputs.Except(inputKinds ?? []).Any()) missing.Add("required_inputs");
        return [.. missing];
    }
    public static string[] DecisionMissing(ReviewDecisionContent c, ReviewRules? rules = null)
    {
        var missing = new List<string>();
        if (c.Kind == null) missing.Add("decision_kind");
        if (c.AgendaKey == null) missing.Add("agenda_key");
        if (c.Statement == null) missing.Add("statement");
        if (c.Kind == "GOVERNANCE_DIRECTIVE" && c.Commitments.Length == 0) missing.Add("commitments");
        // The evaluator of the effect cannot be the owner of the work (§20).
        if (c.Commitments.Any(s => s.Category == null || s.Deliverable == null || s.OwnerId == null || s.DueDate == null || s.Criterion == null || s.EvaluatorId == null || s.EffectiveFrom == null || s.EffectiveTo == null ||
            s.EvaluatorId == s.OwnerId)) missing.Add("commitment_incomplete");
        return rules == null ? [.. missing, PolicyMissing] : [.. missing];
    }
    public static string[] MinutesMissing(ReviewMinutesContent c, IReadOnlyCollection<ReviewFact> facts, bool planComplete, bool decisionProposed, ReviewRules? rules = null)
    {
        var missing = new List<string>(); var current = Effective(facts);
        if (c.Conclusion == null) missing.Add("conclusion");
        if (c.Summary == null) missing.Add("summary");
        if (!planComplete) missing.Add("plan_incomplete");
        if (!current.Any(f => f.Kind == SessionFinish)) missing.Add("finished_session");
        if (OpenSession(facts) != null) missing.Add("open_session");
        var present = Present(facts);
        if (present.Length == 0 && !current.Any(f => f.Kind == Attendance && f.Disposition == "PRESENT_REPORTED")) missing.Add("attendance");
        else if (rules != null && present.Length < rules.Review.MinimumPresent) missing.Add("quorum");
        if (current.Any(f => f.OccurredAt == null)) missing.Add("clock_unresolved");
        if (!InOrder(current)) missing.Add("clock_order");
        if (!decisionProposed && c.NoDecisionReason == null) missing.Add("no_decision_reason");
        return rules == null ? [.. missing, PolicyMissing] : [.. missing];
    }
    // Members reported present. A person named only by text is no member and does not count for the minimum.
    private static Guid[] Present(IEnumerable<ReviewFact> facts) => [.. Effective(facts).Where(f => f.Kind == Attendance && f.Disposition == "PRESENT_REPORTED").Select(f => f.PersonId).OfType<Guid>().Distinct()];

    // ---- Submission, approval, commitments and closing (§6-14) --------------------------
    public static ReviewItemHead? Newest(ReviewStanding s, string kind, string key) => s.Items.Where(i => i.Kind == kind && i.Key == key).MaxBy(i => i.Revision);
    // DRAFT, SUBMITTED or the outcome of the last review. An inconclusive review leaves the text submitted for another one.
    public static string Status(IEnumerable<ReviewStepRecord> steps, ReviewItemHead item) => steps.LastOrDefault(x => x.Target == item.Kind && x.ItemKey == item.Key && x.ItemRevision == item.Revision) switch
        { null => Draft, { Action: "SUBMIT" } or { Outcome: "INCONCLUSIVE" } => "SUBMITTED", var last => last.Outcome! };
    public static ReviewItemHead? ApprovedItem(ReviewStanding s, string kind, string key) => s.Items.Where(i => i.Kind == kind && i.Key == key && Status(s.Steps, i) == Approved).MaxBy(i => i.Revision);
    public static bool MinutesApproved(ReviewStanding s) => s.Steps.Any(x => x.Target == Minutes && x.Action == "REVIEW" && x.Outcome == Approved && x.CycleNo == s.CycleNo);

    // The commitments of the newest approved revision of every decision, each with its state from its own steps.
    public static ReviewCommitment[] Commitments(ReviewStanding s) => [.. s.Items.Where(i => i.Kind == Decision).Select(i => i.Key).Distinct().Order(StringComparer.Ordinal).Select(k => ApprovedItem(s, Decision, k)).OfType<ReviewItemHead>()
        .SelectMany(i => ((ReviewDecisionContent)s.Content(i)).Commitments.Select(spec => new ReviewCommitment(i.Key, i.Revision, spec, CommitmentState(Of(s.Steps, i.Key, i.Revision, spec.Key)))))];
    private static IEnumerable<ReviewStepRecord> Of(IEnumerable<ReviewStepRecord> steps, string decision, long revision, string key) =>
        steps.Where(x => x.Target == Commitment && x.ItemKey == decision && x.ItemRevision == revision && x.CommitmentKey == key);
    private static string CommitmentState(IEnumerable<ReviewStepRecord> steps) => steps.Aggregate("ASSIGNED", (state, x) => NextCommitment(state, x.Action, x.Outcome) ?? state);
    private static string? NextCommitment(string state, string action, string? outcome) => (state, action, outcome) switch
    {
        ("ASSIGNED" or "BLOCKED" or "REWORK_REQUIRED", "ACCEPT", null) => "IN_PROGRESS",
        ("ASSIGNED", "DECLINE", _) when DeclineReasons.Contains(outcome) => "BLOCKED",
        ("IN_PROGRESS", "COMPLETE", null) => "VERIFICATION_PENDING",
        ("VERIFICATION_PENDING", "VERIFY", "VALID") => "EFFECTIVENESS_PENDING",
        ("VERIFICATION_PENDING", "VERIFY", "INVALID") => "IN_PROGRESS",
        ("VERIFICATION_PENDING", "VERIFY", "INCONCLUSIVE") => "VERIFICATION_PENDING",
        ("EFFECTIVENESS_PENDING", "EVALUATE", "EFFECTIVE") => "VERIFIED_EFFECTIVE",
        ("EFFECTIVENESS_PENDING", "EVALUATE", "NOT_EFFECTIVE") => "REWORK_REQUIRED",
        ("EFFECTIVENESS_PENDING", "EVALUATE", "INCONCLUSIVE") => "EFFECTIVENESS_PENDING",
        ("VERIFIED_EFFECTIVE", "CLOSE", null) => "CLOSED",
        ("VERIFIED_EFFECTIVE" or "CLOSED", "REOPEN", _) when CommitmentReopenReasons.Contains(outcome) => "REWORK_REQUIRED",
        ("ASSIGNED" or "BLOCKED", "CANCEL", null) => "CANCELLED",
        _ => null
    };
    // After the minutes are approved the root follows its open commitments.
    public static string Follow(ReviewStanding s, string state) => state is not (Approved or FollowUp) ? state : Commitments(s).Any(c => c.State is not ("CLOSED" or "CANCELLED")) ? FollowUp : Approved;

    private static bool Mandated(ReviewStanding s, string approval) => s.CanApprove && s.Rules!.Mandate.Mandates.Any(m => m.Approvals.Contains(approval) &&
        (m.PersonId == s.Actor || m.Role == CompanyRulePolicy.PermissionHolder || m.Role != null && s.Roles.Contains(m.Role)));
    // Nobody reviews a text they wrote in any revision or submitted in any cycle.
    private static bool Wrote(ReviewStanding s, string kind, string key) => s.Items.Any(i => i.Kind == kind && i.Key == key && i.ActorId == s.Actor) ||
        s.Steps.Any(x => x.Target == kind && x.ItemKey == key && x.Action == "SUBMIT" && x.ActorId == s.Actor);

    public static ReviewStep Take(ReviewStanding s, ReviewStepInput x)
    {
        if (!Targets.Contains(x.Target) || !Actions.Contains(x.Action) || !RiskPolicy.Reason(x.Reason) || x.Evidence != null && !RiskPolicy.TextLong(x.Evidence) ||
            (x.Target is Decision or Commitment) != (x.ItemKey != "") || (x.Target == Commitment) != (x.CommitmentKey != "") || (x.Action == "COMPLETE") != (x.Evidence != null)) return ReviewStep.Fail("invalid_request");
        if (s.Rules == null) return ReviewStep.Fail("management_review_incomplete", PolicyMissing);
        return x.Target switch { Commitment => TakeCommitment(s, x), Root => TakeRoot(s, x), _ => TakeItem(s, x) };
    }

    private static ReviewStep TakeItem(ReviewStanding s, ReviewStepInput x)
    {
        var item = Newest(s, x.Target, x.ItemKey); if (item == null) return ReviewStep.Fail("linked_resource_unavailable");
        var status = Status(s.Steps, item);
        if (x.Action == "SUBMIT")
        {
            if (x.Outcome != null) return ReviewStep.Fail("invalid_request");
            if (status != Draft || x.Target switch { Plan => s.State is not (Draft or Cancelled or Planned or InProgress), Minutes => s.State != InProgress, _ => s.State is not (InProgress or RecordReview or Approved or FollowUp) })
                return ReviewStep.Fail("invalid_state");
            if (!s.CanWrite) return ReviewStep.Fail("permission_denied");
            string[] missing = s.Content(item) switch
            {
                ReviewPlanContent p => PlanMissing(p, s.Rules, s.AgendaInputKinds),
                ReviewDecisionContent d => DecisionMissing(d, s.Rules),
                ReviewMinutesContent m => [.. MinutesMissing(m, s.Facts, true, s.Items.Any(i => i.Kind == Decision), s.Rules), .. ApprovedItem(s, Plan, "") == null ? ["plan_not_approved"] : Array.Empty<string>()],
                _ => throw new InvalidDataException("management_review_content_unavailable")
            };
            return missing.Length > 0 ? ReviewStep.Fail("management_review_incomplete", missing) : ReviewStep.To(x.Target == Minutes ? RecordReview : s.State);
        }
        if (x.Action != "REVIEW" || !ReviewOutcomes(x.Target).Contains(x.Outcome)) return ReviewStep.Fail("invalid_request");
        if (status != "SUBMITTED") return ReviewStep.Fail("invalid_state");
        var rule = s.Rules!.Independence; var plan = ApprovedItem(s, Plan, "") is { } approved ? (ReviewPlanContent)s.Content(approved) : null;
        var mandate = x.Target; var blocked = Wrote(s, x.Target, x.ItemKey);
        // The minutes confirm who was present, so the person who recorded the attendance does not approve them.
        if (x.Target == Minutes) blocked |= s.AttendanceRecorders.Contains(s.Actor) || rule.ChairMayApproveMinutes != true && plan?.ChairId == s.Actor;
        if (x.Target == Decision)
        {
            var decision = (ReviewDecisionContent)s.Content(item); mandate = decision.Kind!;
            // The owner of the work never approves the decision that creates it.
            blocked |= decision.Commitments.Any(c => c.OwnerId == s.Actor) || rule.ParticipantMayDecide != true && (plan?.ChairId == s.Actor || plan?.ParticipantIds.Contains(s.Actor) == true || Present(s.Facts).Contains(s.Actor));
        }
        if (!Mandated(s, mandate)) return ReviewStep.Fail("permission_denied");
        if (blocked) return ReviewStep.Fail("separation_of_duties");
        // A new decision text never silently drops work that has begun under the approved one.
        if (x.Target == Decision && x.Outcome == Approved && Commitments(s).Any(c => c.DecisionKey == x.ItemKey && c.State is not ("ASSIGNED" or "BLOCKED" or "CLOSED" or "CANCELLED")))
            return ReviewStep.Fail("management_review_incomplete", "open_commitments");
        return ReviewStep.To(x.Target switch
        {
            Plan => x.Outcome == Approved && s.State is (Draft or Cancelled) ? Planned : s.State,
            Minutes => x.Outcome switch { Approved => Approved, "REJECTED" => InProgress, _ => RecordReview },
            _ => s.State
        });
    }

    private static ReviewStep TakeCommitment(ReviewStanding s, ReviewStepInput x)
    {
        var c = Commitments(s).SingleOrDefault(c => c.DecisionKey == x.ItemKey && c.Spec.Key == x.CommitmentKey); if (c == null) return ReviewStep.Fail("linked_resource_unavailable");
        if (x.Outcome != null && !Outcomes.Contains(x.Outcome)) return ReviewStep.Fail("invalid_request");
        if (s.State is Draft or Planned or Cancelled or Closed || NextCommitment(c.State, x.Action, x.Outcome) == null) return ReviewStep.Fail("invalid_state");
        var steps = Of(s.Steps, c.DecisionKey, c.DecisionRevision, c.Spec.Key).ToArray(); var owner = c.Spec.OwnerId == s.Actor; var worked = owner || steps.Any(p => p.Action is "ACCEPT" or "COMPLETE" && p.ActorId == s.Actor);
        switch (x.Action)
        {
            case "ACCEPT" or "DECLINE" or "COMPLETE": return owner ? ReviewStep.To(s.State) : ReviewStep.Fail("permission_denied");
            case "EVALUATE":
                if (c.Spec.EvaluatorId != s.Actor) return ReviewStep.Fail("permission_denied");
                if (worked || s.Rules!.Independence.VerifierMayEvaluate != true && steps.Any(p => p.Action == "VERIFY" && p.ActorId == s.Actor)) return ReviewStep.Fail("separation_of_duties");
                // The effect is judged after the observation period has ended, not before (§13).
                return c.Spec.EffectiveTo is { } end && s.Today > end ? ReviewStep.To(s.State) : ReviewStep.Fail("management_review_incomplete", "observation_period");
            default:
                if (!Mandated(s, x.Action == "VERIFY" ? "COMPLETION" : "CLOSE")) return ReviewStep.Fail("permission_denied");
                // A cancellation ends the work like a closing does, so the owner and everybody who worked on it are excluded from both.
                return worked && x.Action != "REOPEN" ? ReviewStep.Fail("separation_of_duties") : ReviewStep.To(s.State);
        }
    }

    private static ReviewStep TakeRoot(ReviewStanding s, ReviewStepInput x)
    {
        if (x.Action is not ("CLOSE" or "REOPEN") || (x.Action == "REOPEN") != ReviewReopenReasons.Contains(x.Outcome) || x.Action == "CLOSE" && x.Outcome != null) return ReviewStep.Fail("invalid_request");
        if (x.Action == "REOPEN") return s.State is not (Approved or FollowUp or Closed) ? ReviewStep.Fail("invalid_state") : Mandated(s, "CLOSE") ? ReviewStep.To(InProgress) : ReviewStep.Fail("permission_denied");
        if (s.State is not (Approved or FollowUp)) return ReviewStep.Fail("invalid_state");
        if (!Mandated(s, "CLOSE")) return ReviewStep.Fail("permission_denied");
        // Neither an author nor a person who sent the plan, the minutes or a decision closes the review.
        if (s.Items.Any(i => i.ActorId == s.Actor) || s.Steps.Any(p => p.Action == "SUBMIT" && p.ActorId == s.Actor)) return ReviewStep.Fail("separation_of_duties");
        var missing = new List<string>();
        if (s.Items.Where(i => i.Kind == Decision).Select(i => i.Key).Distinct().Any(k => Status(s.Steps, Newest(s, Decision, k)!) is Draft or "SUBMITTED")) missing.Add("open_decisions");
        if (Commitments(s).Any(c => c.State is not ("CLOSED" or "CANCELLED"))) missing.Add("open_commitments");
        return missing.Count > 0 ? ReviewStep.Fail("management_review_incomplete", [.. missing]) : ReviewStep.To(Closed);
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
    // A meeting without an approved plan is an unplanned one; every session says where and why it took place.
    public static ReviewStep RecordFact(string state, ReviewFact fact, string? text, string? correctionReason, IReadOnlyCollection<ReviewFact> facts, bool hasPerson, DateTimeOffset now)
    {
        if (!FactKinds.Contains(fact.Kind) || fact.Id == Guid.Empty || fact.SessionId == Guid.Empty || fact.PersonId == Guid.Empty || fact.OccurredAt > now || text != null && !RiskPolicy.TextLong(text)) return ReviewStep.Fail("invalid_request");
        if (fact.Kind switch { SessionFinish => !FinishDispositions.Contains(fact.Disposition), Attendance => !AttendanceDispositions.Contains(fact.Disposition) || !hasPerson, _ => fact.Disposition != null }) return ReviewStep.Fail("invalid_request");
        var needsExplanation = fact.Kind != Attendance || fact.OccurredAt == null;
        if (needsExplanation && text == null || (fact.SupersedesId == null ? correctionReason != null : !RiskPolicy.Reason(correctionReason))) return ReviewStep.Fail("invalid_request");
        // Approved minutes describe a finished record; a later fact needs a reopened cycle.
        if (state is RecordReview or Approved or FollowUp or Closed) return ReviewStep.Fail("invalid_state");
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
    // status: of the newest revision of the same text. A submitted text is not edited; a reviewer decides or returns it first.
    public static ReviewStep SaveDraft(string state, string kind, IReadOnlyCollection<ReviewFact> facts, string status = Draft) => kind switch
    {
        _ when status == "SUBMITTED" || state == Closed => ReviewStep.Fail("invalid_state"),
        Plan when state is RecordReview or Approved or FollowUp => ReviewStep.Fail("invalid_state"),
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
        state is not (Draft or Planned) || hasFacts ? ReviewStep.Fail("invalid_state") : ReviewStep.To(Cancelled);
}
