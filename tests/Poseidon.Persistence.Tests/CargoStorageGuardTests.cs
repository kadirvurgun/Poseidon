using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// SCREENS-CARGO: history is append-only, a declaration is never deleted or moved, and a confirmed, passed or not-applicable result is storable only with its rule and answers.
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
    public void Model_stores_a_positive_decision_only_with_its_rule_and_no_readiness_at_all()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model; var entity = model.FindEntityType(typeof(CargoReview))!;
        Assert.Contains("(\"Result\" IN ('VERIFIED','PASS','NOT_APPLICABLE'))=(\"RuleId\" IS NOT NULL) AND (\"RuleId\" IS NULL)=(\"RuleRevision\" IS NULL) AND (\"RuleId\" IS NULL)=(\"AnswersJson\" IS NULL)", string.Join(" ", entity.GetCheckConstraints().Select(c => c.Sql)), StringComparison.Ordinal);
        Assert.Contains(entity.GetForeignKeys(), k => k.PrincipalEntityType.ClrType == typeof(CompanyRule));
        // No column for a limit, a rule result or a readiness verdict exists in the schema; a ready result is read, never saved.
        Assert.DoesNotContain(model.GetEntityTypes().Where(e => e.GetSchema() == "cargo").SelectMany(e => e.GetProperties()), p => new[] { "Limit", "Ready", "Applicab", "Score" }.Any(x => p.Name.Contains(x, StringComparison.Ordinal)));
    }
}
