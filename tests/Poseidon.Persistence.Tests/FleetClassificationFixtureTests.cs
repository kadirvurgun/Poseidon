using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// MD-02 demo fixture: FICTIONAL fleet groups and a starter vessel type catalog that the product's own policy accepts,
// and a model that keeps the vessel classification tenant-bound, kind-matched and delete-restricted.
public sealed class FleetClassificationFixtureTests
{
    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Fixture_definitions_pass_the_catalog_policy_with_unique_normalized_codes()
    {
        foreach (var (code, name, description) in FleetClassificationFixtures.Groups)
        {
            Assert.Empty(FleetClassificationPolicy.ValidateGroup(code, name, description, null, false));
            Assert.Equal(code, FleetClassificationPolicy.NormalizeCode(code));
            Assert.Contains("FICTIONAL", description, StringComparison.Ordinal);
        }
        foreach (var (code, name, kind) in FleetClassificationFixtures.Types)
        {
            Assert.Empty(FleetClassificationPolicy.ValidateType(code, name, kind.ToString(), null, false));
            Assert.Equal(code, FleetClassificationPolicy.NormalizeCode(code));
        }
        Assert.Equal(FleetClassificationFixtures.Groups.Length, FleetClassificationFixtures.Groups.Select(g => g.Code).Distinct().Count());
        Assert.Equal(FleetClassificationFixtures.Types.Length, FleetClassificationFixtures.Types.Select(t => t.Code).Distinct().Count());
        // Both kinds are offered, so a ship and a tug can each be classified.
        Assert.Contains(FleetClassificationFixtures.Types, t => t.Kind == VesselKind.Ship);
        Assert.Contains(FleetClassificationFixtures.Types, t => t.Kind == VesselKind.Tug);
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Fixture_ids_are_deterministic_per_tenant_and_kind()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.Equal(FleetClassificationFixtures.Id(a, "vessel-type", "BULK"), FleetClassificationFixtures.Id(a, "vessel-type", "BULK"));
        Assert.NotEqual(FleetClassificationFixtures.Id(a, "vessel-type", "BULK"), FleetClassificationFixtures.Id(b, "vessel-type", "BULK"));
        Assert.NotEqual(FleetClassificationFixtures.Id(a, "vessel-type", "BULK"), FleetClassificationFixtures.Id(a, "fleet-group", "BULK"));
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Vessel_classification_references_are_tenant_bound_kind_matched_and_restrict_delete()
    {
        using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options, Guid.NewGuid(), new ActorContext("model-test", "System", "model"));
        var vessel = db.Model.FindEntityType(typeof(Vessel))!;
        var group = vessel.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(FleetGroup));
        Assert.Equal(["TenantId", "FleetGroupId"], group.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Restrict, group.DeleteBehavior);
        var type = vessel.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(VesselType));
        Assert.Equal(["TenantId", "VesselTypeId", "Kind"], type.Properties.Select(p => p.Name));
        Assert.Equal(["TenantId", "Id", "Kind"], type.PrincipalKey.Properties.Select(p => p.Name));
        Assert.Equal(DeleteBehavior.Restrict, type.DeleteBehavior);
        foreach (var catalog in new[] { typeof(FleetGroup), typeof(VesselType) })
        {
            var entity = db.Model.FindEntityType(catalog)!;
            Assert.NotNull(entity.GetDeclaredQueryFilters().SingleOrDefault());
            Assert.True(entity.GetIndexes().Single(i => i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "Code"])).IsUnique);
            Assert.True(entity.FindProperty("Version")!.IsConcurrencyToken);
        }
    }
}
