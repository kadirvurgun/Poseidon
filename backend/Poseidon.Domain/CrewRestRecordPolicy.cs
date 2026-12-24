namespace Poseidon.Domain;

// NP-04 (docs/analysis/nozzle-parity-plan-20261215.md NP-04; MLC 2006 Standard A2.3 paragraphs 5, 6, 12 and 14; STCW Code A-VIII/1 and the ILO/IMO model format of the
// table of shipboard working arrangements and records of hours of rest). The monthly record of one seafarer is one duty ledger that covers one calendar month (UTC), entered in
// half-hour cells. A cell that is not entered is UNKNOWN and never rest. The checks of each day are those of the approved company rule (CrewRestRulePolicy): 10 hours in any 24,
// 77 in any 7 days, at most two periods of which one is at least 6 hours, at most 14 hours between them; never looser than the conventions.
// The seafarer and the master (or the person the master authorizes) sign the record. A signature is the act of an authenticated person on one content revision: editing the record
// afterwards opens a new revision and the old signatures no longer count for it.
// An exception under A2.3.14 (safety of the ship, persons on board or cargo, help to other ships or persons in distress) is recorded with its basis and approved by a second person.
// It never removes a breach and never makes a breach compliant: the breach stays in the list, marked as covered by an approved exception, and compensatory rest is still owed.
public static class CrewRestRecordPolicy
{
    public const int CellSeconds = 1800, CellsPerDay = 48;
    // A month of half-hour cells alternating work and rest: at most 31 x 48 segments.
    public const int MaxMonthSegments = 31 * CellsPerDay;
    public const char WorkCell = 'W', RestCell = 'R', UnknownCell = 'U', MixedCell = 'M';

    public const string Seafarer = "SEAFARER", Master = "MASTER";
    public static readonly string[] SignatureRoles = [Seafarer, Master];

    public const string Requested = "REQUESTED", Approved = "APPROVED", Rejected = "REJECTED";
    public static readonly string[] ExceptionStates = [Requested, Approved, Rejected];
    public const string Approve = "APPROVE", Reject = "REJECT";
    public static readonly string[] Decisions = [Approve, Reject];
    // MLC 2006 Standard A2.3 paragraph 14 (also STCW A-VIII/1 paragraph 1): the only grounds on which the master may suspend the schedule.
    public static readonly string[] ExceptionBases = ["SHIP_SAFETY", "PERSONS_ON_BOARD", "CARGO", "ASSIST_OTHER_SHIP", "PERSONS_IN_DISTRESS"];
    public const long MaxExceptionSeconds = 7 * 86400;

    public const string Excepted = "EXCEPTED_A2_3_14", Breach = "BREACH";

