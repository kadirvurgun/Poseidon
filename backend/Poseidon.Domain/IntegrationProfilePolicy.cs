using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// UXF-05 (user feedback 21.12.2026, docs/tasks/ux-feedback-20261221.md): "Entegrasyon profili". One named connection of a company to an outside
// system that an integration administrator keeps in a grid: type, direction, address, how it signs in (only the NAME of an operator secret entry,
// never a value), which events it carries, when, and its state (Taslak / Etkin / Pasif). It sits next to the reviewed 63.02 connector catalog
// (IntegrationPolicy): a profile may point to an approved catalog connector (for example an ERP mapping of NP-08), but it is no approval of one.
// A draft may be incomplete (POL-DEFAULT-01); switching it on lists what is missing and needs a successful connection test of the same revision.
public sealed record IntegrationProfileInput(string? Name, Guid? CompanyId, string? ConnectorType, string? Direction, string? EndpointUrl, string? AuthType,
    string? SecretId, string? SecretVersion, string[]? Events, string? Schedule, Guid? CatalogConnectorId, string? Notes, string? ErpSystem = null)
{ public override string ToString() => nameof(IntegrationProfileInput); }

public static partial class IntegrationProfilePolicy
{
    public const string Draft = "DRAFT", Enabled = "ENABLED", Disabled = "DISABLED";
    public static readonly string[] Statuses = [Draft, Enabled, Disabled];
    public const string Webhook = "WEBHOOK_OUT", RestApi = "REST_API", SftpCsv = "SFTP_CSV", Email = "EMAIL", Erp = "ERP";
    public static readonly string[] ConnectorTypes = [Webhook, RestApi, SftpCsv, Email, Erp];
    public const string Outbound = "OUTBOUND", Inbound = "INBOUND";
    public static readonly string[] Directions = [Outbound, Inbound];
    public const string NoAuth = "NONE", Bearer = "BEARER_TOKEN", Basic = "BASIC", Hmac = "HMAC_SIGNATURE";
    public static readonly string[] AuthTypes = [NoAuth, Bearer, Basic, Hmac];
    public const string OnEvent = "ON_EVENT";
    public static readonly string[] Schedules = [OnEvent, "HOURLY", "DAILY", "MANUAL"];
    public const string RunFinished = "INTEGRATION_RUN_FINISHED", ProfileTest = "PROFILE_TEST";
    // The event catalogue a profile can carry. Delivered: the server sends it today (IntegrationProfileDeliveryWorker). The others can be chosen
    // and are shown as "not sent yet"; their delivery comes with the module that owns the record (NP-03, NP-08, NP-12, NP-13).
    public static readonly (string Code, bool Delivered)[] Events =
    [
        (RunFinished, true), ("CERTIFICATE_EXPIRING", false), ("WORK_ORDER_COMPLETED", false), ("SAFETY_EVENT_REPORTED", false),
        ("PURCHASE_ORDER_APPROVED", false), ("INVOICE_APPROVED", false),
    ];
    public static readonly string[] SortKeys = ["name", "connectorType", "direction", "status", "lastTestAt", "updatedAt"];
    public const string TestOk = "OK", TestFailed = "FAILED";
    // Closed result codes of a connection test or a delivery: never a message of the platform or of the other side.
    public static readonly string[] ResultCodes = ["NOT_CONFIGURED", "SECRET_UNAVAILABLE", "ADDRESS_NOT_RESOLVED", "ADDRESS_NOT_PUBLIC", "CONNECTION_FAILED", "TLS_FAILED",
        "TIMEOUT", "REDIRECT_REFUSED", "ACCESS_REFUSED", "REQUEST_REFUSED", "SOURCE_UNAVAILABLE", "TEST_NOT_SUPPORTED", "ENDPOINT_INVALID", EndpointNotListed];
    public const string EndpointNotListed = "ENDPOINT_NOT_ALLOWED", EndpointNotAllowed = "endpoint_not_allowed";
    public const string Pending = "PENDING", Delivered = "DELIVERED", Failed = "FAILED";
    public static readonly string[] DeliveryStates = [Pending, Delivered, Failed];
    public const int MaxAttempts = 5;
    // Audit result codes of the profile commands (SecurityEventCodes.Results).
    public static readonly string[] AuditCodes = ["profile_enabled", "duplicate_name", "profile_incomplete", "profile_test_required", "test_too_frequent", "test_not_supported", "connector_unavailable", EndpointNotAllowed];

