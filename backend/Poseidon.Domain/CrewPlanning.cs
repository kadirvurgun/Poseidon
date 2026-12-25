namespace Poseidon.Domain;

// SCREENS-CREW: pure rules behind the 13.05 crew and competence screens (53.02 Rev3, 58.04, 61.02, 52.01 paragraph:1908-1980).
// Nothing here is an approval, a fitness decision, a score or a ranking; a missing record is never a positive result.

// 53.02 paragraph:123-157. One competence definition; a published revision is never edited in place.
public static class CompetenceDefinitionPolicy
{
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Published = "PUBLISHED", Retired = "RETIRED";
    public static readonly string[] States = [Draft, InReview, Published, Retired];
    public static readonly string[] Actions = ["SUBMIT", "RETURN", "PUBLISH", "REVISE", "RETIRE"];
    public static readonly string[] EvidenceTypes = ["OBSERVED_TASK", "SIMULATOR", "DRILL", "ORAL", "WRITTEN", "DOCUMENT_REVIEW"];

    public static string? Next(string state, string action) => (state, action) switch {
        (Draft, "SUBMIT") => InReview,
        (InReview, "RETURN") => Draft,
        (InReview, "PUBLISH") => Published,
        (Published, "REVISE") => Draft,
        (Draft or Published, "RETIRE") => Retired,
        _ => null
    };
    public static bool Reviewer(string action) => action is "RETURN" or "PUBLISH";

    // paragraph:49: trim + ASCII upper case, ^[A-Z][A-Z0-9._-]{2,63}$.
    public static bool Code(string? value) => value is { Length: >= 3 and <= 64 } && value[0] is >= 'A' and <= 'Z' &&
        value.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or '-');

    // paragraph:51-94: the fields a definition needs before it can be submitted. A draft may miss any of them.
    public static string[] Missing(string? family, string? statement, bool? critical, string? scope, string? evidenceType, string? source, string? scale)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(family)) missing.Add("family");
        if (statement is not { Length: >= 20 }) missing.Add("statement");
        if (critical == null) missing.Add("critical");
        if (string.IsNullOrWhiteSpace(scope)) missing.Add("vesselTypeScope");
        if (string.IsNullOrWhiteSpace(evidenceType)) missing.Add("evidenceType");
        if (string.IsNullOrWhiteSpace(source)) missing.Add("sourceReference");
        if (string.IsNullOrWhiteSpace(scale)) missing.Add("scale");
        return missing.ToArray();
    }
}

public sealed record DutySegment(DateTimeOffset StartUtc, DateTimeOffset EndUtc, string Classification, string? WorkCategory = null);
public sealed record RestRule(string Code, long WindowSeconds, long MinimumRestSeconds, string Source);
// LowestRestSeconds comes only from windows that are completely recorded; null means there is no such window.
public sealed record RestMeasurement(string Code, long WindowSeconds, long MinimumRestSeconds, string State, long? LowestRestSeconds,
    DateTimeOffset? LowestWindowEndUtc, bool CompleteCoverage, string Source);
public sealed record WorkRestResult(string State, RestMeasurement[] Measurements, long WorkSeconds, long RestSeconds, long UnknownSeconds);

// 58.04 paragraph:74-160. Only recorded, verified segments count; every second without one is UNKNOWN and is never rest.
public static class CrewWorkRestPolicy
{
    public const string Work = "WORK", Rest = "REST", Unknown = "UNKNOWN";
    public static readonly string[] Classifications = [Work, Rest, Unknown];
    public static readonly string[] WorkCategories = ["WATCH", "TRAINING", "DRILL", "MAINTENANCE", "EMERGENCY", "OTHER"];
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Returned = "RETURNED", Verified = "VERIFIED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Submitted, Returned, Verified, Withdrawn];
    public static readonly string[] Actions = ["SUBMIT", "RETURN", "VERIFY", "REOPEN", "WITHDRAW"];
    // NP-04: one monthly record in half-hour cells (CrewRestRecordPolicy.MaxMonthSegments).
    public const int MaxSegments = 31 * 48;

    public const string NoRecord = "NO_VERIFIED_RECORD", Incomplete = "INCOMPLETE_RECORD", Below = "BELOW_STATED_MINIMUM", Met = "STATED_MINIMUM_MET_RULE_NOT_APPROVED";
    public static readonly string[] ResultStates = [NoRecord, Incomplete, Below, Met];
    // The only two limits written in the source set. 08.01 row 32 (MLC Reg 2.3 / STCW VIII) is still REVIEW and 58.04
    // paragraph:122-141 requires a published rule pack, so meeting them is never reported as compliance.
    public static readonly RestRule[] StatedMinimums = [
        new("REST_24H", 86400, 36000, "90.01 paragraph:371"),
        new("REST_7D", 604800, 277200, "90.01 paragraph:371")];