    public static DateTimeOffset MonthStart(DateOnly month) => new(new DateOnly(month.Year, month.Month, 1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    public static DateTimeOffset MonthEnd(DateOnly month) => MonthStart(month).AddMonths(1);
    public static int Days(DateOnly month) => DateTime.DaysInMonth(month.Year, month.Month);
    public static bool TryMonth(string? text, out DateOnly month)
    {
        month = default;
        return text is { Length: 7 } && DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out month);
    }

    // The record of a monthly form: the whole month, cut at "now" when the month is not over; whole half-hours only.
    public static bool MonthRecord(DateTimeOffset start, DateTimeOffset end, IReadOnlyList<DutySegment> segments) =>
        start.Offset == TimeSpan.Zero && start.Day == 1 && start.TimeOfDay == TimeSpan.Zero && end <= start.AddMonths(1) &&
        new[] { start, end }.Concat(segments.SelectMany(s => new[] { s.StartUtc, s.EndUtc })).All(t => t.ToUnixTimeSeconds() % CellSeconds == 0);

    // One text of 48 cells per day. A cell that one known kind fills completely shows it; a cell with two kinds is mixed; any other cell is unknown.
    public static string[] Grid(DateOnly month, IEnumerable<DutySegment> segments)
    {
        var known = CrewWorkRestPolicy.Disjoint(segments); var start = MonthStart(month).ToUnixTimeSeconds(); var days = Days(month);
        var cells = new char[days * CellsPerDay];
        for (var i = 0; i < cells.Length; i++)
        {
            long a = start + (long)i * CellSeconds, b = a + CellSeconds;
            var parts = known.Where(k => k.End > a && k.Start < b).ToArray();
            var covered = parts.Sum(k => Math.Min(k.End, b) - Math.Max(k.Start, a));
            cells[i] = parts.Length == 0 ? UnknownCell : parts.Select(k => k.Kind).Distinct().Count() > 1 ? MixedCell : covered < CellSeconds ? UnknownCell : parts[0].Kind == CrewWorkRestPolicy.Work ? WorkCell : RestCell;
        }
        return [.. Enumerable.Range(0, days).Select(d => new string(cells, d * CellsPerDay, CellsPerDay))];
    }

    // The inverse of Grid for a form: consecutive equal cells become one segment; unknown cells become no segment. Cells after "end" are dropped.
    public static DutySegment[] Segments(DateOnly month, IReadOnlyList<string> days, DateTimeOffset end)
    {
        var start = MonthStart(month); var result = new List<DutySegment>(); var limit = end.ToUnixTimeSeconds();
        char? open = null; long from = 0;
        void Close(long at) { if (open is { } k && at > from) result.Add(new(DateTimeOffset.FromUnixTimeSeconds(from), DateTimeOffset.FromUnixTimeSeconds(at), k == WorkCell ? CrewWorkRestPolicy.Work : CrewWorkRestPolicy.Rest)); open = null; }
        for (var d = 0; d < days.Count; d++)
            for (var c = 0; c < CellsPerDay; c++)
            {
                var at = start.ToUnixTimeSeconds() + ((long)d * CellsPerDay + c) * CellSeconds;
                if (at >= limit) { Close(Math.Min(at, limit)); return [.. result]; }
                var cell = c < days[d].Length ? days[d][c] : UnknownCell;
                if (cell is not (WorkCell or RestCell)) { Close(at); continue; }
                if (open != cell) { Close(at); open = cell; from = at; }
            }
        Close(Math.Min(start.AddDays(days.Count).ToUnixTimeSeconds(), limit));
        return [.. result];
    }

    public sealed record Day(DateOnly Date, long WorkSeconds, long RestSeconds, long UnknownSeconds, int RestPeriods, long LongestRestSeconds, string State, string Reason);

    // Hours of each day as the rule counts them (a rest shorter than the shortest period is work) and the answer of the rule for the 24 hours and 7 days that end in that day.
    // Without an approved rule every day is UNKNOWN with the reason of the rule; a day that has not begun is not listed.
    public static Day[] Month(DateOnly month, IReadOnlyList<DutySegment> segments, CrewRestRule? rule, string noRuleReason, DateTimeOffset now)
    {
        var counted = rule == null ? segments.ToArray() : CrewRestRulePolicy.Counted(segments, rule);
        var known = CrewWorkRestPolicy.Disjoint(counted); var result = new List<Day>();
        for (var d = 0; d < Days(month); d++)
        {
            var from = MonthStart(month).AddDays(d); if (from >= now) break;
            var to = from.AddDays(1) < now ? from.AddDays(1) : now; long a = from.ToUnixTimeSeconds(), b = to.ToUnixTimeSeconds();
            long Sum(string kind) => known.Where(k => k.Kind == kind).Sum(k => Math.Max(0, Math.Min(k.End, b) - Math.Max(k.Start, a)));
            var rests = known.Where(k => k.Kind == CrewWorkRestPolicy.Rest && k.End > a && k.Start < b).Select(k => Math.Min(k.End, b) - Math.Max(k.Start, a)).ToArray();
            long work = Sum(CrewWorkRestPolicy.Work), rest = Sum(CrewWorkRestPolicy.Rest);
            var fact = rule == null ? new CrewWorkRestFact(CrewWorkRestStates.Unknown, noRuleReason) : CrewRestRulePolicy.Evaluate(segments, rule, from, to);
            result.Add(new(DateOnly.FromDateTime(from.UtcDateTime), work, rest, b - a - work - rest, rests.Length, rests.Length == 0 ? 0 : rests.Max(), fact.State, fact.Reason));
        }
        return [.. result];
    }

    // A record that nobody has verified yet can show a breach (never hidden) but never "within the rule": only verified hours are compliant.
    public const string NotVerified = "WORK_REST_RECORD_NOT_VERIFIED";
    public static Day[] Provisional(Day[] days, bool verified) =>
        verified ? days : [.. days.Select(d => d.State == CrewWorkRestStates.Compliant ? d with { State = CrewWorkRestStates.Unknown, Reason = NotVerified } : d)];

    // The verified hours before the month that the 24-hour and 7-day windows of the first days reach, cut at the start of the month.
    public static DutySegment[] Before(DateOnly month, IEnumerable<DutySegment> verified)
    {
        var start = MonthStart(month);
        return [.. verified.Where(s => s.StartUtc < start).Select(s => s.EndUtc > start ? s with { EndUtc = start } : s)];
    }

    // The revision whose hours a signature is about: the last save. A state change (submit, verify) keeps the hours, a save after a reopening changes them.
    public static long? ContentRevision(IEnumerable<(long Revision, string Action)> history) =>
        history.Where(h => h.Action == "SAVE").Select(h => (long?)h.Revision).DefaultIfEmpty(null).Max();

    // Refusal code, or null when the role may sign a record in this state. The seafarer signs a submitted or verified record; the master signs only after the independent verification.
    public static string? SignRefusal(string role, string state) => role switch
    {
        Seafarer when state is CrewWorkRestPolicy.Submitted or CrewWorkRestPolicy.Verified => null,
        Master when state == CrewWorkRestPolicy.Verified => null,
        _ when SignatureRoles.Contains(role) => "invalid_transition",
        _ => "validation_failed"
    };

    public static bool ExceptionValid(DateTimeOffset start, DateTimeOffset end, string? basis, string? reason, DateTimeOffset now) =>
        start.Offset == TimeSpan.Zero && end.Offset == TimeSpan.Zero && end > start && (end - start).TotalSeconds <= MaxExceptionSeconds && start <= now &&
        basis != null && ExceptionBases.Contains(basis, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(reason) && reason.Length <= 1000;

    public static string? NextException(string state, string decision) => (state, decision) switch
    {
        (Requested, Approve) => Approved,
        (Requested, Reject) => Rejected,
        _ => null
    };

    // A breach of a day is covered when an approved exception of the person overlaps that day. The breach is still a breach; only its marking changes.
    public static bool Covered(DateOnly day, IEnumerable<(DateTimeOffset Start, DateTimeOffset End)> approved)
    {
        var a = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero); var b = a.AddDays(1);
        return approved.Any(e => e.Start < b && e.End > a);
    }
}
