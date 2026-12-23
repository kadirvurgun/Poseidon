using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// OFF-07 (RAD-001-AC5): a completion request is immutable attributed lineage, enforced in the audited SaveChanges path before
// any database access; the model only admits PENDING_REVIEW requests captured while IN_PROGRESS, and an outcome can be a
// completion request only for the completion operation (never committed evidence, never a completion state).
[Trait("Category", "Unit")]
[Trait("Requirement", "RAD-001-AC5")]
public sealed class WorkOrderCompletionRequestStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000c007");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static WorkOrderCompletionRequest Request() => new() { TenantId = Tenant, Id = Guid.NewGuid(), VesselId = Guid.NewGuid(), WorkOrderId = Guid.NewGuid(), ActorId = Guid.NewGuid(),
        EnrollmentId = Guid.NewGuid(), CommandId = Guid.NewGuid(), ExecutionRevision = 3, ExecutionState = "IN_PROGRESS", EvidenceHash = new string('A', 64),
        Evaluation = "EVIDENCE_PRESENT_PENDING_HUMAN_REVIEW" };

    [Fact]
    public void Completion_request_cannot_be_rewritten_or_deleted()
    {
        using var db = Context();
        var request = Request();
        db.Attach(request); request.State = "COMPLETED";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var other = Request();
        db.Attach(other); db.Remove(other);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }

    [Fact]
    public void Model_admits_only_pending_review_requests_and_binds_results_to_their_operation()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        var request = model.FindEntityType(typeof(WorkOrderCompletionRequest))!;
        Assert.Equal("offline", request.GetSchema());
        var checks = string.Join("\n", request.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("\"State\" = 'PENDING_REVIEW'", checks);
        Assert.Contains("\"ExecutionState\" = 'IN_PROGRESS'", checks);
        Assert.Contains("\"Provenance\" = 'OfflineCapturedUnverified'", checks);
        Assert.DoesNotContain("VERIFIED", checks);
        Assert.Contains(request.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "ActorId", "CommandId"]));
        Assert.Contains(request.GetForeignKeys(), f => f.PrincipalEntityType.ClrType == typeof(WorkOrderOfflineOutcome));
        var outcome = string.Join("\n", model.FindEntityType(typeof(WorkOrderOfflineOutcome))!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("(\"Result\" <> 'Committed' OR \"Operation\" = 'work-order.execution-evidence.v1')", outcome);
        Assert.Contains("(\"Result\" <> 'CompletionRequested' OR \"Operation\" = 'work-order.completion-request.v1')", outcome);
        Assert.Equal("work-order.execution-evidence.v1", new WorkOrderOfflineOutcome().Operation);
    }
}
