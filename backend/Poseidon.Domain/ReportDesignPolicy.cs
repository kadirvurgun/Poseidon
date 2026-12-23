using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// v6 "report-builder", "saved-reports", "scheduled-reports" on top of the standard report library (55.01 RPT 01/04). A saved report is
// one active standard report as its data source with a chosen subset of its columns, a vessel and period filter and an optional
// grouping. It is always evaluated with the reader's own current rights: sharing a definition with a role shares the question,
// never data. A schedule produces a run into the owner's in-app "ready reports" box (NP-10: on the server's own schedule) and, when the owner
// asks, an e-mail to the owner's own verified address that names the report and links to it (no rows).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportDesign([property: JsonRequired] string[] Columns, Guid? VesselId, int? PeriodDays, string? GroupBy)
{ public override string ToString() => nameof(ReportDesign); }

public static class ReportDesignPolicy
{
    public const string Active = "ACTIVE", Archived = "ARCHIVED";
    public static readonly string[] States = [Active, Archived];
    public const string Daily = "DAILY", Weekly = "WEEKLY", Monthly = "MONTHLY";
    public static readonly string[] Cadences = [Daily, Weekly, Monthly];
    public const string Manual = "MANUAL", Scheduled = "SCHEDULED";
    public static readonly string[] Triggers = [Manual, Scheduled];
    public const string Ready = "READY", Refused = "REFUSED";
    public static readonly string[] RunStates = [Ready, Refused];
    // NP-10 e-mail delivery of a scheduled run (to the owner's own verified address only).
    public const string DeliveryPending = "PENDING", DeliverySent = "SENT", DeliveryFailed = "FAILED", DeliveryNotConfigured = "NOT_CONFIGURED";
    public static readonly string[] DeliveryStates = [DeliveryPending, DeliverySent, DeliveryFailed, DeliveryNotConfigured];
    public const string AddressUnavailable = "address_unavailable", Rejected = "rejected", Exhausted = "exhausted", OwnerUnavailable = "owner_unavailable";
    // The report center says what really happens to a schedule: e-mail can be sent from this server, or only the in-app box is filled.
    public const string DeliveryEmail = "EMAIL", DeliveryInAppOnly = "IN_APP_ONLY";
    public const int MaxDeliveryAttempts = 3;
    // Retry wait after a transient failure of the given attempt (1-based).
    public static TimeSpan RetryAfter(int attempt) => TimeSpan.FromMinutes(attempt <= 1 ? 5 : 30);
    // Sharing a definition with roles changes what other people see in their list: tenant configuration (config.draft).
    public const string SharePermission = CompanyRulePolicy.DraftPermission;
    public const int MaxNameLength = 120, MaxShared = 9, MaxDefinitionsPerOwner = 100, MaxSchedulesPerOwner = 20, KeptRunsPerOwner = 20,
        MaxStoredRows = 2000, MaxPeriodDays = 366, MaxDueRunsPerRequest = 5;

