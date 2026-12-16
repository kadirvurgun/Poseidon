using Poseidon.Domain;
using Xunit;
namespace Poseidon.Domain.Tests;

// QA NP-01/02 finding 5: the approved hours of rest rule. Never looser than MLC A2.3 and STCW A-VIII/1; FICTIONAL records only.
[Trait("Requirement", "NP-02")]
public sealed class CrewRestRulePolicyTests
{
    private static readonly DateTimeOffset To = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
    private static (string?, string?)[] Items(string day = "10", string week = "77", string parts = "2", string longest = "6", string gap = "14", string age = "12", string method = CrewRestRulePolicy.AnyMoment, string shortest = "1") =>
        [(CrewRestRulePolicy.Day, day), (CrewRestRulePolicy.Week, week), (CrewRestRulePolicy.Parts, parts), (CrewRestRulePolicy.Longest, longest), (CrewRestRulePolicy.Gap, gap), (CrewRestRulePolicy.RecordAge, age), (CrewRestRulePolicy.CountMethod, method), (CrewRestRulePolicy.CountReference, "FICTIONAL guidance"), (CrewRestRulePolicy.Shortest, shortest)];
    private static readonly CrewRestRule Rule = CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items())!, Duty = CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(method: CrewRestRulePolicy.FromDuty))!;
    // Ten days that end at To; every day is cut at the hours given, beginning with work.
    private static DutySegment[] Days(params double[] hours) => Week(_ => hours);
    private static DutySegment[] Week(Func<int, double[]> day) => [.. Enumerable.Range(0, 10).SelectMany(d =>
    {
        var start = To.AddDays(d - 10); double[] cut = [0, .. day(d), 24];
        return cut.Zip(cut.Skip(1)).Select((p, i) => new DutySegment(start.AddHours(p.First), start.AddHours(p.Second), i % 2 == 0 ? CrewWorkRestPolicy.Work : CrewWorkRestPolicy.Rest)).Where(s => s.EndUtc > s.StartUtc);
    })];
    private static CrewWorkRestFact Judge(IEnumerable<DutySegment> s, CrewRestRule? rule = null) => CrewRestRulePolicy.Evaluate(s, rule ?? Rule, To.AddDays(-1), To);

    [Fact]
    public void A_complete_verified_record_within_the_approved_rule_is_compliant_and_every_missing_fact_is_unknown()
    {
        var good = Days(12); Assert.Equal((CrewWorkRestStates.Compliant, CrewRestRulePolicy.Compliant), (Judge(good).State, Judge(good).Reason));
        Assert.Equal(CrewRestRulePolicy.NoRule, CrewRestRulePolicy.Evaluate(good, null, To.AddDays(-1), To).Reason); Assert.Equal(CrewRestRulePolicy.NoRecord, Judge([]).Reason);
        // One hour without a record inside the seven days, and a record that covers less than seven days.
        var hole = good.Select((s, i) => i == 8 ? s with { EndUtc = s.EndUtc.AddHours(-1) } : s); Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRulePolicy.Incomplete), (Judge(hole).State, Judge(hole).Reason));
        Assert.Equal(CrewRestRulePolicy.Incomplete, Judge(good.Skip(10)).Reason);
        // Two records that disagree about the same hour: neither counts.
        Assert.Equal(CrewRestRulePolicy.Incomplete, Judge([.. good, new(To.AddHours(-30), To.AddHours(-29), CrewWorkRestPolicy.Work), new(To.AddHours(-30), To.AddHours(-29), CrewWorkRestPolicy.Rest)]).Reason);
    }

    [Fact]
    public void A_known_breach_is_non_compliant_also_when_other_hours_are_missing()
    {
        var tired = Week(d => d == 9 ? [0, 5, 10, 14.5] : [10]); Assert.Equal((CrewWorkRestStates.NonCompliant, CrewRestRulePolicy.DayShort), (Judge(tired).State, Judge(tired).Reason));
        Assert.Equal(CrewRestRulePolicy.LongWork, Judge(Days(15)).Reason);
        Assert.Equal(CrewRestRulePolicy.WeekShort, Judge(Days(0, 10.5, 24)).Reason);
        // Three periods, and two periods without one of six hours.
        Assert.Equal(CrewRestRulePolicy.Divided, Judge(Days(0, 4, 8, 12, 16, 20)).Reason);
        // A day and a half of work in a row, with nothing recorded before the last four days.
        var work = Week(d => d == 7 ? [24] : [12]).Where(s => s.StartUtc >= To.AddDays(-4)); Assert.Equal(CrewWorkRestStates.NonCompliant, Judge(work).State);
    }

    [Fact]
    public void Time_since_the_end_of_the_record_counts_as_work_and_a_record_that_is_too_old_is_unknown()
    {
        DutySegment[] Until(double hours) => [.. Days(12).Where(s => s.StartUtc < To.AddHours(-hours)).Select(s => s.EndUtc > To.AddHours(-hours) ? s with { EndUtc = To.AddHours(-hours) } : s)];
        Assert.Equal(CrewWorkRestStates.Compliant, Judge(Until(1)).State);
        // Within the greatest age, but three hours of work since then would already be a breach.
        Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRulePolicy.Stale), (Judge(Until(3)).State, Judge(Until(3)).Reason));
        Assert.Equal(CrewRestRulePolicy.Stale, Judge(Until(1), CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(age: "1"))! with { RecordAgeSeconds = 3599 }).Reason);
    }

    [Fact]
    public void A_division_that_only_the_edge_of_the_24_hours_breaks_is_left_to_a_person()
    {
        // Six and five hours of rest every day: some windows hold three pieces, but the periods themselves are allowed.
        var split = Days(6, 12, 17, 22); var answer = Judge(split); Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRulePolicy.Review), (answer.State, answer.Reason));
    }

    // A steady pattern of hours, work first, that ends at every half hour of its cycle; with ANY_MOMENT the same times give the answers of before.
    private static DutySegment[] Steady(double shift, params double[] cycle)
    {
        var all = new List<DutySegment>(); var at = To.AddDays(-12).AddHours(shift);
        for (var i = 0; at < To; i++) { var end = at.AddHours(cycle[i % cycle.Length]); if (end > To) end = To; all.Add(new(at, end, i % 2 == 0 ? CrewWorkRestPolicy.Work : CrewWorkRestPolicy.Rest)); at = end; }
        return [.. all];
    }
    private static string[] Phases(CrewRestRule rule, bool moment, params double[] cycle) => [.. Enumerable.Range(0, (int)(cycle.Sum() * 2)).Select(i => CrewRestRulePolicy.Evaluate(Steady(i / 2d, cycle), rule, moment ? To : To.AddDays(-1), To)).Select(f => f.State + ":" + f.Reason).Distinct().Order()];

    [Fact]
    public void Counted_from_duty_steady_divided_rest_is_compliant_at_every_hour_of_the_watch()
    {
        foreach (var moment in new[] { false, true }) foreach (var cycle in new double[][] { [6, 6], [4, 8], [8, 4, 4, 8], [12, 12] })
            Assert.Equal([CrewWorkRestStates.Compliant + ":" + CrewRestRulePolicy.Compliant], Phases(Duty, moment, cycle));
        // 6+4 gives the ten hours of a day, and 70 hours when it goes on for a week: two such days among longer rests are compliant, a week of them is not, whatever the method.
        Assert.Equal(CrewWorkRestStates.Compliant, Judge(Week(d => d >= 8 ? [7, 13, 20] : [6, 12, 18]), Duty).State); Assert.Equal(CrewWorkRestStates.Compliant, CrewRestRulePolicy.Evaluate(Week(d => d >= 8 ? [7, 13, 20] : [6, 12, 18]), Duty, To, To).State);
        Assert.Equal([CrewWorkRestStates.NonCompliant + ":" + CrewRestRulePolicy.WeekShort], Phases(Duty, false, 7, 6, 7, 4)); Assert.Equal([CrewWorkRestStates.NonCompliant + ":" + CrewRestRulePolicy.WeekShort], Phases(Rule, false, 7, 6, 7, 4));
        // The other method is as strict as before: the edge of some 24 hours leaves these watches to a person.
        Assert.Equal([CrewWorkRestStates.Unknown + ":" + CrewRestRulePolicy.Review], Phases(Rule, false, 6, 6));
        Assert.Equal([CrewWorkRestStates.Compliant + ":" + CrewRestRulePolicy.Compliant], Phases(Rule, false, 4, 8));
    }

    [Fact]
    public void Counted_from_duty_a_division_that_the_rule_does_not_allow_is_a_breach()
    {
        // 5+5 has no period of six hours; 4+4+4 has three periods; 6+2+2 and 6+3+3 have ten hours only with a third period.
        foreach (var moment in new[] { false, true }) foreach (var cycle in new double[][] { [7, 5], [4, 4], [5, 6, 5, 2, 4, 2], [4, 6, 4, 3, 4, 3] })
            Assert.All(Phases(Duty, moment, cycle), x => Assert.StartsWith(CrewWorkRestStates.NonCompliant, x, StringComparison.Ordinal));
        Assert.Contains(CrewWorkRestStates.NonCompliant + ":" + CrewRestRulePolicy.Divided, Phases(Duty, true, 4, 4));
        // A third, shorter period besides ten hours in two periods is no breach (MSN 1877 paragraph 4.2.5 counts it for the week).
        Assert.Equal([CrewWorkRestStates.Compliant + ":" + CrewRestRulePolicy.Compliant], Phases(Duty, false, 5, 6, 5, 4, 2, 2));
    }

    [Fact]
    public void Six_on_six_off_with_an_overrun_of_thirty_minutes_is_a_breach_where_the_facts_make_it_one()
    {
        // Work 00-06, 12-18. One watch that goes on until 06:30 leaves 5.5 and 6 hours: still allowed.
        Assert.Equal(CrewWorkRestStates.Compliant, Judge(Week(d => d == 8 ? [6.5, 12, 18] : [6, 12, 18]), Duty).State);
        // Both watches of the day: no period of six hours in the 24 hours from 00:00.
        Assert.Equal((CrewWorkRestStates.NonCompliant, CrewRestRulePolicy.Divided), (Judge(Week(d => d == 8 ? [6.5, 12, 18.5] : [6, 12, 18]), Duty).State, Judge(Week(d => d == 8 ? [6.5, 12, 18.5] : [6, 12, 18]), Duty).Reason));
        // Called out for thirty minutes in the middle of a rest: three real periods, the two longest have nine hours. Still seen when only the present moment is asked.
        var called = Week(d => d == 9 ? [6, 8.75, 9.25, 12, 18] : [6, 12, 18]); Assert.Equal(CrewRestRulePolicy.Divided, Judge(called, Duty).Reason);
        Assert.Equal(CrewRestRulePolicy.Divided, CrewRestRulePolicy.Evaluate(called, Duty, To, To).Reason);
        // It is known before the 24 hours are over: after the call-out the rest of the day cannot repair periods of 2.75 and 2.75 hours when the next watch has begun and six hours no longer fit.
        DutySegment[] Until(DutySegment[] s, DateTimeOffset t) => [.. s.Where(x => x.StartUtc < t).Select(x => x.EndUtc > t ? x with { EndUtc = t } : x)];
        var late = To.AddHours(-5); Assert.Equal(CrewRestRulePolicy.Divided, CrewRestRulePolicy.Evaluate(Until(called, late), Duty, late, late).Reason);
        // A breach of the day before does not follow a person who has rested since.
        Assert.Equal(CrewWorkRestStates.Compliant, CrewRestRulePolicy.Evaluate(Week(d => d == 8 ? [6.5, 12, 18.5] : d == 9 ? [1] : [6, 12, 18]), Duty, To, To).State);
    }

    [Fact]
    public void The_totals_and_the_longest_work_are_rolling_with_both_methods_and_missing_time_is_never_compliant()
    {
        foreach (var rule in new[] { Rule, Duty })
        {
            Assert.Equal(CrewRestRulePolicy.DayShort, Judge(Week(d => d == 9 ? [0, 5, 10, 14.5] : [10]), rule).Reason); Assert.Equal(CrewRestRulePolicy.LongWork, Judge(Days(15), rule).Reason); Assert.Equal(CrewRestRulePolicy.WeekShort, Judge(Days(0, 10.5, 24), rule).Reason);
            Assert.Equal(CrewRestRulePolicy.Incomplete, Judge(Days(6, 12, 18).Select((s, i) => i == 30 ? s with { EndUtc = s.EndUtc.AddHours(-1) } : s), rule).Reason);
        }
    }

    // Second safety QA, M3: MLC A2.3 1(b) does not count short breaks as rest; the company says how short.
    [Fact]
    public void A_period_shorter_than_the_shortest_one_is_work_in_every_check()
    {
        foreach (var rule in new[] { Rule, Duty })
        {
            // 10.5 hours of sleep and a break of 45 minutes every day: 78.75 hours as they are written down, 73.5 hours of rest.
            Assert.Equal((CrewWorkRestStates.NonCompliant, CrewRestRulePolicy.WeekShort), (Judge(Days(0, 10.5, 15, 15.75), rule).State, Judge(Days(0, 10.5, 15, 15.75), rule).Reason));
            // A break of exactly the shortest period counts.
            Assert.Null(Judge(Days(0, 10.5, 15, 16), rule).State == CrewWorkRestStates.NonCompliant ? "breach" : null);
            // 7 and 2.5 hours and a break are no ten hours, and a break does not end fourteen hours of work.
            Assert.Equal(CrewRestRulePolicy.DayShort, Judge(Week(d => d == 9 ? [0, 7, 13, 15.5, 20, 20.5] : [0, 12]), rule).Reason);
            Assert.Equal(CrewRestRulePolicy.LongWork, Judge(Week(d => d == 9 ? [7, 7.5, 15] : [0, 12]), rule).Reason);
        }
        Assert.Equal(CrewWorkRestStates.Compliant, Judge(Days(0, 10.5, 15, 16), Duty).State);
        // A company that asks for six hours does not count the four of 6+4: the work goes on through them.
        Assert.Equal(CrewRestRulePolicy.LongWork, Judge(Week(d => d >= 8 ? [7, 13, 20] : [6, 12, 18]), CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(method: CrewRestRulePolicy.FromDuty, shortest: "6"))).Reason);
        // The hours that the rule counts are the ones that are shown.
        Assert.DoesNotContain(CrewRestRulePolicy.Counted(Days(0, 10.5, 15, 15.75), Rule), s => s.Classification == CrewWorkRestPolicy.Rest && s.EndUtc - s.StartUtc < TimeSpan.FromHours(1));
    }

    [Fact]
    public void A_short_period_next_to_missing_time_is_no_breach_and_no_proof()
    {
        // The rest has begun half an hour ago after 13.75 hours of work: it does not end the work yet, and it is no breach either.
        DutySegment[] now = [.. Week(d => d == 9 ? [0, 9.75, 23.5] : d == 8 ? [0, 12, 23] : [0, 12])]; Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRulePolicy.Incomplete), (Judge(now, Duty).State, Judge(now, Duty).Reason));
        // The same half hour in a steady day changes nothing.
        Assert.Equal(CrewWorkRestStates.Compliant, Judge(Week(d => d == 9 ? [0, 12, 23.5] : [0, 12]), Duty).State);
        // Half an hour of rest left over beside an hour without a record.
        var torn = Week(d => d == 9 ? [0, 10.5, 12, 13.25] : [0, 12]).Select(s => s.StartUtc == To.AddHours(-12) ? s with { StartUtc = To.AddHours(-11.5) } : s); Assert.Equal(CrewWorkRestStates.Unknown, Judge(torn, Duty).State);
    }

    [Fact]
    public void A_rule_without_the_shortest_period_is_no_rule_and_says_so()
    {
        foreach (var bad in new[] { "0.75", "6.25", "0", "-1", "1.1", "one" }) { Assert.Null(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(shortest: bad))); Assert.False(CrewRestRulePolicy.Limit(CrewRestRulePolicy.Shortest, bad, out _)); }
        foreach (var good in new[] { "1", "1.25", "6" }) Assert.NotNull(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(shortest: good)));
        var items = Items().Where(i => i.Item1 != CrewRestRulePolicy.Shortest).ToArray(); Assert.Null(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, items)); Assert.False(CrewRestRulePolicy.HasShortest(items)); Assert.True(CrewRestRulePolicy.HasMethod(items));
        Assert.Equal(["shortest_period"], CompanyRulePolicy.Missing(CompanyRulePolicy.CrewRest, CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL", Items = [.. items.Select((i, n) => new RuleItem("L" + n, i.Item2, i.Item1, null, null))] }));
    }

    // Second safety QA, B1 for rest: reopening, editing or withdrawing the newest record can only lead to UNKNOWN. The time behind the allowed age counts as work, so a breach never hides there.
    [Fact]
    public void Removing_the_newest_record_never_turns_a_breach_into_a_compliant_record()
    {
        var random = new Random(20261218); var breaches = 0; var compliant = 0;
        foreach (var rule in new[] { Rule, Duty }) for (var run = 0; run < 2500; run++)
        {
            var all = new List<DutySegment>(); var at = To.AddDays(-12);
            for (var rest = 0; at < To; rest ^= 1) { var recent = at > To.AddDays(-2); var e = at.AddMinutes(15 * (rest == 1 ? random.Next(recent ? 4 : 44, 57) : random.Next(8, 50))); if (e > To) e = To; all.Add(new(at, e, rest == 1 ? CrewWorkRestPolicy.Rest : CrewWorkRestPolicy.Work)); at = e; }
            var cut = To.AddMinutes(-15 * random.Next(1, 48)); DutySegment[] kept = [.. all.Where(s => s.StartUtc < cut).Select(s => s.EndUtc > cut ? s with { EndUtc = cut } : s)];
            if (Judge(kept, rule).State != CrewWorkRestStates.Compliant) { if (Judge(all, rule).State == CrewWorkRestStates.NonCompliant) breaches++; continue; }
            compliant++; Assert.NotEqual(CrewWorkRestStates.NonCompliant, Judge(all, rule).State);
        }
        Assert.True(breaches > 100 && compliant > 100, $"{breaches} {compliant}");
    }

    [Fact]
    public void Without_a_method_or_its_reference_there_is_no_rule_and_no_default()
    {
        foreach (var gone in new[] { CrewRestRulePolicy.CountMethod, CrewRestRulePolicy.CountReference })
        {
            var items = Items().Where(i => i.Item1 != gone).ToArray(); Assert.Null(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, items)); Assert.False(CrewRestRulePolicy.HasMethod(items));
            var c = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL", Items = [.. items.Select((i, n) => new RuleItem("L" + n, i.Item2, i.Item1, null, null))] };
            Assert.Equal(["count_method"], CompanyRulePolicy.Missing(CompanyRulePolicy.CrewRest, c));
        }
        Assert.Null(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(method: "BOTH"))); Assert.Null(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, [.. Items(), (CrewRestRulePolicy.CountMethod, CrewRestRulePolicy.FromDuty)]));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.CrewRest, CompanyRuleContent.Empty with { Items = [new("M", "NORWAY", CrewRestRulePolicy.CountMethod, null, null)] }));
    }

    [Fact]
    public void The_company_can_be_stricter_and_never_looser_than_the_conventions()
    {
        foreach (var looser in new[] { Items(day: "9.75"), Items(week: "76"), Items(parts: "3"), Items(longest: "5"), Items(gap: "14.25"), Items(age: "25"), Items(parts: "1.5"), Items(day: "ten"), [.. Items().Skip(1)], [.. Items(), .. Items().Take(1)] })
            Assert.Null(CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, looser));
        Assert.Equal(CrewWorkRestStates.NonCompliant, Judge(Days(12), CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(day: "13"))!).State);
        const string kind = CompanyRulePolicy.CrewRest; var c = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL", Items = [.. Items().Select((i, n) => new RuleItem("L" + n, i.Item2, i.Item1, null, null))] };
        Assert.True(CompanyRulePolicy.ValidDraft(kind, c)); Assert.Empty(CompanyRulePolicy.Missing(kind, c)); Assert.NotEmpty(CompanyRulePolicy.Missing(kind, c with { Items = [.. c.Items.Skip(1)] }));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, c with { Items = [new("L", "9", CrewRestRulePolicy.Day, null, null)] }));
    }

    // Every minute of the period is looked at one by one, and the answer has to be the same.
    [Fact]
    public void The_answer_is_the_same_as_of_a_minute_by_minute_reference()
    {
        var random = new Random(20261216); var seen = new HashSet<string>();
        for (var run = 0; run < 400; run++)
        {
            var minutes = new bool[10 * 1440]; var loose = run % 4; // rest = true
            for (int at = 0, rest = 0; at < minutes.Length; rest ^= 1) { var n = (rest == 1 ? random.Next(6, 10 + loose) : random.Next(4, 12 + loose)) * 60 + random.Next(0, 4) * 15; for (var i = 0; i < n && at < minutes.Length; i++) minutes[at++] = rest == 1; }
            var segments = new List<DutySegment>(); for (int i = 0, s = 0; i < minutes.Length; i++) if (i + 1 == minutes.Length || minutes[i + 1] != minutes[i]) { segments.Add(new(To.AddDays(-10).AddMinutes(s), To.AddDays(-10).AddMinutes(i + 1), minutes[i] ? CrewWorkRestPolicy.Rest : CrewWorkRestPolicy.Work)); s = i + 1; }
            var expected = Reference(minutes); seen.Add(expected); Assert.Equal(expected, Judge(segments).State);
            var duty = DutyReference(minutes); seen.Add("DUTY " + duty); Assert.Equal(duty, Judge(segments, Duty).State);
        }
        Assert.Equal(5, seen.Count);
    }

    // With short breaks in the record: a break that the edge of the record cuts is looked at in both readings, minute by minute.
    [Fact]
    public void The_answer_with_short_breaks_is_the_same_as_of_a_minute_by_minute_reference()
    {
        var random = new Random(20261217); var seen = new HashSet<string>(); var rule = CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items(shortest: "1.5"))!;
        for (var run = 0; run < 300; run++)
        {
            var minutes = new bool[10 * 1440];
            for (int at = 0, rest = 0; at < minutes.Length; rest ^= 1) { var n = rest == 1 ? random.Next(3) == 0 ? random.Next(1, 8) * 15 : random.Next(9 + run % 3, 13) * 60 : random.Next(2, 9) * 60; for (var i = 0; i < n && at < minutes.Length; i++) minutes[at++] = rest == 1; }
            var segments = new List<DutySegment>(); for (int i = 0, s = 0; i < minutes.Length; i++) if (i + 1 == minutes.Length || minutes[i + 1] != minutes[i]) { segments.Add(new(To.AddDays(-10).AddMinutes(s), To.AddDays(-10).AddMinutes(i + 1), minutes[i] ? CrewWorkRestPolicy.Rest : CrewWorkRestPolicy.Work)); s = i + 1; }
            bool[] As(bool open) { var m = minutes.ToArray(); for (var i = 0; i < m.Length;) { if (!m[i]) { i++; continue; } var e = i; while (e < m.Length && m[e]) e++; if (e - i < 90 && !(open && (i == 0 || e == m.Length))) for (var k = i; k < e; k++) m[k] = false; i = e; } return m; }
            string strict = Reference(As(false)), loose = Reference(As(true)); const string bad = CrewWorkRestStates.NonCompliant;
            var expected = strict == bad && loose == bad ? bad : strict == bad || loose == bad || strict == CrewWorkRestStates.Unknown || loose == CrewWorkRestStates.Unknown ? CrewWorkRestStates.Unknown : CrewWorkRestStates.Compliant;
            seen.Add(expected); Assert.Equal(expected, Judge(segments, rule).State);
        }
        Assert.Equal(3, seen.Count);
    }

    // The same with the division counted from duty: closed 24 hours from and to the edges of work, and the open one with nothing but rest to come.
    private static string DutyReference(bool[] m)
    {
        int from = m.Length - 1440; bool Good(IEnumerable<bool> w) { var runs = new List<int>(); var n = 0; foreach (var r in w.Append(false)) { if (r) n++; else { if (n > 0) runs.Add(n); n = 0; } } return runs.Count > 0 && runs.Max() >= 360 && runs.OrderDescending().Take(2).Sum() >= 600; }
        for (int i = 0, work = 0; i < m.Length; i++) { work = m[i] ? 0 : work + 1; if (work > 14 * 60 && i + 1 > from - 1440) return CrewWorkRestStates.NonCompliant; }
        for (var t = from; t <= m.Length; t++) if (m[(t - 10080)..t].Count(x => x) < 77 * 60 || m[(t - 1440)..t].Count(x => x) < 600) return CrewWorkRestStates.NonCompliant;
        var first = Good(m[(from - 1440)..from]) ? from : from - 1439;
        for (var t = Math.Max(1, first - 1440); t < m.Length; t++)
        {
            if (m[t] == m[t - 1]) continue;
            if (m[t]) { if (t >= first && t >= 1440 && !Good(m[(t - 1440)..t])) return CrewWorkRestStates.NonCompliant; }
            else if (t + 1440 >= first && !Good(Enumerable.Range(t, 1440).Select(x => x >= m.Length || m[x]))) return CrewWorkRestStates.NonCompliant;
        }
        return CrewWorkRestStates.Compliant;
    }

    private static string Reference(bool[] m)
    {
        var review = false; int from = m.Length - 1440;
        for (int i = 0, work = 0; i < m.Length; i++) { work = m[i] ? 0 : work + 1; if (work > 14 * 60 && i + 1 > from - 1440) return CrewWorkRestStates.NonCompliant; }
        var sum = new int[m.Length + 1]; for (var i = 0; i < m.Length; i++) sum[i + 1] = sum[i] + (m[i] ? 1 : 0);
        for (var t = from; t <= m.Length; t++)
        {
            if (sum[t] - sum[t - 10080] < 77 * 60 || sum[t] - sum[t - 1440] < 600) return CrewWorkRestStates.NonCompliant;
            var parts = new List<(int Cut, int Whole)>();
            for (var i = t - 1440; i < t;) { if (!m[i]) { i++; continue; } var e = i; while (e < t && m[e]) e++; int s = i, w = e; while (s > 0 && m[s - 1]) s--; while (w < m.Length && m[w]) w++; parts.Add((e - i, w - s)); i = e; }
            var cut = parts.Select(p => p.Cut).OrderDescending().ToArray(); if (cut.Take(2).Sum() >= 600 && cut[0] >= 360) continue;
            var whole = parts.Select(p => p.Whole).OrderDescending().ToArray(); if (whole.Take(2).Sum() < 600 || whole[0] < 360) return CrewWorkRestStates.NonCompliant; review = true;
        }
        return review ? CrewWorkRestStates.Unknown : CrewWorkRestStates.Compliant;
    }
}
