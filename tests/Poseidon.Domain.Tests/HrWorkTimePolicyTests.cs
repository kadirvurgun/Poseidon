using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OPEN-HR / 52.01 Rev6 (paragraph:484-494, 530-563): the company's own working-time setting, closing and attendance files. Every value is fictional.
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrWorkTimePolicyTests
{
    [Fact]
    public void One_unknown_part_makes_a_total_unknown_and_never_zero()
    {
        Assert.Equal(900, HrWorkTimePolicy.Total([480, 420])); Assert.Null(HrWorkTimePolicy.Total([480, null])); Assert.Null(HrWorkTimePolicy.Total([null])); Assert.Equal(480, HrWorkTimePolicy.Total([480, 0])); // a confirmed absence is a known zero
    }

    private static readonly Guid Ann = Guid.NewGuid();
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly HrWorkTimeContent None = new(null, null, null, null, null, null, null, []);
    private static HrWorkTimePolicy.Work On(int day, int start, int hours, int? pause = null, bool check = true)
    {
        var from = new DateTimeOffset(Monday.AddDays(day), new(start, 0), TimeSpan.Zero);
        return new(Ann, Monday.AddDays(day), new(from, from.AddHours(hours)), pause, check);
    }

    [Fact]
    public void A_setting_states_at_least_one_value_and_names_what_it_does_not_contain()
    {
        Assert.Contains("workTime", HrWorkTimePolicy.Validate(null).Keys);
        Assert.Contains("workTime", HrWorkTimePolicy.Validate(None).Keys);
        Assert.Contains("holidays", HrWorkTimePolicy.Validate(None with { Holidays = null }).Keys);
        Assert.Contains("holidays", HrWorkTimePolicy.Validate(None with { Holidays = ["2027-01-01", "2027-01-01"] }).Keys);
        Assert.Contains("breakMinutes", HrWorkTimePolicy.Validate(None with { BreakAfterMinutes = 360 }).Keys);
        Assert.Contains("maxDailyMinutes", HrWorkTimePolicy.Validate(None with { MaxDailyMinutes = 1441 }).Keys);
        Assert.Empty(HrWorkTimePolicy.Validate(None with { MaxDailyMinutes = 600 }));
        Assert.Equal(6, HrWorkTimePolicy.Missing(null).Length);
        Assert.Equal(["WeeklyLimit", "Rest", "BreakRules", "Overtime", "HolidayCalendar"], HrWorkTimePolicy.Missing(None with { MaxDailyMinutes = 600 }));
    }

    [Fact]
    public void Limits_are_found_per_day_week_rest_and_break_and_an_old_shift_alone_never_blocks()
    {
        var daily = None with { MaxDailyMinutes = 480 };
        Assert.Equal(["DailyLimit"], HrWorkTimePolicy.Violations(daily, [On(0, 8, 9)]).Select(x => x.Kind).ToArray());
        Assert.Empty(HrWorkTimePolicy.Violations(daily, [On(0, 8, 9, 60)]));
        Assert.Empty(HrWorkTimePolicy.Violations(daily, [On(0, 8, 9, check: false)]));
        var weekly = None with { MaxWeeklyMinutes = 1200 };
        Assert.Equal((1440, 1200, Monday), HrWorkTimePolicy.Violations(weekly, [On(0, 8, 8, check: false), On(1, 8, 8), On(6, 8, 8)]).Select(x => (x.Minutes, x.Limit, x.Day)).Single());
        Assert.Empty(HrWorkTimePolicy.Violations(weekly, [On(0, 8, 8), On(1, 8, 8), On(7, 8, 8)])); // the next week starts on Monday
        var rest = None with { MinRestMinutes = 660 };
        Assert.Equal((600, Monday.AddDays(1)), HrWorkTimePolicy.Violations(rest, [On(0, 14, 8), On(1, 8, 8)]).Select(x => (x.Minutes, x.Day)).Single());
        var pause = None with { BreakAfterMinutes = 360, BreakMinutes = 30 };
        Assert.Equal(2, HrWorkTimePolicy.Violations(pause, [On(0, 8, 8), On(1, 8, 8, 15), On(2, 8, 8, 30), On(3, 8, 6)]).Length);
    }

    [Fact]
    public void Overtime_needs_a_threshold_and_never_counts_one_minute_twice()
    {
        var work = new[] { (Monday, 600), (Monday.AddDays(1), 600), (Monday.AddDays(7), 500) };
        Assert.Null(HrWorkTimePolicy.Overtime(null, work));
        Assert.Null(HrWorkTimePolicy.Overtime(None with { MaxDailyMinutes = 480 }, work));
        Assert.Equal(260, HrWorkTimePolicy.Overtime(None with { OvertimeDailyMinutes = 480 }, work));
        Assert.Equal(220, HrWorkTimePolicy.Overtime(None with { OvertimeDailyMinutes = 500, OvertimeWeeklyMinutes = 980 }, work));
    }

    [Fact]
    public void A_weekly_pattern_writes_the_chosen_days_and_skips_only_stated_holidays()
    {
        Assert.Equal([Monday, Monday.AddDays(2), Monday.AddDays(14), Monday.AddDays(16)], HrWorkTimePolicy.Days(Monday, Monday.AddDays(20), [1, 3], 2, []));
        Assert.Equal([Monday.AddDays(7)], HrWorkTimePolicy.Days(Monday, Monday.AddDays(13), [1], 1, [Monday]));
        Assert.Equal([Monday.AddDays(6)], HrWorkTimePolicy.Days(Monday, Monday.AddDays(6), [7], 1, []));
    }

    [Fact]
    public void A_period_closes_only_when_every_shift_has_a_verified_record_or_a_confirmed_absence()
    {
        var now = new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
        HrShiftClosingPolicy.Line Row(bool verified = false, bool open = false, bool explained = false, bool openCase = false) => new(Guid.NewGuid(), verified, open, explained, openCase);
        Assert.Equal("hr_shift_period_running", HrShiftClosingPolicy.Rejection(now.AddMinutes(1), [Row(true)], now));
        Assert.Equal("hr_shift_attendance_open", HrShiftClosingPolicy.Rejection(now, [Row(true, true)], now));
        Assert.Equal("hr_shift_case_open", HrShiftClosingPolicy.Rejection(now, [Row(openCase: true)], now));
        Assert.Equal("hr_shift_attendance_missing", HrShiftClosingPolicy.Rejection(now, [Row(true), Row()], now));
        Assert.Null(HrShiftClosingPolicy.Rejection(now, [Row(true), Row(explained: true)], now));
        Assert.True(HrShiftCasePolicy.ExplainsNoAttendance("NoShow", "Confirmed")); Assert.False(HrShiftCasePolicy.ExplainsNoAttendance("Late", "Confirmed")); Assert.False(HrShiftCasePolicy.ExplainsNoAttendance("NoShow", "Reported"));
    }

    [Fact]
    public void An_attendance_file_names_every_wrong_line_and_reads_local_time_of_the_plan()
    {
        const string header = "employeeNo;workDate;shiftCode;start;end;breakMinutes\r\n";
        var (lines, errors) = HrAttendanceImportPolicy.Parse(header + "E-1;2027-01-04;day;2027-01-04T08:00;2027-01-04T16:30;30\r\nE-2;2027-01-04;DAY;2027-01-04T08:00+01:00;;\r\n", "Europe/Istanbul");
        Assert.Empty(errors);
        Assert.Equal(("DAY", new DateTimeOffset(2027, 1, 4, 5, 0, 0, TimeSpan.Zero), 30), (lines[0].ShiftCode, lines[0].From, lines[0].BreakMinutes));
        Assert.Equal((new DateTimeOffset(2027, 1, 4, 7, 0, 0, TimeSpan.Zero), null, null), (lines[1].From, lines[1].To, lines[1].BreakMinutes));
        Assert.Equal(["2:columns_invalid", "3:value_invalid"], HrAttendanceImportPolicy.Parse(header + "E-1;2027-01-04\nE-1;04.01.2027;DAY;2027-01-04T08:00;;", "Europe/Istanbul").Errors);
        Assert.Equal(["1:header_invalid"], HrAttendanceImportPolicy.Parse("name;salary\nx;1", "UTC").Errors);
        // An hour that the clock change skips is not a time; it is refused instead of moved.
        Assert.Equal(["2:value_invalid"], HrAttendanceImportPolicy.Parse(header + "E-1;2027-03-28;DAY;2027-03-28T02:30;;", "Europe/Berlin").Errors);
    }
}
