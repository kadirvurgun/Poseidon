using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-04 monthly rest-hour record: half-hour grid, day checks under the approved rule, signature and exception rules.
public sealed class CrewRestRecordPolicyTests
{
    private static readonly DateOnly June = new(2026, 6, 1);
    private static DateTimeOffset At(int day, double hour) => CrewRestRecordPolicy.MonthStart(June).AddDays(day - 1).AddHours(hour);
    private static readonly (string, string)[] Items = [(CrewRestRulePolicy.Day, "10"), (CrewRestRulePolicy.Week, "77"), (CrewRestRulePolicy.Parts, "2"), (CrewRestRulePolicy.Longest, "6"),
        (CrewRestRulePolicy.Gap, "14"), (CrewRestRulePolicy.RecordAge, "24"), (CrewRestRulePolicy.Shortest, "1"), (CrewRestRulePolicy.CountMethod, CrewRestRulePolicy.FromDuty), (CrewRestRulePolicy.CountReference, "FICTIONAL flag guidance")];
    private static CrewRestRule Rule => CrewRestRulePolicy.Rule(Guid.NewGuid(), 1, Items.Select(i => ((string?)i.Item1, (string?)i.Item2)))!;
    // 6 rest, 6 work, 6 rest, 6 work every day: 12 hours of rest in two periods of 6.
    private static string SixSix => new string('R', 12) + new string('W', 12) + new string('R', 12) + new string('W', 12);

    [Fact]
    public void A_grid_becomes_segments_and_back_and_unknown_cells_stay_unknown()
    {
        var days = Enumerable.Repeat(SixSix, 30).ToArray(); days[4] = new string('U', 48);
        var segments = CrewRestRecordPolicy.Segments(June, days, CrewRestRecordPolicy.MonthEnd(June));
        Assert.All(segments, s => Assert.Equal(0, s.StartUtc.ToUnixTimeSeconds() % 1800));
        Assert.Equal(days, CrewRestRecordPolicy.Grid(June, segments));
        Assert.DoesNotContain(segments, s => s.StartUtc < At(6, 0) && s.EndUtc > At(5, 0));
        Assert.True(CrewRestRecordPolicy.MonthRecord(At(1, 0), CrewRestRecordPolicy.MonthEnd(June), segments));
        Assert.False(CrewRestRecordPolicy.MonthRecord(At(2, 0), CrewRestRecordPolicy.MonthEnd(June), segments));
    }

    [Fact]
    public void Cells_after_now_are_not_recorded_and_a_mixed_cell_is_shown_as_mixed()
    {
        var days = Enumerable.Repeat(new string('R', 48), 30).ToArray();
        var segments = CrewRestRecordPolicy.Segments(June, days, At(3, 0));
        Assert.Equal(At(3, 0), segments.Max(s => s.EndUtc));
        var mixed = CrewRestRecordPolicy.Grid(June, [new(At(1, 0), At(1, 0.25), CrewWorkRestPolicy.Work), new(At(1, 0.25), At(1, 1), CrewWorkRestPolicy.Rest)]);
        Assert.Equal(CrewRestRecordPolicy.MixedCell, mixed[0][0]); Assert.Equal(CrewRestRecordPolicy.RestCell, mixed[0][1]); Assert.Equal(CrewRestRecordPolicy.UnknownCell, mixed[0][2]);
    }