    public static string? Next(string state, string action) => (state, action) switch {
        (Draft or Returned, "SUBMIT") => Submitted,
        (Submitted, "RETURN") => Returned,
        (Submitted, "VERIFY") => Verified,
        (Verified, "REOPEN") => Draft,
        (Draft or Returned, "WITHDRAW") => Withdrawn,
        _ => null
    };
    public static bool Reviewer(string action) => action is "RETURN" or "VERIFY";
    // Everybody who ever recorded, submitted or reopened this record stays excluded, also after an earlier verification: a reopened
    // record starts from the same hours. The database trigger applies the same rule.
    public static bool Authored(string action) => action is "SAVE" or "SUBMIT" or "REOPEN";
    public static bool Independent(IEnumerable<(Guid Actor, string Action)> steps, Guid actor) => !steps.Any(s => s.Actor == actor && Authored(s.Action));

    private static bool Second(DateTimeOffset t) => t.Offset == TimeSpan.Zero && t.Ticks % TimeSpan.TicksPerSecond == 0;

    // Ordered, disjoint, whole-second UTC segments inside one finite period of at most 31 days that has already happened.
    public static bool Valid(DateTimeOffset start, DateTimeOffset end, IReadOnlyList<DutySegment> segments, DateTimeOffset now)
    {
        if (!Second(start) || !Second(end) || end <= start || end - start > TimeSpan.FromDays(31) || end > now || segments.Count > MaxSegments) return false;
        var previous = start;
        foreach (var s in segments)
        {
            if (s == null || !Second(s.StartUtc) || !Second(s.EndUtc) || s.EndUtc <= s.StartUtc || s.StartUtc < previous || s.EndUtc > end ||
                !Classifications.Contains(s.Classification) || s.WorkCategory != null && (s.Classification != Work || !WorkCategories.Contains(s.WorkCategory))) return false;
            previous = s.EndUtc;
        }
        return true;
    }

    // Evaluates every window that ends in [from, to]. Totals are piecewise linear in the window end, so the extrema lie on
    // the period bounds, on segment bounds and on segment bounds plus the window length (paragraph:155).
    public static WorkRestResult Evaluate(IEnumerable<DutySegment> verified, DateTimeOffset from, DateTimeOffset to)
    {
        long a = from.ToUnixTimeSeconds(), b = to.ToUnixTimeSeconds();
        var known = Disjoint(verified);
        var measurements = StatedMinimums.Select(rule => Measure(known, rule, a, b)).ToArray();
        long work = Sum(known, Work, a, b), rest = Sum(known, Rest, a, b);
        var state = known.Length == 0 ? NoRecord
            : measurements.Any(m => m.State == Below) ? Below
            : measurements.Any(m => m.State == Unknown) ? Incomplete : Met;
        return new(state, measurements, work, rest, Math.Max(0, b - a) - work - rest);
    }

    private static RestMeasurement Measure((long Start, long End, string Kind)[] known, RestRule rule, long a, long b)
    {
        var ends = known.SelectMany(s => new[] { s.Start, s.End, s.Start + rule.WindowSeconds, s.End + rule.WindowSeconds })
            .Append(a).Append(b).Where(t => t >= a && t <= b).Distinct().Order();
        long? lowest = null, at = null;
        var complete = true;
        foreach (var t in ends)
        {
            long start = t - rule.WindowSeconds, rest = Sum(known, Rest, start, t);
            if (rest + Sum(known, Work, start, t) < rule.WindowSeconds) { complete = false; continue; }
            if (lowest == null || rest < lowest) { lowest = rest; at = t; }
        }
        // A recorded shortage stays visible even when other windows are incomplete; a partial record never passes.
        var state = lowest < rule.MinimumRestSeconds ? Below : complete && lowest != null ? Met : Unknown;
        return new(rule.Code, rule.WindowSeconds, rule.MinimumRestSeconds, state, lowest,
            at is { } end ? DateTimeOffset.FromUnixTimeSeconds(end) : null, complete, rule.Source);
    }

    private static long Sum((long Start, long End, string Kind)[] known, string kind, long a, long b) =>
        known.Where(s => s.Kind == kind).Sum(s => Math.Max(0, Math.Min(s.End, b) - Math.Max(s.Start, a)));

