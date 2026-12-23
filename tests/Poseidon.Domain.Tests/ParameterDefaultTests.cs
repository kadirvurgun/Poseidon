using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UXF-03 (PO UAT 21.12.2026): every tenant setting has a documented default; a tenant without a value of its own uses the
// default (effective = company value ?? default); a SAFETY source default is never in effect without an approved company value.
[Trait("Requirement", "UXF-03")]
public sealed class ParameterDefaultTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.Parse("10000000-0000-4000-8000-000000000001");
    private static readonly ParameterScopeLevel[] Chain = [new("TENANT", Tenant), new("GLOBAL", null)];
    private static readonly string NoSelector = ParameterValuePolicy.Hash("{}");

    private static ParameterCandidate Approved(string value, DateTimeOffset from) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 2, "TENANT", Tenant, NoSelector, "VALUE", value, from, null, from, new string('a', 64));

    public static TheoryData<string> TenantSettingKeys()
    {
        var data = new TheoryData<string>();
        foreach (var d in ParameterRegistry.Definitions.Skip(12)) data.Add(d.Key);
        return data;
    }

    [Fact]
    public void Tenant_settings_are_registered_after_the_foundation_with_unique_keys()
    {
        Assert.True(ParameterRegistry.Definitions.Count > 12);
        Assert.Equal(ParameterRegistry.Definitions.Count, ParameterRegistry.Definitions.Select(d => d.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(ParameterRegistry.Definitions.Skip(12), d =>
        {
            Assert.True(d.Writable);
            Assert.Contains("TENANT", d.AllowedScopes);
            Assert.Empty(d.RequiredSelectors);
            Assert.NotNull(d.ApprovedProductDefault);
            Assert.Contains(d.Type.Type, new[] { "INTEGER", "BOOLEAN" });
            Assert.Equal(d.Risk != "SAFETY", d.ProductDefaultDeploymentAccepted);
            Assert.Same(d, ParameterRegistry.Find(d.Key));
        });
    }

    [Theory]
    [MemberData(nameof(TenantSettingKeys))]
    public void The_default_is_a_valid_value_of_its_own_type(string key)
    {
        var d = ParameterRegistry.Find(key)!;
        var (json, error) = ParameterValuePolicy.Value(d, JsonDocument.Parse(d.ApprovedProductDefault!).RootElement);
        Assert.Null(error);
        Assert.Equal(d.ApprovedProductDefault, json);
    }

    [Theory]
    [MemberData(nameof(TenantSettingKeys))]
    public void Without_a_company_value_the_accepted_default_is_effective_and_a_safety_default_is_not(string key)
    {
        var d = ParameterRegistry.Find(key)!;
        var result = ParameterResolver.Resolve(d, Chain, NoSelector, [], Now, Now);
        if (d.ProductDefaultDeploymentAccepted)
        {
            Assert.Equal("RESOLVED", result.Status);
            Assert.Equal(d.ApprovedProductDefault, result.ValueJson);
            Assert.True(result.FallbackUsed);
            Assert.Equal("GLOBAL", result.SourceScope);
        }
        else
        {
            Assert.Equal("SAFETY", d.Risk);
            Assert.Equal("UNCONFIGURED", result.Status);
            Assert.Null(result.ValueJson);
            Assert.Contains("PRODUCT_DEFAULT_NOT_DEPLOYMENT_ACCEPTED", result.ReasonCodes);
        }
    }

    [Fact]
    public void An_approved_company_value_wins_over_the_default_and_the_default_returns_by_a_new_approved_value()
    {
        var d = ParameterRegistry.Definitions.Skip(12).First(x => x.ProductDefaultDeploymentAccepted && x.Type.Type == "INTEGER");
        var other = (d.Type.Minimum ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (other == d.ApprovedProductDefault) other = d.Type.Maximum!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var company = ParameterResolver.Resolve(d, Chain, NoSelector, [Approved(other, Now.AddDays(-2))], Now, Now);
        Assert.Equal("RESOLVED", company.Status); Assert.Equal(other, company.ValueJson); Assert.False(company.FallbackUsed);
        Assert.Equal("TENANT", company.SourceScope);
        // "Varsayılana dön": a later approved value equal to the default is the company's value again, in the same audited lineage.
        var reset = ParameterResolver.Resolve(d, Chain, NoSelector, [Approved(other, Now.AddDays(-2)), Approved(d.ApprovedProductDefault!, Now.AddDays(-1))], Now, Now);
        Assert.Equal(d.ApprovedProductDefault, reset.ValueJson);
    }

    [Fact]
    public void A_safety_setting_resolves_only_after_an_approved_company_value()
    {
        var d = ParameterRegistry.Definitions.Skip(12).First(x => x.Risk == "SAFETY");
        Assert.Equal("UNCONFIGURED", ParameterResolver.Resolve(d, Chain, NoSelector, [], Now, Now).Status);
        var approved = ParameterResolver.Resolve(d, Chain, NoSelector, [Approved(d.ApprovedProductDefault!, Now.AddMinutes(-1))], Now, Now);
        Assert.Equal("RESOLVED", approved.Status); Assert.Equal(d.ApprovedProductDefault, approved.ValueJson);
    }
}
