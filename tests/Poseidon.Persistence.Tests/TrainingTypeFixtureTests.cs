using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// MD-03 demo fixture: FICTIONAL training types that the product's own policy accepts, no asserted validity, and a tenant-bound,
// concurrency-checked model with the storage vocabularies equal to the domain ones.
public sealed class TrainingTypeFixtureTests
{
    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Fixture_types_pass_the_policy_with_unique_normalized_fictional_codes()
    {
        foreach (var (code, name, category) in TrainingTypeFixtures.Types)
        {
            Assert.Empty(TrainingTypePolicy.Validate(code, name, category, null, null, null, false));
            Assert.Equal(code, TrainingTypePolicy.NormalizeCode(code));
            Assert.StartsWith("KURGUSAL", code, StringComparison.Ordinal);
            Assert.StartsWith("KURGUSAL", name, StringComparison.Ordinal);
        }
        Assert.Equal(TrainingTypeFixtures.Types.Length, TrainingTypeFixtures.Types.Select(p => p.Code).Distinct().Count());
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Equal(TrainingTypeFixtures.Id(a, "X"), TrainingTypeFixtures.Id(a, "X"));
        Assert.NotEqual(TrainingTypeFixtures.Id(a, "X"), TrainingTypeFixtures.Id(b, "X"));
        Assert.Equal(TrainingTypePolicy.Statuses, TrainingTypeStorage.Statuses);
        Assert.Equal(TrainingTypePolicy.Categories, TrainingTypeStorage.Categories);
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Catalog_is_tenant_filtered_unique_per_tenant_and_concurrency_checked()
    {
        using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options, Guid.NewGuid(), new ActorContext("model-test", "System", "model"));
        var entity = db.Model.FindEntityType(typeof(TrainingType))!;
        Assert.NotNull(entity.GetDeclaredQueryFilters().SingleOrDefault());
        Assert.True(entity.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"])).IsUnique);
        Assert.True(entity.FindProperty("Version")!.IsConcurrencyToken);
        Assert.True(entity.FindProperty("ValidityMonths")!.IsNullable);
        Assert.Null(entity.FindProperty("ValidityMonths")!.GetDefaultValue());
        Assert.Equal(["TenantId", "Id"], entity.FindPrimaryKey()!.Properties.Select(p => p.Name));
    }
}
