using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Poseidon.Domain;

// SCREENS-VOYAGE: pure rules behind watch-handover, voyage-live and arrival-readiness (60.01 Rev3 section 8, 9 and 11).
// Every value is a declaration of a named account. Nothing here is a live position, a fitness result or a clearance.

// 60.01 paragraph:310-337. Two different people sign: the outgoing officer offers, the relieving officer accepts or returns.
public static class WatchHandoverPolicy
{
    public const string ReadPermission = "operations.watch.read", PreparePermission = "operations.watch.prepare", AcceptPermission = "operations.watch.accept";
    public const string Draft = "DRAFT", Offered = "OFFERED", Returned = "RETURNED", Accepted = "ACCEPTED";
    public static readonly string[] States = [Draft, Offered, Returned, Accepted];
    public const string Save = "SAVE", Offer = "OFFER", Accept = "ACCEPT", Return = "RETURN", Correct = "CORRECT";
    public static readonly string[] Actions = [Offer, Accept, Return, Correct];
    public const string Deck = "DECK", Engine = "ENGINE";
    public static readonly string[] Departments = [Deck, Engine];
    // 14.02 row 2156 (deck log, navigation status). No other code list is published.
    public static readonly string[] NavigationStates = ["UNDERWAY", "AT_ANCHOR", "MOORED", "PILOTAGE", "RESTRICTED", "OTHER"];
    // 60.01 paragraph:311 and 322 ask for these sources. None of them exists in the product, so an acceptance is the officer's
    // own signature and never a proof of fitness, of a planned duty or of the technical condition.
    public static readonly string[] UnprovenSources = ["WATCH_FITNESS_NOT_ASSESSED", "DUTY_PLAN_NOT_LINKED", "TECHNICAL_SNAPSHOT_NOT_LINKED", "ACCOUNT_NOT_LINKED_TO_CREW_RECORD"];

    public static string? Next(string state, string action) => (state, action) switch {
        (Draft or Returned, Offer) => Offered,
        (Offered, Accept) => Accepted,
        (Offered, Return) => Returned,
        // The accepted revision and both signatures stay in the history; the new content needs new signatures.
        (Accepted, Correct) => Draft,
        _ => null
    };
    public static bool Editable(string state) => state is Draft or Returned;
    public static bool Relieving(string action) => action is Accept or Return;
    public static bool NeedsReason(string action) => action is Return or Correct;
    // Everybody who ever saved, offered or corrected this handover wrote part of the text being signed, also before an earlier
    // acceptance: a correction starts from the accepted text. The database trigger applies the same rule.
    public static bool Authored(string action) => action is Save or Offer or Correct;
    public static bool Independent(IEnumerable<(Guid Actor, string Action)> steps, Guid actor) => !steps.Any(s => s.Actor == actor && Authored(s.Action));

    public static bool Window(DateTimeOffset? start, DateTimeOffset? end) => start == null || end == null || end > start;
    // The relieving officer may state when the watch was really taken over. Without that statement the time stays unknown.
    public static bool TakenOver(DateTimeOffset? at, DateTimeOffset watchStart, DateTimeOffset now) => at == null || at >= watchStart && at <= now;

    // Required content of 60.01 paragraph:311; traffic and visibility are optional notes there. A draft may miss any field, an offer
    // may not. "None" has to be written by the officer, it is never assumed.
    public static string[] Missing(DateTimeOffset? start, DateTimeOffset? end, string? navigationState, string? machinery, string? openOperations, string? standingOrders)
    {
        var missing = new List<string>();
        void Need(bool present, string field) { if (!present) missing.Add(field); }
        Need(start != null, "watchStart"); Need(end != null, "watchEnd"); Need(navigationState != null, "navigationState");
        Need(!string.IsNullOrWhiteSpace(machinery), "machinery"); Need(!string.IsNullOrWhiteSpace(openOperations), "openOperations"); Need(!string.IsNullOrWhiteSpace(standingOrders), "standingOrders");
        return missing.ToArray();
    }
}

// 60.01 paragraph:248-302. The plan and the observed times are independent: a plan never becomes an actual time and a
// cancelled plan never removes one. There is no close: no voyage closure policy is published (paragraph:281).
public static class VoyagePolicy
{
    public const string ReadPermission = "operations.voyage.read", WritePermission = "operations.voyage.write";
    public const string Draft = "DRAFT", Planned = "PLANNED", Cancelled = "CANCELLED";
    public static readonly string[] States = [Draft, Planned, Cancelled];
    public const string Save = "SAVE", Plan = "PLAN", Revise = "REVISE", Cancel = "CANCEL", Departure = "DEPARTURE", Arrival = "ARRIVAL";
    public static readonly string[] Actions = [Plan, Revise, Cancel];
    public static readonly string[] Events = [Departure, Arrival];
    public const string NotObserved = "NOT_OBSERVED", Underway = "UNDERWAY", Arrived = "ARRIVED", Conflict = "CONFLICT";
    public static readonly string[] Phases = [NotObserved, Underway, Arrived, Conflict];

