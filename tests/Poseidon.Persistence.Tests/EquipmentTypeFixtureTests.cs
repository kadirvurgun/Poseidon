using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// MD-03 equipment types: FICTIONAL demo fixture types that the product's own policy accepts, a tenant-bound, concurrency-checked
// catalog model, the RESTRICT tenant-composite reference from an equipment record, and the backfill's administrative-only guard.
public sealed class EquipmentTypeFixtureTests
{
    private static PoseidonDbContext ModelOnly() => new(new DbContextOptionsBuilder<PoseidonDbContext>()
        .UseNpgsql("Host=localhost;Database=model-only").Options, Guid.NewGuid(), new ActorContext("model-test", "System", "model"));

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Fixture_types_pass_the_policy_with_unique_normalized_fictional_codes()
    {
        foreach (var (code, name, category) in EquipmentTypeFixtures.Types)
        {
            Assert.Empty(EquipmentTypePolicy.Validate(code, name, category, null));
            Assert.Equal(code, EquipmentTypePolicy.NormalizeCode(code));
            Assert.StartsWith("KURGUSAL", code, StringComparison.Ordinal);
            Assert.StartsWith("KURGUSAL", name, StringComparison.Ordinal);
        }
        Assert.Equal(EquipmentTypeFixtures.Types.Length, EquipmentTypeFixtures.Types.Select(p => p.Code).Distinct().Count());
        Assert.Equal(5, EquipmentTypeFixtures.Types.Length);
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Equal(EquipmentTypeFixtures.Id(a, "X"), EquipmentTypeFixtures.Id(a, "X"));
        Assert.NotEqual(EquipmentTypeFixtures.Id(a, "X"), EquipmentTypeFixtures.Id(b, "X"));
        // Distinct from the training type fixture ids for the same tenant and code.
        Assert.NotEqual(EquipmentTypeFixtures.Id(a, "X"), TrainingTypeFixtures.Id(a, "X"));
        Assert.Equal(EquipmentTypePolicy.Statuses, EquipmentTypeStorage.Statuses);
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Catalog_is_tenant_filtered_unique_per_tenant_and_concurrency_checked()
    {
        using var db = ModelOnly();
        var entity = db.Model.FindEntityType(typeof(EquipmentType))!;
        Assert.Equal(("core", "EquipmentTypes"), (entity.GetSchema(), entity.GetTableName()));
        Assert.NotNull(entity.GetDeclaredQueryFilters().SingleOrDefault());
        Assert.True(entity.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"])).IsUnique);
        Assert.True(entity.FindProperty("Version")!.IsConcurrencyToken);
        Assert.True(entity.FindProperty("Category")!.IsNullable);
        Assert.Null(entity.FindProperty("Category")!.GetDefaultValue());
        Assert.Equal(["TenantId", "Id"], entity.FindPrimaryKey()!.Properties.Select(p => p.Name));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Equipment_references_the_type_tenant_bound_and_restricts_delete()
    {
        using var db = ModelOnly();
        var fk = db.Model.FindEntityType(typeof(Asset))!.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(EquipmentType));
        Assert.Equal(["TenantId", "EquipmentTypeId"], fk.Properties.Select(p => p.Name));
        Assert.Equal(["TenantId", "Id"], fk.PrincipalKey.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal("FK_Assets_EquipmentType", fk.GetConstraintName());
        Assert.True(fk.Properties[1].IsNullable);
        // The free text stays: a record without a link keeps what was recorded (review required), nothing is dropped.
        Assert.NotNull(db.Model.FindEntityType(typeof(Asset))!.FindProperty(nameof(Asset.EquipmentType)));
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Catalog_part_references_the_type_tenant_bound_and_restricts_delete()
    {
        using var db = ModelOnly();
        var entity = db.Model.FindEntityType(typeof(PartCatalogItem))!;
        var fk = entity.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(EquipmentType));
        Assert.Equal(["TenantId", "EquipmentTypeId"], fk.Properties.Select(p => p.Name));
        Assert.Equal(["TenantId", "Id"], fk.PrincipalKey.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal("FK_PartCatalogItems_EquipmentType", fk.GetConstraintName());
        Assert.True(fk.Properties[1].IsNullable);
        // The free text stays (review required when unlinked) and holds any catalog type name.
        Assert.Equal(EquipmentTypePolicy.NameLimit, entity.FindProperty(nameof(PartCatalogItem.EquipmentType))!.GetMaxLength());
        Assert.Contains(entity.GetIndexes(), i => i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "EquipmentTypeId"]));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Backfill_runs_only_on_an_administrative_import_context()
    {
        await using var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Guid.NewGuid(),
            new ActorContext("user", "User", "request"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => EquipmentTypeLinkBackfill.RunAsync(db, TestContext.Current.CancellationToken));
    }
}
