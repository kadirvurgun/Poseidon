namespace Poseidon.Domain;

// The rest rule of the company: hours in exact seconds. RecordAge is how far behind now the verified record may end.
public sealed record CrewRestRule(Guid Id, long Revision, long DaySeconds, long WeekSeconds, int Parts, long LongestPartSeconds, long GapSeconds, long RecordAgeSeconds);

// 58.04 paragraph 122-161 with the limits of MLC 2006 Standard A2.3 and STCW Code A-VIII/1: at least 10 hours of rest in any 24 hours and 77 in any 7 days, the hours of a day
// in at most two periods of which one has 6 hours, and at most 14 hours between two periods. The company writes the rule and a second person approves it; it may be
// stricter than these limits and never looser. Exceptions that a flag allows are not supported: they would be looser.
public static class CrewRestRulePolicy
{
    public const string Day = "REST_24H_MIN_HOURS", Week = "REST_7D_MIN_HOURS", Parts = "REST_PARTS_MAX", Longest = "REST_LONGEST_PART_MIN_HOURS", Gap = "REST_GAP_MAX_HOURS", RecordAge = "RECORD_MAX_AGE_HOURS";
    public static readonly string[] Areas = [Day, Week, Parts, Longest, Gap, RecordAge];
    // MLC A2.3.12 asks for daily records, so a record that ends more than a day ago is never a current one.
    private static (decimal Min, decimal Max) Range(string area) => area switch { Day => (10, 24), Week => (77, 168), Parts => (1, 2), Longest => (6, 24), Gap => (1, 14), _ => (1, 24) };
    // Hours in steps of a quarter; the number of periods is whole.
    public static bool Limit(string? area, string? text, out decimal value)
    {
        value = 0; if (area == null || !Areas.Contains(area, StringComparer.Ordinal) || !PermitToWorkPolicy.Decimal(text, out value)) return false;
        var (min, max) = Range(area); return value >= min && value <= max && (area == Parts ? decimal.Truncate(value) == value : decimal.Truncate(value * 4) == value * 4);
    }
    // Null: a limit is missing, given twice or outside the range, or the limits contradict each other.
    public static CrewRestRule? Rule(Guid id, long revision, IEnumerable<(string? Area, string? Text)> items)
    {
        var all = items.ToArray(); var v = new decimal[Areas.Length];
        for (var i = 0; i < Areas.Length; i++) { var own = all.Where(x => x.Area == Areas[i]).ToArray(); if (own.Length != 1 || !Limit(own[0].Area, own[0].Text, out v[i])) return null; }
        if (v[3] > v[0] || v[1] < v[0]) return null;
        static long Seconds(decimal hours) => (long)(hours * 3600);
        return new(id, revision, Seconds(v[0]), Seconds(v[1]), (int)v[2], Seconds(v[3]), Seconds(v[4]), Seconds(v[5]));
    }

    private const long L24 = 86400, L7 = 604800;
    public static readonly long LookbackSeconds = L7;
    public const string Compliant = "WORK_REST_WITHIN_APPROVED_RULE", NoRule = "WORK_REST_RULE_NOT_APPROVED", NoRecord = "WORK_REST_SOURCE_UNAVAILABLE", Incomplete = "WORK_REST_RECORD_INCOMPLETE", Stale = "WORK_REST_RECORD_STALE",
        DayShort = "WORK_REST_BELOW_24H_MINIMUM", WeekShort = "WORK_REST_BELOW_7D_MINIMUM", Divided = "WORK_REST_PERIODS_NOT_ALLOWED", LongWork = "WORK_REST_GAP_TOO_LONG", Review = "WORK_REST_DIVISION_REVIEW_REQUIRED";

    // Every 24 hours and every 7 days that end in [from, to]. A known breach is NON_COMPLIANT also when other time is missing; COMPLIANT needs a complete verified record.
    // The record may end before "to" by at most the approved age, and then the time since counts as work: if that could already be a breach, the answer is not known.
    public static CrewWorkRestFact Evaluate(IEnumerable<DutySegment> verified, CrewRestRule? rule, DateTimeOffset from, DateTimeOffset to)
    {
        if (rule == null) return new(CrewWorkRestStates.Unknown, NoRule);
        var known = CrewWorkRestPolicy.Disjoint(verified); if (known.Length == 0) return new(CrewWorkRestStates.Unknown, NoRecord);
        long b = to.ToUnixTimeSeconds(), end = Math.Min(b, known.Max(s => s.End)), a = Math.Min(from.ToUnixTimeSeconds(), end);
        var found = Judge(known, rule, a, end);
        if (found.Breach != null) return new(CrewWorkRestStates.NonCompliant, found.Breach);
        if (b - end > rule.RecordAgeSeconds) return new(CrewWorkRestStates.Unknown, Stale);
        if (!found.Complete) return new(CrewWorkRestStates.Unknown, Incomplete);
        if (found.Review) return new(CrewWorkRestStates.Unknown, Review);
        if (end < b && Judge([.. known, (end, b, CrewWorkRestPolicy.Work)], rule, end, b) is { } worst && (worst.Breach != null || worst.Review)) return new(CrewWorkRestStates.Unknown, Stale);
        return new(CrewWorkRestStates.Compliant, Compliant);
    }