    // paragraph:151: a WORK/REST contradiction or an UNKNOWN source makes the affected time unknown; duplicates count once.
    internal static (long Start, long End, string Kind)[] Disjoint(IEnumerable<DutySegment> verified)
    {
        var rows = verified.Select(s => (Start: s.StartUtc.ToUnixTimeSeconds(), End: s.EndUtc.ToUnixTimeSeconds(), Kind: s.Classification)).Where(s => s.End > s.Start).ToArray();
        var cuts = rows.SelectMany(s => new[] { s.Start, s.End }).Distinct().Order().ToArray();
        var result = new List<(long Start, long End, string Kind)>();
        for (var i = 0; i + 1 < cuts.Length; i++)
        {
            var kinds = rows.Where(s => s.Start <= cuts[i] && s.End >= cuts[i + 1]).Select(s => s.Kind).Distinct().ToArray();
            if (kinds is not [Work] and not [Rest]) continue;
            if (result.Count > 0 && result[^1].End == cuts[i] && result[^1].Kind == kinds[0]) result[^1] = (result[^1].Start, cuts[i + 1], kinds[0]);
            else result.Add((cuts[i], cuts[i + 1], kinds[0]));
        }
        return result.ToArray();
    }
}

// 61.02 paragraph:198 and 2250-2278: planned emergency duty readiness. It never proves presence at an assembly point.
public sealed record EmergencyRoleCheck(string Code, string State);
public static class EmergencyRolePolicy
{
    public const string Pass = "PASS", Fail = "FAIL", Unknown = "UNKNOWN", NotApplicable = "NOT_APPLICABLE";
    public static readonly string[] Statuses = ["ACTIVE", "RETIRED"];
    public static readonly string[] Results = [Fail, Unknown];

    public static EmergencyRoleCheck Presence(string code, string presence) => new(code, presence switch {
        "OnboardDeclaration" => Pass, "OutsidePeriod" => Fail, _ => Unknown });
    public static EmergencyRoleCheck Requirement(string code, string? gapState) => new(code, gapState switch {
        CrewGapStates.Satisfied => Pass, CrewGapStates.Gap => Fail, CrewGapStates.NotApplicable => NotApplicable, _ => Unknown });

    // Acknowledgement and drill records have no source yet, so a duty can be a known failure or unknown, never ready.
    public static string Result(IEnumerable<EmergencyRoleCheck> checks) => checks.Any(c => c.State == Fail) ? Fail : Unknown;
}

// 52.01 paragraph:1908-1980. An approval pins the handover rule of the company and the sources of that moment. Applying it once creates a preparation
// assignment by the rules of the crew module; a plan is never a sign-on and never ends the assignment of the person who leaves.
public static class CrewRotationPolicy
{
    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Returned = "RETURNED", Rejected = "REJECTED", Cancelled = "CANCELLED", Approved = "APPROVED", Applied = "APPLIED";
    public static readonly string[] States = [Draft, Submitted, Returned, Rejected, Cancelled, Approved, Applied];
    public const string Save = "SAVE", Submit = "SUBMIT", Approve = "APPROVE", Apply = "APPLY", Revise = "REVISE", Cancel = "CANCEL", ApplyPermission = "crew.rotation.apply";
    public static readonly string[] Actions = [Submit, "RETURN", "REJECT", Cancel, Revise];
    public static readonly string[] HistoryActions = [Save, .. Actions, Approve, Apply], AuthorActions = [Save, Submit, Revise];
    public static readonly string[] Reasons = ["INITIAL_JOIN", "RELIEF", "TRANSFER"];
    public const string Suitable = "SUITABLE", NotSuitable = "NOT_SUITABLE", Unknown = "UNKNOWN", Withheld = "WITHHELD";

    public static string? Next(string state, string action) => (state, action) switch {
        (Draft or Returned, Submit) => Submitted,
        (Submitted, "RETURN") => Returned,
        (Submitted, "REJECT") => Rejected,
        (Submitted, Approve) => Approved,
        (Approved, Apply) => Applied,
        // The way out of an approval that is not usable any more: correct the plan or cancel it.
        (Approved, Revise) => Draft,
        (Draft or Returned or Submitted or Approved, Cancel) => Cancelled,
        _ => null
    };

