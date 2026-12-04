using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// Family: the code library that filters the shared read; null shows every instrument.
public sealed record RegulatoryScreen(string Id, string[] Sections, string? Family = null);
// Owner: the record that owns the value. NOT_STORED: the product has no field or policy for it yet.
public sealed record RegulatorySchemaField(string Key, string Owner);
public sealed record RegulatoryCriterion(string Path, string Field, string Operator, string? Value);

// SCREENS-COMPLIANCE-1 (13.05 compliance screens; 60.03 regulatory read models). One registry and one read behind every
// regulatory screen: a code library is the same requirement/control trace filtered by the declared instrument. Nothing here
// is law text, an interpretation or a compliance verdict, and an undeclared value stays undeclared.
public static partial class RegulatoryScreens
{
    public const string Summary = "SUMMARY", Profile = "PROFILE", Coverage = "COVERAGE", Requirements = "REQUIREMENTS", Sources = "SOURCES", Plan = "PLAN",
        Schema = "SCHEMA", Changes = "CHANGES", Impact = "IMPACT", Radar = "RADAR", Reasons = "REASONS", Controls = "CONTROLS", Gates = "GATES", Rules = "RULES";
    public const string Other = "OTHER", Undeclared = "UNDECLARED";
    public static readonly string[] Families = ["ISM", "SOLAS", "STCW", "MLC", "MARPOL"];
    public const int PageSize = 25, MaxRows = 2000;

    public static readonly RegulatoryScreen[] Screens = [
        new("regulatory-library", [Summary, Requirements]),
        new("compliance-workspace", [Profile, Summary, Requirements]),
        new("regulatory-control", [Summary, Coverage, Requirements]),
        new("unified-regulatory", [Profile, Summary, Coverage, Requirements]),
        new("regulatory-coverage-matrix", [Coverage]),
        new("requirement-master", [Summary, Requirements]),
        new("regulatory-trace", [Requirements]),
        new("applicability", [Profile, Summary, Requirements]),
        new("regulatory-source-governance", [Sources]),
        new("ism-requirements", [Summary, Requirements], "ISM"),
        new("ism-atomic", [Coverage, Requirements], "ISM"),
        new("ism-complete-map", [Summary, Coverage], "ISM"),
        new("solas-control", [Summary, Requirements], "SOLAS"),
        new("solas-chapters", [Coverage], "SOLAS"),
        new("stcw-control", [Summary, Coverage, Requirements], "STCW"),
        new("mlc-control", [Summary, Coverage, Requirements], "MLC"),
        new("marpol-control", [Summary, Coverage, Requirements], "MARPOL"),
        new("regulatory-corpus", [Sources, Plan]),
        new("regulatory-schema", [Schema]),
        new("regulatory-change-register", [Changes]),
        new("regulatory-versioning", [Sources, Changes]),
        new("regulatory-impact", [Impact]),
        new("regulatory-change-radar", [Radar]),
        // SCREENS-COMPLIANCE-2 (13.05 screens 2, 32, 33 and 34): the recorded reason tree, the controls, the open steps of each
        // requirement and control pair, and the saved rule criteria. Nothing is evaluated, edited, verified or granted here.
        new("why-engine", [Reasons]),
        new("operational-control-library", [Controls]),
        new("verification-gates", [Gates]),
        new("applicability-rule-builder", [Rules]),
    ];
    public static RegulatoryScreen? Find(string id) => Screens.SingleOrDefault(s => s.Id == id);

