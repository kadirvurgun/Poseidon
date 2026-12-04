using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Poseidon.Domain;

// One source record: the declared paths with their state. Mismatch: a path that holds another type than the mapping declares.
public sealed record SourceRecord(MappingSampleValue[] Values, string[] Mismatch) { public override string ToString() => nameof(SourceRecord); }
// Codes are closed ("target field:CODE" or "CODE"); they never carry a value of the source.
public sealed record StagedRowResult(int Number, string Outcome, string[] Codes);
public sealed record StagedResult(string? Failure, ImportTable Table, StagedRowResult[] Rows) { public override string ToString() => nameof(StagedResult); }

// 63.02 §9-14 and §18: what one run of an approved connector may become. A received answer is never business data: a person reviews the staged
// rows and the owner module's own commands write them. Nothing here reads a clock, a network or a store.
public static class IntegrationRuntime
{
    public const string RunRead = "integration.run.read", RunStart = "integration.run.start", RunReview = "integration.run.review", Activate = "integration.run.activate";
    public const string Active = "ACTIVE", Paused = "PAUSED", Ended = "ENDED", NotActive = "NOT_ACTIVE";
    public static readonly string[] ActivationStates = [Active, Paused, Ended], ActivationActions = ["PAUSE", "RESUME", "END"];
    public const string Queued = "QUEUED", Running = "RUNNING", RetryWait = "RETRY_WAIT", Staged = "STAGED", Prepared = "PREPARED", Unknown = "UNKNOWN",
        Checked = "CHECKED", Unchanged = "UNCHANGED", Accepted = "ACCEPTED", Rejected = "REJECTED", Released = "RELEASED", Delivered = "DELIVERED", DeadLetter = "DEAD_LETTER", Cancelled = "CANCELLED", Closed = "CLOSED";
    // At most one open run for an activation, so a newer answer never overtakes one that a person is still looking at.
    public static readonly string[] OpenStates = [Queued, Running, RetryWait, Staged, Prepared, Unknown];
    public static readonly string[] RunStates = [.. OpenStates, Checked, Unchanged, Accepted, Rejected, Released, Delivered, DeadLetter, Cancelled, Closed];
    public static readonly string[] Triggers = ["MANUAL", "SCHEDULE", "FILE", "REPLAY"], Decisions = ["ACCEPT", "REJECT"], ExportDomains = ["vessel", "equipment"];
    // Transport codes of the adapter, then codes of the content.
    public static readonly string[] ErrorCodes = ["ADDRESS_NOT_RESOLVED", "ADDRESS_NOT_PUBLIC", "CONNECTION_FAILED", "TLS_FAILED", "TIMEOUT", "REDIRECT_REFUSED", "ACCESS_REFUSED", "REQUEST_REFUSED", "SOURCE_UNAVAILABLE", "ANSWER_TOO_LARGE", "ANSWER_TYPE_INVALID",
        "SECRET_UNAVAILABLE", "NOT_CONFIGURED", "ACTIVATOR_UNAVAILABLE", "LEASE_LOST", "RESULT_UNKNOWN", "SOURCE_INVALID", "SOURCE_EMPTY", "SOURCE_TOO_LARGE", "MAPPING_STOPPED", "MAPPING_LIMIT_EXCEEDED", "NO_USABLE_ROW", "PROTECTED_STORAGE_UNAVAILABLE"];
    public static readonly string[] HealthStates = ["UNKNOWN", "HEALTHY", "DEGRADED", "UNAVAILABLE", "STALE", "BLOCKED"];
    public const int MaxBytes = 1024 * 1024, MaxRecords = ImportWorkbook.MaxRows, MaxExport = 1000, MaxAttempts = 4;
    private static readonly int[] Backoff = [1, 5, 15];
    // null: no further automatic attempt.
    public static TimeSpan? RetryAfter(int attempts) => attempts >= 1 && attempts < MaxAttempts ? TimeSpan.FromMinutes(Backoff[attempts - 1]) : null;

