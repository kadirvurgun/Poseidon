namespace Poseidon.Domain;

// The rest rule of the company: hours in exact seconds. RecordAge is how far behind now the verified record may end.
public sealed record CrewRestRule(Guid Id, long Revision, long DaySeconds, long WeekSeconds, int Parts, long LongestPartSeconds, long GapSeconds, long RecordAgeSeconds, string Method, long ShortestSeconds);

// 58.04 paragraph 122-161 with the limits of MLC 2006 Standard A2.3 and STCW Code A-VIII/1: at least 10 hours of rest in any 24 hours and 77 in any 7 days, the hours of a day
// in at most two periods of which one has 6 hours, and at most 14 hours between two periods. The company writes the rule and a second person approves it; it may be
// stricter than these limits and never looser. Exceptions that a flag allows are not supported: they would be looser.
// The total of a day, the total of seven days and the longest work are looked at for every moment. How the 24 hours are counted when the division into periods is judged is a choice of the
// company, with a reference to the guidance of its flag, because the conventions do not say it and the edge of a 24 hours cuts a rest into a part that nobody took:
// FROM_DUTY counts 24 hours forward from each start of work after rest and 24 hours back from each end of work before rest. The Norwegian Maritime Authority publishes "from the time you go
// on duty and 24 hours forward in time, or from the time you go off duty and 24 hours back in time"; UK MSN 1877 Amendment 2 paragraph 4.2.5 counts "from the start of the main period of work,
// but may be counted from the start of any period of work". ANY_MOMENT counts 24 hours that end at any moment and leaves a division that only the edge breaks to a person.
// MLC A2.3 1(b): hours of rest do not include short breaks. The convention names no length, so the company chooses the shortest period that counts as rest, with the same flag reference; a shorter
// period is work in every check. The number is the choice of the company and never a quoted legal value.
// No method, no reference or no shortest period: no rule. There is no default, and no method is called legally confirmed here.
public static class CrewRestRulePolicy
{
    public const string Day = "REST_24H_MIN_HOURS", Week = "REST_7D_MIN_HOURS", Parts = "REST_PARTS_MAX", Longest = "REST_LONGEST_PART_MIN_HOURS", Gap = "REST_GAP_MAX_HOURS", RecordAge = "RECORD_MAX_AGE_HOURS",
        CountMethod = "REST_COUNT_METHOD", CountReference = "REST_COUNT_REFERENCE", FromDuty = "FROM_DUTY", AnyMoment = "ANY_MOMENT", Shortest = "REST_SHORTEST_PERIOD_HOURS";
    private static readonly string[] Limits = [Day, Week, Parts, Longest, Gap, RecordAge, Shortest];
    public static readonly string[] Areas = [.. Limits, CountMethod, CountReference], Methods = [FromDuty, AnyMoment];
    // MLC A2.3.12 asks for daily records, so a record that ends more than a day ago is never a current one.
    private static (decimal Min, decimal Max) Range(string area) => area switch { Day => (10, 24), Week => (77, 168), Parts => (1, 2), Longest => (6, 24), Gap => (1, 14), Shortest => (1, 6), _ => (1, 24) };
    // What an item of the rule may say: a limit in its range, one of the two methods, or a reference in words.
    public static bool Valid(string? area, string? text) => area == CountMethod ? Methods.Contains(text, StringComparer.Ordinal) : area == CountReference ? !string.IsNullOrWhiteSpace(text) : Limit(area, text, out _);
    // Hours in steps of a quarter; the number of periods is whole.
    public static bool Limit(string? area, string? text, out decimal value)
    {
        value = 0; if (area == null || !Limits.Contains(area, StringComparer.Ordinal) || !PermitToWorkPolicy.Decimal(text, out value)) return false;
        var (min, max) = Range(area); return value >= min && value <= max && (area == Parts ? decimal.Truncate(value) == value : decimal.Truncate(value * 4) == value * 4);
    }
    // The method and the reference are both given, once.
    public static bool HasMethod(IEnumerable<(string? Area, string? Text)> items) { var all = items.ToArray(); return new[] { CountMethod, CountReference }.All(a => all.Where(x => x.Area == a).ToArray() is [var one] && Valid(a, one.Text)); }
    // The shortest period that counts as rest is given once and in its range.
    public static bool HasShortest(IEnumerable<(string? Area, string? Text)> items) => items.Where(x => x.Area == Shortest).ToArray() is [var one] && Valid(Shortest, one.Text);
    // Null: a limit or the counting method is missing, given twice or outside the range, or the limits contradict each other.
    public static CrewRestRule? Rule(Guid id, long revision, IEnumerable<(string? Area, string? Text)> items)
    {
        var all = items.ToArray(); var v = new decimal[Limits.Length]; if (!HasMethod(all)) return null;
        for (var i = 0; i < Limits.Length; i++) { var own = all.Where(x => x.Area == Limits[i]).ToArray(); if (own.Length != 1 || !Limit(own[0].Area, own[0].Text, out v[i])) return null; }
        if (v[3] > v[0] || v[1] < v[0]) return null;
        static long Seconds(decimal hours) => (long)(hours * 3600);
        return new(id, revision, Seconds(v[0]), Seconds(v[1]), (int)v[2], Seconds(v[3]), Seconds(v[4]), Seconds(v[5]), all.Single(x => x.Area == CountMethod).Text!, Seconds(v[6]));
    }