    private static (string? Breach, bool Complete, bool Review) Judge((long Start, long End, string Kind)[] known, CrewRestRule rule, long a, long b)
    {
        var rest = known.Where(s => s.Kind == CrewWorkRestPolicy.Rest).OrderBy(s => s.Start).Select(s => (s.Start, s.End)).ToArray(); var complete = true; var review = false;
        long Covered(long s, long e) => known.Sum(k => Math.Max(0, Math.Min(k.End, e) - Math.Max(k.Start, s)));
        // Work without a rest in between. The known stretch counts as far as it reaches; unknown time ends it.
        long stretch = 0, last = long.MinValue;
        foreach (var k in known.OrderBy(k => k.Start))
        {
            if (k.Kind != CrewWorkRestPolicy.Work) { stretch = 0; last = k.End; continue; }
            stretch = (k.Start == last ? stretch : 0) + k.End - k.Start; last = k.End;
            if (stretch > rule.GapSeconds && k.End > a - L24 && k.Start < b) return (LongWork, complete, review);
        }
        foreach (var t in Ends(known.Select(k => (k.Start, k.End)), L7, a, b))
            if (Covered(t - L7, t) < L7) complete = false; else if (rest.Sum(r => Math.Max(0, Math.Min(r.End, t) - Math.Max(r.Start, t - L7))) < rule.WeekSeconds) return (WeekShort, complete, review);
        foreach (var t in Candidates(known.Select(k => (k.Start, k.End)), rest, a, b))
        {
            if (Covered(t - L24, t) < L24) { complete = false; continue; }
            var inside = rest.Where(r => r.Start < t && r.End > t - L24).ToArray(); var parts = inside.Select(r => Math.Min(r.End, t) - Math.Max(r.Start, t - L24)).OrderDescending().ToArray();
            if (parts.Sum() < rule.DaySeconds) return (DayShort, complete, review);
            if (parts.Take(rule.Parts).Sum() >= rule.DaySeconds && parts[0] >= rule.LongestPartSeconds) continue;
            // A period that the edge of the 24 hours cuts is longer in reality. Only when the whole periods do not fit either is the breach certain; otherwise a person has to look at it.
            var whole = inside.Select(r => r.End - r.Start).OrderDescending().ToArray();
            if (whole.Take(rule.Parts).Sum() < rule.DaySeconds || whole[0] < rule.LongestPartSeconds) return (Divided, complete, review);
            review = true;
        }
        return (null, complete, review);
    }

    // Totals are straight lines between the edges of the segments, so the lowest value lies on an edge (58.04 paragraph 155).
    private static long[] Ends(IEnumerable<(long Start, long End)> segments, long window, long a, long b) =>
        [.. segments.SelectMany(s => new[] { s.Start, s.End, s.Start + window, s.End + window }).Append(a).Append(b).Where(t => t >= a && t <= b).Distinct().Order()];
    // The largest parts can also change places between two edges: where the cut first part, the cut last part and a whole part are equal (paragraph 156).
    private static long[] Candidates(IEnumerable<(long Start, long End)> segments, (long Start, long End)[] rest, long a, long b)
    {
        var edges = Ends(segments, L24, a, b); var all = new HashSet<long>(edges);
        for (var i = 0; i + 1 < edges.Length; i++)
        {
            long t0 = edges[i], t1 = edges[i + 1], s0 = t0 - L24; void Add(long t) { if (t > t0 && t < t1) all.Add(t); }
            var first = rest.Where(r => r.Start <= s0 && r.End > s0).Select(r => (long?)(r.End - s0)).FirstOrDefault(); var last = rest.Where(r => r.Start <= t0 && r.End > t0).Select(r => (long?)(t0 - r.Start)).FirstOrDefault();
            if (first is { } f && last is { } l) { Add(t0 + (f - l) / 2); Add(t0 + (f - l) / 2 + 1); }
            foreach (var whole in rest.Where(r => r.Start > s0 && r.End <= t0).Select(r => r.End - r.Start).Distinct()) { if (first is { } x) Add(t0 + x - whole); if (last is { } y) Add(t0 + whole - y); }
        }
        return [.. all.Order()];
    }
}