    // 14.02: the 21 fields shared by the regulatory trace screens, each read from the record that owns it.
    public static readonly RegulatorySchemaField[] SchemaFields = [
        new("record_id", "REQUIREMENT"), new("vessel_imo", "VESSEL_PROFILE"), new("requirement_ref", "REQUIREMENT"), new("responsible_role", "CONTROL"),
        new("record_datetime", "REQUIREMENT"), new("status", "COMPUTED"), new("evidence_ref", "EVIDENCE"), new("verifier", "VERIFICATION"),
        new("instrument", "REQUIREMENT"), new("clause", "REQUIREMENT"), new("edition", "REQUIREMENT"), new("effective_date", "REQUIREMENT"),
        new("applicability", "APPLICABILITY"), new("applicability_basis", "APPLICABILITY"), new("control_id", "CONTROL"), new("control_owner", "CONTROL"),
        new("required_evidence", "CONTROL"), new("verification_method", "CONTROL"), new("last_verified", "VERIFICATION"), new("effectiveness", "NOT_STORED"),
        new("notes", "REQUIREMENT"),
    ];

    // The family is the first code name written as a whole word in the declared text; a missing text is never guessed.
    public static string Family(TextInput instrument, TextInput? sourceTitle = null)
    {
        var declared = instrument.State == "Known" ? instrument.Value : sourceTitle?.State == "Known" ? sourceTitle.Value : null;
        if (declared == null) return Undeclared;
        var match = FamilyPattern().Match(declared);
        return match.Success ? match.Value.ToUpperInvariant() : Other;
    }

    // The planned clause the declared instrument names directly after the code name ("SOLAS Chapter II-2/10", "ISM Code 7").
    // Any other wording is null: the requirement stays in the group whose clause is not recognised.
    public static string? Clause(TextInput instrument, string family)
    {
        if (instrument.State != "Known" || !Families.Contains(family)) return null;
        var name = FamilyPattern().Match(instrument.Value!);
        if (!name.Success || !string.Equals(name.Value, family, StringComparison.OrdinalIgnoreCase)) return null;
        var match = ClausePattern().Match(instrument.Value![(name.Index + name.Length)..]);
        if (!match.Success) return null;
        var token = match.Groups["clause"].Value.ToUpperInvariant();
        if (family == "ISM" && int.TryParse(token.Split('.')[0], out var part) && part is >= 13 and <= 16) return "13-16";
        return RegulatoryPlan.Items.Where(i => i.Family == family && i.Clause != null).Select(i => i.Clause!).Distinct()
            .Where(c => token == c || token.StartsWith(c + ".", StringComparison.Ordinal)).MaxBy(c => c.Length);
    }

    public const string NotAssessed = "NOT_ASSESSED", ReviewRequired = "REVIEW_REQUIRED", Applicable = "APPLICABLE", NotApplicable = "NOT_APPLICABLE";
    // Only a current evaluation whose every result for this requirement is a recorded APPLICABLE/NOT_APPLICABLE decides.
    public static string Applicability(bool current, IReadOnlyCollection<string> results) =>
        results.Count == 0 ? NotAssessed :
        !current || results.Any(r => r is not (Applicable or NotApplicable)) ? ReviewRequired :
        results.Contains(Applicable) ? Applicable : NotApplicable;

    public const string VesselNotSelected = "VESSEL_NOT_SELECTED", Withheld = "WITHHELD", Unbound = "UNBOUND", NotVerified = "NOT_VERIFIED", Verified = "VERIFIED";
    // VERIFIED repeats the current human verification recorded on every linked control; it is never derived from a
    // saved record, a file or an applicability result. bound: each applicable rule has a linked control.
    public static string Status(bool vessel, bool readable, string applicability, bool bound, IReadOnlyCollection<string> verifications) =>
        !vessel ? VesselNotSelected : !readable ? Withheld : applicability != Applicable ? applicability :
        !bound || verifications.Count == 0 ? Unbound : verifications.All(v => v == Verified) ? Verified : NotVerified;

    // Open steps of one requirement and control pair. No step left means only that each step has a record; it opens no gate.
    public static string[] OpenSteps(string applicability, bool linked, string? controlState, int evidence, string? verification)
    {
        var steps = new List<string>();
        if (applicability is not (Applicable or NotApplicable)) steps.Add("APPLICABILITY_NOT_DECIDED");
        if (!linked) steps.Add("CONTROL_NOT_LINKED");
        else
        {
            if (controlState != "PUBLISHED") steps.Add("CONTROL_NOT_PUBLISHED");
            if (evidence == 0) steps.Add("EVIDENCE_NOT_LINKED");
            if (verification != Verified) steps.Add("VERIFICATION_NOT_RECORDED");
        }
        return steps.ToArray();
    }

