using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// v6 coverage matrix "system-lookups" and "dynamic-fields" (route-coverage-20261205.md): code lists and added form fields that the
// tenant defines itself. The analysis names the screens but no list or field, so every entry here is company configuration
// (UserDeclaredUnverified), never a regulatory catalog. One person prepares a revision, another one with config.approve publishes it
// (the four-eyes rule of the parameter register, 54.01). A published revision is never edited; a new revision replaces it from its
// effective time on. A code that a record uses is never removed, only made inactive.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LookupItem([property: JsonRequired] string Code, [property: JsonRequired] string Label, [property: JsonRequired] bool Active, [property: JsonRequired] int Order,
    // UXF-08: optional English wording of the label; omitted when null so stored content reads and writes as before.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LabelEn = null)
{ public override string ToString() => nameof(LookupItem); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DynamicFieldDefinition([property: JsonRequired] string Key, [property: JsonRequired] string Label, [property: JsonRequired] string Type,
    [property: JsonRequired] bool Required, string? ListCode, [property: JsonRequired] int Order, [property: JsonRequired] bool Active, string? Help,
    DynamicFieldCondition? VisibleWhen = null, DynamicFieldCondition? RequiredWhen = null,
    // UXF-08: optional English wording of the label and the help text (omitted when null).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LabelEn = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HelpEn = null)
{ public override string ToString() => nameof(DynamicFieldDefinition); }
// One shape for both kinds; the field the kind does not use stays empty.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// Severities: the rules of a SEVERITY_POLICY (UAT4-SEVERITY-POLICY-20261207); empty for the other kinds.
public sealed record TenantDefinitionContent(string? Name, [property: JsonRequired] LookupItem[] Items, [property: JsonRequired] DynamicFieldDefinition[] Fields,
    SeverityRule[]? Severities = null,
    // UXF-08: optional English wording of the list name (omitted when null).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NameEn = null)
{ public override string ToString() => nameof(TenantDefinitionContent); }

public static class TenantDefinitionPolicy
{
    public const string LookupList = "LOOKUP_LIST", FieldSet = "FIELD_SET", SeverityPolicy = "SEVERITY_POLICY";
    public static readonly string[] Kinds = [LookupList, FieldSet, SeverityPolicy];
    public const string Draft = "DRAFT", Published = "PUBLISHED", Superseded = "SUPERSEDED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Published, Superseded, Withdrawn];
    public static readonly string[] Decisions = ["PUBLISH", "WITHDRAW"];
    public const string ReadPermission = CompanyRulePolicy.ReadPermission, DraftPermission = CompanyRulePolicy.DraftPermission, ApprovePermission = CompanyRulePolicy.ApprovePermission;
    public const string Text = "TEXT", Number = "NUMBER", Date = "DATE", Lookup = "LOOKUP", YesNo = "BOOLEAN";
    public static readonly string[] FieldTypes = [Text, Number, Date, Lookup, YesNo];
    // Record types whose form shows the added fields. Extension pattern: docs/phases/CONFIG-REPORTS-20261205.md.
    public const string Moc = "MOC";
    public static readonly string[] RecordTypes = [Moc];
    public const int MaxItems = 200, MaxFields = 40, MaxLabel = 120, MaxHelp = 300, MaxTextValue = 1000;
    // Lists the product itself defines: shown read-only next to the tenant lists, never stored or edited here.
    public static readonly IReadOnlyDictionary<string, string[]> SystemLists = new Dictionary<string, string[]>
    {
        ["SYS_MOC_TYPES"] = MocPolicy.Types,
        ["SYS_SAFETY_EVENT_CATEGORIES"] = SafetyEventPolicy.Categories,
    };

    private static readonly Regex ListCodeFormat = new("^[A-Z][A-Z0-9_]{1,39}$", RegexOptions.CultureInvariant);
    private static readonly Regex ItemCodeFormat = new("^[A-Z0-9][A-Z0-9_]{0,39}$", RegexOptions.CultureInvariant);
    private static readonly Regex FieldKeyFormat = new("^[a-z][a-z0-9_]{1,39}$", RegexOptions.CultureInvariant);

    public static bool ValidCode(string kind, string? code) => kind == LookupList ? code != null && ListCodeFormat.IsMatch(code) && !code.StartsWith("SYS_", StringComparison.Ordinal)
        : kind == SeverityPolicy ? code == SafetyEventSeverityPolicy.Code
        : kind == FieldSet && RecordTypes.Contains(code);
    private static bool Label(string? value, int max) => value != null && value.Trim().Length > 0 && value.Length <= max && !value.Any(char.IsControl);
    private static bool Unique(IEnumerable<string> values) { var all = values.ToArray(); return all.Distinct(StringComparer.Ordinal).Count() == all.Length; }

    // Field-path errors of a draft (`errors: {path:[code]}`); empty when the draft may be stored. Missing content is allowed in a draft.
    // `code` is the list code or the record type; a field set's conditions may test that record type's attributes (UAT4-FIELDS-ATTR-20261207).
    public static Dictionary<string, string[]> DraftErrors(string kind, TenantDefinitionContent? c, string? code = null)
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Add(string path, string code) { if (!errors.TryGetValue(path, out var list)) errors[path] = list = []; if (!list.Contains(code)) list.Add(code); }
        if (c == null) { Add("$", "invalid_body"); return Done(); }
        if (c.Name != null && !Label(c.Name, MaxLabel)) Add("name", "invalid_text");
        if (c.NameEn != null && !Label(c.NameEn, MaxLabel)) Add("nameEn", "invalid_text");
        if (kind != SeverityPolicy && c.Severities is { Length: > 0 }) Add("severities", "not_allowed");
        if (kind == SeverityPolicy)
        {
            if (c.Items.Length > 0) Add("items", "not_allowed");
            if (c.Fields.Length > 0) Add("fields", "not_allowed");
            SafetyEventSeverityPolicy.Validate(c.Severities, Add);
        }
        else if (kind == LookupList)
        {
            if (c.Fields.Length > 0) Add("fields", "not_allowed");
            if (c.Items.Length > MaxItems) Add("items", "too_many");
            for (var i = 0; i < c.Items.Length; i++)
            {
                var item = c.Items[i];
                if (item == null) { Add($"items[{i}]", "invalid_body"); continue; }
                if (!ItemCodeFormat.IsMatch(item.Code ?? "")) Add($"items[{i}].code", "invalid_code");
                if (!Label(item.Label, MaxLabel)) Add($"items[{i}].label", "invalid_text");
                if (item.LabelEn != null && !Label(item.LabelEn, MaxLabel)) Add($"items[{i}].labelEn", "invalid_text");
                if (item.Order is < 0 or > 9999) Add($"items[{i}].order", "out_of_range");
            }
            if (c.Items.All(i => i != null) && !Unique(c.Items.Select(i => i.Code))) Add("items", "duplicate_code");
        }
        else
        {
            if (c.Items.Length > 0) Add("items", "not_allowed");
            if (c.Fields.Length > MaxFields) Add("fields", "too_many");
            for (var i = 0; i < c.Fields.Length; i++)
            {
                var f = c.Fields[i];
                if (f == null) { Add($"fields[{i}]", "invalid_body"); continue; }
                if (!FieldKeyFormat.IsMatch(f.Key ?? "")) Add($"fields[{i}].key", "invalid_code");
                if (!Label(f.Label, MaxLabel)) Add($"fields[{i}].label", "invalid_text");
                if (!FieldTypes.Contains(f.Type)) Add($"fields[{i}].type", "unknown_code");
                if (f.Type == Lookup ? f.ListCode == null || !(ListCodeFormat.IsMatch(f.ListCode) || SystemLists.ContainsKey(f.ListCode)) : f.ListCode != null)
                    Add($"fields[{i}].listCode", f.Type == Lookup ? "required" : "not_allowed");
                if (f.Help != null && !Label(f.Help, MaxHelp)) Add($"fields[{i}].help", "invalid_text");
                if (f.LabelEn != null && !Label(f.LabelEn, MaxLabel)) Add($"fields[{i}].labelEn", "invalid_text");
                if (f.HelpEn != null && !Label(f.HelpEn, MaxHelp)) Add($"fields[{i}].helpEn", "invalid_text");
                if (f.Order is < 0 or > 9999) Add($"fields[{i}].order", "out_of_range");
            }
            if (c.Fields.All(f => f != null) && !Unique(c.Fields.Select(f => f.Key))) Add("fields", "duplicate_code");
            // UAT3-DYNFIELD-CONDITIONS-20261207: conditional visibility / requirement (closed predicate, same field set only).
            DynamicFieldConditions.Validate(c.Fields, Add, code);
        }
        return Done();
        Dictionary<string, string[]> Done() => errors.ToDictionary(e => e.Key, e => e.Value.ToArray(), StringComparer.Ordinal);
    }

    // What stops a publication (POL-DEFAULT-01): a draft may be incomplete, a published revision may not.
    public static string[] Missing(string kind, TenantDefinitionContent c) => kind == SeverityPolicy ? SafetyEventSeverityPolicy.Missing(c.Severities)
        : kind == LookupList
        ? [.. (c.Name == null ? new[] { "name" } : []), .. (c.Items.Any(i => i.Active) ? [] : new[] { "items" })]
        : [.. (c.Fields.Length == 0 ? new[] { "fields" } : [])];

    // UXF-07 (PO 21.12.2026 "Pasifleştir"): a list that was published before may be made passive as a whole: every value stays and is
    // inactive, so records keep the codes they hold and no new selection is possible. A list that was never published still needs an
    // active value. The revision goes through the same four-eyes publication as every other change.
    public static bool Deactivated(TenantDefinitionContent c) => c.Items.Length > 0 && c.Items.All(i => !i.Active);
    public static string[] Missing(string kind, TenantDefinitionContent c, bool publishedBefore) =>
        kind == LookupList && publishedBefore && Deactivated(c) ? [.. Missing(kind, c).Where(m => m != "items")] : Missing(kind, c);

    // Changes a later revision may not make to what an earlier published revision has: a code or key is never removed while
    // a record uses it, and a published field keeps its type and list (stored values keep their meaning).
    public static Dictionary<string, string[]> ChangeErrors(string kind, TenantDefinitionContent draft, TenantDefinitionContent? published, Func<string, bool> inUse)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (published == null) return errors;
        if (kind == LookupList)
        {
            foreach (var old in published.Items.Where(o => draft.Items.All(i => i.Code != o.Code) && inUse(o.Code))) errors[$"items.{old.Code}"] = ["value_in_use"];
            return errors;
        }
        foreach (var old in published.Fields)
        {
            var now = draft.Fields.FirstOrDefault(f => f.Key == old.Key);
            if (now == null) { if (inUse(old.Key)) errors[$"fields.{old.Key}"] = ["field_in_use"]; }
            else if (now.Type != old.Type || now.ListCode != old.ListCode) errors[$"fields.{old.Key}"] = ["field_type_immutable"];
        }
        return errors;
    }

    // selfApproval (SYSADMIN-02, SystemAdministratorSelfApproval): the tenant's system administrator may publish its own definition.
    // The severity policy says which open events stop a departure: there the second person is never left out.
    public static bool SecondPersonOnly(string kind) => kind == SeverityPolicy;
    public static string? Decide(string state, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, string[] missing, DateTimeOffset? effectiveFrom, DateTimeOffset now,
        bool selfApproval = false) =>
        !Decisions.Contains(decision) || !RiskPolicy.Reason(reason) || effectiveFrom is { } from && (from < now.AddMinutes(-5) || from > now.AddYears(2)) ? "invalid_request"
        : decision == "WITHDRAW" ? state == Draft ? null : "invalid_state"
        : state != Draft ? "invalid_state" : actor == Guid.Empty || authors.Contains(actor) && !selfApproval ? "separation_of_duties" : missing.Length > 0 ? "definition_incomplete" : null;

    // The revision in force at a time: published or superseded, started and not yet replaced.
    public static bool InForce(string state, DateTimeOffset? from, DateTimeOffset? to, DateTimeOffset at) =>
        state is Published or Superseded && from is { } start && start <= at && (to == null || to > at);

    // One value of an added field, as text. Null clears it. Returns an error code or null.
    public static string? ValueError(DynamicFieldDefinition field, string? value, IReadOnlyCollection<string>? activeCodes, IReadOnlyCollection<string>? knownCodes)
    {
        if (value == null) return null;
        if (value.Length == 0 || value.Any(char.IsControl) && field.Type != Text) return "invalid_value";
        return field.Type switch
        {
            Text => value.Length > MaxTextValue || value.Trim().Length == 0 ? "invalid_text" : null,
            Number => decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _) && value.Length <= 32 ? null : "invalid_number",
            Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "invalid_date",
            YesNo => value is "true" or "false" ? null : "invalid_value",
            // An inactive code stays valid on the record that already holds it; a new selection must be active.
            Lookup => activeCodes?.Contains(value) == true || knownCodes?.Contains(value) == true ? null : "unknown_code",
            _ => "invalid_value"
        };
    }

    // Required, active, visible fields without a value: the host record's submission is refused with these keys (draft saving stays free).
    // A conditional field counts only while its condition holds; an undecidable (UNKNOWN) condition keeps it visible and required.
    public static string[] MissingValues(IEnumerable<DynamicFieldDefinition> fields, IReadOnlyDictionary<string, string?> values,
        IReadOnlyDictionary<string, RecordAttributeValue>? attributes = null)
    {
        var all = fields.ToArray(); var states = DynamicFieldConditions.Evaluate(all, values, attributes);
        return [.. all.Where(f => states.TryGetValue(f.Key, out var s) && s.Required && (!values.TryGetValue(f.Key, out var v) || v == null))
            .OrderBy(f => f.Order).ThenBy(f => f.Key, StringComparer.Ordinal).Select(f => "extra_field:" + f.Key)];
    }
}
