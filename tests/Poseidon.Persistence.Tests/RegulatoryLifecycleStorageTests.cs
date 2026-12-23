using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// RAD-015: the qualification event store admits IN_PRINCIPLE and keeps transition evidence in a nullable
// column (legacy and DRAFT events carry none). Model-level only; the PostgreSQL proof is in the API tests.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-015")]
public sealed class RegulatoryLifecycleStorageTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a0151");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void The_state_constraint_lists_the_rad_015_order_and_evidence_is_an_optional_text_column()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        var events = model.FindEntityType(typeof(RegulatoryQualificationEvent))!;
        Assert.Equal("\"Revision\" > 0 AND \"State\" IN ('DRAFT','IN_REVIEW','IN_PRINCIPLE','ADOPTED','AWAITING','FUTURE_EFFECTIVE','IN_FORCE','SUPERSEDED')",
            Assert.Single(events.GetCheckConstraints()).Sql);
        var evidence = events.FindProperty(nameof(RegulatoryQualificationEvent.EvidenceJson))!;
        Assert.True(evidence.IsNullable); Assert.Equal("text", evidence.GetColumnType());
    }

    [Fact]
    public void One_migration_carries_the_change_after_the_retained_history()
    {
        using var db = Context();
        var ids = db.GetService<IMigrationsAssembly>().Migrations.Keys.Order(StringComparer.Ordinal).ToArray();
        var id = Assert.Single(ids, x => x.EndsWith("_Rad015RegulatoryLifecycle", StringComparison.Ordinal));
        Assert.True(Array.IndexOf(ids, id) > Array.IndexOf(ids, "20261212205521_PartCatalog"));
    }
}
