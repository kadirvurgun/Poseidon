using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// 63.02 §3-7. A draft may be incomplete (POL-DEFAULT-01); submission lists what is missing. Nothing has a default answer.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SecretReference([property: JsonRequired] string SecretId, [property: JsonRequired] string VersionRef)
{ public override string ToString() => nameof(SecretReference); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConnectorSchedule([property: JsonRequired] string Mode, int? IntervalSeconds);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ConnectorContent(string? Name, string? ConnectorType, string? Direction, string? Protocol, string? AuthType, string? EndpointPolicyCode, SecretReference? SecretRef,
    [property: JsonRequired] string[] DomainCodes, ConnectorSchedule? Schedule, string? Criticality, Guid? OwnerId, string? Notes)
{ public override string ToString() => nameof(ConnectorContent); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingSourceField([property: JsonRequired] string Path, [property: JsonRequired] string Type, [property: JsonRequired] bool Stable);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingStep([property: JsonRequired] string Op, string? Mode, string? Locale, string? Format);
// One target field. The value comes from source fields (more than one: joined with the separator) or from a fixed text, then runs through
// the steps in order. DefaultValue is used only when a source field is absent, never for an empty, null or invalid value.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingEntry([property: JsonRequired] string TargetField, [property: JsonRequired] string[] SourcePaths, string? Literal, string? Separator, [property: JsonRequired] MappingStep[] Steps,
    string? DefaultValue, [property: JsonRequired] string ErrorPolicy, string? Notes)
{ public override string ToString() => nameof(MappingEntry); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingContent([property: JsonRequired] string TargetSchema, [property: JsonRequired] MappingSourceField[] SourceFields, [property: JsonRequired] MappingEntry[] Entries, [property: JsonRequired] string[] IdentityPaths)
{ public override string ToString() => nameof(MappingContent); }

// State: VALUE, NULL or MISSING. A missing field and an explicit null are different inputs (§6).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MappingSampleValue([property: JsonRequired] string Path, [property: JsonRequired] string State, string? Value)
{ public override string ToString() => nameof(MappingSampleValue); }
public sealed record MappingResult(string TargetField, string State, string? Value, string? Code, bool DefaultApplied);
public sealed record MappingDryRun(string Outcome, string[] Codes, MappingResult[] Results);

public sealed record DefinitionStep(string? ToState, string? Failure, string[] Missing)
{
    internal static DefinitionStep To(string state) => new(state, null, []);
    internal static DefinitionStep Fail(string code, params string[] missing) => new(null, code, missing);
}

// Connector and mapping definitions: draft, independent decision on the text, new version, retirement. Nothing here opens a connection.
// Activation, pause, polling, dispatch and health need an adapter, a source system register, a secret broker and a worker (§3-5, §18).
// The product has none of them, so those steps have no operation and every definition stays NOT_CONFIGURED with health UNKNOWN.
public static partial class IntegrationPolicy
{
    public const string SourceVersion = "63.02-rev3:s3-s7";
    public const string Connector = "CONNECTOR", Mapping = "MAPPING";
    public const string Draft = "DRAFT", InReview = "IN_REVIEW", Returned = "RETURNED", Rejected = "REJECTED", Approved = "APPROVED", Retired = "RETIRED";
    public const string ConnectorRead = "integration.connector.read", ConnectorWrite = "integration.connector.write", ConnectorApprove = "integration.connector.approve",
        MappingRead = "integration.mapping.read", MappingWrite = "integration.mapping.write", MappingApprove = "integration.mapping.approve";
    public static readonly string[] Kinds = [Connector, Mapping];
    public static readonly string[] States = [Draft, InReview, Returned, Rejected, Approved, Retired];
    public static readonly string[] Decisions = ["APPROVE", "RETURN", "REJECT"];
    public static readonly string[] ReasonCodes = ["CREATE", "EDIT", "SUBMIT", "APPROVE", "RETURN", "REJECT", "REVISE", "RETIRE", "SYNTHETIC_INCOMPLETE_DRAFT"];
    public static readonly string[] ConnectorTypes = ["PULL_API", "PUSH_WEBHOOK", "FILE_IMPORT", "OUTBOUND_COMMAND"];
    public static readonly string[] Directions = ["INBOUND", "OUTBOUND", "BIDIRECTIONAL"];
    public const string ControlledFile = "CONTROLLED_FILE", HttpsJson = "HTTPS_JSON", UnsupportedProtocol = "SFTP_MANIFEST";
    public static readonly string[] Protocols = [HttpsJson, ControlledFile];
    public static readonly string[] AuthTypes = ["MTLS", "OAUTH2_CLIENT", "SIGNED_WEBHOOK", "NONE"];
    public static readonly string[] ScheduleModes = ["MANUAL", "INTERVAL", "WEBHOOK"];
    public static readonly string[] Criticalities = ["STANDARD", "CRITICAL"];
    // The registered targets are the import templates of the product. There is no outbound target.
    public static readonly string[] TargetSchemas = ["vessel", "crew", "certificate", "equipment"];
    public static readonly string[] SourceTypes = ["STRING", "BOOLEAN", "INT64", "DATE"];
    public static readonly string[] Operations = ["TRIM", "CASE", "PARSE_DATE", "PARSE_INT64"];
    public static readonly string[] CaseModes = ["UPPER", "LOWER"];
    public static readonly string[] Locales = ["en-US", "tr-TR"];
    public static readonly IReadOnlyDictionary<string, string> DateFormats = new Dictionary<string, string>(StringComparer.Ordinal)
    { ["ISO_DATE"] = "yyyy-MM-dd", ["BASIC_DATE"] = "yyyyMMdd", ["DMY_DOT"] = "dd.MM.yyyy", ["DMY_SLASH"] = "dd/MM/yyyy", ["MDY_SLASH"] = "MM/dd/yyyy" };
    public static readonly string[] ErrorPolicies = ["REJECT_ROW", "QUARANTINE_ROW", "STOP_RUN"];
    public static readonly string[] SampleStates = ["VALUE", "NULL", "MISSING"];
    // A fixed or default text may only fill a field that identifies, dates and authorises nothing (§6-7).
    public static readonly string[] DefaultableTargets = ["notes", "location", "source_system"];
    // Joining names or dates never makes an identity (§6).
    private static readonly string[] IdentityTargets = ["record_key", "person_id", "employee_no", "code", "certificate_no", "endorsement_no", "serial_number"];
    private static readonly string[] ReferenceTargets = ["record_key", "person_id", "position_ref", "parent_ref", "document_ref"];
    private static readonly string[] DateTargets = ["issue_date", "expiry_date", "endorsement_expiry", "commission_date", "from", "to", "contract_end_date"];
    private static readonly string[] NumberTargets = ["base_version", "person_base_version", "profile_base_version", "renewal_lead_days"];
    public const int MaxSourceFields = 200, MaxEntries = 100, MaxJoined = 10, MaxSteps = 5, MaxOutput = 4000;

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9_\-]{1,49}\z", RegexOptions.CultureInvariant)] private static partial Regex CodePattern();
    [GeneratedRegex(@"\A(/[A-Za-z][A-Za-z0-9_\-]{0,63}){1,8}\z", RegexOptions.CultureInvariant)] private static partial Regex PathPattern();
    public static bool Code(string? value) => value != null && CodePattern().IsMatch(value);
    private static bool OneOf(string[] values, string? value) => value == null || values.Contains(value, StringComparer.Ordinal);
    private static bool Unique<T>(IEnumerable<T> values) { var all = values.ToArray(); return all.Distinct().Count() == all.Length; }
    private static bool Long(string? value, int max = 2000) => value == null || RiskPolicy.TextLong(value) && value.Length <= max;

    // ---- Connector ---------------------------------------------------------------------
    // null: the draft can be stored. Codes of a refusal never carry the refused text.
    public static string? CheckConnector(ConnectorContent? c)
    {
        if (c is { Protocol: UnsupportedProtocol }) return "protocol_unsupported";
        if (c is not { DomainCodes: not null } || c.Name != null && (!RiskPolicy.TextShort(c.Name) || c.Name.Length > 120) || !OneOf(ConnectorTypes, c.ConnectorType) || !OneOf(Directions, c.Direction) ||
            !OneOf(Protocols, c.Protocol) || !OneOf(AuthTypes, c.AuthType) || c.EndpointPolicyCode != null && !Code(c.EndpointPolicyCode) || c.DomainCodes.Length > TargetSchemas.Length || !Unique(c.DomainCodes) ||
            c.DomainCodes.Any(d => !TargetSchemas.Contains(d, StringComparer.Ordinal)) || !OneOf(Criticalities, c.Criticality) || c.OwnerId == Guid.Empty || !Long(c.Notes) ||
            c.Schedule != null && (!ScheduleModes.Contains(c.Schedule.Mode, StringComparer.Ordinal) || (c.Schedule.Mode == "INTERVAL") != (c.Schedule.IntervalSeconds is >= 60 and <= 86400) || c.Schedule.Mode != "INTERVAL" && c.Schedule.IntervalSeconds != null))
            return "invalid_request";
        if (SecretText.Looks(c.Name) || SecretText.Looks(c.Notes) || c.SecretRef != null && !SecretText.Reference(c.SecretRef)) return "secret_material_not_allowed";
        return null;
    }

    // endpointListed: the chosen address is in the current allow-list of this company. Codes are stable for the screen.
    public static string[] ConnectorMissing(ConnectorContent c, bool endpointListed)
    {
        var missing = new List<string>();
        if (c.Name == null) missing.Add("name");
        if (c.ConnectorType == null) missing.Add("connector_type");
        if (c.Direction == null) missing.Add("direction");
        if (c.Protocol == null) missing.Add("protocol");
        if (c.AuthType == null) missing.Add("auth_type");
        if (c.DomainCodes.Length == 0) missing.Add("domains");
        if (c.Schedule == null) missing.Add("schedule");
        if (c.Criticality == null) missing.Add("criticality");
        if (c.OwnerId == null) missing.Add("owner");
        if (c.Protocol == HttpsJson && !endpointListed) missing.Add("endpoint");
        if (c.Protocol == HttpsJson && c.SecretRef == null) missing.Add("secret_ref");
        if (c.Protocol == ControlledFile && (c.EndpointPolicyCode != null || c.SecretRef != null) ||
            c.Protocol != null && c.ConnectorType != null && (c.Protocol == ControlledFile) != (c.ConnectorType == "FILE_IMPORT")) missing.Add("protocol_rule");
        if (c.Protocol != null && c.AuthType != null && (c.Protocol == ControlledFile) != (c.AuthType == "NONE") ||
            c.ConnectorType != null && c.AuthType is "MTLS" or "OAUTH2_CLIENT" or "SIGNED_WEBHOOK" && (c.AuthType == "SIGNED_WEBHOOK") != (c.ConnectorType == "PUSH_WEBHOOK")) missing.Add("auth_rule");
        if (c.ConnectorType != null && c.Schedule != null && !(c.ConnectorType switch { "PULL_API" => c.Schedule.Mode is "MANUAL" or "INTERVAL", "PUSH_WEBHOOK" => c.Schedule.Mode == "WEBHOOK", _ => c.Schedule.Mode == "MANUAL" })) missing.Add("schedule_rule");
        if (c.ConnectorType != null && c.Direction is "INBOUND" or "OUTBOUND" && (c.ConnectorType == "OUTBOUND_COMMAND") != (c.Direction == "OUTBOUND")) missing.Add("direction_rule");
        // Two directions need one mapping set each (§3); an outbound mapping has no registered target here.
        if (c.Direction == "BIDIRECTIONAL") missing.Add("outbound_mapping");
        return [.. missing];
    }

    // What an activation needs and the product does not have. Never empty.
    public static string[] ActivationBlockers(ConnectorContent c, bool allowListConfigured, bool endpointListed) =>
    [
        .. c.Protocol == ControlledFile ? Array.Empty<string>() : !allowListConfigured ? ["endpoint_allow_list"] : endpointListed ? [] : ["endpoint_not_listed"],
        "source_system", "adapter", .. c.Protocol == ControlledFile ? Array.Empty<string>() : ["secret_broker"], "worker"
    ];

    // ---- Mapping -----------------------------------------------------------------------
    public static string? CheckMapping(MappingContent? c, ImportTemplateDefinition? target)
    {
        if (c is not { SourceFields: not null, Entries: not null, IdentityPaths: not null } || c.SourceFields.Length > MaxSourceFields || c.Entries.Length > MaxEntries || c.IdentityPaths.Length > 3 ||
            c.SourceFields.Any(f => f == null || f.Path == null || !PathPattern().IsMatch(f.Path) || !SourceTypes.Contains(f.Type, StringComparer.Ordinal)) || !Unique(c.SourceFields.Select(f => f.Path)) ||
            c.Entries.Any(e => e is not { TargetField: not null, SourcePaths: not null, Steps: not null } || e.SourcePaths.Length > MaxJoined || e.Steps.Length > MaxSteps || e.SourcePaths.Length > 0 && e.Literal != null ||
                !ErrorPolicies.Contains(e.ErrorPolicy, StringComparer.Ordinal) || e.Separator is { Length: > 10 } || e.Separator?.Any(char.IsControl) == true || e.Separator != null && e.SourcePaths.Length < 2 ||
                !Fixed(e.Literal) || !Fixed(e.DefaultValue) || e.DefaultValue != null && e.SourcePaths.Length == 0 || !Long(e.Notes) || e.Steps.Any(s => !Step(s))) ||
            !Unique(c.Entries.Select(e => e.TargetField)) || !Unique(c.IdentityPaths)) return "invalid_request";
        if (c.SourceFields.Any(f => SecretText.LooksName(f.Path))) return "secret_material_not_allowed";
        if (target == null || !TargetSchemas.Contains(c.TargetSchema, StringComparer.Ordinal)) return "target_schema_unsupported";
        var fields = target.Fields.ToDictionary(f => f.Key, StringComparer.Ordinal); var paths = c.SourceFields.ToDictionary(f => f.Path, StringComparer.Ordinal);
        foreach (var e in c.Entries)
        {
            if (!fields.TryGetValue(e.TargetField, out var field)) return "target_schema_unsupported";
            // Verification, status and alert state belong to their owner module; a mapping can never set them.
            if (!field.UserWritable) return "protected_target_field";
            if ((e.Literal != null || e.DefaultValue != null) && !DefaultableTargets.Contains(e.TargetField, StringComparer.Ordinal)) return "default_not_allowed";
            if (e.SourcePaths.Length > 1 && IdentityTargets.Contains(e.TargetField, StringComparer.Ordinal)) return "identity_source_invalid";
            if (!Unique(e.SourcePaths) || e.SourcePaths.Any(p => p == null || !paths.ContainsKey(p))) return "source_path_invalid";
            if (SecretText.Looks(e.Literal) || SecretText.Looks(e.DefaultValue) || SecretText.Looks(e.Notes)) return "secret_material_not_allowed";
        }
        return c.IdentityPaths.Any(p => p == null || !paths.TryGetValue(p, out var f) || !f.Stable) ? "identity_source_invalid" : null;

        static bool Fixed(string? value) => value == null || RiskPolicy.TextShort(value);
        static bool Step(MappingStep? s) => s != null && s.Op switch
        {
            "TRIM" or "PARSE_INT64" => s is { Mode: null, Locale: null, Format: null },
            "CASE" => s.Format == null && CaseModes.Contains(s.Mode, StringComparer.Ordinal) && Locales.Contains(s.Locale, StringComparer.Ordinal),
            "PARSE_DATE" => s is { Mode: null, Locale: null, Format: not null } && DateFormats.ContainsKey(s.Format),
            _ => false
        };
    }
    public static string TargetType(string field) => DateTargets.Contains(field, StringComparer.Ordinal) ? "DATE" : NumberTargets.Contains(field, StringComparer.Ordinal) ? "INT64" : field == "endorsement_required" ? "BOOLEAN" : "STRING";

    // null: the steps do not fit the type of the source.
    private static string? ResultType(MappingEntry e, IReadOnlyDictionary<string, MappingSourceField> fields)
    {
        var type = e.SourcePaths.Length == 1 ? fields[e.SourcePaths[0]].Type : e.SourcePaths.All(p => fields[p].Type == "STRING") ? "STRING" : null;
        foreach (var s in e.Steps) type = type != "STRING" ? null : s.Op switch { "PARSE_DATE" => "DATE", "PARSE_INT64" => "INT64", _ => type };
        return type;
    }
    // "code" or "code:target field".
    public static string[] MappingMissing(MappingContent c, ImportTemplateDefinition target)
    {
        var missing = new List<string>(); var fields = c.SourceFields.ToDictionary(f => f.Path, StringComparer.Ordinal);
        if (c.SourceFields.Length == 0) missing.Add("source_fields");
        if (c.IdentityPaths.Length == 0) missing.Add("identity_paths");
        missing.AddRange(target.Fields.Where(f => f is { RequiredInput: true, UserWritable: true } && c.Entries.All(e => e.TargetField != f.Key)).Select(f => "target_required:" + f.Key));
        foreach (var e in c.Entries)
            if (e.SourcePaths.Length == 0 && e.Literal == null) missing.Add("entry_source:" + e.TargetField);
            else if (ResultType(e, fields) != TargetType(e.TargetField)) missing.Add("entry_type:" + e.TargetField);
        return [.. missing];
    }

    // Deterministic evaluation of values that a person typed in. No clock, network, file, expression or stored data is read.
    // It checks the mapping only: the owner module's own checks and the target record are not part of it.
    public static bool ValidSample(MappingContent c, MappingSampleValue[]? sample) => sample != null && sample.Length <= MaxSourceFields && Unique(sample.Select(s => s?.Path)) &&
        sample.All(s => s != null && c.SourceFields.Any(f => f.Path == s.Path) && SampleStates.Contains(s.State, StringComparer.Ordinal) && (s.State == "VALUE") == (s.Value != null) && s.Value is not { Length: > MaxOutput });
    public static MappingDryRun Run(MappingContent c, ImportTemplateDefinition target, MappingSampleValue[] sample)
    {
        var fields = c.SourceFields.ToDictionary(f => f.Path, StringComparer.Ordinal); var values = sample.ToDictionary(s => s.Path, StringComparer.Ordinal);
        var required = target.Fields.Where(f => f.RequiredInput).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        MappingResult[] results = [.. c.Entries.Select(One)];
        var failing = c.Entries.Zip(results).Where(x => x.Second.State == "ERROR").Select(x => x.First.ErrorPolicy).ToHashSet(StringComparer.Ordinal); var codes = new List<string>();
        // A record without its stable identity, or a target without a required field, cannot become a row whatever the entries say.
        if (c.IdentityPaths.Length == 0 || c.IdentityPaths.Any(p => !values.TryGetValue(p, out var v) || string.IsNullOrWhiteSpace(v.Value))) codes.Add("IDENTITY_MISSING");
        if (required.Any(r => c.Entries.All(e => e.TargetField != r))) codes.Add("REQUIRED_TARGET_NOT_MAPPED");
        var outcome = failing.Contains("STOP_RUN") ? "STOP_RUN" : failing.Contains("QUARANTINE_ROW") ? "QUARANTINE_ROW" : failing.Count > 0 || codes.Count > 0 ? "REJECT_ROW" : "MAPPED";
        return new(outcome, [.. codes], results);

        MappingResult One(MappingEntry e)
        {
            MappingResult Fail(string code) => new(e.TargetField, "ERROR", null, code, false);
            if (e.SourcePaths.Length == 0 && e.Literal == null) return Fail("ENTRY_INCOMPLETE");
            if (ResultType(e, fields) != TargetType(e.TargetField)) return Fail("MAPPING_TYPE_MISMATCH");
            string? value = e.Literal; var state = "VALUE"; var defaulted = false;
            if (e.SourcePaths.Length > 0)
            {
                var parts = e.SourcePaths.Select(p => values.GetValueOrDefault(p) ?? new(p, "MISSING", null)).ToArray();
                state = parts.Any(p => p.State == "MISSING") ? "MISSING" : parts.Any(p => p.State == "NULL") ? "NULL" : "VALUE";
                if (parts.Any(p => p.State == "VALUE" && !Typed(fields[p.Path].Type, p.Value!))) return Fail("SOURCE_TYPE_INVALID");
                value = state == "VALUE" ? string.Join(e.Separator ?? "", parts.Select(p => p.Value)) : null;
            }
            if (state == "VALUE")
                foreach (var s in e.Steps)
                {
                    value = s.Op switch
                    {
                        "TRIM" => value!.Trim(),
                        "CASE" => s.Mode == "UPPER" ? value!.ToUpper(CultureInfo.GetCultureInfo(s.Locale!)) : value!.ToLower(CultureInfo.GetCultureInfo(s.Locale!)),
                        "PARSE_DATE" => DateOnly.TryParseExact(value, DateFormats[s.Format!], CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
                        _ => Number(value!) ? value : null
                    };
                    if (value == null) return Fail("VALUE_NOT_READABLE");
                }
            else if (state == "MISSING" && e.DefaultValue != null) { state = "VALUE"; value = e.DefaultValue; defaulted = true; }
            if (state == "VALUE" && value!.Length == 0) { state = "NULL"; value = null; }
            if (value is { Length: > MaxOutput }) return Fail("MAPPING_LIMIT_EXCEEDED");
            if (state != "VALUE" && required.Contains(e.TargetField)) return Fail("TARGET_REQUIRED");
            if (value != null && ReferenceTargets.Contains(e.TargetField, StringComparer.Ordinal) && !Guid.TryParseExact(value, "D", out _)) return Fail("REFERENCE_INVALID");
            return new(e.TargetField, state, value, null, defaulted);
        }
        static bool Number(string v) => long.TryParse(v, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);
        static bool Typed(string type, string v) => type switch
        { "INT64" => Number(v), "BOOLEAN" => v is "true" or "false", "DATE" => DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _), _ => true };
    }

    // ---- Lifecycle ---------------------------------------------------------------------
    public static DefinitionStep Edit(string state) => state is Draft or Returned ? DefinitionStep.To(state) : DefinitionStep.Fail("invalid_state");
    public static DefinitionStep Submit(string state, string[] missing) => state is not (Draft or Returned) ? DefinitionStep.Fail("invalid_state") :
        missing.Length > 0 ? DefinitionStep.Fail("integration_definition_incomplete", missing) : DefinitionStep.To(InReview);
    // Nobody who wrote any version of the record, or submitted it, decides on it.
    public static DefinitionStep Decide(string state, string decision, string? reason, Guid actor, Guid[] authors, Guid? submittedBy)
    {
        if (!Decisions.Contains(decision, StringComparer.Ordinal) || !RiskPolicy.Reason(reason)) return DefinitionStep.Fail("invalid_request");
        if (state != InReview) return DefinitionStep.Fail("invalid_state");
        return submittedBy == null || submittedBy == actor || authors.Contains(actor) ? DefinitionStep.Fail("separation_of_duties") :
            DefinitionStep.To(decision switch { "APPROVE" => Approved, "RETURN" => Returned, _ => Rejected });
    }
    public static DefinitionStep Revise(string state, string? reason) => !RiskPolicy.Reason(reason) ? DefinitionStep.Fail("invalid_request") : state is Approved or Rejected ? DefinitionStep.To(Draft) : DefinitionStep.Fail("invalid_state");
    public static DefinitionStep Retire(string state, string? reason, bool inUse) => !RiskPolicy.Reason(reason) ? DefinitionStep.Fail("invalid_request") :
        state is InReview or Retired ? DefinitionStep.Fail("invalid_state") : inUse ? DefinitionStep.Fail("definition_in_use") : DefinitionStep.To(Retired);
}

// 63.02 §3 SecretRef and §5: only the name of a secret store entry is accepted. The check is a safety net against a pasted value, not proof
// that a text is harmless; a refused text is never returned, logged or stored.
public static partial class SecretText
{
    [GeneratedRegex(@"\A[a-z][a-z0-9-]{0,39}(/[a-z][a-z0-9-]{0,39}){1,5}\z", RegexOptions.CultureInvariant)] private static partial Regex EntryPattern();
    [GeneratedRegex(@"\A(v?[0-9]{1,6}|[0-9]{4}-[0-9]{2}(-[0-9]{2})?)\z", RegexOptions.CultureInvariant)] private static partial Regex VersionPattern();
    [GeneratedRegex(@"-----BEGIN|\beyJ[A-Za-z0-9_-]{8,}\.|\b(AKIA|ASIA)[A-Z0-9]{12,}|\b(gh[pousr]_|github_pat_|glpat-|xox[abprs]-|sk-|sk_live_|AIza|ya29\.)[A-Za-z0-9_-]{6,}|://[^/\s:@]*:[^/\s@]*@", RegexOptions.CultureInvariant)]
    private static partial Regex KnownShape();
    [GeneratedRegex(@"\b(password|passwd|pwd|parola|sifre|şifre|secret|client_?secret|api[_ -]?key|access[_ -]?key|account_?key|token|authorization|bearer|basic)\b\s*[:=]\s*\S|\b(bearer|basic)\s+[A-Za-z0-9+/_=.-]{8,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Assignment();
    [GeneratedRegex(@"[A-Za-z0-9+/_=]{20,}", RegexOptions.CultureInvariant)] private static partial Regex Run();

    public static bool Looks(string? text) => text != null && (KnownShape().IsMatch(text) || Assignment().IsMatch(text) || Run().Matches(text).Any(m => Random(m.Value)));
    // Field names such as "/MainEngineCylinder1Temperature" mix case and digits, so only known key shapes and hexadecimal runs count here.
    public static bool LooksName(string path) => KnownShape().IsMatch(path) || path.Split('/').Any(s => s.Length >= 32 && s.All(char.IsAsciiHexDigit));
    // Long unbroken runs of hexadecimal characters, or of upper case, lower case and digits together.
    private static bool Random(string run) => run.Any(char.IsAsciiDigit) && (run.Length >= 32 && run.All(char.IsAsciiHexDigit) || run.Any(char.IsAsciiLetterUpper) && run.Any(char.IsAsciiLetterLower));
    // A path of at least two lower case names, for example "vault/erp-feed/client", and a version number or date.
    public static bool Reference(SecretReference? r) => r is { SecretId: not null, VersionRef: not null } && r.SecretId.Length <= 200 && EntryPattern().IsMatch(r.SecretId) && VersionPattern().IsMatch(r.VersionRef) &&
        !r.SecretId.Split('/').Any(s => s.Length >= 16 && s.Count(char.IsAsciiDigit) * 4 > s.Length) && !Looks(r.SecretId);
}

// 63.02 §5: an address is an entry of the operator's allow-list, never a text of the user. These are the checks that need no network;
// DNS, TLS and redirect rules belong to a worker that does not exist here.
public static class EndpointAddress
{
    public static string? Canonical(string? value)
    {
        if (value is not { Length: > 8 and <= 2048 } || value.Any(c => c <= ' ' || c is '@' or '?' or '#' or '\\' or '%' or '\u007f') || !value.StartsWith("https://", StringComparison.Ordinal) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.HostNameType != UriHostNameType.Dns || value.Split('/').Skip(3).Any(s => s is "." or "..") ||
            value.IndexOf("//", 8, StringComparison.Ordinal) >= 0) return null;
        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant(); var labels = host.Split('.');
        // A numeric last label is an address in another notation; the named suffixes are local to a machine or a network.
        if (labels.Length < 2 || labels.Any(l => l.Length == 0) || !labels[^1].Any(char.IsAsciiLetter) || labels[^1].StartsWith("0x", StringComparison.Ordinal) || labels[^1] is "localhost" or "local" or "internal" or "localdomain" or "home" or "lan") return null;
        return "https://" + host + (uri.IsDefaultPort ? "" : ":" + uri.Port.ToString(CultureInfo.InvariantCulture)) + uri.AbsolutePath.TrimEnd('/');
    }
}
