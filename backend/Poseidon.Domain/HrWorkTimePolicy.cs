using System.Globalization;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// OPEN-HR / 52.01 Rev6 (paragraph:484-494, 530-563). The company's own working-time setting for shore shifts. POSEIDON ships no
// legal limit and no default. Hours only: no value here is money, and no result says that a plan follows the law.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrWorkTimeContent(int? MaxDailyMinutes, int? MaxWeeklyMinutes, int? MinRestMinutes, int? OvertimeDailyMinutes, int? OvertimeWeeklyMinutes, int? BreakAfterMinutes, int? BreakMinutes, string[]? Holidays);

public static class HrWorkTimePolicy
{
    public const int MaxHolidays = 400, MaxBreak = 1440;
    private const int Day = 1440, Week = 10080;

    public static Dictionary<string, string[]> Validate(HrWorkTimeContent? x)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (x is null) { errors["workTime"] = ["required_for_kind"]; return errors; }
        void Range(string field, int? value, int max) { if (value is < 1 || value > max) errors[field] = ["minutes_in_range"]; }
        Range("maxDailyMinutes", x.MaxDailyMinutes, Day); Range("maxWeeklyMinutes", x.MaxWeeklyMinutes, Week); Range("minRestMinutes", x.MinRestMinutes, Week);
        Range("overtimeDailyMinutes", x.OvertimeDailyMinutes, Day); Range("overtimeWeeklyMinutes", x.OvertimeWeeklyMinutes, Week);
        Range("breakAfterMinutes", x.BreakAfterMinutes, Day); Range("breakMinutes", x.BreakMinutes, Day);
        if ((x.BreakAfterMinutes is null) != (x.BreakMinutes is null)) errors.TryAdd("breakMinutes", ["both_break_values_required"]);
        var days = x.Holidays?.Select(HrShiftPolicy.ParseDate).ToArray();
        if (days == null || days.Length > MaxHolidays || days.Any(d => d is null) || days.Distinct().Count() != days.Length) errors["holidays"] = ["distinct_dates_0_400"];
        // A setting that states nothing would look like a check that does not exist.
        if (errors.Count == 0 && days!.Length == 0 && x is { MaxDailyMinutes: null, MaxWeeklyMinutes: null, MinRestMinutes: null, OvertimeDailyMinutes: null, OvertimeWeeklyMinutes: null, BreakAfterMinutes: null })
            errors["workTime"] = ["at_least_one_value"];
        return errors;
    }

    // Which checks the setting does not contain. They are shown as not set up, never as passed.
    public static string[] Missing(HrWorkTimeContent? x) => new (bool Absent, string Name)[]
    {
        (x?.MaxDailyMinutes is null, "DailyLimit"), (x?.MaxWeeklyMinutes is null, "WeeklyLimit"), (x?.MinRestMinutes is null, "Rest"), (x?.BreakAfterMinutes is null, "BreakRules"),
        (x?.OvertimeDailyMinutes is null && x?.OvertimeWeeklyMinutes is null, "Overtime"), (x?.Holidays is not { Length: > 0 }, "HolidayCalendar")
    }.Where(m => m.Absent).Select(m => m.Name).ToArray();

    // A shift counts completely on the local day on which it starts. BreakMinutes null: nobody stated a break.
    public sealed record Work(Guid PersonId, DateOnly Day, HrPeriod Window, int? BreakMinutes, bool Checked)
    {
        public int Gross => (int)(Window.To!.Value - Window.From).TotalMinutes;
        public int Net => Gross - (BreakMinutes ?? 0);
    }
    public sealed record Violation(Guid PersonId, string Kind, DateOnly Day, int Minutes, int Limit);
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    // Checked rows are the ones this plan may still change; the others are only context, so an old shift never blocks a new plan.
    public static Violation[] Violations(HrWorkTimeContent rule, IEnumerable<Work> work)
    {
        var found = new List<Violation>();
        foreach (var person in work.GroupBy(x => x.PersonId))
        {
            var rows = person.OrderBy(x => x.Window.From).ToArray();
            if (rule.MaxDailyMinutes is { } daily) found.AddRange(rows.GroupBy(x => x.Day).Where(d => d.Any(x => x.Checked) && d.Sum(x => x.Net) > daily).Select(d => new Violation(person.Key, "DailyLimit", d.Key, d.Sum(x => x.Net), daily)));
            if (rule.MaxWeeklyMinutes is { } weekly) found.AddRange(rows.GroupBy(x => WeekStart(x.Day)).Where(w => w.Any(x => x.Checked) && w.Sum(x => x.Net) > weekly).Select(w => new Violation(person.Key, "WeeklyLimit", w.Key, w.Sum(x => x.Net), weekly)));
            if (rule.MinRestMinutes is { } rest) found.AddRange(rows.Zip(rows.Skip(1)).Where(p => p.First.Checked || p.Second.Checked).Select(p => (p.Second, Gap: (int)(p.Second.Window.From - p.First.Window.To!.Value).TotalMinutes))
                .Where(p => p.Gap < rest).Select(p => new Violation(person.Key, "Rest", p.Second.Day, Math.Max(0, p.Gap), rest)));
            if (rule is { BreakAfterMinutes: { } after, BreakMinutes: { } pause }) found.AddRange(rows.Where(x => x.Checked && x.Gross > after && (x.BreakMinutes ?? 0) < pause).Select(x => new Violation(person.Key, "Break", x.Day, x.BreakMinutes ?? 0, pause)));
        }
        return [.. found.OrderBy(x => x.Day).ThenBy(x => x.Kind, StringComparer.Ordinal).ThenBy(x => x.PersonId)];
    }

    // Verified attendance only. In each week the larger of the daily and the weekly excess counts, so one minute is never counted twice.
    public static int? Overtime(HrWorkTimeContent? rule, IEnumerable<(DateOnly Day, int Minutes)> worked)
    {
        if (rule is null or { OvertimeDailyMinutes: null, OvertimeWeeklyMinutes: null }) return null;
        return worked.GroupBy(x => WeekStart(x.Day)).Sum(week => Math.Max(
            rule.OvertimeDailyMinutes is { } daily ? week.GroupBy(x => x.Day).Sum(d => Math.Max(0, d.Sum(x => x.Minutes) - daily)) : 0,
            rule.OvertimeWeeklyMinutes is { } weekly ? Math.Max(0, week.Sum(x => x.Minutes) - weekly) : 0));
    }

    // One unknown part makes the whole sum unknown; it never counts as zero.
    public static int? Total(IEnumerable<int?> parts) => parts.Aggregate((int?)0, (sum, x) => sum + x);

    // paragraph:487. Days of a weekly pattern inside the roster; 1 is Monday. The first week is the week of the first day.
    public static DateOnly[] Days(DateOnly from, DateOnly to, int[] weekdays, int everyWeeks, IReadOnlyCollection<DateOnly> skip) =>
        Enumerable.Range(0, Math.Max(0, to.DayNumber - from.DayNumber + 1)).Select(from.AddDays)
            .Where(d => weekdays.Contains(((int)d.DayOfWeek + 6) % 7 + 1) && (WeekStart(d).DayNumber - WeekStart(from).DayNumber) / 7 % everyWeeks == 0 && !skip.Contains(d)).ToArray();
}

