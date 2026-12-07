using System.Globalization;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// Local times of the company zone, "HH:mm". To may be "24:00".
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowSpan([property: JsonRequired] string From, [property: JsonRequired] string To);
// Day: 1 is Monday, 7 is Sunday. A day that is not in the list is closed.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowWorkday([property: JsonRequired] int Day, [property: JsonRequired] WorkflowSpan[] Spans);
// Replaces the weekday. No spans: closed; spans: a half day or an extra working day.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowHoliday([property: JsonRequired] DateOnly Date, string? Name, [property: JsonRequired] WorkflowSpan[] Spans);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowCalendarContent(string? Name, string? TimeZone, [property: JsonRequired] WorkflowWorkday[] Days, [property: JsonRequired] WorkflowHoliday[] Holidays, string? Notes)
{ public override string ToString() => nameof(WorkflowCalendarContent); }
// The people who get the task of one module step. The module still decides who may really take the decision.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowStepPeople([property: JsonRequired] string Step, [property: JsonRequired] Guid[] People, int? DurationMinutes);
// UAT-WF-02 deputy (54.03 §8 W03-010 paragraphs 194 and 311): while the principal is away the deputy may give the principal's additional decision
// in the principal's slot, inside [From, Until). The rule is part of the approved mapping (four eyes); it never changes the task owner.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowDeputy([property: JsonRequired] Guid PrincipalId, [property: JsonRequired] Guid DeputyId, [property: JsonRequired] DateTimeOffset From, [property: JsonRequired] DateTimeOffset Until);
// Every duration is in working minutes of the approved calendar. Reminder: before the due time. Escalation: after it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorkflowApproversContent(string? Name, [property: JsonRequired] WorkflowStepPeople[] Steps, int? AdditionalMinutes, int? ReminderMinutes, int? EscalationMinutes, Guid? EscalationId, string? Notes,
    WorkflowDeputy[]? Deputies = null)
{ public override string ToString() => nameof(WorkflowApproversContent); }

// 54.03 §9 W03-011 and the approver mapping: what a company has to enter before one of its definitions can run. The product proposes no
// working week, no holiday, no person and no duration.
public static class WorkflowSettingPolicy
{
    public const string Calendar = "CALENDAR", Approvers = "APPROVERS";
    public const int MaxMinutes = 525600, MaxReminder = 43200, MaxHolidays = 400, MaxSpans = 6, MaxPeople = 16, MaxHorizonDays = 1830, MaxDeputies = 32;
    // The same technical ceiling as a 52.02 delegation (DelegationPolicy.MaximumWindow); not an approved policy value.
    public static readonly TimeSpan MaxDeputyWindow = DelegationPolicy.MaximumWindow;
    public static readonly string[] Kinds = [Calendar, Approvers];

    private static int? Minute(string? text, bool end) => end && text == "24:00" ? 1440 :
        text is { Length: 5 } && TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t.Hour * 60 + t.Minute : null;
    private static bool Spans(WorkflowSpan[]? spans)
    {
        if (spans is not { Length: <= MaxSpans } || spans.Any(s => s == null || Minute(s.From, false) is not { } from || Minute(s.To, true) is not { } to || to <= from)) return false;
        var ordered = spans.OrderBy(s => Minute(s.From, false)).ToArray();
        return ordered.Zip(ordered.Skip(1)).All(p => Minute(p.First.To, true) <= Minute(p.Second.From, false));
    }
    public static bool Zone(string? id) => id is { Length: > 0 and <= 64 } && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && (zone.HasIanaId || id == "UTC");

