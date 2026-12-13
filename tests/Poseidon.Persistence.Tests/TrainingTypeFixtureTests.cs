using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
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

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Matrix_requirements_and_plan_items_reference_the_type_tenant_bound_and_restrict_delete()
    {
        using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>()
            .UseNpgsql("Host=localhost;Database=model-only").Options, Guid.NewGuid(), new ActorContext("model-test", "System", "model"));
        foreach (var (owner, name) in new[] { (typeof(CrewCompetenceRequirement), "FK_CompetenceRequirements_TrainingType"), (typeof(HrTrainingPlanItem), "FK_TrainingPlanItems_TrainingType") })
        {
            var fk = db.Model.FindEntityType(owner)!.GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(TrainingType));
            Assert.Equal(["TenantId", "TrainingTypeId"], fk.Properties.Select(p => p.Name));
            Assert.Equal(["TenantId", "Id"], fk.PrincipalKey.Properties.Select(p => p.Name));
            Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
            Assert.Equal(name, fk.GetConstraintName());
            Assert.True(fk.Properties[1].IsNullable);
        }
        // Only a TRAINING or FAMILIARIZATION requirement may carry a training type.
        var check = db.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model.FindEntityType(typeof(CrewCompetenceRequirement))!.GetCheckConstraints().Single(c => c.Name == "CK_CrewCompetenceRequirement_TrainingType");
        Assert.Contains("'TRAINING', 'FAMILIARIZATION'", check.Sql, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Backfill_runs_only_on_an_administrative_import_context()
    {
        await using var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Guid.NewGuid(),
            new ActorContext("user", "User", "request"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => TrainingTypeLinkBackfill.RunAsync(db, TestContext.Current.CancellationToken));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void A_closed_plan_item_may_only_gain_its_catalog_link()
    {
        var tenant = Guid.NewGuid();
        HrTrainingPlanItem Closed() => new() { TenantId = tenant, Id = Guid.NewGuid(), PersonId = Guid.NewGuid(), Title = "FICTIONAL", RequirementCode = "FIC-BST",
            State = HrTrainingPlanPolicy.Cancelled, CreatedBy = "user", Revision = 2 };
        using (var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), tenant, new ActorContext("user", "User", "request")))
        {
            var row = Closed(); db.Attach(row); row.TrainingTypeId = Guid.NewGuid(); row.Title = "tampered";
            Assert.Contains("closed training plan item", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
        using (var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), tenant, new ActorContext("user", "User", "request")))
        {
            var row = Closed(); row.TrainingTypeId = Guid.NewGuid(); db.Attach(row); row.TrainingTypeId = Guid.NewGuid();
            // Re-pointing an existing link of a closed item is not a backfill.
            Assert.Contains("closed training plan item", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
        using (var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), tenant, new ActorContext("user", "User", "request")))
        {
            var row = Closed(); db.Attach(row); row.TrainingTypeId = Guid.NewGuid();
            // QA #3: a user (non-administrative) context may not add even the bare link to a closed item.
            Assert.Contains("closed training plan item", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
        using (var db = new PoseidonDbContext(SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Guid.Empty,
            new ActorContext("system:training-type-link-backfill", "System", Guid.NewGuid().ToString("D"), Source: "Migration"), administrativeImport: true))
        {
            var row = Closed(); db.Attach(row); row.TrainingTypeId = Guid.NewGuid();
            // The guard lets the backfill link through; the unreachable database is what stops this unit test.
            var error = Record.Exception(() => db.SaveChanges());
            Assert.DoesNotContain("closed training plan item", error?.Message ?? "", StringComparison.Ordinal);
        }
    }
}
