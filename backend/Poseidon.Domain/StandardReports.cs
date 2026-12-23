using System.Globalization;
using System.Text;

namespace Poseidon.Domain;

// SCREENS-REPORTS, 55.01 paragraph:1184-1185 "Hazır raporların başlangıç seti". STD-01, STD-02 and STD-05 read existing
// owning records; NP-10 adds STD-04, 06, 07, 08, 09 and 10 over their owning modules. STD-03 stays DATASET_NOT_ACTIVE (no owning
// record holds "eksik neden" per target object; docs/phases/NP-10.md): an empty result is never shown as success.
public sealed record StandardReport(string Id, string DatasetState, string[] Columns, string[] Filters, string? PeriodField, int? DefaultPeriodDays,
    string[] RequiredPermissions, string OwnerModule, string Source);

public static class StandardReports
{
    public const string Active = "ACTIVE", NotActive = "DATASET_NOT_ACTIVE";
    public const string FleetInventory = "STD-01", CertificateDates = "STD-02", SafetyActions = "STD-05";
    // NP-10 (55.01 paragraph:1185).
    public const string PmsDue = "STD-04", CrewCredentials = "STD-06", TrainingObligations = "STD-07", TugUtilization = "STD-08", Downtime = "STD-09", ManagementReview = "STD-10";
    // A training item of the office (no vessel) is listed with this code in the vessel column; it is no unknown vessel.
    public const string Shore = "SHORE";
    public const int DueSoonDays = 30;
    // 55.01: an export right is separate from the read right. Reading a report needs only its dataset's read permissions.
    public const string ExportPermission = "reporting.run.export";
    public const int PageSize = 50; // 55.01 paragraph:1151 default page
    public const int MaxRows = 10_000; // 55.01 paragraph:997 default bound; above it the report is refused (422), never truncated

    public static readonly StandardReport[] All =
    [
        new(FleetInventory, Active, ["vesselCode", "vesselName", "company", "vesselKind", "imo", "shipType", "flag", "administrativeState"], ["vesselId"], null, null,
            ["directory.read"], "59.01 directory and regulatory profile", "55.01/paragraph:1184"),
        new(CertificateDates, Active, ["vesselCode", "vesselName", "certificate", "certificateNumber", "issueDate", "expiryDate", "dateState", "verification"],
            ["vesselId", "from", "to"], "expiryDate", 30, ["directory.read", "certificate.read"], "14.02 vessel certificates", "55.01/paragraph:1184"),
        Inactive("STD-03"),
        new(PmsDue, Active, ["vesselCode", "vesselName", "job", "dueState", "dueDate", "dueMeter", "criticality", "postponement", "observation"],
            ["vesselId", "from", "to"], "dueDate", null, ["directory.read", "maintenance.read", "equipment.read"], "06.01 PMS plans (MaintenanceCurrentReader)", "55.01/paragraph:1185"),
        new(SafetyActions, Active, ["vesselCode", "vesselName", "eventNo", "action", "actionKind", "dueDate", "dueState"],
            ["vesselId", "from", "to"], "dueDate", null, ["directory.read", "hse.safety_event.read"], "61.01 safety actions", "55.01/paragraph:1185"),
        new(CrewCredentials, Active, ["vesselCode", "vesselName", "assignmentFrom", "assignmentTo", "certificate", "expiryDate", "endorsementExpiry", "dueState", "verification"],
            ["vesselId", "from", "to"], "expiryDate", null, ["directory.read", "crew.read", "crew.certificate.read", "crew.identity.read"], "15.01 crew credentials and assignments", "55.01/paragraph:1185"),
        new(TrainingObligations, Active, ["vesselCode", "vesselName", "training", "requirement", "dueDate", "plannedDate", "state", "completedOn", "verification", "dueState"],
            ["vesselId", "from", "to"], "dueDate", null, ["directory.read", "training.read"], "HR training plan (HrTrainingPlanPolicy)", "55.01/paragraph:1185"),
        new(TugUtilization, Active, ["vesselCode", "vesselName", "jobNumber", "jobType", "state", "startedAt", "endedAt", "durationMinutes", "verification"],
            ["vesselId", "from", "to"], "startedAt", null, ["directory.read", "mode.tug", "tug.read"], "18.01 towage executions (TowageExecutionPolicy)", "55.01/paragraph:1185"),
        new(Downtime, Active, ["vesselCode", "vesselName", "downtimeType", "startedAt", "endedAt", "declaredMinutes", "durationMinutes", "lossOfHire", "closureState"],
            ["vesselId", "from", "to"], "startedAt", null, ["directory.read", "operations.downtime.read"], "DEV-102 operational downtime (DowntimePolicy)", "55.01/paragraph:1185"),
        new(ManagementReview, Active, ["company", "reviewNo", "kind", "periodFrom", "periodTo", "state", "meetings", "decisions", "commitments"],
            ["from", "to"], "periodTo", null, ["directory.read", "governance.read"], "63.04 management review (ManagementReviewPolicy)", "55.01/paragraph:1185"),
    ];
    private static StandardReport Inactive(string id) => new(id, NotActive, [], [], null, null, ["directory.read"], "55.01", id == "STD-03" ? "55.01/paragraph:1184" : "55.01/paragraph:1185");

