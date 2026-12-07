using System.Globalization;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// UAT3-DYNFIELD-CONDITIONS-20261207 (PO UAT-DYN-02 / AUD-04): conditional visibility and conditional requirement of an added field.
// A closed declarative predicate over other fields of the same field set: no expression text, formula or executable code
// (54.04 paragraph 592: "hesaplanan alan, formula ... ve kullanıcı tanımlı executable kod desteklenmez"). Operators and the three-valued
// result follow 09.01 §3/§7: EQUALS/NOT_EQUALS/IN with a missing input give UNKNOWN; FILLED/EMPTY read the form itself, which is
// authoritative, so they are never UNKNOWN. UNKNOWN never hides a field or drops its requirement ("Kritik UNKNOWN = REVIEW_REQUIRED",
// POL-DEFAULT-01): the field stays visible, keeps its requirement and is marked for review.
// The predicate is part of the field-set revision content, so it is versioned, four-eyes published and immutable with that revision.
// The client evaluator (frontend/src/product/dynamic-field-conditions.ts) implements the same table; both run
// contracts/dynamic-field-conditions.cases.v1.json.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DynamicFieldClause([property: JsonRequired] string Field, [property: JsonRequired] string Operator, string[]? Values)
{ public override string ToString() => nameof(DynamicFieldClause); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DynamicFieldCondition([property: JsonRequired] string Match, [property: JsonRequired] DynamicFieldClause[] Clauses)
{ public override string ToString() => nameof(DynamicFieldCondition); }

public enum Tri { False, True, Unknown }

/// <summary>Evaluated state of one field for the values at hand.</summary>
/// <param name="Visible">Shown on the form (a hidden field is neither shown nor required).</param>
/// <param name="Required">A value is needed before the host record is submitted.</param>
/// <param name="Review">A condition could not be decided (UNKNOWN): the field is shown and kept required as declared.</param>
/// <param name="HiddenValue">The field is hidden by its condition but still holds a value; the value is kept, not counted, and flagged.</param>
public sealed record DynamicFieldState(bool Visible, bool Required, bool Review, bool HiddenValue);

public static class DynamicFieldConditions
{
    public const string All = "ALL", Any = "ANY";
    public static readonly string[] Matches = [All, Any];
    public const string EqualsOp = "EQUALS", NotEquals = "NOT_EQUALS", In = "IN", Filled = "FILLED", Empty = "EMPTY";
    public static readonly string[] Operators = [EqualsOp, NotEquals, In, Filled, Empty];
    public const int MaxClauses = 10, MaxInValues = 50;

    public static IEnumerable<string> References(DynamicFieldDefinition f) =>
        new[] { f.VisibleWhen, f.RequiredWhen }.Where(c => c != null).SelectMany(c => c!.Clauses ?? []).Where(c => c != null).Select(c => c.Field).Where(k => k != null).Distinct(StringComparer.Ordinal);

    // Structural errors of the conditions of a field set (draft-time). `codes` returns the known codes of a list (published tenant list or
    // product list), or null when the list is not published yet; publication checks it again (see ValueErrors).
    public static void Validate(DynamicFieldDefinition[] fields, Action<string, string> add)
    {
        var byKey = new Dictionary<string, DynamicFieldDefinition>(StringComparer.Ordinal);
        foreach (var f in fields) if (f?.Key != null) byKey.TryAdd(f.Key, f);
        for (var i = 0; i < fields.Length; i++)
        {
            var f = fields[i];
            if (f == null) continue;
            if (f.Required && f.RequiredWhen != null) add($"fields[{i}].requiredWhen", "conflicting_rule");
            Check(f, f.VisibleWhen, $"fields[{i}].visibleWhen");
            Check(f, f.RequiredWhen, $"fields[{i}].requiredWhen");
        }
        // A cycle (A depends on B depends on A) has no order of evaluation.
        foreach (var key in Cyclic(fields)) add($"fields[{Array.FindIndex(fields, f => f?.Key == key)}].visibleWhen", "condition_cycle");

        void Check(DynamicFieldDefinition owner, DynamicFieldCondition? c, string path)
        {
            if (c == null) return;
            if (!Matches.Contains(c.Match)) add(path + ".match", "unknown_code");
            if (c.Clauses == null || c.Clauses.Length is 0 or > MaxClauses) { add(path + ".clauses", c.Clauses is { Length: > MaxClauses } ? "too_many" : "required"); return; }
            for (var j = 0; j < c.Clauses.Length; j++)
            {
                var clause = c.Clauses[j]; var at = $"{path}.clauses[{j}]";
                if (clause == null) { add(at, "invalid_body"); continue; }
                if (!Operators.Contains(clause.Operator)) { add(at + ".operator", "unknown_code"); continue; }
                if (clause.Field == owner.Key) { add(at + ".field", "self_reference"); continue; }
                if (clause.Field == null || !byKey.TryGetValue(clause.Field, out var target)) { add(at + ".field", "unknown_field"); continue; }
                if (!target.Active) { add(at + ".field", "field_inactive"); continue; }
                var values = clause.Values ?? [];
                var expected = clause.Operator switch { EqualsOp or NotEquals => values.Length == 1, In => values.Length is >= 1 and <= MaxInValues, _ => values.Length == 0 };
                if (!expected) { add(at + ".values", clause.Operator is Filled or Empty ? "not_allowed" : "invalid_count"); continue; }
                if (values.Distinct(StringComparer.Ordinal).Count() != values.Length) { add(at + ".values", "duplicate_code"); continue; }
                // Type compatibility: every compared value is a valid value of the referenced field. List membership is checked with the list (ValueErrors).
                foreach (var v in values)
                    if (target.Type == TenantDefinitionPolicy.Lookup ? v == null || v.Length is 0 or > 40 : TenantDefinitionPolicy.ValueError(target, v, null, null) != null || v == null)
                    { add(at + ".values", "invalid_value"); break; }
            }
        }
    }

    // Compared lookup codes that the referenced list does not hold: "fields[i].<rule>.clauses[j].values" → unknown_code. `codes` gives the known codes of a
    // list or null when it is not published; such a list counts as an error only when `strict` (publication), not while a draft is prepared.
    public static Dictionary<string, string[]> ValueErrors(DynamicFieldDefinition[] fields, Func<string, IReadOnlyCollection<string>?> codes, bool strict)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var byKey = fields.Where(f => f?.Key != null).GroupBy(f => f.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        for (var i = 0; i < fields.Length; i++)
            foreach (var (rule, c) in new[] { ("visibleWhen", fields[i]?.VisibleWhen), ("requiredWhen", fields[i]?.RequiredWhen) })
                for (var j = 0; c?.Clauses != null && j < c.Clauses.Length; j++)
                {
                    var clause = c.Clauses[j];
                    if (clause?.Field == null || !byKey.TryGetValue(clause.Field, out var target) || target.Type != TenantDefinitionPolicy.Lookup || target.ListCode == null) continue;
                    var known = codes(target.ListCode);
                    if (known == null ? strict : (clause.Values ?? []).Any(v => !known.Contains(v))) errors[$"fields[{i}].{rule}.clauses[{j}].values"] = ["unknown_code"];
                }
        return errors;
    }

    // Keys that take part in a dependency cycle (through either rule).
    public static string[] Cyclic(DynamicFieldDefinition[] fields)
    {
        var graph = fields.Where(f => f?.Key != null).GroupBy(f => f.Key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => References(g.First()).ToArray(), StringComparer.Ordinal);
        var state = new Dictionary<string, int>(StringComparer.Ordinal); var cyclic = new HashSet<string>(StringComparer.Ordinal); var stack = new List<string>();
        void Visit(string key)
        {
            state[key] = 1; stack.Add(key);
            foreach (var next in graph.GetValueOrDefault(key) ?? [])
            {
                if (!graph.ContainsKey(next)) continue;
                if (state.GetValueOrDefault(next) == 1) foreach (var k in stack.Skip(stack.IndexOf(next))) cyclic.Add(k);
                else if (state.GetValueOrDefault(next) == 0) Visit(next);
            }
            stack.RemoveAt(stack.Count - 1); state[key] = 2;
        }
        foreach (var key in graph.Keys) if (state.GetValueOrDefault(key) == 0) Visit(key);
        return [.. cyclic.Order(StringComparer.Ordinal)];
    }

    // The state of every field for the values at hand. Missing keys of `values` count as not answered.
    public static Dictionary<string, DynamicFieldState> Evaluate(IEnumerable<DynamicFieldDefinition> definitions, IReadOnlyDictionary<string, string?> values)
    {
        var fields = definitions.Where(f => f?.Key != null).GroupBy(f => f.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var visibility = new Dictionary<string, Tri>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        string? Value(string key) => values.TryGetValue(key, out var v) && v != null ? v : null;

        Tri Visible(string key)
        {
            if (visibility.TryGetValue(key, out var known)) return known;
            var f = fields[key];
            // An inactive field is only shown on a record that already holds a value; it is never required.
            if (!f.Active) return visibility[key] = Value(key) != null ? Tri.True : Tri.False;
            if (f.VisibleWhen == null) return visibility[key] = Tri.True;
            // A cycle cannot be published; should one be met anyway, the conservative answer is UNKNOWN.
            if (!visiting.Add(key)) return Tri.Unknown;
            var result = Condition(f.VisibleWhen);
            visiting.Remove(key);
            return visibility[key] = result;
        }

        Tri Clause(DynamicFieldClause c)
        {
            if (c?.Field == null || !fields.TryGetValue(c.Field, out var target) || !target.Active || !Operators.Contains(c.Operator)) return Tri.Unknown;
            // A referenced field hidden by its own condition does not apply: it reads as definitely empty.
            var v = Visible(c.Field) == Tri.False ? null : Value(c.Field);
            var vals = c.Values ?? [];
            return c.Operator switch
            {
                Filled => v != null ? Tri.True : Tri.False,
                Empty => v == null ? Tri.True : Tri.False,
                _ when v == null => Visible(c.Field) == Tri.False ? (c.Operator == NotEquals ? Tri.True : Tri.False) : Tri.Unknown,
                EqualsOp => vals.Length == 1 && Same(target.Type, v, vals[0]) ? Tri.True : Tri.False,
                NotEquals => vals.Length == 1 && Same(target.Type, v, vals[0]) ? Tri.False : Tri.True,
                In => vals.Any(x => Same(target.Type, v, x)) ? Tri.True : Tri.False,
                _ => Tri.Unknown,
            };
        }

        Tri Condition(DynamicFieldCondition c)
        {
            if (c.Clauses == null || c.Clauses.Length == 0 || !Matches.Contains(c.Match)) return Tri.Unknown;
            var results = c.Clauses.Select(Clause).ToArray();
            return c.Match == All
                ? results.Contains(Tri.False) ? Tri.False : results.Contains(Tri.Unknown) ? Tri.Unknown : Tri.True
                : results.Contains(Tri.True) ? Tri.True : results.Contains(Tri.Unknown) ? Tri.Unknown : Tri.False;
        }

        var states = new Dictionary<string, DynamicFieldState>(StringComparer.Ordinal);
        foreach (var (key, f) in fields)
        {
            var visible = Visible(key);
            var rule = !f.Active ? Tri.False : f.Required ? Tri.True : f.RequiredWhen == null ? Tri.False : Condition(f.RequiredWhen);
            var shown = visible != Tri.False;
            states[key] = new(shown, shown && rule != Tri.False, f.Active && (visible == Tri.Unknown || shown && rule == Tri.Unknown), !shown && Value(key) != null);
        }
        return states;
    }

    // Two values of the referenced field's type are the same: numbers by value, everything else by exact text.
    public static bool Same(string type, string a, string b) => type == TenantDefinitionPolicy.Number ? CanonicalNumber(a) is { } x && x == CanonicalNumber(b) : a.Trim() == b.Trim();

    // "+001.50" and "1.5" are one number; the text form avoids binary rounding and matches the client.
    public static string? CanonicalNumber(string value)
    {
        var s = value.Trim();
        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _)) return null;
        var negative = s.StartsWith('-'); s = s.TrimStart('+', '-');
        var parts = s.Split('.'); var whole = parts[0].TrimStart('0'); var fraction = parts.Length > 1 ? parts[1].TrimEnd('0') : "";
        if (whole.Length == 0) whole = "0";
        var text = fraction.Length > 0 ? whole + "." + fraction : whole;
        return negative && text != "0" ? "-" + text : text;
    }
}