    private const long L24 = 86400, L7 = 604800;
    public static readonly long LookbackSeconds = L7;
    public const string Compliant = "WORK_REST_WITHIN_APPROVED_RULE", NoRule = "WORK_REST_RULE_NOT_APPROVED", NoMethod = "WORK_REST_COUNT_METHOD_NOT_SET", NoShortest = "WORK_REST_SHORTEST_PERIOD_NOT_SET", NoRecord = "WORK_REST_SOURCE_UNAVAILABLE", Incomplete = "WORK_REST_RECORD_INCOMPLETE", Stale = "WORK_REST_RECORD_STALE",
        DayShort = "WORK_REST_BELOW_24H_MINIMUM", WeekShort = "WORK_REST_BELOW_7D_MINIMUM", Divided = "WORK_REST_PERIODS_NOT_ALLOWED", LongWork = "WORK_REST_GAP_TOO_LONG", Review = "WORK_REST_DIVISION_REVIEW_REQUIRED";

    // Every 24 hours and every 7 days that end in [from, to]. A known breach is NON_COMPLIANT also when other time is missing; COMPLIANT needs a complete verified record.
    // The record may end before "to" by at most the approved age, and then the time since counts as work: if that could already be a breach, the answer is not known.
    public static CrewWorkRestFact Evaluate(IEnumerable<DutySegment> verified, CrewRestRule? rule, DateTimeOffset from, DateTimeOffset to)
    {
        if (rule == null) return new(CrewWorkRestStates.Unknown, NoRule);
        var recorded = CrewWorkRestPolicy.Disjoint(verified); if (recorded.Length == 0) return new(CrewWorkRestStates.Unknown, NoRecord);
        // A short period that missing time touches may be longer in reality. Counted as work it must not hide a breach, and counted as rest it must not make one: where the two answers differ, nobody knows.
        var known = Counted(recorded, rule, false); var longer = Counted(recorded, rule, true);
        long b = to.ToUnixTimeSeconds(), end = Math.Min(b, known.Max(s => s.End)), a = Math.Min(from.ToUnixTimeSeconds(), end);
        // A rest that goes on at the end of the record is not short yet: the time to come may still complete it.
        long? resting = recorded[^1] is { Kind: CrewWorkRestPolicy.Rest } last ? last.Start : null;
        var found = Judge(known, rule, a, end, resting);
        if (!known.SequenceEqual(longer)) { var best = Judge(longer, rule, a, end); if (best.Breach != null && found.Breach != null) found = best; else if (best.Breach != found.Breach) found = (null, false, false); else found = (found.Breach, found.Complete && best.Complete, found.Review || best.Review); }
        if (found.Breach != null) return new(CrewWorkRestStates.NonCompliant, found.Breach);
        if (b - end > rule.RecordAgeSeconds) return new(CrewWorkRestStates.Unknown, Stale);
        if (!found.Complete) return new(CrewWorkRestStates.Unknown, Incomplete);
        if (found.Review) return new(CrewWorkRestStates.Unknown, Review);
        if (end < b && Judge([.. known, (end, b, CrewWorkRestPolicy.Work)], rule, end, b) is { } worst && (worst.Breach != null || worst.Review)) return new(CrewWorkRestStates.Unknown, Stale);
        return new(CrewWorkRestStates.Compliant, Compliant);
    }