    // The criteria of a saved rule in reading order; Path names the group ("all.0", "any.1.not"). The tree itself is not changed.
    public static RegulatoryCriterion[] Criteria(JsonElement when)
    {
        var items = new List<RegulatoryCriterion>();
        void Add(JsonElement node, string path)
        {
            foreach (var group in new[] { "all", "any" })
                if (node.TryGetProperty(group, out var children))
                {
                    var index = 0;
                    foreach (var child in children.EnumerateArray()) Add(child, $"{path}{group}.{index++}.");
                    return;
                }
            if (node.TryGetProperty("not", out var negated)) { Add(negated, path + "not."); return; }
            items.Add(new(path.TrimEnd('.'), node.GetProperty("field").GetString()!, node.GetProperty("operator").GetString()!, node.TryGetProperty("value", out var value) ? Text(value) : null));
        }
        Add(when, "");
        return items.ToArray();
    }
    private static string Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(Text)),
        JsonValueKind.String => value.GetString()!,
        _ => value.GetRawText()
    };
    public static RegulatoryCriterion[] Scope(JsonElement scope) => scope.EnumerateObject().Select(p => new RegulatoryCriterion("", p.Name, "IN", Text(p.Value))).ToArray();

    public static readonly string[] GapCodes = ["INSTRUMENT_MISSING", "CLAUSE_NOT_RECOGNISED", "EDITION_MISSING", "EFFECTIVE_DATE_MISSING", "SOURCE_NOT_PINNED",
        "SOURCE_REVISION_SUPERSEDED", "QUALIFICATION_NOT_RECORDED"];
    public static string[] Gaps(RegisterContent content, string family, string? clause, long? pinnedRevision, long? currentRevision, string basis)
    {
        var gaps = new List<string>();
        if (content.Instrument.State != "Known") gaps.Add("INSTRUMENT_MISSING");
        else if (Families.Contains(family) && clause == null) gaps.Add("CLAUSE_NOT_RECOGNISED");
        if (content.Amendment.State != "Known") gaps.Add("EDITION_MISSING");
        if (content.EffectiveDate.State != "Known") gaps.Add("EFFECTIVE_DATE_MISSING");
        if (pinnedRevision == null) gaps.Add("SOURCE_NOT_PINNED");
        else if (currentRevision > pinnedRevision) gaps.Add("SOURCE_REVISION_SUPERSEDED");
        if (basis == RequirementLifecyclePolicy.BasisNone) gaps.Add("QUALIFICATION_NOT_RECORDED");
        return gaps.ToArray();
    }

    public static (string Field, TextInput Value)[] Fields(RegisterContent c) => [("title", c.Title), ("authority", c.Authority), ("locator", c.Locator),
        ("instrument", c.Instrument), ("amendment", c.Amendment), ("effectiveDate", c.EffectiveDate), ("declaration", c.Declaration), ("observedAt", c.ObservedAt)];

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(ISM|SOLAS|STCW|MLC|MARPOL)(?![\p{L}\p{N}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FamilyPattern();
    // Filler words between the code name and the clause, an optional STCW part letter, then one clause token.
    [GeneratedRegex(@"^(?:[\s,.:§/()]|\b(?:code|convention|kodu|kod|sözleşmesi|chapter|ch|bölüm|annex|ek|regulation|reg|kural|standard|section|madde|part\s+[ab]|as|amended|73/78|19\d\d|20\d\d)\b)*(?:[AB]-?)?(?<clause>[IVX]+(?:-[12](?!\d))?|\d{1,2}(?:\.\d{1,2})*(?:-\d{1,2})?)(?![\p{L}\p{N}-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClausePattern();
}
