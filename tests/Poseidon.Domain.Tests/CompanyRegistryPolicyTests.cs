using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-03 company registry: closed query keys and filter values, and the vessel registry company filter.
public sealed class CompanyRegistryPolicyTests
{
    private static KeyValuePair<string, int>[] Query(params (string Key, int Count)[] pairs) =>
        pairs.Select(p => new KeyValuePair<string, int>(p.Key, p.Count)).ToArray();

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Query_keys_are_a_closed_set_each_given_once()
    {
        Assert.True(CompanyRegistryPolicy.IsQueryClosed(Query()));
        Assert.True(CompanyRegistryPolicy.IsQueryClosed(Query(("q", 1), ("status", 1), ("sort", 1), ("dir", 1), ("offset", 1), ("limit", 1))));
        Assert.True(CompanyRegistryPolicy.IsQueryClosed(Query(("Limit", 1))));
        Assert.False(CompanyRegistryPolicy.IsQueryClosed(Query(("tenantId", 1))));
        Assert.False(CompanyRegistryPolicy.IsQueryClosed(Query(("kind", 1))));
        Assert.False(CompanyRegistryPolicy.IsQueryClosed(Query(("q", 2))));
    }

    [Theory]
    [Trait("Requirement", "MD-03")]
    [InlineData(null, true)]
    [InlineData("all", true)]
    [InlineData("Draft", true)]
    [InlineData("Active", true)]
    [InlineData("Inactive", true)]
    [InlineData("active", false)]
    [InlineData("Retired", false)]
    [InlineData("NotApplicable", false)]
    [InlineData("", false)]
    public void Status_filter_is_the_legal_entity_lifecycle_or_all(string? status, bool valid) =>
        Assert.Equal(valid, CompanyRegistryPolicy.IsStatusFilter(status));

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Sort_direction_and_search_are_bounded()
    {
        foreach (var key in new[] { "code", "name", "status", "vessels" }) Assert.True(CompanyRegistryPolicy.IsSort(key));
        Assert.True(CompanyRegistryPolicy.IsSort(null));
        Assert.False(CompanyRegistryPolicy.IsSort("tenantId")); Assert.False(CompanyRegistryPolicy.IsSort("Code"));
        Assert.True(CompanyRegistryPolicy.IsDirection("asc")); Assert.True(CompanyRegistryPolicy.IsDirection("desc")); Assert.True(CompanyRegistryPolicy.IsDirection(null));
        Assert.False(CompanyRegistryPolicy.IsDirection("up"));
        Assert.True(CompanyRegistryPolicy.IsSearch(new string('x', 100))); Assert.True(CompanyRegistryPolicy.IsSearch(null));
        Assert.False(CompanyRegistryPolicy.IsSearch(new string('x', 101))); Assert.False(CompanyRegistryPolicy.IsSearch("a\nb"));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Vessel_registry_company_filter_takes_a_company_id_only()
    {
        var id = Guid.NewGuid();
        Assert.True(CompanyRegistryPolicy.IsCompanyFilter(null, out var none) && none == null);
        Assert.True(CompanyRegistryPolicy.IsCompanyFilter(id.ToString("D"), out var parsed) && parsed == id);
        Assert.False(CompanyRegistryPolicy.IsCompanyFilter("none", out _));
        Assert.False(CompanyRegistryPolicy.IsCompanyFilter(Guid.Empty.ToString("D"), out _));
        Assert.False(CompanyRegistryPolicy.IsCompanyFilter(id.ToString("N"), out _));
        Assert.False(CompanyRegistryPolicy.IsCompanyFilter("", out _));
    }
}
