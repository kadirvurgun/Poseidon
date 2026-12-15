using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// OFF-05 (RAD-001-AC2): offline permit-to-work lineage is immutable in the audited SaveChanges path before any database
// access; the enrollment may only renew its lease, be revoked once and bind its first public key; the "captured offline"
// provenance of an isolation point can never be cleared.
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-001-AC2")]
public sealed class PermitToWorkOfflineStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000af005");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    [Fact]
    public void Offline_outcome_and_lifecycle_rows_cannot_be_rewritten_or_deleted()
    {
        using var db = Context();
        var outcome = new PermitToWorkOfflineOutcome { TenantId = Tenant, ActorId = Guid.NewGuid(), CommandId = Guid.NewGuid(), Result = "MaterialConflict" };
        db.Attach(outcome); outcome.Result = "Committed";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var lifecycle = new PermitToWorkOfflineLifecycle { TenantId = Tenant, Id = Guid.NewGuid(), Action = "Enrolled" };
        db.Attach(lifecycle); db.Remove(lifecycle);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }

    [Fact]
    public void Enrollment_ownership_and_bound_key_are_immutable()
    {
        using var db = Context();
        var bound = new PermitToWorkOfflineEnrollment { TenantId = Tenant, Id = Guid.NewGuid(), ActorId = Guid.NewGuid(), VesselId = Guid.NewGuid(), PublicKey = "k1" };
        db.Attach(bound); bound.PublicKey = "k2";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var owned = new PermitToWorkOfflineEnrollment { TenantId = Tenant, Id = Guid.NewGuid(), ActorId = Guid.NewGuid(), VesselId = Guid.NewGuid() };
        db.Attach(owned); owned.VesselId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var revoked = new PermitToWorkOfflineEnrollment { TenantId = Tenant, Id = Guid.NewGuid(), ActorId = Guid.NewGuid(), VesselId = Guid.NewGuid(), RevokedAt = DateTimeOffset.UtcNow };
        db.Attach(revoked); revoked.RevokedAt = DateTimeOffset.UtcNow.AddMinutes(1);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Captured_offline_provenance_of_an_isolation_point_is_never_cleared()
    {
        using var db = Context();
        var point = new WorkPermitIsolation { TenantId = Tenant, VesselId = Guid.NewGuid(), PermitId = Guid.NewGuid(), Id = Guid.NewGuid(), Description = "FICTIONAL", Method = "FICTIONAL", CapturedOffline = true };
        db.Attach(point); point.CapturedOffline = false;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Model_carries_closed_operations_create_shape_single_resolution_and_permit_binding()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        var outcome = model.FindEntityType(typeof(PermitToWorkOfflineOutcome))!;
        var check = Assert.Single(outcome.GetCheckConstraints(), c => c.Name == "CK_PermitToWorkOfflineOutcome_State");
        Assert.Contains("'permit-to-work.draft.create.v1'", check.Sql); Assert.Contains("'ServerRetained'", check.Sql);
        Assert.DoesNotContain("APPROVE", check.Sql); Assert.DoesNotContain("ACTIVATE", check.Sql);
        var resolution = Assert.Single(outcome.GetIndexes(), i => i.GetDatabaseName() == "UX_PermitToWorkOfflineOutcome_Resolution");
        Assert.True(resolution.IsUnique); Assert.Equal("\"ParentCommandId\" IS NOT NULL", resolution.GetFilter());
        var permit = Assert.Single(outcome.GetForeignKeys(), f => f.GetConstraintName() == "FK_PermitToWorkOfflineOutcome_Permit");
        Assert.Equal(typeof(WorkPermit), permit.PrincipalEntityType.ClrType); Assert.Equal(DeleteBehavior.Restrict, permit.DeleteBehavior);
        Assert.Equal("offline", model.FindEntityType(typeof(PermitToWorkOfflineEnrollment))!.GetSchema());
        var windows = model.FindEntityType(typeof(OfflineLeaseWindowRecord))!;
        Assert.Contains(windows.GetCheckConstraints(), c => c.Sql.Contains("'PermitToWork'"));
    }
}