    public static StandardReport? Find(string? id) => All.SingleOrDefault(r => r.Id == id);
    public static bool Permits(StandardReport report, IReadOnlyCollection<string> permissions) => report.RequiredPermissions.All(p => permissions.Contains(p, StringComparer.Ordinal));

    // RFC 4180 quoting; a cell that a spreadsheet would evaluate (= + - @ or a control character) is prefixed with an
    // apostrophe (55.01 paragraph:990). null is written as UNKNOWN, never as an empty or zero cell.
    public static string CsvCell(string? value)
    {
        var text = value ?? "UNKNOWN";
        if (text.Length > 0 && (text[0] is '=' or '+' or '-' or '@' || char.IsControl(text[0]))) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
    public static string Csv(IEnumerable<string> columns, IEnumerable<IReadOnlyList<string?>> rows)
    {
        var text = new StringBuilder().AppendJoin(',', columns.Select(CsvCell)).Append("\r\n");
        foreach (var row in rows) text.AppendJoin(',', row.Select(CsvCell)).Append("\r\n");
        return text.ToString();
    }
    public static string Date(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public static string Instant(DateTimeOffset value) => value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture);
    public static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    // NP-10: the date band of a due date (crew credentials): no date is REVIEW_REQUIRED, never VALID.
    public static string DateBand(DateOnly? due, DateOnly today) =>
        due is not { } d ? "REVIEW_REQUIRED" : d < today ? "EXPIRED" : d <= today.AddDays(DueSoonDays) ? "DUE" : "VALID";
    // Closed state words of an owning module as report codes ("NotVerified" -> "NOT_VERIFIED", "Technical Failure" -> "TECHNICAL_FAILURE").
    // null stays null (UNKNOWN); it never becomes a value.
    public static string? Code(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (!char.IsLetterOrDigit(c)) { if (text.Length > 0 && text[^1] != '_') text.Append('_'); continue; }
            if (char.IsUpper(c) && i > 0 && char.IsLower(value[i - 1]) && text.Length > 0 && text[^1] != '_') text.Append('_');
            text.Append(char.ToUpperInvariant(c));
        }
        return text.ToString().Trim('_') is { Length: > 0 } code ? code : null;
    }
    // Whole minutes between two recorded instants; an open or inverted interval is UNKNOWN (null), never zero.
    public static long? Minutes(DateTimeOffset? from, DateTimeOffset? to) => from is { } f && to is { } t && t >= f ? (long)Math.Floor((t - f).TotalMinutes) : null;
    // A period filter on a date that may be unknown: an unknown date is never dropped by the period (it stays listed as UNKNOWN).
    public static bool InPeriod(DateOnly? value, DateOnly? from, DateOnly? to) => value is not { } v || (from == null || v >= from) && (to == null || v <= to);
}
