using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// QA RAD-005 m1/m2 (docs/phases/PRODUCT-UX-22.md): the age limit of the last check and the dotted software version case are the company's
// CYBER_INVENTORY_RULE, read only in its approved version. No host and no database: the rule reference, the reading of its content and the
// exported contract of the fleet inventory page.
[Trait("Requirement", "RAD-005")]
public sealed class CyberInventoryRuleUnitTests
{
    private static CompanyRule Rule(CompanyRuleContent content, bool approved) => new() {
        TenantId = Guid.NewGuid(), Id = Guid.NewGuid(), Kind = CompanyRulePolicy.CyberInventory, Revision = 2, State = approved ? CompanyRulePolicy.Approved : CompanyRulePolicy.Draft,
        ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json), ApprovedAt = approved ? DateTimeOffset.UnixEpoch : null, ApprovedBy = approved ? Guid.NewGuid() : null };
    private static CompanyRuleContent Content(int? days, bool dotted) => CompanyRuleContent.Empty with { Title = "FICTIONAL inventory rule", Basis = "FICTIONAL basis",
        Items = days is { } d ? [new("MAX-AGE", "FICTIONAL check", CompanyRulePolicy.VerificationMaxAge, null, null, IntervalDays: d)] : [], AcceptableAreas = dotted ? [CompanyRulePolicy.DottedVersions] : [] };

    [Fact]
    public void An_approved_rule_reaches_the_inventory_with_its_limit_and_allowed_case()
    {
        var rule = Rule(Content(180, true), approved: true);
        var reference = Assert.IsType<CompanyRuleRefDto>(CompanyRuleEndpoints.Ref(rule));
        Assert.Equal((CompanyRulePolicy.CyberInventory, 2L), (reference.Kind, reference.Revision));
        Assert.Equal(180, Assert.Single(reference.Items).IntervalDays);
        Assert.Equal([CompanyRulePolicy.DottedVersions], reference.AcceptableAreas);
        Assert.Equal(new CyberAssetPolicy.InventoryRule(180, true), CyberAssetPolicy.Rule(CompanyRuleEndpoints.Content(rule)));
    }

    [Fact]
    public void A_draft_rule_is_never_shown_as_the_rule_in_use()
    {
        Assert.Null(CompanyRuleEndpoints.Ref(Rule(Content(30, true), approved: false)));
        // An approved rule without a limit and without the case: no age limit and dotted versions stay refused.
        Assert.Equal(new CyberAssetPolicy.InventoryRule(null, false), CyberAssetPolicy.Rule(CompanyRuleEndpoints.Content(Rule(Content(null, false), approved: true))));
    }

    [Fact]
    public void Without_a_rule_the_page_reports_no_limit_and_no_dotted_versions()
    {
        var page = new CyberFleetAssetPage([], false, "AVAILABLE", [], [], false, CyberAssetPolicy.DeviceClasses, CyberAssetPolicy.ConnectionStates, CyberAssetPolicy.Criticalities);
        Assert.Null(page.InventoryRule); Assert.Null(page.VerificationMaxAgeDays); Assert.False(page.DottedVersionsAllowed);
        // The refusal of a dotted version stays the registered 422 network code.
        Assert.Equal(422, CyberAccess.Status(CyberTextPolicy.Network));
    }

    [Fact]
    public void The_exported_contract_describes_the_rule_fields_of_the_fleet_inventory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Poseidon.slnx"))) dir = dir.Parent;
        using var contract = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "contracts", "openapi.v1.json")));
        var properties = contract.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("CyberFleetAssetPage").GetProperty("properties");
        foreach (var name in new[] { "inventoryRule", "verificationMaxAgeDays", "dottedVersionsAllowed" }) Assert.True(properties.TryGetProperty(name, out _), name);
    }
}
