using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UXF-08: the English wording of company list entries, code list values, added fields and list names. Stored content without
// the new members reads and writes exactly as before; the English wording is optional and bounded like its Turkish text.
public sealed class BilingualDefinitionTextTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static CompanyRuleContent List(params RuleItem[] items) => CompanyRuleContent.Empty with { Items = items };

    [Fact]
    [Trait("Requirement", "UXF-08")]
    public void Company_list_entries_take_an_optional_english_wording()
    {
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Ports, List(new RuleItem("TRIST", "İstanbul", null, null, null, TextEn: "Istanbul"))));
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.PtwWorkTypes, List(new RuleItem("HOT", "Sıcak çalışma", null, null, null, TextEn: "Hot work"))));
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Certificates, List(new RuleItem("IOPP", "IOPP sertifikası", CompanyRulePolicy.AllVessels, null, null, TextEn: null))));
        // Questions and texts of other rules carry no English wording here; an over-long or blank wording is refused.
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Arrival, CompanyRuleContent.Empty with { Items = [new RuleItem("Q1", "Soru", "port", true, false, TextEn: "Question")] }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Ports, List(new RuleItem("TRIST", "İstanbul", null, null, null, TextEn: new string('a', 5000)))));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Ports, List(new RuleItem("TRIST", "İstanbul", null, null, null, TextEn: "   "))));
    }

    [Fact]
    [Trait("Requirement", "UXF-08")]
    public void Stored_rule_items_without_english_wording_round_trip_unchanged()
    {
        const string stored = """{"key":"TRIST","text":"İstanbul","area":null,"required":null,"allowNotApplicable":null}""";
        var item = JsonSerializer.Deserialize<RuleItem>(stored, Web)!;
        Assert.Null(item.TextEn);
        Assert.DoesNotContain("textEn", JsonSerializer.Serialize(item, Web), StringComparison.Ordinal);
        var withEnglish = JsonSerializer.Deserialize<RuleItem>("""{"key":"TRIST","text":"İstanbul","area":null,"required":null,"allowNotApplicable":null,"textEn":"Istanbul"}""", Web)!;
        Assert.Equal("Istanbul", withEnglish.TextEn);
        Assert.Contains("\"textEn\":\"Istanbul\"", JsonSerializer.Serialize(withEnglish, Web), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "UXF-08")]
    public void Code_list_values_and_list_name_take_an_optional_english_wording()
    {
        var content = new TenantDefinitionContent("Hasar türleri", [new LookupItem("DENT", "Ezik", true, 10, LabelEn: "Dent"), new LookupItem("CRACK", "Çatlak", true, 20)], [], NameEn: "Damage types");
        Assert.Empty(TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.LookupList, content));
        var bad = content with { NameEn = " ", Items = [new LookupItem("DENT", "Ezik", true, 10, LabelEn: new string('x', TenantDefinitionPolicy.MaxLabel + 1))] };
        var errors = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.LookupList, bad);
        Assert.Equal(["invalid_text"], errors["nameEn"]);
        Assert.Equal(["invalid_text"], errors["items[0].labelEn"]);
    }

    [Fact]
    [Trait("Requirement", "UXF-08")]
    public void Added_fields_take_an_optional_english_label_and_help()
    {
        var field = new DynamicFieldDefinition("hull_note", "Gövde notu", TenantDefinitionPolicy.Text, false, null, 10, true, "Kısa açıklama", LabelEn: "Hull note", HelpEn: "Short note");
        Assert.Empty(TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new TenantDefinitionContent(null, [], [field]), TenantDefinitionPolicy.Moc));
        var bad = field with { LabelEn = "a\u0001b", HelpEn = new string('h', TenantDefinitionPolicy.MaxHelp + 1) };
        var errors = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new TenantDefinitionContent(null, [], [bad]), TenantDefinitionPolicy.Moc);
        Assert.Equal(["invalid_text"], errors["fields[0].labelEn"]);
        Assert.Equal(["invalid_text"], errors["fields[0].helpEn"]);
    }

    [Fact]
    [Trait("Requirement", "UXF-08")]
    public void Stored_definition_content_without_english_wording_round_trips_unchanged()
    {
        const string stored = """{"name":"Hasar türleri","items":[{"code":"DENT","label":"Ezik","active":true,"order":10}],"fields":[]}""";
        var content = JsonSerializer.Deserialize<TenantDefinitionContent>(stored, Web)!;
        Assert.Null(content.NameEn);
        Assert.Null(content.Items[0].LabelEn);
        var written = JsonSerializer.Serialize(content, Web);
        Assert.DoesNotContain("nameEn", written, StringComparison.Ordinal);
        Assert.DoesNotContain("labelEn", written, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "UXF-08")]
    public void English_wording_of_a_column_is_optional_and_bounded()
    {
        var errors = new Dictionary<string, string[]>();
        BilingualText.Validate(errors, "descriptionEn", null, 500);
        BilingualText.Validate(errors, "notesEn", "  ", 1000);
        Assert.Empty(errors);
        BilingualText.Validate(errors, "descriptionEn", new string('d', 501), 500);
        Assert.Equal(["too_long"], errors["descriptionEn"]);
        Assert.Null(BilingualText.Normalize("   "));
        Assert.Equal("Spare parts", BilingualText.Normalize("  Spare parts "));
    }
}