    public static bool IsStatus(string? v) => v != null && Statuses.Contains(v);
    public static bool IsConnectorType(string? v) => v != null && ConnectorTypes.Contains(v);
    public static bool IsDirection(string? v) => v != null && Directions.Contains(v);
    public static bool IsEvent(string? v) => v != null && Events.Any(e => e.Code == v);
    public static bool IsDeliveredEvent(string? v) => v != null && Events.Any(e => e.Code == v && e.Delivered);
    public static bool Http(string? type) => type is Webhook or RestApi or Erp;

    [GeneratedRegex(@"\A[A-Za-z0-9._%+-]{1,64}@[A-Za-z0-9-]{1,63}(\.[A-Za-z0-9-]{1,63})+\z", RegexOptions.CultureInvariant)] private static partial Regex MailPattern();

    // The address in its stored form, or null when the text is no address of the kind. HTTP kinds: https, a DNS name that is not local to a
    // machine or network, no user, query or fragment (EndpointAddress). The server checks every resolved address again at each connection.
    public static string? Endpoint(string? type, string? value)
    {
        if (value is not { Length: > 0 and <= 2048 } || SecretText.Looks(value)) return null;
        value = value.Trim();
        if (Http(type)) return EndpointAddress.Canonical(value);
        if (type == SftpCsv)
        {
            if (!value.StartsWith("sftp://", StringComparison.Ordinal) || value.Any(c => c <= ' ' || c is '@' or '?' or '#' or '\\') || !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.HostNameType != UriHostNameType.Dns) return null;
            return EndpointAddress.Canonical("https://" + value["sftp://".Length..]) is { } https ? "sftp://" + https["https://".Length..] : null;
        }
        return type == Email && MailPattern().IsMatch(value) ? value.ToLowerInvariant() : null;
    }

    public static Dictionary<string, string[]> Validate(IntegrationProfileInput i, uint? expectedVersion, bool update)
    {
        var e = new Dictionary<string, string[]>();
        void Add(string field, string code) { if (!e.ContainsKey(field)) e[field] = [code]; }
        if (update && expectedVersion is null or 0) Add("expectedVersion", "required");
        var name = i.Name?.Trim();
        if (string.IsNullOrEmpty(name)) Add("name", "required"); else if (name.Length is < 2 or > 120) Add("name", "length"); else if (SecretText.Looks(name)) Add("name", "secret_material_not_allowed");
        if (i.CompanyId is null || i.CompanyId == Guid.Empty) Add("companyId", "required");
        if (!IsConnectorType(i.ConnectorType)) Add("connectorType", i.ConnectorType == null ? "required" : "invalid");
        if (!IsDirection(i.Direction)) Add("direction", i.Direction == null ? "required" : "invalid");
        else if (i.Direction == Inbound && i.ConnectorType is Webhook or Email) Add("direction", "invalid");
        if (!string.IsNullOrWhiteSpace(i.EndpointUrl))
        {
            if (i.EndpointUrl.Length > 2048) Add("endpointUrl", "length");
            else if (SecretText.Looks(i.EndpointUrl)) Add("endpointUrl", "secret_material_not_allowed");
            else if (IsConnectorType(i.ConnectorType) && Endpoint(i.ConnectorType, i.EndpointUrl) == null) Add("endpointUrl", "invalid");
        }
        if (i.AuthType == null || !AuthTypes.Contains(i.AuthType)) Add("authType", i.AuthType == null ? "required" : "invalid");
        else if (i.AuthType == Hmac && i.ConnectorType != Webhook) Add("authType", "invalid");
        var hasSecret = !string.IsNullOrWhiteSpace(i.SecretId) || !string.IsNullOrWhiteSpace(i.SecretVersion);
        if (hasSecret)
        {
            if (i.AuthType == NoAuth) Add("secretId", "not_allowed");
            else if (string.IsNullOrWhiteSpace(i.SecretId) || string.IsNullOrWhiteSpace(i.SecretVersion)) Add(string.IsNullOrWhiteSpace(i.SecretId) ? "secretId" : "secretVersion", "required");
            // Only the name of an entry of the operator's secret store; a pasted value is refused and never returned.
            else if (!SecretText.Reference(new SecretReference(i.SecretId!.Trim(), i.SecretVersion!.Trim()))) Add("secretId", "secret_reference_invalid");
        }
        var events = i.Events ?? [];
        if (events.Length > 20 || events.Distinct(StringComparer.Ordinal).Count() != events.Length || events.Any(x => !IsEvent(x))) Add("events", "invalid");
        else if (events.Length > 0 && i.Direction == Inbound) Add("events", "not_allowed");
        if (i.Schedule != null && !Schedules.Contains(i.Schedule)) Add("schedule", "invalid");
        if (i.CatalogConnectorId == Guid.Empty) Add("catalogConnectorId", "invalid");
        if (i.Notes is { Length: > 1000 }) Add("notes", "length"); else if (SecretText.Looks(i.Notes)) Add("notes", "secret_material_not_allowed");
        // NP-08: the ERP mapping template a profile follows; only for the ERP connector type. A draft may leave it empty (named in Missing).
        if (i.ErpSystem != null)
        {
            if (!ErpMappingTemplates.IsCode(i.ErpSystem)) Add("erpSystem", "invalid");
            else if (i.ConnectorType != Erp) Add("erpSystem", "not_allowed");
        }
        return e;
    }