    // State of one source at one moment. Travel and visa data have no source in this product and stay unknown.
    public sealed record Source(string Code, string State, string[] Reasons);
    // Only the requirements of the proposed position count. Without a requirement or without records on this vessel nothing is known.
    public static Source Suitability(CrewEligibilityResult? result, bool tooLong = false)
    {
        if (tooLong) return new(CompanyRulePolicy.Suitability, Unknown, ["PERIOD_TOO_LONG"]);
        if (result == null) return new(CompanyRulePolicy.Suitability, Unknown, ["NO_RECORDS_ON_PROPOSED_VESSEL"]);
        var gaps = result.Gaps.Where(g => g.Mandatory && g.State != CrewGapStates.NotApplicable).ToArray();
        if (gaps.Any(g => g.State == CrewGapStates.Gap)) return new(CompanyRulePolicy.Suitability, NotSuitable, ["MANDATORY_REQUIREMENT_NOT_MET"]);
        if (result.Reasons.Any(r => r.Code == "WORK_REST_NON_COMPLIANT")) return new(CompanyRulePolicy.Suitability, NotSuitable, ["WORK_REST_NON_COMPLIANT"]);
        if (result.Reasons.Any(r => r.Code == "CREW_INPUT_LIMIT_EXCEEDED")) return new(CompanyRulePolicy.Suitability, Unknown, ["TOO_MANY_RECORDS"]);
        return gaps.Length == 0 ? new(CompanyRulePolicy.Suitability, Unknown, ["NO_REQUIREMENT_FOR_POSITION"]) :
            gaps.All(g => g.State == CrewGapStates.Satisfied) ? new(CompanyRulePolicy.Suitability, Suitable, []) : new(CompanyRulePolicy.Suitability, Unknown, ["REQUIREMENT_NOT_CONFIRMED"]);
    }
    public static readonly Source TravelUnknown = new(CompanyRulePolicy.Travel, Unknown, ["NO_TRAVEL_SOURCE"]);

    // The check of the requirements covers a limited period. A longer one was not checked, so it cannot be accepted as unknown either.
    public static bool TooLong(DateOnly? from, DateOnly? to) => from is { } start && to is { } end && !new CrewEligibilityWindow(start, end).Valid;

    // Why a plan cannot be approved now. A known gap always stops; an unknown source only passes when the company rule allows it.
    public static string? ApprovalRefusal(string state, bool author, string[] missing, bool tooLong, CompanyRuleContent? rule, IReadOnlyCollection<Source> sources) =>
        Next(state, Approve) == null ? "invalid_transition" : author ? "separation_of_duties" : missing.Length > 0 ? "required_fields_missing" : tooLong ? "rotation_period_too_long" : rule == null ? "handover_rule_missing" :
        sources.Any(s => s.State == Withheld) ? "rotation_source_withheld" : sources.Any(s => s.State == NotSuitable) ? "rotation_not_suitable" :
        sources.Any(s => s.State == Unknown && !rule.AcceptableAreas.Contains(s.Code)) ? "rotation_source_unknown" : null;
    // The approval is used once, with the rule and the sources it was given for.
    public static string? ApplyRefusal(string state, DateTimeOffset? validUntil, DateTimeOffset now, bool ruleCurrent, bool sourcesCurrent, bool overlap) =>
        Next(state, Apply) == null ? "invalid_transition" : validUntil is not { } until || until <= now ? "rotation_approval_expired" : !ruleCurrent ? "rule_changed" :
        !sourcesCurrent ? "evidence_changed" : overlap ? "rotation_period_overlap" : null;
    public static bool Reviewer(string action) => action is "RETURN" or "REJECT";
    public static bool Period(DateOnly? from, DateOnly? to) => from == null || to == null || to > from;

    public static string[] Missing(string reason, Guid? position, DateOnly? reliefOn, DateOnly? from, DateOnly? to, Guid? currentAssignment, Guid? outgoingAssignment)
    {
        var missing = new List<string>();
        if (position == null) missing.Add("positionId");
        if (reliefOn == null) missing.Add("plannedReliefOn");
        if (from == null) missing.Add("proposedFrom");
        if (to == null) missing.Add("proposedTo");
        if (reason != "INITIAL_JOIN" && currentAssignment == null) missing.Add("currentAssignmentId");
        if (reason == "RELIEF" && outgoingAssignment == null) missing.Add("outgoingAssignmentId");
        return missing.ToArray();
    }
}

// 53.01 paragraph:799-800 and 1998-2060. Days of a declared assignment on this vessel; not verified sea service, not months.
public static class DeclaredServicePolicy
{
    public static int? Days(IEnumerable<(DateOnly? From, DateOnly? To)> periods, DateOnly asOf)
    {
        var rows = periods.ToArray();
        if (rows.Length == 0 || rows.Any(p => p.From == null)) return null;
        var days = 0; var covered = DateOnly.MinValue;
        foreach (var (from, to) in rows.OrderBy(p => p.From))
        {
            var start = from!.Value > covered ? from.Value : covered;
            var end = to is { } t && t < asOf ? t : asOf;
            if (end > start) { days += end.DayNumber - start.DayNumber; covered = end; }
        }
        return days;
    }
}