    [Fact]
    public void Days_follow_the_approved_rule_and_without_it_every_day_is_unknown()
    {
        var days = Enumerable.Repeat(SixSix, 30).ToArray();
        // Day 10: three rest periods of 4 hours: 12 hours of rest, but no period of 6 hours.
        days[9] = new string('R', 8) + new string('W', 8) + new string('R', 8) + new string('W', 8) + new string('R', 8) + new string('W', 8);
        var segments = CrewRestRecordPolicy.Segments(June, days, CrewRestRecordPolicy.MonthEnd(June));
        var now = CrewRestRecordPolicy.MonthEnd(June).AddDays(1);
        var noRule = CrewRestRecordPolicy.Month(June, segments, null, CrewRestRulePolicy.NoRule, now);
        Assert.Equal(30, noRule.Length); Assert.All(noRule, d => Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRulePolicy.NoRule), (d.State, d.Reason)));
        var judged = CrewRestRecordPolicy.Month(June, segments, Rule, CrewRestRulePolicy.NoRule, now);
        Assert.Equal(12 * 3600, judged[0].RestSeconds); Assert.Equal(2, judged[0].RestPeriods); Assert.Equal(6 * 3600, judged[0].LongestRestSeconds); Assert.Equal(0, judged[0].UnknownSeconds);
        Assert.Equal(CrewWorkRestStates.NonCompliant, judged[9].State); Assert.Equal(CrewRestRulePolicy.Divided, judged[9].Reason);
        // The first days have no complete seven days before them: not compliant yet, never assumed.
        Assert.Equal(CrewWorkRestStates.Unknown, judged[0].State);
        Assert.Equal(CrewWorkRestStates.Compliant, judged[20].State);
    }

    [Fact]
    public void A_day_that_has_not_begun_is_not_listed_and_missing_hours_are_unknown_not_rest()
    {
        var days = Enumerable.Repeat(new string('U', 48), 30).ToArray(); days[0] = new string('R', 24) + new string('U', 24);
        var segments = CrewRestRecordPolicy.Segments(June, days, CrewRestRecordPolicy.MonthEnd(June));
        var list = CrewRestRecordPolicy.Month(June, segments, Rule, CrewRestRulePolicy.NoRule, At(3, 12));
        Assert.Equal(3, list.Length); Assert.Equal(12 * 3600, list[0].UnknownSeconds); Assert.Equal(12 * 3600, list[0].RestSeconds);
        Assert.All(list, d => Assert.NotEqual(CrewWorkRestStates.Compliant, d.State));
    }

    [Fact]
    public void A_signature_belongs_to_the_last_saved_hours()
    {
        Assert.Null(CrewRestRecordPolicy.ContentRevision([]));
        Assert.Equal(1, CrewRestRecordPolicy.ContentRevision([(1, "SAVE"), (2, "SUBMIT"), (3, "VERIFY")]));
        Assert.Equal(5, CrewRestRecordPolicy.ContentRevision([(1, "SAVE"), (2, "SUBMIT"), (3, "VERIFY"), (4, "REOPEN"), (5, "SAVE")]));
        Assert.Null(CrewRestRecordPolicy.SignRefusal(CrewRestRecordPolicy.Seafarer, CrewWorkRestPolicy.Submitted));
        Assert.Null(CrewRestRecordPolicy.SignRefusal(CrewRestRecordPolicy.Seafarer, CrewWorkRestPolicy.Verified));
        Assert.Equal("invalid_transition", CrewRestRecordPolicy.SignRefusal(CrewRestRecordPolicy.Seafarer, CrewWorkRestPolicy.Draft));
        Assert.Equal("invalid_transition", CrewRestRecordPolicy.SignRefusal(CrewRestRecordPolicy.Master, CrewWorkRestPolicy.Submitted));
        Assert.Null(CrewRestRecordPolicy.SignRefusal(CrewRestRecordPolicy.Master, CrewWorkRestPolicy.Verified));
        Assert.Equal("validation_failed", CrewRestRecordPolicy.SignRefusal("WITNESS", CrewWorkRestPolicy.Verified));
    }

    [Fact]
    public void An_exception_needs_an_A2_3_14_basis_a_reason_and_a_bounded_past_period_and_never_hides_a_breach()
    {
        var now = At(20, 0);
        Assert.True(CrewRestRecordPolicy.ExceptionValid(At(2, 6), At(2, 12), "SHIP_SAFETY", "FICTIONAL engine failure in narrow waters", now));
        Assert.False(CrewRestRecordPolicy.ExceptionValid(At(2, 6), At(2, 12), "COLLECTIVE_AGREEMENT", "FICTIONAL", now));
        Assert.False(CrewRestRecordPolicy.ExceptionValid(At(2, 6), At(2, 12), "CARGO", " ", now));
        Assert.False(CrewRestRecordPolicy.ExceptionValid(At(2, 6), At(10, 6), "CARGO", "FICTIONAL", now));
        Assert.False(CrewRestRecordPolicy.ExceptionValid(At(21, 0), At(21, 6), "CARGO", "FICTIONAL", now));
        Assert.Equal(CrewRestRecordPolicy.Approved, CrewRestRecordPolicy.NextException(CrewRestRecordPolicy.Requested, CrewRestRecordPolicy.Approve));
        Assert.Null(CrewRestRecordPolicy.NextException(CrewRestRecordPolicy.Approved, CrewRestRecordPolicy.Reject));
        Assert.True(CrewRestRecordPolicy.Covered(new DateOnly(2026, 6, 2), [(At(2, 6), At(2, 12))]));
        Assert.False(CrewRestRecordPolicy.Covered(new DateOnly(2026, 6, 3), [(At(2, 6), At(2, 12))]));
    }

    [Fact]
    public void The_pdf_copy_is_a_well_formed_document_with_plain_text()
    {
        var bytes = SimplePdf.Document([[new(30, 560, 12, false, "Kayıt (şğüöçİ) \\ test"), new(30, 540, 8, true, "RRWW")]]);
        var text = System.Text.Encoding.ASCII.GetString(bytes);
        Assert.StartsWith("%PDF-1.4", text); Assert.EndsWith("%%EOF\n", text);
        Assert.Contains("(Kayit \\(sguocI\\) \\\\ test) Tj", text);
        var xref = int.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + 10)..].Split('\n')[0]);
        Assert.StartsWith("xref", text[xref..]);
    }

    [Fact]
    public void The_first_days_use_the_verified_week_before_the_month_and_an_unverified_record_is_never_within_the_rule()
    {
        var days = Enumerable.Repeat(SixSix, 30).ToArray();
        var june = CrewRestRecordPolicy.Segments(June, days, CrewRestRecordPolicy.MonthEnd(June));
        var may = new DateOnly(2026, 5, 1);
        var mayAll = CrewRestRecordPolicy.Segments(may, Enumerable.Repeat(SixSix, 31).ToArray(), CrewRestRecordPolicy.MonthEnd(may));
        var crossing = new DutySegment(At(1, 0).AddHours(-1), At(1, 0).AddHours(1), CrewWorkRestPolicy.Rest);
        Assert.Equal(At(1, 0), Assert.Single(CrewRestRecordPolicy.Before(June, [crossing])).EndUtc);
        Assert.Empty(CrewRestRecordPolicy.Before(June, june));
        var now = CrewRestRecordPolicy.MonthEnd(June).AddDays(1);
        var alone = CrewRestRecordPolicy.Month(June, june, Rule, CrewRestRulePolicy.NoRule, now);
        Assert.NotEqual(CrewWorkRestStates.Compliant, alone[0].State);
        var withMay = CrewRestRecordPolicy.Month(June, [.. CrewRestRecordPolicy.Before(June, mayAll), .. june], Rule, CrewRestRulePolicy.NoRule, now);
        Assert.Equal(CrewWorkRestStates.Compliant, withMay[0].State); Assert.Equal(alone[0].RestSeconds, withMay[0].RestSeconds);
        var draft = CrewRestRecordPolicy.Provisional(withMay, verified: false);
        Assert.DoesNotContain(draft, d => d.State == CrewWorkRestStates.Compliant);
        Assert.Equal((CrewWorkRestStates.Unknown, CrewRestRecordPolicy.NotVerified), (draft[0].State, draft[0].Reason));
        Assert.Equal(withMay, CrewRestRecordPolicy.Provisional(withMay, verified: true));
    }
}
