using System.Globalization;

namespace Poseidon.Domain;

// SCREENS-HR-SHIFT / 52.01 Rev6 (paragraph:459-529, 547-582, 599-782). Closed vocabularies and pure rules only.
// No working-time limit, rest rule, break rule, overtime or pay exists here: the source gives no approved policy for them, so
// nothing in this file says that a plan or an attendance is lawful. Shore shifts are HR plans, never crew work/rest records.
public static class HrShiftPolicy
{
    // Technical sizes of one roster and one command. They are not working-time limits (paragraph:494, 785-791).
    public const int MaxDays = 62, MaxShifts = 200, MaxAssignments = 1000, MaxBatch = 62, MaxPeople = 500;
    public static readonly string[] TemplateStates = ["Draft", "Active", "Superseded", "Retired", "Cancelled"];
    public static readonly string[] RosterStates = ["Draft", "InReview", "Published", "Superseded", "Cancelled"];
    public static readonly string[] AssignmentStates = ["Proposed", "Confirmed", "Superseded", "Swapped"];
    public static readonly string[] WorkCategories = ["Watch", "Training", "Drill", "Maintenance", "Emergency", "Other"]; // paragraph:483
    public static readonly string[] AmendActions = ["AddShifts", "GenerateShifts", "RemoveShifts", "Assign", "Unassign"];

    public static TimeOnly? ParseTime(string? value) => TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    public static DateOnly? ParseDate(string? value) => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static Dictionary<string, string[]> ValidateTemplate(string? name, string? category, string? start, string? end, int? endDayOffset, int? requiredCount, int? breakMinutes = null)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!HrSourcePolicy.ValidText(name, 200)) errors["name"] = ["text_1_200_required"];
        if (category is null || !WorkCategories.Contains(category, StringComparer.Ordinal)) errors["workCategory"] = ["closed_category_required"];
        var (from, to) = (ParseTime(start), ParseTime(end));
        if (from is null) errors["startTime"] = ["local_time_required"];
        if (to is null) errors["endTime"] = ["local_time_required"];
        if (endDayOffset is null or < 0 or > 7) errors["endDayOffset"] = ["days_0_7_required"];
        // paragraph:493: the same clock time without a later day is a zero-length shift and is refused.
        else if (from is { } a && to is { } b && endDayOffset == 0 && b <= a) errors["endTime"] = ["must_follow_start"];
        if (requiredCount is null or < 1 or > MaxPeople) errors["requiredCount"] = ["people_1_500_required"];
        // A planned break is stated or unknown; it lies inside the shift and is no proof that somebody rested.
        if (breakMinutes is < 0 or > HrWorkTimePolicy.MaxBreak || breakMinutes is { } pause && from is { } start0 && to is { } end0 && endDayOffset is { } days &&
            pause >= days * 1440 + (end0 - start0).TotalMinutes - (end0 < start0 ? 1440 : 0)) errors["breakMinutes"] = ["shorter_than_shift"];
        return errors;
    }

    // paragraph:489: a skipped local hour is refused, a repeated one needs fold 0 (first) or 1 (second). Nothing is moved silently.
    public static (DateTimeOffset? At, string? Rejection) Instant(DateOnly day, TimeOnly time, string zoneId, int? fold)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var local = day.ToDateTime(time, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) return (null, "hr_shift_time_invalid");
        var offset = zone.GetUtcOffset(local);
        if (zone.IsAmbiguousTime(local))
        {
            if (fold is null) return (null, "hr_shift_local_ambiguous");
            var offsets = zone.GetAmbiguousTimeOffsets(local);
            offset = fold == 0 ? offsets.Max() : offsets.Min(); // the larger offset is the earlier instant
        }
        return (new DateTimeOffset(local, offset).ToUniversalTime(), null);
    }

    // The first instant of a calendar day; where a clock change skips midnight, the day starts one hour later.
    public static DateTimeOffset DayStart(DateOnly day, string zoneId) => Instant(day, TimeOnly.MinValue, zoneId, 0).At ?? Instant(day, new(1, 0), zoneId, 0).At ?? new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    public static (HrPeriod? Window, string? Rejection) Window(DateOnly day, TimeOnly start, TimeOnly end, int endDayOffset, string zoneId, int? fold)
    {
        var from = Instant(day, start, zoneId, fold);
        if (from.Rejection != null) return (null, from.Rejection);
        var to = Instant(day.AddDays(endDayOffset), end, zoneId, fold);
        if (to.Rejection != null) return (null, to.Rejection);
        return to.At > from.At ? (new HrPeriod(from.At!.Value, to.At), null) : (null, "hr_shift_time_invalid");
    }

    public static Dictionary<string, string[]> ValidatePeriod(DateOnly? from, DateOnly? to)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (from is null) errors["periodFrom"] = ["date_required"];
        if (to is null) errors["periodTo"] = ["date_required"];
        else if (from is { } start && (to < start || to.Value.DayNumber - start.DayNumber >= MaxDays)) errors["periodTo"] = ["period_1_62_days_required"];
        return errors;
    }

    // Anyone who created, changed or submitted any version of the content is an author of it and of every later version.
    public static string[] WithAuthor(string[] authors, string actor) => authors.Contains(actor, StringComparer.Ordinal) ? authors : [.. authors, actor];
    public static bool Independent(string actor, string[] authors) => !authors.Contains(actor, StringComparer.Ordinal);

    public sealed record Shift(Guid Id, int RequiredCount);
    public sealed record Assignment(Guid ShiftId, Guid OriginId, Guid PersonId, HrPeriod Window, bool EmploymentCovers);
    // An assignment of the version that is in force now.
    public sealed record InForce(Guid OriginId, HrPeriod Window, bool HasAttendance);

    // One rule for submission and for publication. `busy` is every other interval in which a person is not available; the answer
    // never says which one it was, so the refusal cannot disclose a leave, an absence, another company or a vessel (paragraph:584).
    public static string? PlanRejection(IReadOnlyCollection<Shift> shifts, IReadOnlyCollection<Assignment> assignments, IReadOnlyCollection<InForce> inForce,
        ILookup<Guid, HrPeriod> busy, DateTimeOffset now)
    {
        if (shifts.Count == 0 && inForce.Count == 0) return "hr_shift_roster_empty";
        // Planned hours are an intention about the future (paragraph:464): a started shift is neither added nor changed nor removed.
        var before = inForce.Select(x => x.OriginId).ToHashSet();
        var after = assignments.Select(x => x.OriginId).ToHashSet();
        if (assignments.Any(x => x.Window.From <= now && !before.Contains(x.OriginId)) ||
            inForce.Any(x => (x.Window.From <= now || x.HasAttendance) && !after.Contains(x.OriginId))) return "hr_shift_started";
        if (assignments.Any(x => !x.EmploymentCovers)) return "hr_period_outside_employment";
        // paragraph:505: coverage counts distinct people.
        var people = assignments.ToLookup(x => x.ShiftId, x => x.PersonId);
        if (shifts.Any(x => people[x.Id].Distinct().Count() < x.RequiredCount)) return "hr_shift_unfilled";
        foreach (var person in assignments.GroupBy(x => x.PersonId))
        {
            if (SelfOverlap(person.Select(x => x.Window))) return "hr_shift_overlap";
            // A shift that already started keeps its recorded plan: a leave approved later shows as a conflict and does not rewrite it.
            if (person.Any(x => x.Window.From > now && busy[person.Key].Any(x.Window.Overlaps))) return "hr_shift_person_unavailable";
        }
        return null;
    }

    public static bool SelfOverlap(IEnumerable<HrPeriod> windows)
    {
        var ordered = windows.OrderBy(x => x.From).ToArray();
        for (var i = 1; i < ordered.Length; i++) if (ordered[i].Overlaps(ordered[i - 1])) return true;
        return false;
    }
}