    public static string? Next(string state, string action) => (state, action) switch {
        (Draft, Plan) => Planned,
        (Planned, Revise) => Draft,
        (Draft or Planned, Cancel) => Cancelled,
        _ => null
    };
    public static bool NeedsReason(string action) => action is Revise or Cancel;
    public static string Phase(string state, DateTimeOffset? departure, DateTimeOffset? arrival) =>
        state == Cancelled && (departure != null || arrival != null) ? Conflict : arrival != null ? Arrived : departure != null ? Underway : NotObserved;

    public static bool PlanTimes(DateTimeOffset? departure, DateTimeOffset? arrival) => departure == null || arrival == null || arrival > departure;
    // An actual time lies in the past and the arrival is not before the departure. Either may be unknown.
    public static bool ActualTimes(DateTimeOffset? departure, DateTimeOffset? arrival, DateTimeOffset now) =>
        (departure == null || departure <= now) && (arrival == null || arrival <= now) && (departure == null || arrival == null || arrival >= departure);

    public static string[] Missing(string? fromPort, string? toPort, DateTimeOffset? departure, DateTimeOffset? arrival)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(fromPort)) missing.Add("fromPort");
        if (string.IsNullOrWhiteSpace(toPort)) missing.Add("toPort");
        if (departure == null) missing.Add("plannedDepartureAt");
        if (arrival == null) missing.Add("plannedArrivalAt");
        return missing.ToArray();
    }
}

// One kind of open or read point of an arrival assessment; Count joins equal observations. No record id, name or free text.
public sealed record ArrivalItem(string Component, string Result, string Reason, int Count);
// The same item for one reader: with AccessRequired the other values are null.
public sealed record ArrivalItemView(string Component, bool AccessRequired, string? Result, string? Reason, int? Count);
public sealed record ArrivalOutcome(string State, ArrivalItem[] Items, string Hash);

// 60.01 paragraph:238-245 and 279-281. The arrival has its own assessment and its own human decision; a departure decision is
// never an input. The source needs a published arrival policy with its required components. None is approved, so an assessment
// can be BLOCKED or REVIEW_REQUIRED but never READY, and RELEASE is closed. HOLD and DENY only restrict and stay open.
public static class ArrivalAssessmentPolicy
{
    public const string ReadPermission = "operations.arrival.read", AssessPermission = "operations.arrival.assess", DecidePermission = "operations.arrival.decide";
    public const string Scope = "ArrivalDecision", MasterDuty = "Master";
    public static readonly string[] Duties = [MasterDuty];
    public const string Blocked = "BLOCKED", ReviewRequired = "REVIEW_REQUIRED";
    public static readonly string[] States = [Blocked, ReviewRequired];
    public const string Current = "CURRENT", Forecast = "FORECAST";
    public static readonly string[] Modes = [Current, Forecast];
    public const string Pass = "PASS", Fail = "FAIL", Unknown = "UNKNOWN", Condition = "CONDITIONAL";
    public static readonly string[] Results = [Fail, Unknown, Condition, Pass];
    public const string Release = "RELEASE", Hold = "HOLD", Deny = "DENY";
    public static readonly string[] Decisions = [Release, Hold, Deny];
    public static readonly string[] AllowedDecisions = [Hold, Deny];
    public static readonly string[] ReleaseBlockers = ["ARRIVAL_CHECKLIST_NOT_APPROVED", "ARRIVAL_POLICY_NOT_PUBLISHED", "RESERVATION_AND_GRANT_NOT_AVAILABLE"];
    public static readonly string[] Components = ["crew", "technical", "statutory", "safety", "emergency", "duty", "port", "pilotage", "cargo", "weather", "checklist"];
    public const int ReasonMin = 10, ReasonMax = 2000, MaxItems = 512;

    // Components read from a module with its own read right. The stored items carry facts of that module.
    public static readonly string[] SourceComponents = ["crew", "technical", "statutory", "safety"];
    private const string LimitReason = "ASSESSMENT_ITEM_LIMIT_EXCEEDED";

