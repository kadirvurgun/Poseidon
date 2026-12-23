using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT3-DYNFIELD-CONDITIONS-20261207 (PO UAT-DYN-02 / AUD-04): conditional visibility and requirement of added fields. FICTIONAL content only.
// Sources: 09.01 §3 (three-valued logic, UNKNOWN → review) and §7 (operators), 54.04 paragraphs 128/592/620.
[Trait("Requirement", "UAT3-DYNFIELD-CONDITIONS")]
public sealed class DynamicFieldConditionTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static DynamicFieldDefinition Field(string key, string type = TenantDefinitionPolicy.Text, bool required = false, string? list = null, bool active = true,
        DynamicFieldCondition? visible = null, DynamicFieldCondition? requiredWhen = null) =>
        new(key, "FICTIONAL " + key, type, required, list, 10, active, null, visible, requiredWhen);
    private static DynamicFieldCondition When(string field, string op, params string[] values) => new(DynamicFieldConditions.All, [new(field, op, values)]);
    private static Dictionary<string, string[]> Errors(params DynamicFieldDefinition[] fields) => TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], fields));

    public sealed record SharedCase(string Id, string Description, DynamicFieldDefinition[] Fields, Dictionary<string, string?> Values,
        Dictionary<string, DynamicFieldState> Expected, string[] Missing, string? RecordType = null, Dictionary<string, RecordAttributeValue>? Attributes = null);
    private sealed record SharedCases(int Version, SharedCase[] Cases);

    public static TheoryData<string> CaseIds() { var data = new TheoryData<string>(); foreach (var c in Load()) data.Add(c.Id); return data; }
    private static SharedCase[] Load()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        var path = Path.Combine(root?.FullName ?? throw new InvalidOperationException("repository root not found"), "contracts", "dynamic-field-conditions.cases.v1.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("cases").Deserialize<SharedCase[]>(Json)!;
    }

    // The same cases run in frontend/src/product/dynamic-field-conditions.test.ts: server and client agree on every state.
    [Theory, MemberData(nameof(CaseIds))]
    public void Shared_cases_give_the_expected_states_and_missing_list(string id)
    {
        var c = Load().Single(x => x.Id == id);
        Assert.DoesNotContain(TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], c.Fields), c.RecordType), e => !e.Value.Contains("field_inactive"));
        var states = DynamicFieldConditions.Evaluate(c.Fields, c.Values, c.Attributes);
        foreach (var (key, expected) in c.Expected) Assert.Equal((id, key, expected), (id, key, states[key]));
        Assert.Equal(c.Missing, TenantDefinitionPolicy.MissingValues(c.Fields, c.Values, c.Attributes));
    }

    [Fact]
    public void An_unanswered_controlling_field_never_hides_a_required_field()
    {
        // POL-DEFAULT-01 / 09.01 §3: UNKNOWN is not FALSE. The dependent field stays required and is marked for review.
        var fields = new[] { Field("a"), Field("b", required: true, visible: When("a", DynamicFieldConditions.EqualsOp, "X")) };
        var state = DynamicFieldConditions.Evaluate(fields, new Dictionary<string, string?>())["b"];
        Assert.True(state.Visible); Assert.True(state.Required); Assert.True(state.Review);
        Assert.Equal(["extra_field:b"], TenantDefinitionPolicy.MissingValues(fields, new Dictionary<string, string?>()));
        Assert.Empty(TenantDefinitionPolicy.MissingValues(fields, new Dictionary<string, string?> { ["a"] = "Y" }));
    }

    [Fact]
    public void Validation_rejects_unknown_self_inactive_and_cyclic_references()
    {
        var errors = Errors(Field("a", visible: When("a", DynamicFieldConditions.Filled)), Field("b", visible: When("zz", DynamicFieldConditions.Filled)),
            Field("c", visible: When("d", DynamicFieldConditions.Filled)), Field("d", active: false));
        Assert.Equal(["self_reference"], errors["fields[0].visibleWhen.clauses[0].field"]);
        Assert.Equal(["unknown_field"], errors["fields[1].visibleWhen.clauses[0].field"]);
        Assert.Equal(["field_inactive"], errors["fields[2].visibleWhen.clauses[0].field"]);
        var cycle = Errors(Field("p", visible: When("q", DynamicFieldConditions.Filled)), Field("q", requiredWhen: When("r", DynamicFieldConditions.Filled)),
            Field("r", visible: When("p", DynamicFieldConditions.Empty)), Field("s", visible: When("p", DynamicFieldConditions.Filled)));
        Assert.Equal(["condition_cycle"], cycle["fields[0].visibleWhen"]);
        Assert.Equal(["condition_cycle"], cycle["fields[1].visibleWhen"]);
        Assert.Equal(["condition_cycle"], cycle["fields[2].visibleWhen"]);
        Assert.False(cycle.ContainsKey("fields[3].visibleWhen"));
        Assert.Equal(["p", "q", "r"], DynamicFieldConditions.Cyclic([Field("p", visible: When("q", "FILLED")), Field("q", visible: When("r", "FILLED")), Field("r", visible: When("p", "FILLED"))]));
    }

    [Fact]
    public void Validation_checks_operator_value_count_and_type()
    {
        var errors = Errors(Field("n", TenantDefinitionPolicy.Number), Field("y", TenantDefinitionPolicy.YesNo), Field("d", TenantDefinitionPolicy.Date),
            Field("t1", visible: When("n", DynamicFieldConditions.EqualsOp, "abc")),
            Field("t2", visible: When("y", DynamicFieldConditions.EqualsOp, "no")),
            Field("t3", visible: When("d", DynamicFieldConditions.In, "2026-12-07", "07.12.2026")),
            Field("t4", visible: When("n", DynamicFieldConditions.EqualsOp, "1", "2")),
            Field("t5", visible: When("n", DynamicFieldConditions.Filled, "1")),
            Field("t6", visible: When("n", "CONTAINS", "1")),
            Field("t7", visible: new("SOME", [new("n", DynamicFieldConditions.Filled, null)])),
            Field("t8", visible: new(DynamicFieldConditions.Any, [])),
            Field("t9", visible: When("n", DynamicFieldConditions.In, "1", "1")),
            Field("t10", required: true, requiredWhen: When("n", DynamicFieldConditions.Filled)),
            Field("ok", visible: new(DynamicFieldConditions.Any, [new("n", DynamicFieldConditions.In, ["1.5", "-2"]), new("y", DynamicFieldConditions.EqualsOp, ["true"]), new("d", DynamicFieldConditions.Empty, [])])));
        Assert.Equal(["invalid_value"], errors["fields[3].visibleWhen.clauses[0].values"]);
        Assert.Equal(["invalid_value"], errors["fields[4].visibleWhen.clauses[0].values"]);
        Assert.Equal(["invalid_value"], errors["fields[5].visibleWhen.clauses[0].values"]);
        Assert.Equal(["invalid_count"], errors["fields[6].visibleWhen.clauses[0].values"]);
        Assert.Equal(["not_allowed"], errors["fields[7].visibleWhen.clauses[0].values"]);
        Assert.Equal(["unknown_code"], errors["fields[8].visibleWhen.clauses[0].operator"]);
        Assert.Equal(["unknown_code"], errors["fields[9].visibleWhen.match"]);
        Assert.Equal(["required"], errors["fields[10].visibleWhen.clauses"]);
        Assert.Equal(["duplicate_code"], errors["fields[11].visibleWhen.clauses[0].values"]);
        Assert.Equal(["conflicting_rule"], errors["fields[12].requiredWhen"]);
        Assert.DoesNotContain(errors.Keys, k => k.StartsWith("fields[13]", StringComparison.Ordinal));
    }

    [Fact]
    public void Lookup_values_must_exist_in_the_list_strictly_at_publication()
    {
        var fields = new[] { Field("pp", TenantDefinitionPolicy.Lookup, list: "PRIO"), Field("qq", visible: When("pp", DynamicFieldConditions.In, "HIGH", "URGENT")) };
        Assert.Empty(Errors(fields));
        var known = new Dictionary<string, IReadOnlyCollection<string>> { ["PRIO"] = ["LOW", "HIGH"] };
        Assert.Equal(["unknown_code"], DynamicFieldConditions.ValueErrors(fields, l => known.GetValueOrDefault(l), false)["fields[1].visibleWhen.clauses[0].values"]);
        // An unpublished list is not an error while the draft is prepared, but it is at publication.
        Assert.Empty(DynamicFieldConditions.ValueErrors(fields, _ => null, false));
        Assert.Single(DynamicFieldConditions.ValueErrors(fields, _ => null, true));
        Assert.Empty(DynamicFieldConditions.ValueErrors([fields[0], Field("qq", visible: When("pp", DynamicFieldConditions.EqualsOp, "HIGH"))], l => known.GetValueOrDefault(l), true));
    }

    [Fact]
    public void A_published_definition_without_conditions_still_reads()
    {
        // Revisions stored before this change have no condition members; they deserialize with no condition (always visible).
        var old = JsonSerializer.Deserialize<TenantDefinitionContent>("""{"name":null,"items":[],"fields":[{"key":"a1","label":"A","type":"TEXT","required":true,"listCode":null,"order":1,"active":true,"help":null}]}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })!;
        Assert.Null(old.Fields[0].VisibleWhen);
        Assert.Equal(["extra_field:a1"], TenantDefinitionPolicy.MissingValues(old.Fields, new Dictionary<string, string?>()));
    }

    [Theory]
    [InlineData("+01.50", "1.5")]
    [InlineData("-0", "0")]
    [InlineData("10", "10.000")]
    [InlineData("-.5", "-0.5")]
    public void Numbers_compare_by_value(string a, string b) => Assert.True(DynamicFieldConditions.Same(TenantDefinitionPolicy.Number, a, b));

    [Fact]
    public void The_fictional_seed_example_is_a_valid_conditional_field()
    {
        var content = new TenantDefinitionContent(null, [], [Field("kurgusal_oncelik", TenantDefinitionPolicy.Lookup, true, "KURGUSAL_ONCELIK"),
            Field("kurgusal_gerekce", required: true, visible: When("kurgusal_oncelik", DynamicFieldConditions.EqualsOp, "HIGH"))]);
        Assert.Empty(TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, content));
        Assert.Equal(["extra_field:kurgusal_gerekce"], TenantDefinitionPolicy.MissingValues(content.Fields, new Dictionary<string, string?> { ["kurgusal_oncelik"] = "HIGH" }));
        Assert.Empty(TenantDefinitionPolicy.MissingValues(content.Fields, new Dictionary<string, string?> { ["kurgusal_oncelik"] = "LOW" }));
    }

    // UAT4-FIELDS-ATTR-20261207: conditions on the host record's own attributes (per-host registry).
    [Fact]
    [Trait("Requirement", "UAT4-FIELDS-ATTR")]
    public void Record_attribute_references_are_validated_against_the_host_registry()
    {
        var onType = Field("fa", visible: When("record.type", DynamicFieldConditions.EqualsOp, "SOFTWARE"));
        Assert.Empty(TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], [onType]), TenantDefinitionPolicy.Moc));
        // Unknown attribute for the host, and no host at all.
        var unknown = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], [Field("fa", visible: When("record.vesselType", DynamicFieldConditions.Filled))]), TenantDefinitionPolicy.Moc);
        Assert.Equal(["unknown_attribute"], unknown["fields[0].visibleWhen.clauses[0].field"]);
        Assert.Equal(["unknown_attribute"], Errors(onType)["fields[0].visibleWhen.clauses[0].field"]);
        // A code outside the product list, and a value of the wrong type.
        var code = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], [Field("fa", visible: When("record.type", DynamicFieldConditions.In, "SOFTWARE", "NOT_A_TYPE"))]), TenantDefinitionPolicy.Moc);
        Assert.Equal(["unknown_code"], code["fields[0].visibleWhen.clauses[0].values"]);
        var type = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], [Field("fa", visible: When("record.temporary", DynamicFieldConditions.EqualsOp, "maybe"))]), TenantDefinitionPolicy.Moc);
        Assert.Equal(["invalid_value"], type["fields[0].visibleWhen.clauses[0].values"]);
        // A field key can never be mistaken for an attribute (keys have no dot).
        Assert.All(DynamicFieldHostAttributes.ByRecordType.Keys, t => Assert.Contains(t, TenantDefinitionPolicy.RecordTypes));
    }

    [Fact]
    [Trait("Requirement", "UAT4-FIELDS-ATTR")]
    public void Host_attribute_values_cover_every_registered_attribute_and_keep_unanswered_as_null()
    {
        var values = DynamicFieldHostAttributes.Values(TenantDefinitionPolicy.Moc, new Dictionary<string, string?> { ["type"] = "SOFTWARE" });
        Assert.Equal(("SOFTWARE", null as string), (values["type"].Value, values["temporary"].Value));
        var field = Field("fa", required: true, visible: When("record.temporary", DynamicFieldConditions.EqualsOp, "true"));
        var state = DynamicFieldConditions.Evaluate([field], new Dictionary<string, string?>(), values)["fa"];
        Assert.Equal((true, true, true), (state.Visible, state.Required, state.Review));
    }
}