    public static Dictionary<string, string[]> Errors(string? name, ReportDesign? design, StandardReport? source, string[]? shared, IReadOnlyCollection<string> roleCodes)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (name == null || name.Trim().Length == 0 || name.Length > MaxNameLength || name.Any(char.IsControl)) errors["name"] = ["invalid_text"];
        if (source == null || source.DatasetState != StandardReports.Active) errors["sourceReportId"] = ["unknown_code"];
        if (design == null) { errors["design"] = ["invalid_body"]; return errors; }
        if (source != null)
        {
            if (design.Columns.Length == 0) errors["design.columns"] = ["required"];
            else if (design.Columns.Any(c => !source.Columns.Contains(c)) || design.Columns.Distinct(StringComparer.Ordinal).Count() != design.Columns.Length) errors["design.columns"] = ["unknown_code"];
            if (design.GroupBy != null && !design.Columns.Contains(design.GroupBy)) errors["design.groupBy"] = ["unknown_code"];
            if (design.PeriodDays != null && (source.PeriodField == null || design.PeriodDays is < 1 or > MaxPeriodDays)) errors["design.periodDays"] = ["out_of_range"];
            if (design.VesselId == Guid.Empty) errors["design.vesselId"] = ["invalid_value"];
            // NP-10: a company dataset (STD-10) has no vessel filter.
            else if (design.VesselId != null && !source.Filters.Contains("vesselId")) errors["design.vesselId"] = ["not_allowed"];
        }
        if (shared == null || shared.Length > MaxShared || shared.Any(r => !roleCodes.Contains(r)) || shared.Distinct(StringComparer.Ordinal).Count() != shared.Length)
            errors["sharedRoles"] = ["unknown_code"];
        return errors;
    }

    public static Dictionary<string, string[]> ScheduleErrors(string? cadence, int minuteOfDay, int? weekday, int? monthDay)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!Cadences.Contains(cadence)) errors["cadence"] = ["unknown_code"];
        if (minuteOfDay is < 0 or > 1439) errors["minuteOfDay"] = ["out_of_range"];
        if (cadence == Weekly ? weekday is not (>= 1 and <= 7) : weekday != null) errors["weekday"] = [cadence == Weekly ? "required" : "not_allowed"];
        // 1..28 so that every month has the day; no "last day" rule is invented.
        if (cadence == Monthly ? monthDay is not (>= 1 and <= 28) : monthDay != null) errors["monthDay"] = [cadence == Monthly ? "required" : "not_allowed"];
        return errors;
    }

    // First occurrence strictly after `after` (UTC). Weekday is ISO 8601 (1 = Monday).
    public static DateTimeOffset Next(string cadence, int minuteOfDay, int? weekday, int? monthDay, DateTimeOffset after)
    {
        var utc = after.ToUniversalTime();
        var day = new DateTimeOffset(utc.Year, utc.Month, utc.Day, 0, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 400; i++)
        {
            var candidate = day.AddDays(i).AddMinutes(minuteOfDay);
            if (candidate <= utc) continue;
            var iso = ((int)candidate.DayOfWeek + 6) % 7 + 1;
            if (cadence == Daily || cadence == Weekly && iso == weekday || cadence == Monthly && candidate.Day == monthDay) return candidate;
        }
        throw new ArgumentOutOfRangeException(nameof(cadence));
    }

    // NP-10 (55.01 paragraph:1178 "geçersiz sahipte PAUSED"): a schedule whose owner is no longer valid stops itself with the reason recorded;
    // the owner (or a holder of config.approve) starts it again. A schedule that keeps failing waits longer each time (5 min, 10, 20 ... at most
    // 24 h) and pauses after N consecutive failures; N is the company's REPORT_SCHEDULE_RULE (MinimumPresent), 5 when no rule is approved.
    public const string PausedOwnerUnavailable = "owner_unavailable", PausedOwnerPermission = "owner_permission_lost", PausedOwnerEmail = "owner_email_unverified",
        PausedRepeatedFailures = "repeated_failures";
    public static readonly string[] PauseReasons = [PausedOwnerUnavailable, PausedOwnerPermission, PausedOwnerEmail, PausedRepeatedFailures];
    public const int DefaultFailuresBeforePause = 5, MaxFailuresBeforePause = 20;
    public const string ResumePermission = CompanyRulePolicy.ApprovePermission;
    // The wait after the given consecutive failure (1-based): 5 minutes doubled each time, never more than a day.
    public static TimeSpan Backoff(int failures) => TimeSpan.FromMinutes(Math.Min(24 * 60, 5d * Math.Pow(2, Math.Clamp(failures, 1, 30) - 1)));
    // The company value when it is in range, otherwise the default (a rule that cannot be read never makes the limit looser or zero).
    public static int FailuresBeforePause(int? companyValue) => companyValue is >= 1 and <= MaxFailuresBeforePause ? companyValue.Value : DefaultFailuresBeforePause;
    // One more failure: the new count, when the next attempt may run, and whether the schedule pauses now.
    public static (int Failures, DateTimeOffset RetryAt, bool Pause) AfterFailure(int failures, int limit, DateTimeOffset now)
    {
        var next = Math.Max(0, failures) + 1;
        return (next, now + Backoff(next), next >= Math.Max(1, limit));
    }

    // Rows grouped by one column: the group value (UNKNOWN stays its own group, never merged into a value) and its row count.
    public static (string?[] Group, int Count)[] Group(IEnumerable<string?[]> rows, int column) =>
        [.. rows.GroupBy(r => r[column]).OrderBy(g => g.Key == null).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => (new[] { g.Key }, g.Count()))];
}

// v6 "system-branding": the tenant's display name, short mark and default appearance. No logo file (file storage is closed in UAT);
// the mark is text and the colour comes from the closed product palettes. A person's own appearance choice overrides this default.
public static class TenantBrandingPolicy
{
    public static readonly string[] Palettes = ["harbor", "emerald", "ocean", "graphite"];
    public static readonly string[] Modes = ["system", "light", "dark"];
    public const string WritePermission = CompanyRulePolicy.DraftPermission;

    public static Dictionary<string, string[]> Errors(string? displayName, string? shortName, string? palette, string? mode)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (displayName == null || displayName.Trim().Length == 0 || displayName.Length > 80 || displayName.Any(char.IsControl)) errors["displayName"] = ["invalid_text"];
        if (shortName == null || shortName.Length is < 1 or > 4 || !shortName.All(char.IsLetterOrDigit)) errors["shortName"] = ["invalid_text"];
        if (!Palettes.Contains(palette)) errors["palette"] = ["unknown_code"];
        if (!Modes.Contains(mode)) errors["mode"] = ["unknown_code"];
        return errors;
    }
}