// paragraph:530-546. What happened to one published assignment. No health detail, no penalty and no score exists here.
public static class HrShiftCasePolicy
{
    public const string Swap = "Swap";
    public static readonly string[] Absences = ["NoShow", "Late", "EarlyLeave", "Unavailable"];
    public static readonly string[] Kinds = [Swap, .. Absences];
    // Swap: Requested, Accepted by the other person, Applied by the planner. Absence: Reported, then Confirmed.
    public static readonly string[] States = ["Requested", "Accepted", "Applied", "Reported", "Confirmed", "Declined", "Rejected", "Returned", "Cancelled"];
    public static readonly string[] OpenStates = ["Requested", "Accepted", "Reported"];
    public static readonly string[] ReasonCodes = ["NotStated", "Personal", "ApprovedLeave", "Other"];
    public static readonly string[] Choices = ["Accepted", "Declined"], Statements = ["Accepted", "Disputed"];

    // A person can say before a shift that they cannot come; what really happened is reported only after the start.
    public static string? ReportRejection(string kind, HrPeriod shift, DateTimeOffset now) => kind switch
    {
        "Unavailable" => shift.To <= now ? "hr_shift_started" : null,
        "EarlyLeave" or "Late" or "NoShow" => shift.From > now ? "hr_shift_not_started" : null,
        _ => null
    };
    // Only these two close a shift without an attendance record.
    public static bool ExplainsNoAttendance(string kind, string state) => state == "Confirmed" && (kind is "NoShow" or "Unavailable");
}

