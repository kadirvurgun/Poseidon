using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugRequestInputs(string? CustomerRef = null, string? AssistedVessel = null,
    string? AssistedVesselImo = null, string? JobType = null, DateTimeOffset? RequestedStart = null,
    DateTimeOffset? RequestedEnd = null, string? OperationArea = null, string? PickupPoint = null,
    string? DestinationPoint = null, string? RequiredBollardPull = null, int? RequiredTugCount = null,
    string? SpecialRequirements = null, string? Priority = null, Guid? RequestOwner = null, string? Notes = null, string? RequestSource = null);

// 14.02 rows1916..1931. Bounds are transport/storage limits, not legal/BP thresholds.
public static class TugRequestPolicy
{
    public const string SourceVersion = "poseidon-v46.3-20261030/14.02/1914-1931/TUG-FOUNDATION-01";
    public static readonly string[] RequestSources = ["Customer", "Agent", "Internal", "Contract", "Emergency"];
    public static readonly string[] JobTypes = ["Harbour Towage", "Escort", "Berthing Assist", "Unberthing Assist", "Standby", "Emergency Towage", "Sea Towage"];
    public static readonly string[] Priorities = ["Normal", "High", "Critical", "Emergency"];
    public static bool TryBp(string? text, out decimal? value)
    {
        value = null;
        if (text == null) return true;
        if (!Regex.IsMatch(text, @"\A(0|[1-9][0-9]{0,7})(\.[0-9]{1,2})?\z", RegexOptions.CultureInvariant)) return false;
        value = decimal.Parse(text, CultureInfo.InvariantCulture); return true;
    }
    // PostgreSQL timestamptz stores microseconds. Stored/serialized request instants are canonicalized
    // to that precision so a revision body is identical whether built from a command or a reloaded row.
    public static DateTimeOffset? StoragePrecision(DateTimeOffset? value) =>
        value is { } t ? new DateTimeOffset(t.Ticks - t.Ticks % 10, t.Offset) : null;
    public static string[] Invalid(TugRequestInputs x)
    {
        var errors = new List<string>();
        foreach (var (key, value, max) in new (string, string?, int)[] {
            ("customer_ref", x.CustomerRef, 200), ("assisted_vessel", x.AssistedVessel, 200),
            ("operation_area", x.OperationArea, 200), ("pickup_point", x.PickupPoint, 200),
            ("destination_point", x.DestinationPoint, 200), ("special_requirements", x.SpecialRequirements, 2000), ("notes", x.Notes, 2000) })
            // 14.02 rows1927/1931 explicitly declare textarea/text. Keep line
            // breaks in narrative drafts; short identifiers remain single-line.
            if (value != null && (value.Length > max || value.Any(c => char.IsControl(c) &&
                    (!(key is "special_requirements" or "notes") || c is not ('\r' or '\n' or '\t'))) || string.IsNullOrWhiteSpace(value))) errors.Add(key);
        if (x.RequestSource != null && !RequestSources.Contains(x.RequestSource)) errors.Add("request_source");
        if (x.JobType != null && !JobTypes.Contains(x.JobType)) errors.Add("job_type");
        if (x.Priority != null && !Priorities.Contains(x.Priority)) errors.Add("priority");
        if (x.RequestOwner == Guid.Empty) errors.Add("request_owner");
        if (x.RequiredTugCount is < 1 or > 1000) errors.Add("required_tug_count");
        if (!TryBp(x.RequiredBollardPull, out _)) errors.Add("required_bollard_pull");
        if (x.AssistedVesselImo != null && !ValidImo(x.AssistedVesselImo)) errors.Add("assisted_vessel_imo");
        if (x.RequestedStart?.Offset != null && x.RequestedStart.Value.Offset != TimeSpan.Zero ||
            x.RequestedEnd?.Offset != null && x.RequestedEnd.Value.Offset != TimeSpan.Zero) errors.Add("time_offset");
        if (TugPlanningWindowPolicy.Assess(new(x.RequestedStart, x.RequestedEnd)) == TugPlanningWindowState.InvalidOrder) errors.Add("requested_end");
        return errors.ToArray();
    }
    // U-14: field path (request body path) + stable code per rejected input, so the form can mark the field itself.
    public static Dictionary<string, string[]> FieldErrors(TugRequestInputs x) => Invalid(x).Select(key => key switch
    {
        "requested_end" => ("inputs.requestedEnd", "end_before_start"),
        "time_offset" => (x.RequestedStart is { } s && s.Offset != TimeSpan.Zero ? "inputs.requestedStart" : "inputs.requestedEnd", "utc_offset_required"),
        "required_tug_count" => ("inputs.requiredTugCount", "out_of_range"),
        "required_bollard_pull" => ("inputs.requiredBollardPull", "invalid_number"),
        "assisted_vessel_imo" => ("inputs.assistedVesselImo", "invalid_imo"),
        "request_source" or "job_type" or "priority" or "request_owner" => ("inputs." + Camel(key), "unknown_code"),
        _ => ("inputs." + Camel(key), "invalid_text"),
    }).GroupBy(e => e.Item1, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Select(e => e.Item2).Distinct().ToArray(), StringComparer.Ordinal);
    private static string Camel(string snake)
    {
        var parts = snake.Split('_');
        return parts[0] + string.Concat(parts.Skip(1).Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    }
    public static bool ValidImo(string text) => text.Length == 7 && Regex.IsMatch(text, @"\A[0-9]{7}\z", RegexOptions.CultureInvariant) &&
        Enumerable.Range(0, 6).Sum(i => (text[i] - '0') * (7 - i)) % 10 == text[6] - '0';
    public static string[] Missing(TugRequestInputs x) => new (string Key, bool Missing)[] {
        ("request_source", x.RequestSource == null), ("assisted_vessel", x.AssistedVessel == null), ("job_type", x.JobType == null),
        ("requested_start", x.RequestedStart == null), ("operation_area", x.OperationArea == null),
        ("required_tug_count", x.RequiredTugCount == null), ("priority", x.Priority == null), ("request_owner", x.RequestOwner == null)
    }.Where(x => x.Missing).Select(x => x.Key).ToArray();
}