    public static Dictionary<string, string[]> ValidateStatus(string? status, uint? expectedVersion)
    {
        var e = new Dictionary<string, string[]>();
        if (!IsStatus(status) || status == Draft) e["status"] = ["invalid"];
        if (expectedVersion is null or 0) e["expectedVersion"] = ["required"];
        return e;
    }

    // What a profile still needs before it is switched on. Never a default: an empty field stays empty and is named here.
    public static string[] Missing(string connectorType, string direction, string? endpoint, string authType, string? secretId, string[] events, string? schedule, string? erpSystem = null)
    {
        var missing = new List<string>();
        if (connectorType == Erp && erpSystem == null) missing.Add("erpSystem");
        if (endpoint == null) missing.Add("endpointUrl");
        if (authType != NoAuth && secretId == null) missing.Add("secret");
        if (schedule == null) missing.Add("schedule");
        if (direction == Outbound && schedule == OnEvent && events.Length == 0) missing.Add("events");
        return [.. missing];
    }

    // Only a profile whose connection was tested successfully in its current revision can be switched on.
    public static string? EnableRefusal(string[] missing, string? lastOutcome, long? lastTestRevision, long revision) =>
        missing.Length > 0 ? "profile_incomplete" : lastOutcome != TestOk || lastTestRevision != revision ? "profile_test_required" : null;

    // 63.02 §5 (QA PR #82): a stored secret is keyed by tenant/company/entry, not by host, so a person who can type an address could send it anywhere.
    // An address is therefore "listed" only when it is an operator allow-list entry of the profile's company (Integration:EndpointPolicies, canonical
    // https base address) or lies below one ("https://erp.example.com/api" covers "https://erp.example.com/api/poseidon", never "…/api2").
    public static bool Listed(string? endpoint, IEnumerable<string> allowed) => endpoint != null && EndpointAddress.Canonical(endpoint) == endpoint &&
        allowed.Any(a => endpoint == a || endpoint.StartsWith(a + "/", StringComparison.Ordinal));
    // A test or delivery that signs in (any sign-in other than NONE) goes only to a listed address. A test without sign-in carries no secret and may
    // reach any public https address (the transport's SSRF guard stays).
    public static string? CallRefusal(string authType, bool listed) => authType != NoAuth && !listed ? EndpointNotAllowed : null;
    // Switching on makes the server call the address on its own for every event, so every HTTP profile needs a listed address, signed in or not.
    public static string? EnableAddressRefusal(string connectorType, bool listed) => Http(connectorType) && !listed ? EndpointNotAllowed : null;

    // An enabled profile is switched off (Pasifleştir) before it is changed or deleted; a draft or a switched-off profile can go.
    public static bool CanEdit(string status) => status != Enabled;
    public static bool CanDelete(string status) => status != Enabled;
    public static bool Testable(string connectorType) => Http(connectorType);

    // 1, 5, 30 minutes, 2 and 6 hours; after MaxAttempts a delivery stays FAILED and is visible on the Olaylar tab.
    public static TimeSpan Backoff(int attempts) => attempts switch { <= 1 => TimeSpan.FromMinutes(1), 2 => TimeSpan.FromMinutes(5), 3 => TimeSpan.FromMinutes(30), 4 => TimeSpan.FromHours(2), _ => TimeSpan.FromHours(6) };
}