public static class HrShiftClosingPolicy
{
    public static readonly string[] States = ["Open", "Requested", "Closed"];
    public sealed record Line(Guid OriginId, bool Verified, bool OpenRecord, bool Explained, bool OpenCase);
    public static string? Rejection(DateTimeOffset periodEnd, IReadOnlyCollection<Line> lines, DateTimeOffset now) =>
        periodEnd > now ? "hr_shift_period_running" : lines.Any(x => x.OpenRecord) ? "hr_shift_attendance_open" : lines.Any(x => x.OpenCase) ? "hr_shift_case_open" :
        lines.Any(x => !x.Verified && !x.Explained) ? "hr_shift_attendance_missing" : null;
}

// Attendance from a file of another system. The columns are fixed, every line is checked and one bad line refuses the file.
public static class HrAttendanceImportPolicy
{
    public static readonly string[] Columns = ["employeeNo", "workDate", "shiftCode", "start", "end", "breakMinutes"];
    public const int MaxLines = 500, MaxLength = 60000;
    public sealed record Line(int Number, string EmployeeNo, DateOnly WorkDate, string ShiftCode, DateTimeOffset From, DateTimeOffset? To, int? BreakMinutes);

    public static (Line[] Lines, string[] Errors) Parse(string? csv, string zoneId)
    {
        if (string.IsNullOrWhiteSpace(csv) || csv.Length > MaxLength) return ([], ["1:file_empty_or_too_large"]);
        var rows = csv.TrimStart('﻿').ReplaceLineEndings("\n").Split('\n').Select((text, index) => (Text: text.Trim(), Number: index + 1)).Where(x => x.Text.Length > 0).ToArray();
        var separator = rows[0].Text.Contains(';') ? ';' : ',';
        if (!rows[0].Text.Split(separator).Select(x => x.Trim()).SequenceEqual(Columns, StringComparer.OrdinalIgnoreCase)) return ([], [$"{rows[0].Number}:header_invalid"]);
        if (rows.Length == 1 || rows.Length - 1 > MaxLines) return ([], ["1:lines_1_500"]);
        var (lines, errors) = (new List<Line>(), new List<string>());
        foreach (var (text, number) in rows.Skip(1))
        {
            var cells = text.Split(separator).Select(x => x.Trim()).ToArray();
            if (cells.Length != Columns.Length || text.Contains('"')) { errors.Add($"{number}:columns_invalid"); continue; }
            var (day, from, to) = (HrShiftPolicy.ParseDate(cells[1]), Instant(cells[3], zoneId), cells[4].Length == 0 ? null : Instant(cells[4], zoneId));
            var pause = cells[5].Length == 0 ? null : int.TryParse(cells[5], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes) && minutes <= HrWorkTimePolicy.MaxBreak ? minutes : (int?)-1;
            if (cells[0].Length is 0 or > 64 || cells[2].Length is 0 or > 64 || day is null || from is null || cells[4].Length > 0 && to is null || pause == -1) { errors.Add($"{number}:value_invalid"); continue; }
            lines.Add(new(number, cells[0], day.Value, HrDepartmentPolicy.NormalizeCode(cells[2]), from.Value, to, pause));
        }
        return ([.. lines], [.. errors]);
    }
    // A local time of the plan's zone, or an instant with its own offset. A skipped or repeated local hour needs the offset.
    private static DateTimeOffset? Instant(string value, string zoneId)
    {
        string[] local = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];
        if (DateTime.TryParseExact(value, local, CultureInfo.InvariantCulture, DateTimeStyles.None, out var wall))
            return HrShiftPolicy.Instant(DateOnly.FromDateTime(wall), new(wall.Hour, wall.Minute), zoneId, null).At?.AddSeconds(wall.Second);
        return DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd'T'HH:mmzzz", "yyyy-MM-dd'T'HH:mm:sszzz", "yyyy-MM-dd'T'HH:mm'Z'", "yyyy-MM-dd'T'HH:mm:ss'Z'"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at.ToUniversalTime() : null;
    }
}

// OPEN-HR / 52.01 paragraph:619. Which account belongs to which person: stated by one person and confirmed by another, never guessed from a name or an address.
public static class HrAccountLinkPolicy
{
    public static readonly string[] States = ["Proposed", "Active", "Ended", "Cancelled"];
}
