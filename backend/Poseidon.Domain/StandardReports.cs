using System.Globalization;
using System.Text;

namespace Poseidon.Domain;

// SCREENS-REPORTS, 55.01 paragraph:1184-1185 "Hazır raporların başlangıç seti". STD-01, STD-02 and STD-05 read existing
// owning records. Every other template stays DATASET_NOT_ACTIVE: an empty result is never shown as success.
public sealed record StandardReport(string Id, string DatasetState, string[] Columns, string[] Filters, string? PeriodField, int? DefaultPeriodDays,
    string[] RequiredPermissions, string OwnerModule, string Source);

public static class StandardReports
{
    public const string Active = "ACTIVE", NotActive = "DATASET_NOT_ACTIVE";
    public const string FleetInventory = "STD-01", CertificateDates = "STD-02", SafetyActions = "STD-05";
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
        Inactive("STD-03"), Inactive("STD-04"),
        new(SafetyActions, Active, ["vesselCode", "vesselName", "eventNo", "action", "actionKind", "dueDate", "dueState"],
            ["vesselId", "from", "to"], "dueDate", null, ["directory.read", "hse.safety_event.read"], "61.01 safety actions", "55.01/paragraph:1185"),
        Inactive("STD-06"), Inactive("STD-07"), Inactive("STD-08"), Inactive("STD-09"), Inactive("STD-10"),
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
}