    // Points the source asks for that have no record in this product. They are open in every assessment. Confidential safety reports
    // are never read here: this line is the same with and without such reports, and the safety component is never positive.
    public static readonly ArrivalItem[] OpenPoints = [
        new("safety", Unknown, "CONFIDENTIAL_REPORTS_NOT_INCLUDED", 1),
        new("emergency", Unknown, "EMERGENCY_SOURCE_UNAVAILABLE", 1),
        new("duty", Unknown, "DUTY_AND_REST_ASSESSMENT_UNAVAILABLE", 1),
        new("port", Unknown, "PORT_REQUIREMENTS_SOURCE_UNAVAILABLE", 1),
        new("pilotage", Unknown, "PILOTAGE_AND_MOORING_PLAN_UNAVAILABLE", 1),
        new("cargo", Unknown, "CARGO_CONTEXT_UNAVAILABLE", 1),
        new("weather", Unknown, "WEATHER_SOURCE_UNAVAILABLE", 1),
        new("checklist", Unknown, "ARRIVAL_CHECKLIST_NOT_APPROVED", 1)];

    public static string Mode(string phase) => phase == VoyagePolicy.Underway ? Current : Forecast;
    // Why a voyage cannot be assessed, or null.
    public static string? Refusal(string state, string phase) =>
        phase is VoyagePolicy.Arrived or VoyagePolicy.Conflict ? "voyage_already_arrived" : state != VoyagePolicy.Planned ? "voyage_not_planned" : null;
    public static bool ValidReason(string? reason) => reason != null && reason.Trim() == reason && reason.Length is >= ReasonMin and <= ReasonMax &&
        !reason.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t'));

    // What one reader may see now. A component whose source this reader may not read is named once, without result, reason or
    // number. Its place in the list depends on its name only, and the total of all items is left out with it.
    public static ArrivalItemView[] Visible(IEnumerable<ArrivalItem> items, IReadOnlySet<string> readable)
    {
        var withheld = SourceComponents.Where(c => !readable.Contains(c)).ToArray();
        var shown = withheld.Length == 0 ? items : items.Where(i => !withheld.Contains(i.Component) && i.Reason != LimitReason).Concat(OpenPoints.Where(p => !withheld.Contains(p.Component))).Distinct();
        return [.. shown.Select(i => new ArrivalItemView(i.Component, false, i.Result, i.Reason, i.Count)), .. withheld.Select(c => new ArrivalItemView(c, true, null, null, null))];
    }

    // Any known failure blocks; everything else still needs the review of a person. Nothing is averaged.
    public static ArrivalOutcome Evaluate(IEnumerable<DepartureCheck> checks, Guid voyage, long revision, string mode)
    {
        // The absence of open reports is no positive safety result: confidential reports are not part of it.
        var input = checks.Where(c => c.Category != "safety" || c.Result != Pass).ToArray();
        if (!Modes.Contains(mode, StringComparer.Ordinal) || input.Any(c => !Components.Contains(c.Category, StringComparer.Ordinal) || !Results.Contains(c.Result, StringComparer.Ordinal) ||
            !DepartureReadinessEngine.ValidReasonCode(c.Reason))) throw new ArgumentException("invalid_arrival_check");
        var items = input.GroupBy(c => (c.Category, c.Result, c.Reason)).Select(g => new ArrivalItem(g.Key.Category, g.Key.Result, g.Key.Reason, g.Count())).Concat(OpenPoints)
            .OrderBy(i => Array.IndexOf(Results, i.Result)).ThenBy(i => Array.IndexOf(Components, i.Component)).ThenBy(i => i.Reason, StringComparer.Ordinal).ToArray();
        // The most severe points come first and the fixed open points always stay, so a cut never hides a failure behind a pass. The hash covers every observation.
        var shown = items.Length <= MaxItems ? items : [.. items.Except(OpenPoints).Take(MaxItems - 1 - OpenPoints.Length), .. OpenPoints, new ArrivalItem("checklist", Unknown, LimitReason, items.Length - MaxItems + 1)];
        var text = $"poseidon.arrival-assessment.v1\n{voyage:D}|{revision.ToString(CultureInfo.InvariantCulture)}|{mode}\n" + string.Join('\n', input
            .Select(c => string.Join('|', c.Category, c.Result, c.Reason, c.SourceKind ?? "-", c.SourceId?.ToString("D") ?? "-", c.SourceRevision?.ToString(CultureInfo.InvariantCulture) ?? "-"))
            .Order(StringComparer.Ordinal));
        return new(input.Any(c => c.Result == Fail) ? Blocked : ReviewRequired, shown, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))));
    }
}
