using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// UAT4-SIMOPS-01 (50.01 Rev3 paragraphs 176-177, 831-838): the review events are append-only, the head moves one revision at a time and stays with its
// vessel and permit, all before any database access; the model carries the human-decision CHECK and the one-live-review-per-permit index.
[Trait("Category", "Unit")]
[Trait("Requirement", "UAT4-SIMOPS-01")]
public sealed class SimopsReviewStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000c51c");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static SimopsReview Head() => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), PermitId = Guid.NewGuid(), Revision = 2, ContentHash = new string('a', 64) };

    [Fact]
    public void Review_events_are_append_only()
    {
        using var db = Context();
        var e = new SimopsReviewEvent { TenantId = Tenant, VesselId = Guid.NewGuid(), ReviewId = Guid.NewGuid(), Revision = 3, Action = "APPROVE", State = "APPROVED", Reason = "FICTIONAL reason" };
        db.Attach(e); e.Reason = "FICTIONAL rewritten";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear(); db.Attach(e); db.Remove(e);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }

    [Fact]
    public void The_head_appends_exactly_one_revision_and_keeps_its_vessel_and_permit()
    {
        using var db = Context();
        var skipped = Head(); db.Attach(skipped); skipped.Revision = 4;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var silent = Head(); db.Attach(silent); silent.State = "APPROVED";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var moved = Head(); db.Attach(moved); moved.Revision = 3; moved.PermitId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var relabelled = Head(); db.Attach(relabelled); relabelled.Revision = 3; relabelled.Provenance = "SyntheticUnverified";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var deleted = Head(); db.Attach(deleted); db.Remove(deleted);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void The_model_keeps_decisions_human_independent_and_one_live_review_per_permit()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        var head = model.FindEntityType(typeof(SimopsReview))!;
        var check = head.GetCheckConstraints().Single(c => c.Name == "CK_SimopsReview_State").Sql;
        Assert.Contains("\"DecidedBy\"<>\"SubmittedBy\"", check);
        Assert.Contains("(\"State\"<>'APPROVED' OR \"Decision\"='APPROVE')", check);
        Assert.Contains("\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','WITHDRAWN')", check);
        var live = head.GetIndexes().Single(i => i.GetDatabaseName() == "IX_SimopsReviews_LivePermit");
        Assert.True(live.IsUnique); Assert.Equal("\"State\"<>'WITHDRAWN'", live.GetFilter());
        Assert.Equal(["TenantId", "PermitId"], live.Properties.Select(p => p.Name));
        var events = model.FindEntityType(typeof(SimopsReviewEvent))!.GetCheckConstraints().Single().Sql;
        Assert.Contains("'SUBMIT','APPROVE','RETURN','REJECT','REVISE','WITHDRAW'", events);
        Assert.Equal("FK_SimopsReview_Permit", head.GetForeignKeys().Single().GetConstraintName());
        Assert.NotNull(model.FindEntityType(typeof(WorkPermitIsolation))!.FindProperty(nameof(WorkPermitIsolation.AssetId)));
    }
}