    // The record as the rule counts it: a rest shorter than the shortest period is work. Open = a short rest next to missing time, which is counted as rest instead.
    private static (long Start, long End, string Kind)[] Counted((long Start, long End, string Kind)[] known, CrewRestRule rule, bool open)
    {
        var result = new List<(long Start, long End, string Kind)>();
        for (var i = 0; i < known.Length; i++)
        {
            var k = known[i]; var whole = i > 0 && known[i - 1].End == k.Start && i + 1 < known.Length && known[i + 1].Start == k.End;
            if (k.Kind == CrewWorkRestPolicy.Rest && k.End - k.Start < rule.ShortestSeconds && (whole || !open)) k.Kind = CrewWorkRestPolicy.Work;
            if (result.Count > 0 && result[^1].End == k.Start && result[^1].Kind == k.Kind) result[^1] = (result[^1].Start, k.End, k.Kind); else result.Add(k);
        }
        return [.. result];
    }
    public static DutySegment[] Counted(IEnumerable<DutySegment> verified, CrewRestRule rule) => [.. Counted(CrewWorkRestPolicy.Disjoint(verified), rule, false).Select(k => new DutySegment(DateTimeOffset.FromUnixTimeSeconds(k.Start), DateTimeOffset.FromUnixTimeSeconds(k.End), k.Kind))];

    private static (string? Breach, bool Complete, bool Review) Judge((long Start, long End, string Kind)[] known, CrewRestRule rule, long a, long b, long? resting = null)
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
            if (rule.Method == FromDuty || Fits(parts, rule)) continue;
            // A period that the edge of the 24 hours cuts is longer in reality. Only when the whole periods do not fit either is the breach certain; otherwise a person has to look at it.
            var whole = inside.Select(r => r.End - r.Start).OrderDescending().ToArray();
            if (whole.Take(rule.Parts).Sum() < rule.DaySeconds || whole[0] < rule.LongestPartSeconds) return (Divided, complete, review);
            review = true;
        }
        if (rule.Method == FromDuty) { if (FromDutyBreach(known, rest, rule, a, b, resting) is { } found) return (found, complete, review); }
        return (null, complete, review);
    }

    private static bool Fits(long[] parts, CrewRestRule rule) => parts.Length > 0 && parts.Take(rule.Parts).Sum() >= rule.DaySeconds && parts[0] >= rule.LongestPartSeconds;

    // 24 hours from each start of work after rest, and 24 hours back from each end of work before rest. Looked at are those that end in [a, b], and those that reach into the 24 hours before a when
    // these are not well divided themselves: a person who rested well since is not judged by the day before. From a start of work less than 24 hours ago the rest of the time is still open; it is a
    // breach as soon as no rest in the open time could make the division right. Time without a record is missing and is never a breach here.
    private static string? FromDutyBreach((long Start, long End, string Kind)[] known, (long Start, long End)[] rest, CrewRestRule rule, long a, long b, long? resting)
    {
        long Covered(long s, long e) => known.Sum(k => Math.Max(0, Math.Min(k.End, e) - Math.Max(k.Start, s)));
        long[] Pieces(long s, long e) => [.. rest.Select(r => Math.Min(r.End, e) - Math.Max(r.Start, s)).Where(x => x > 0).OrderDescending()];
        var first = Fits(Pieces(a - L24, a), rule) ? a : a - L24 + 1;
        string? Judged(long s, long e) => e < first || Covered(s, Math.Min(e, b)) < Math.Min(e, b) - s ? null : Pieces(s, e) is var p && Fits(p, rule) ? null : p.Sum() < rule.DaySeconds ? DayShort : Divided;
        for (var i = 1; i < known.Length; i++)
        {
            var (before, after) = (known[i - 1], known[i]); if (before.End != after.Start || before.Kind == after.Kind || after.Start > b) continue;
            if (after.Kind == CrewWorkRestPolicy.Rest) { if (Judged(after.Start - L24, after.Start) is { } back) return back; continue; }
            var end = after.Start + L24; if (end <= b) { if (Judged(after.Start, end) is { } forward) return forward; continue; }
            // The open time counts as rest, joined to the rest that goes on now.
            if (Covered(after.Start, b) < b - after.Start) continue;
            var open = rest.Where(r => r.End > after.Start && r.Start < b).Select(r => (Start: Math.Max(r.Start, after.Start), End: Math.Min(r.End, b))).ToList();
            if (open.Count > 0 && open[^1].End == b) open[^1] = (open[^1].Start, end); else open.Add((Math.Max(resting ?? b, after.Start), end));
            if (!Fits([.. open.Select(r => r.End - r.Start).OrderDescending()], rule)) return Divided;
        }
        return null;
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