    // The same list for the screen, for the activation and before every dispatch. approved: the approved text, or null.
    public static string[] Blockers(ConnectorContent? approved, bool allowListConfigured, bool endpointListed, bool tokenAddress, bool secretAvailable, bool mappingApproved, bool worker)
    {
        if (approved == null) return ["approved_version"];
        var found = new List<string>();
        if (approved.ConnectorType == "PUSH_WEBHOOK") found.Add("webhook_receiver");
        if (approved.Protocol == IntegrationPolicy.HttpsJson)
        {
            if (!allowListConfigured) found.Add("endpoint_allow_list"); else if (!endpointListed) found.Add("endpoint_not_listed");
            if (approved.AuthType == "OAUTH2_CLIENT" && endpointListed && !tokenAddress) found.Add("token_address");
            if (!secretAvailable) found.Add("secret_broker");
            if (!worker) found.Add("worker");
        }
        if (approved.Direction == "INBOUND" && !mappingApproved) found.Add("approved_mapping");
        return [.. found];
    }

    // ---- Reading a source --------------------------------------------------------------
    // The document is one list of objects, or one object with the list in "items". Duplicate names, deep nesting and other shapes are refused.
    public static (SourceRecord[]? Records, string? Failure) ReadJson(ReadOnlyMemory<byte> bytes, MappingContent mapping)
    {
        if (bytes.Length > MaxBytes) return (null, "SOURCE_TOO_LARGE");
        try
        {
            using var document = JsonDocument.Parse(bytes, new() { MaxDepth = 16, AllowDuplicateProperties = false }); var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("items", out var items)) root = items;
            if (root.ValueKind != JsonValueKind.Array) return (null, "SOURCE_INVALID");
            if (root.GetArrayLength() == 0) return (null, "SOURCE_EMPTY");
            if (root.GetArrayLength() > MaxRecords) return (null, "SOURCE_TOO_LARGE");
            return root.EnumerateArray().Any(x => x.ValueKind != JsonValueKind.Object) ? (null, "SOURCE_INVALID") : ([.. root.EnumerateArray().Select(x => One(x, mapping))], null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return (null, "SOURCE_INVALID"); }

        static SourceRecord One(JsonElement item, MappingContent mapping)
        {
            var values = new List<MappingSampleValue>(); var mismatch = new List<string>();
            foreach (var f in mapping.SourceFields)
            {
                var at = item; var found = true;
                foreach (var name in f.Path.Split('/').Skip(1)) if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(name, out at)) { found = false; break; }
                if (!found) { values.Add(new(f.Path, "MISSING", null)); continue; }
                if (at.ValueKind == JsonValueKind.Null) { values.Add(new(f.Path, "NULL", null)); continue; }
                // No silent conversion between types: a number where a text is declared is a difference a person has to see.
                string? value = (f.Type, at.ValueKind) switch
                {
                    ("STRING" or "DATE", JsonValueKind.String) => at.GetString(), ("INT64", JsonValueKind.Number) => at.GetRawText(),
                    ("BOOLEAN", JsonValueKind.True) => "true", ("BOOLEAN", JsonValueKind.False) => "false", _ => null
                };
                if (value == null || value.Length > IntegrationPolicy.MaxOutput) { mismatch.Add(f.Path); values.Add(new(f.Path, "NULL", null)); }
                else values.Add(new(f.Path, "VALUE", value));
            }
            return new([.. values], [.. mismatch]);
        }
    }
    // A sheet has one header row; the header "name" is the path "/name". An empty cell is an empty value, never a missing field.
    public static (SourceRecord[]? Records, string? Failure) ReadTable(ImportTable table, MappingContent mapping) => table.Rows.Length == 0 ? (null, "SOURCE_EMPTY") : table.Headers.Distinct(StringComparer.Ordinal).Count() != table.Headers.Length ? (null, "SOURCE_INVALID") :
        ([.. table.Rows.Select(cells => new SourceRecord([.. mapping.SourceFields.Select(f =>
        {
            var column = Array.IndexOf(table.Headers, f.Path[1..]);
            return column < 0 ? new MappingSampleValue(f.Path, "MISSING", null) : cells[column] == "" ? new(f.Path, "NULL", null) : new(f.Path, "VALUE", cells[column]);
        })], []))], null);

    // Runs the approved mapping over all records. Only rows without any finding are staged; the others are listed with closed codes.
    public static StagedResult Map(MappingContent mapping, ImportTemplateDefinition target, SourceRecord[] records)
    {
        var headers = mapping.Entries.Select(e => e.TargetField).ToArray(); var empty = new ImportTable(headers, []);
        if (headers.Length > ImportWorkbook.MaxColumns || records.Length > MaxRecords) return new("MAPPING_LIMIT_EXCEEDED", empty, []);
        var runs = records.Select(r => IntegrationPolicy.Run(mapping, target, r.Values)).ToArray();
        string Identity(SourceRecord r) => string.Join('\u001f', mapping.IdentityPaths.Select(p => r.Values.SingleOrDefault(v => v.Path == p)?.Value ?? ""));
        var repeated = records.GroupBy(Identity, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // A field that some records carry and others do not would clear the stored value of the others, so those records are not staged.
        var partly = headers.Where((_, i) => runs.Any(r => r.Results[i].State == "MISSING") && runs.Any(r => r.Results[i].State is "VALUE" or "NULL")).ToHashSet(StringComparer.Ordinal);
        var rows = new List<StagedRowResult>(); var cells = new List<string[]>();
        for (var n = 0; n < records.Length; n++)
        {
            var run = runs[n]; var codes = run.Codes.Concat(run.Results.Where(r => r.Code != null).Select(r => r.TargetField + ":" + r.Code)).ToList(); var outcome = run.Outcome;
            foreach (var path in records[n].Mismatch) codes.Add("SOURCE_TYPE_INVALID");
            if (repeated.Contains(Identity(records[n])) && !run.Codes.Contains("IDENTITY_MISSING")) codes.Add("IDENTITY_REPEATED");
            codes.AddRange(run.Results.Where(r => r.State == "MISSING" && partly.Contains(r.TargetField)).Select(r => r.TargetField + ":FIELD_PARTLY_MISSING"));
            if (codes.Count > 0 && outcome == "MAPPED") outcome = "REJECT_ROW";
            rows.Add(new(n + 1, outcome, [.. codes.Distinct()])); if (outcome == "MAPPED") cells.Add([.. run.Results.Select(r => r.Value ?? "")]);
        }
        if (rows.Any(r => r.Outcome == "STOP_RUN")) return new("MAPPING_STOPPED", empty, [.. rows]);
        // A field that no record carries stays out of the staged result: the stored value is not touched.
        var used = headers.Select((_, i) => i).Where(i => runs.Any(r => r.Results[i].State != "MISSING")).ToArray();
        return new(cells.Count == 0 ? "NO_USABLE_ROW" : null, new([.. used.Select(i => headers[i])], [.. cells.Select(c => used.Select(i => c[i]).ToArray())]), [.. rows]);
    }

    // ---- Health (§18) ------------------------------------------------------------------
    // Only finished attempts of real runs count. No attempt is UNKNOWN, an old success is STALE, and no state says that the source is complete.
    public static string Health(bool blocked, string? lastState, DateTimeOffset? lastAttempt, int? intervalSeconds, DateTimeOffset now) => blocked ? "BLOCKED" : lastState == null || lastAttempt is not { } at ? "UNKNOWN" :
        lastState is DeadLetter or Unknown ? "UNAVAILABLE" : lastState is RetryWait or Running ? "DEGRADED" : now - at > TimeSpan.FromSeconds(Math.Max(86400, 2 * (intervalSeconds ?? 0))) ? "STALE" : "HEALTHY";
    public static string Worst(IEnumerable<string> states) { string[] order = ["BLOCKED", "UNAVAILABLE", "STALE", "DEGRADED", "UNKNOWN", "HEALTHY"]; return states.OrderBy(s => Array.IndexOf(order, s)).FirstOrDefault() ?? "UNKNOWN"; }
}

// 63.02 §5: an address is used only if every result of its name is a public unicast address. Private networks, the machine itself, cloud
// metadata and every transition range that can carry one of them are refused; there is no exception list.
public static class PublicAddress
{
    private static readonly IPNetwork[] Refused4 = [.. new[] { "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24", "192.88.99.0/24", "192.168.0.0/16",
        "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4" }.Select(x => IPNetwork.Parse(x))];
    private static readonly IPNetwork Global6 = IPNetwork.Parse("2000::/3");
    private static readonly IPNetwork[] Refused6 = [.. new[] { "2001::/23", "2001:db8::/32", "2002::/16", "3fff::/20" }.Select(x => IPNetwork.Parse(x))];
    public static bool Is(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => !Refused4.Any(n => n.Contains(address)),
            AddressFamily.InterNetworkV6 => address.ScopeId == 0 && Global6.Contains(address) && !Refused6.Any(n => n.Contains(address)),
            _ => false
        };
    }
}
