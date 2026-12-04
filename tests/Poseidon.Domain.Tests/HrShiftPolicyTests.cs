using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-HR-SHIFT / 52.01 Rev6 (paragraph:459-529, 547-582).
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrShiftPolicyTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ann = Guid.NewGuid(), Ben = Guid.NewGuid(), One = Guid.NewGuid(), Two = Guid.NewGuid();
    private static HrPeriod H(int from, int? to) => new(Now.AddHours(from), to is { } h ? Now.AddHours(h) : null);
    private static HrShiftPolicy.Assignment On(Guid shift, Guid person, int from, int to, Guid? origin = null, bool covers = true) => new(shift, origin ?? Guid.NewGuid(), person, H(from, to), covers);
    private static string? Plan(HrShiftPolicy.Shift[] shifts, HrShiftPolicy.Assignment[] people, HrShiftPolicy.InForce[]? inForce = null, params (Guid Person, HrPeriod Window)[] busy) =>
        HrShiftPolicy.PlanRejection(shifts, people, inForce ?? [], busy.ToLookup(x => x.Person, x => x.Window), Now);

    [Theory]
    [InlineData("08:00", "16:00", 0, 2, null)]
    [InlineData("20:00", "08:00", 1, 1, null)]
    [InlineData("08:00", "08:00", 0, 1, "endTime")]
    [InlineData("08:00", "08:00", 1, 1, null)]
    [InlineData("8:00", "16:00", 0, 1, "startTime")]
    [InlineData("08:00", "24:00", 0, 1, "endTime")]
    [InlineData("08:00", "16:00", 8, 1, "endDayOffset")]
    [InlineData("08:00", "16:00", 0, 0, "requiredCount")]
    public void A_template_is_a_positive_interval_in_local_clock_time(string start, string end, int offset, int count, string? field)
    {
        var errors = HrShiftPolicy.ValidateTemplate("Office", "Other", start, end, offset, count);
        Assert.Equal(field is null ? [] : [field], errors.Keys.ToArray());
        Assert.Contains("workCategory", HrShiftPolicy.ValidateTemplate("Office", "Overtime", start, end, offset, count).Keys);
    }

    [Fact]
    public void A_skipped_local_hour_is_refused_and_a_repeated_one_needs_an_explicit_choice()
    {
        // Europe/Berlin: 28 March 2027 02:00-03:00 does not exist, 31 October 2027 02:00-03:00 exists twice.
        (HrPeriod? Window, string? Rejection) At(int month, int day, int from, int to, int? fold) =>
            HrShiftPolicy.Window(new DateOnly(2027, month, day), new TimeOnly(from, 30), new TimeOnly(to, 30), 0, "Europe/Berlin", fold);
        Assert.Equal("hr_shift_time_invalid", At(3, 28, 2, 10, null).Rejection);
        Assert.Equal("hr_shift_local_ambiguous", At(10, 31, 2, 10, null).Rejection);
        Assert.Equal(new DateTimeOffset(2027, 10, 31, 0, 30, 0, TimeSpan.Zero), At(10, 31, 2, 10, 0).Window!.Value.From);
        Assert.Equal(new DateTimeOffset(2027, 10, 31, 1, 30, 0, TimeSpan.Zero), At(10, 31, 2, 10, 1).Window!.Value.From);
        // The exact length follows the clock change: 01:30-10:30 is ten hours on this day and eight in March.
        Assert.Equal(TimeSpan.FromHours(10), At(10, 31, 1, 10, null).Window is { } autumn ? autumn.To!.Value - autumn.From : default);
        Assert.Equal(TimeSpan.FromHours(8), At(3, 28, 1, 10, null).Window is { } spring ? spring.To!.Value - spring.From : default);
    }

    [Fact]
    public void A_period_has_at_most_62_days()
    {
        var day = new DateOnly(2027, 1, 1);
        Assert.Empty(HrShiftPolicy.ValidatePeriod(day, day)); Assert.Empty(HrShiftPolicy.ValidatePeriod(day, day.AddDays(61)));
        Assert.Contains("periodTo", HrShiftPolicy.ValidatePeriod(day, day.AddDays(62)).Keys);
        Assert.Contains("periodTo", HrShiftPolicy.ValidatePeriod(day, day.AddDays(-1)).Keys);
    }

    [Fact]
    public void Every_author_of_any_version_stays_an_author()
    {
        var authors = HrShiftPolicy.WithAuthor(HrShiftPolicy.WithAuthor(HrShiftPolicy.WithAuthor(["a"], "b"), "a"), "a");
        Assert.Equal(["a", "b"], authors);
        Assert.False(HrShiftPolicy.Independent("b", authors)); Assert.True(HrShiftPolicy.Independent("c", authors));
    }

    [Fact]
    public void A_plan_needs_every_place_filled_by_different_available_people()
    {
        HrShiftPolicy.Shift[] shifts = [new(One, 2)];
        Assert.Equal("hr_shift_roster_empty", Plan([], []));
        Assert.Equal("hr_shift_unfilled", Plan(shifts, [On(One, Ann, 1, 9)]));
        Assert.Equal("hr_shift_unfilled", Plan(shifts, [On(One, Ann, 1, 9), On(One, Ann, 1, 9)])); // one person is not two
        HrShiftPolicy.Assignment[] both = [On(One, Ann, 1, 9), On(One, Ben, 1, 9)];
        Assert.Null(Plan(shifts, both));
        Assert.Equal("hr_shift_person_unavailable", Plan(shifts, both, null, (Ben, H(8, null))));
        Assert.Null(Plan(shifts, both, null, (Ben, H(9, null)))); // the end is exclusive
        Assert.Equal("hr_period_outside_employment", Plan(shifts, [On(One, Ann, 1, 9), On(One, Ben, 1, 9, covers: false)]));
        Assert.Equal("hr_shift_overlap", Plan([new(One, 1), new(Two, 1)], [On(One, Ann, 1, 9), On(Two, Ann, 8, 16)]));
        Assert.Null(Plan([new(One, 1), new(Two, 1)], [On(One, Ann, 1, 9), On(Two, Ann, 9, 16)]));
    }

    [Fact]
    public void A_started_or_attended_shift_is_neither_added_nor_removed_by_a_new_version()
    {
        var origin = Guid.NewGuid(); HrShiftPolicy.Shift[] shifts = [new(One, 1)];
        Assert.Equal("hr_shift_started", Plan(shifts, [On(One, Ann, -1, 7)]));
        Assert.Null(Plan(shifts, [On(One, Ann, -1, 7, origin)], [new(origin, H(-1, 7), false)]));
        Assert.Equal("hr_shift_started", Plan([], [], [new(origin, H(-1, 7), false)]));
        Assert.Equal("hr_shift_started", Plan([], [], [new(origin, H(1, 7), true)]));
        Assert.Null(Plan([], [], [new(origin, H(1, 7), false)])); // a future shift can be taken out of force
        // A leave approved after the start is shown as a conflict; it does not rewrite the plan.
        Assert.Null(Plan(shifts, [On(One, Ann, -1, 7, origin)], [new(origin, H(-1, 7), false)], (Ann, H(-2, 10))));
    }

    [Fact]
    public void Attendance_is_a_past_fact_with_a_source_and_an_open_end_stays_unknown()
    {
        Assert.Empty(HrShiftAttendancePolicy.Validate(Now.AddHours(-9), Now.AddHours(-1), "Document", "LOG-1", Now));
        Assert.Empty(HrShiftAttendancePolicy.Validate(Now.AddHours(-9), null, "UserDeclared", "LOG-1", Now));
        Assert.Contains("actualFrom", HrShiftAttendancePolicy.Validate(Now.AddSeconds(1), null, "Document", "LOG-1", Now).Keys);
        Assert.Contains("actualFrom", HrShiftAttendancePolicy.Validate(Now.AddMilliseconds(-1), null, "Document", "LOG-1", Now).Keys);
        Assert.Contains("actualTo", HrShiftAttendancePolicy.Validate(Now.AddHours(-1), Now.AddHours(-1), "Document", "LOG-1", Now).Keys);
        Assert.Contains("sourceRef", HrShiftAttendancePolicy.Validate(Now.AddHours(-1), null, "Document", "was ill at home", Now).Keys);
        Assert.Equal("hr_attendance_open", HrShiftAttendancePolicy.VerificationRejection(H(-9, null), []));
        Assert.Equal("hr_attendance_conflict", HrShiftAttendancePolicy.VerificationRejection(H(-9, -1), [H(-2, null)]));
        Assert.Null(HrShiftAttendancePolicy.VerificationRejection(H(-9, -1), [H(-1, 0)]));
        Assert.True(HrShiftAttendancePolicy.Near(H(0, 8), Now.AddHours(-24))); Assert.False(HrShiftAttendancePolicy.Near(H(0, 8), Now.AddHours(-25)));
        Assert.False(HrShiftAttendancePolicy.Near(H(0, 8), Now.AddHours(32)));
    }
}