    // null: the draft may be stored, although it can be unfinished.
    public static string? Check(WorkflowCalendarContent? c) => c is { Days: not null, Holidays: not null } && (c.Name == null || RiskPolicy.TextShort(c.Name)) && (c.Notes == null || RiskPolicy.TextLong(c.Notes)) && (c.TimeZone == null || Zone(c.TimeZone)) &&
        c.Days.Length <= 7 && c.Days.All(d => d is { Day: >= 1 and <= 7 } && d.Spans is { Length: > 0 } && Spans(d.Spans)) && c.Days.Select(d => d.Day).Distinct().Count() == c.Days.Length &&
        c.Holidays.Length <= MaxHolidays && c.Holidays.All(h => h != null && h.Date.Year is >= 2000 and <= 2200 && (h.Name == null || RiskPolicy.TextShort(h.Name)) && Spans(h.Spans)) && c.Holidays.Select(h => h.Date).Distinct().Count() == c.Holidays.Length ? null : "invalid_request";
    public static string? Check(WorkflowApproversContent? c, WorkflowSubject subject)
    {
        static bool Minutes(int? value, int max) => value is null || value >= 1 && value <= max;
        return c is { Steps: not null } && (c.Name == null || RiskPolicy.TextShort(c.Name)) && (c.Notes == null || RiskPolicy.TextLong(c.Notes)) && Minutes(c.AdditionalMinutes, MaxMinutes) && Minutes(c.ReminderMinutes, MaxReminder) &&
            Minutes(c.EscalationMinutes, MaxReminder) && c.EscalationId != Guid.Empty && c.Steps.All(s => s is { Step: not null, People: { Length: <= MaxPeople } } && subject.Steps.Any(x => x.Code == s.Step) && Minutes(s.DurationMinutes, MaxMinutes) &&
                !s.People.Contains(Guid.Empty) && s.People.Distinct().Count() == s.People.Length) && c.Steps.Select(s => s.Step).Distinct().Count() == c.Steps.Length && Deputies(c.Deputies) ? null : "invalid_request";
    }
    // No self-deputy, no deputy of a deputy (54.03 paragraph 311: "alt vekâlet yoktur"), a closed window of at most the delegation ceiling.
    private static bool Deputies(WorkflowDeputy[]? rows) => rows == null || rows.Length <= MaxDeputies && rows.All(d => d != null && d.PrincipalId != Guid.Empty && d.DeputyId != Guid.Empty &&
        d.PrincipalId != d.DeputyId && d.Until > d.From && d.Until - d.From <= MaxDeputyWindow) && rows.Select(d => (d.PrincipalId, d.DeputyId, d.From)).Distinct().Count() == rows.Length &&
        !rows.Any(d => rows.Any(x => x.PrincipalId == d.DeputyId));
    public static string[] Missing(WorkflowCalendarContent c) => [.. new[] { c.Name == null ? "name" : null, c.TimeZone == null ? "time_zone" : null, c.Days.Length == 0 ? "working_days" : null }.OfType<string>()];
    public static string[] Missing(WorkflowApproversContent c, WorkflowSubject subject)
    {
        var missing = new List<string>(); if (c.Name == null) missing.Add("name");
        foreach (var s in subject.Steps)
        {
            var row = c.Steps.SingleOrDefault(x => x.Step == s.Code);
            if (row is not { People.Length: > 0 }) missing.Add("step_people:" + s.Code);
            if (row?.DurationMinutes == null) missing.Add("step_duration:" + s.Code);
        }
        if (c.AdditionalMinutes == null) missing.Add("additional_duration");
        if ((c.EscalationMinutes == null) != (c.EscalationId == null)) missing.Add("escalation");
        return [.. missing];
    }
    public static IEnumerable<Guid> PeopleIn(WorkflowApproversContent c) => c.Steps.SelectMany(s => s.People).Concat(c.EscalationId is { } e ? [e] : []).Concat((c.Deputies ?? []).SelectMany(d => new[] { d.PrincipalId, d.DeputyId }));

    // 54.03 paragraphs 194 and 311. null: the deputy may decide now in the principal's slot. A deputy never decides on a record the deputy or the
    // principal wrote or sent, never gives a second vote in one run, and acts only inside an approved, current window for exactly this principal.
    public static string? DeputyFailure(WorkflowApproversContent approvers, Guid principal, Guid deputy, IReadOnlyCollection<Guid> writers, bool deputyDecidedInRun, DateTimeOffset now)
    {
        if (principal == deputy) return "deputy_self";
        if (writers.Contains(deputy) || writers.Contains(principal) || deputyDecidedInRun) return "separation_of_duties";
        return ActiveDeputy(approvers, principal, deputy, now) ? null : "deputy_not_effective";
    }
    public static bool ActiveDeputy(WorkflowApproversContent approvers, Guid principal, Guid deputy, DateTimeOffset now) =>
        (approvers.Deputies ?? []).Any(d => d.PrincipalId == principal && d.DeputyId == deputy && d.From <= now && now < d.Until);

    // A start that the clock change leaves out moves to the first valid minute. A repeated start is the first one, a repeated end the last one.
    private static DateTimeOffset Instant(TimeZoneInfo zone, DateOnly day, int minute, bool end)
    {
        var local = day.ToDateTime(TimeOnly.MinValue).AddMinutes(minute);
        while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
        var offset = zone.IsAmbiguousTime(local) ? (end ? zone.GetAmbiguousTimeOffsets(local).Min() : zone.GetAmbiguousTimeOffsets(local).Max()) : zone.GetUtcOffset(local);
        return new DateTimeOffset(local, offset).ToUniversalTime();
    }
    // The instant at which the given number of working minutes after the start is used up. null: the calendar has not enough working time.
    public static DateTimeOffset? Due(WorkflowCalendarContent calendar, DateTimeOffset start, int minutes)
    {
        if (minutes < 1 || calendar.TimeZone == null || !TimeZoneInfo.TryFindSystemTimeZoneById(calendar.TimeZone, out var zone)) return null;
        var days = calendar.Days.ToDictionary(d => d.Day, d => d.Spans); var holidays = calendar.Holidays.ToDictionary(h => h.Date, h => h.Spans);
        var left = TimeSpan.FromMinutes(minutes); var first = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, zone).DateTime); start = start.ToUniversalTime();
        for (var i = 0; i < MaxHorizonDays; i++)
        {
            var day = first.AddDays(i); var weekday = day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek;
            foreach (var span in (holidays.GetValueOrDefault(day) ?? days.GetValueOrDefault(weekday) ?? []).OrderBy(s => Minute(s.From, false)))
            {
                DateTimeOffset from = Instant(zone, day, Minute(span.From, false)!.Value, false), to = Instant(zone, day, Minute(span.To, true)!.Value, true);
                if (from < start) from = start;
                if (to <= from) continue;
                if (to - from >= left) return from + left;
                left -= to - from;
            }
        }
        return null;
    }
}
