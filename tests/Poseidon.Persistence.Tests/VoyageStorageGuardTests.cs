using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// SCREENS-VOYAGE: history, assessments and decisions are append-only, heads are never deleted, and RELEASE is not a storable arrival decision.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-VOYAGE")]
public sealed class VoyageStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000a6001");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    public static TheoryData<object> Immutable => [new WatchHandoverRevision { TenantId = Tenant, HandoverId = Guid.NewGuid(), Revision = 1 }, new VoyageRevision { TenantId = Tenant, VoyageId = Guid.NewGuid(), Revision = 1 },
        new ArrivalAssessment { TenantId = Tenant, Id = Guid.NewGuid(), Sequence = 1 }, new ArrivalDecision { TenantId = Tenant, Id = Guid.NewGuid(), Sequence = 1 }];

    [Theory]
    [MemberData(nameof(Immutable), DisableDiscoveryEnumeration = true)]
    public void Recorded_steps_cannot_be_changed_or_deleted(object row)
    {
        foreach (var state in new[] { EntityState.Modified, EntityState.Deleted }) {
            using var db = Context(); db.Entry(row).State = state;
            Assert.Contains("append-only", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Heads_are_not_deleted_or_moved_to_another_vessel()
    {
        foreach (var row in new object[] { new WatchHandover { TenantId = Tenant, Id = Guid.NewGuid() }, new Voyage { TenantId = Tenant, Id = Guid.NewGuid() } }) {
            // VesselId is part of a key, so EF itself refuses to move a head to another vessel.
            using var db = Context(); db.Attach(row); Assert.Throws<InvalidOperationException>(() => { db.Entry(row).Property("VesselId").CurrentValue = Guid.NewGuid(); db.ChangeTracker.DetectChanges(); });
            db.ChangeTracker.Clear(); db.Entry(row).State = EntityState.Deleted;
            Assert.Contains("ownership", Assert.Throws<InvalidOperationException>(() => db.SaveChanges()).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Model_ties_a_ready_arrival_to_a_checklist_and_a_release_to_its_conditions()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string checks(Type type) => string.Join(" ", model.FindEntityType(type)!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("(\"Decision\"='RELEASE')=(\"ConditionsJson\" IS NOT NULL)", checks(typeof(ArrivalDecision)), StringComparison.Ordinal);
        Assert.Contains("\"State\"<>'READY' OR \"RuleId\" IS NOT NULL", checks(typeof(ArrivalAssessment)), StringComparison.Ordinal);
        Assert.Contains("(\"Action\"='ACCEPT')=\"StandingOrdersAcknowledged\"", checks(typeof(WatchHandoverRevision)), StringComparison.Ordinal);
    }
}
