using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// SHIP-RECORD-BOOKS: the history of a ship record, its book lines and the page signatures are append-only in the audited
// SaveChanges path; a record stays with its vessel and book and moves by one revision at a time. The database triggers
// hold the same rules for writes that do not pass this path.
[Trait("Category", "Unit")]
[Trait("Requirement", "SHIP-RECORD-BOOKS")]
public sealed class ShipRecordStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000051b0");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void History_lines_and_signatures_cannot_be_changed_or_removed()
    {
        using var db = Context();
        void Rejected(object entity, Action<object> change)
        {
            db.Attach(entity); change(entity);
            Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
            db.ChangeTracker.Clear();
        }
        Rejected(new ShipRecordRevision { TenantId = Tenant, RecordId = Guid.NewGuid(), Revision = 1 }, e => ((ShipRecordRevision)e).Reason = "FICTIONAL changed");
        Rejected(new ShipRecordRevision { TenantId = Tenant, RecordId = Guid.NewGuid(), Revision = 1 }, e => db.Remove(e));
        Rejected(new ShipRecordEntry { TenantId = Tenant, VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.Garbage, Sequence = 1, Hash = "a" }, e => ((ShipRecordEntry)e).Hash = "b");
        Rejected(new ShipRecordPage { TenantId = Tenant, VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.OilOne, FromSequence = 1, ToSequence = 2 }, e => db.Remove(e));
        Rejected(new ShipRecord { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.Garbage, Revision = 2 }, e => db.Remove(e));
        Rejected(new ShipRecord { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.Garbage, Revision = 2 }, e => ((ShipRecord)e).Kind = ShipRecordPolicy.OilOne);
        Rejected(new ShipRecord { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.Garbage, Revision = 2 }, e => ((ShipRecord)e).VesselId = Guid.NewGuid());
        // A head moves by exactly one revision.
        Rejected(new ShipRecord { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.Garbage, Revision = 2 }, e => ((ShipRecord)e).Revision = 4);
        Rejected(new ShipRecord { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), Kind = ShipRecordPolicy.Garbage, Revision = 2 }, e => ((ShipRecord)e).State = ShipRecordPolicy.Verified);
    }
}
