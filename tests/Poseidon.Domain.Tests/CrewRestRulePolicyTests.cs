using Poseidon.Domain;
using Xunit;
namespace Poseidon.Domain.Tests;

// QA NP-01/02 finding 5: the approved hours of rest rule. Never looser than MLC A2.3 and STCW A-VIII/1; FICTIONAL records only.
[Trait("Requirement", "NP-02")]
public sealed class CrewRestRulePolicyTests
{
    private static readonly DateTimeOffset To = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);
    private static (string?, string?)[] Items(string day = "10", string week = "77", string parts = "2", string longest = "6", string gap = "14", string age = "12") =>
        [(CrewRestRulePolicy.Day, day), (CrewRestRulePolicy.Week, week), (CrewRestRulePolicy.Parts, parts), (CrewRestRulePolicy.Longest, longest), (CrewRestRulePolicy.Gap, gap), (CrewRestRulePolicy.RecordAge, age)];
    private static readonly CrewRestRule Rule = CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items())!;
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
        }
        Assert.Equal(3, seen.Count);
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