// Actual attendance (paragraph:547-582): a reported fact about one published assignment. It is never filled from the plan, it is
// not a work/rest classification and its verification is neither the person's own statement nor a 58.04 ledger verification.
public static class HrShiftAttendancePolicy
{
    public static readonly string[] States = ["Recorded", "Returned", "Verified", "Superseded", "Annulled"];
    // A record further away than one day from its shift belongs to another shift. Technical assignment check only.
    public static readonly TimeSpan Reach = TimeSpan.FromDays(1);

    public static Dictionary<string, string[]> Validate(DateTimeOffset? from, DateTimeOffset? to, string? sourceKind, string? sourceRef, DateTimeOffset now, int? breakMinutes = null)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        // paragraph:491: actual times are whole seconds; a fraction is refused, not rounded.
        static bool WholeSecond(DateTimeOffset value) => value.Ticks % TimeSpan.TicksPerSecond == 0;
        if (from is not { } start || !WholeSecond(start) || start > now) errors["actualFrom"] = ["past_whole_second_instant_required"];
        if (to is { } end && (!WholeSecond(end) || end > now || end <= from)) errors["actualTo"] = ["past_whole_second_after_start"];
        if (!HrSourcePolicy.ValidSourceKind(sourceKind)) errors["sourceKind"] = ["closed_source_kind_required"];
        if (!HrLeavePolicy.ValidReference(sourceRef)) errors["sourceRef"] = ["reference_code_required"];
        if (breakMinutes is < 0 or > HrWorkTimePolicy.MaxBreak || breakMinutes is { } pause && from is { } f && to is { } t && pause >= (t - f).TotalMinutes) errors["breakMinutes"] = ["shorter_than_attendance"];
        return errors;
    }

    public static bool Near(HrPeriod planned, DateTimeOffset actualFrom) => actualFrom >= planned.From - Reach && actualFrom < planned.To!.Value + Reach;

    // paragraph:561/568: an open attendance is not verified and its end is never taken from the plan.
    public static string? VerificationRejection(HrPeriod actual, IEnumerable<HrPeriod> otherFacts) =>
        actual.To is null ? "hr_attendance_open" : otherFacts.Any(x => x.Overlaps(actual)) ? "hr_attendance_conflict" : null;
}
