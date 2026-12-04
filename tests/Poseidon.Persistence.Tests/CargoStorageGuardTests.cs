using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// SCREENS-CARGO: history is append-only, a declaration is never deleted or moved, and no confirmed, passed or not-applicable result is storable.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-CARGO")]
public sealed class CargoStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a6203");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void History_cannot_be_changed_or_deleted()
    {
        foreach (var state in new[] { EntityState.Modified, EntityState.Deleted })
            foreach (var row in new Func<object>[] { () => new CargoCaseRevision { TenantId = Tenant, CaseId = Guid.NewGuid(), Revision = 1 }, () => new CargoObservation { TenantId = Tenant, Id = Guid.NewGuid() },
                () => new CargoReview { TenantId = Tenant, CaseId = Guid.NewGuid(), Revision = 1 } }) {
                using var db = Context(); db.Entry(row()).State = state;
                Assert.Contains("append-only", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
            }
    }

    [Fact]
    public void Declarations_are_not_deleted_or_moved()
    {
        void Refused(string message, Action<PoseidonDbContext, CargoCase> change) {
            using var db = Context(); var row = new CargoCase { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid() }; db.Attach(row); change(db, row);
            Assert.Contains(message, Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
        // The ship is part of the key, so a file cannot be moved to another one at all.
        Refused("immutable", (db, row) => db.Entry(row).State = EntityState.Deleted); Refused("part of a key", (_, row) => row.VesselId = Guid.NewGuid());
    }

    [Fact]
    public void Model_cannot_store_a_confirmed_or_passed_result()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        var review = string.Join(" ", model.FindEntityType(typeof(CargoReview))!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("\"Result\" IN ('REJECTED','INCONCLUSIVE')", review, StringComparison.Ordinal); Assert.Contains("\"Result\" IN ('UNKNOWN','FAIL')", review, StringComparison.Ordinal);
        foreach (var value in new[] { "VERIFIED", "PASS", "NOT_APPLICABLE" }) Assert.DoesNotContain($"'{value}'", review, StringComparison.Ordinal);
        var observation = string.Join(" ", model.FindEntityType(typeof(CargoObservation))!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("\"Kind\"='CREW_COMPETENCE' AND \"Outcome\" IN ('UNKNOWN')", observation, StringComparison.Ordinal);
        // No column for a limit, a rule result or a readiness verdict exists in the schema.
        Assert.DoesNotContain(model.GetEntityTypes().Where(e => e.GetSchema() == "cargo").SelectMany(e => e.GetProperties()), p => new[] { "Limit", "Ready", "Applicab", "Score" }.Any(x => p.Name.Contains(x, StringComparison.Ordinal)));
    }
}
