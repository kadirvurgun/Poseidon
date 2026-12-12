using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// MD-04 demo fixture: FICTIONAL catalog parts that the product's own policy accepts, and a tenant-bound, concurrency-checked model.
public sealed class PartCatalogFixtureTests
{
    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Fixture_parts_pass_the_policy_with_unique_normalized_fictional_codes()
    {
        foreach (var (code, name, maker, number, unit, type) in PartCatalogFixtures.Parts)
        {
            Assert.Empty(PartCatalogPolicy.Validate(code, name, maker, number, unit, type, null, null, false));
            Assert.Equal(code, PartCatalogPolicy.NormalizeCode(code));
            Assert.StartsWith("KURGUSAL", code, StringComparison.Ordinal);
            Assert.StartsWith("FICT-", number, StringComparison.Ordinal);
        }
        Assert.Equal(PartCatalogFixtures.Parts.Length, PartCatalogFixtures.Parts.Select(p => p.Code).Distinct().Count());
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Equal(PartCatalogFixtures.Id(a, "X"), PartCatalogFixtures.Id(a, "X"));
        Assert.NotEqual(PartCatalogFixtures.Id(a, "X"), PartCatalogFixtures.Id(b, "X"));
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Catalog_is_tenant_filtered_unique_per_tenant_and_concurrency_checked()
    {
        using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options, Guid.NewGuid(), new ActorContext("model-test", "System", "model"));
        var entity = db.Model.FindEntityType(typeof(PartCatalogItem))!;
        Assert.NotNull(entity.GetDeclaredQueryFilters().SingleOrDefault());
        Assert.True(entity.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"])).IsUnique);
        Assert.True(entity.FindProperty("Version")!.IsConcurrencyToken);
        Assert.Equal(["TenantId", "Id"], entity.FindPrimaryKey()!.Properties.Select(p => p.Name));
    }
}
