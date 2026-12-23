using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// UAT4-SEVERITY-POLICY-20261207: which triaged severities of an open safety event block (departure readiness, high-risk work), need review
// or do not block. The analysis names no such table (query_sources "severity", "şiddet", "olay şiddeti" find only the risk-matrix
// NOT_ASSESSED rules of 50.01 paragraphs 1691-1719), so the mapping is tenant configuration: drafted by one person and published by another
// (tenant definition kind SEVERITY_POLICY, code SAFETY_EVENT, the four-eyes flow of 54.01). With no published policy nothing is derived:
// HIGH/CRITICAL stay blockers as before and every other triaged severity is SEVERITY_POLICY_UNCONFIGURED (review), never a silent "low".
// UNASSESSED is not configurable: an unassessed event always needs review.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SeverityRule([property: JsonRequired] string Severity, [property: JsonRequired] string Outcome)
{ public override string ToString() => nameof(SeverityRule); }

public static class SafetyEventSeverityPolicy
{
    public const string Code = "SAFETY_EVENT";
    public const string NotBlocking = "NOT_BLOCKING", Review = "REVIEW_REQUIRED", Blocking = "BLOCKING";
    // Weakest to strongest: a higher severity never gets a weaker outcome than a lower one.
    public static readonly string[] Outcomes = [NotBlocking, Review, Blocking];
    // The triage severities a tenant maps (SafetyEventPolicy.Severities without UNASSESSED), lowest first.
    public static readonly string[] Severities = ["LOW", "MEDIUM", "HIGH", "CRITICAL"];
    public const string BlockingReason = "SEVERITY_POLICY_BLOCKING", ReviewReason = "SEVERITY_POLICY_REVIEW", UnconfiguredReason = "SEVERITY_POLICY_UNCONFIGURED";

    // Draft errors (`severities[i].severity|outcome`, `severities`). An incomplete draft is allowed; Missing lists what stops publication.
    public static void Validate(SeverityRule[]? rules, Action<string, string> add)
    {
        if (rules == null) return;
        if (rules.Length > Severities.Length) { add("severities", "too_many"); return; }
        for (var i = 0; i < rules.Length; i++)
        {
            var r = rules[i];
            if (r == null) { add($"severities[{i}]", "invalid_body"); continue; }
            if (!Severities.Contains(r.Severity, StringComparer.Ordinal)) add($"severities[{i}].severity", "unknown_code");
            if (!Outcomes.Contains(r.Outcome, StringComparer.Ordinal)) add($"severities[{i}].outcome", "unknown_code");
        }
        var valid = rules.Where(r => r != null && Severities.Contains(r.Severity, StringComparer.Ordinal) && Outcomes.Contains(r.Outcome, StringComparer.Ordinal)).ToArray();
        if (valid.Select(r => r.Severity).Distinct(StringComparer.Ordinal).Count() != valid.Length) { add("severities", "duplicate_code"); return; }
        var ordered = valid.OrderBy(r => Array.IndexOf(Severities, r.Severity)).Select(r => Array.IndexOf(Outcomes, r.Outcome)).ToArray();
        for (var i = 1; i < ordered.Length; i++)
            if (ordered[i] < ordered[i - 1]) { add("severities", "not_monotonic"); return; }
    }

    // Publication needs an outcome for every severity ("severity:<CODE>").
    public static string[] Missing(SeverityRule[]? rules) =>
        [.. Severities.Where(s => rules?.Any(r => r?.Severity == s) != true).Select(s => "severity:" + s)];

    // The mapping of a published policy, or null when it is not complete (treated as no policy).
    public static IReadOnlyDictionary<string, string>? Map(SeverityRule[]? rules)
    {
        var errors = 0; Validate(rules, (_, _) => errors++);
        return rules == null || errors > 0 || Missing(rules).Length > 0 ? null : rules.ToDictionary(r => r.Severity, r => r.Outcome, StringComparer.Ordinal);
    }
}
