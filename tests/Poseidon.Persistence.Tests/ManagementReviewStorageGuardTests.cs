using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// 63.04 §4: texts, meeting facts and history are immutable in the audited SaveChanges path before any database access.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-MGMT-REVIEW")]
public sealed class ManagementReviewStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000c50d");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static void Refused(object row, Action change)
    {
        using var db = Context();
        db.Attach(row); change(); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear(); db.Attach(row); db.Remove(row); Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }

    [Fact]
    public void Texts_meeting_facts_and_history_cannot_be_rewritten_or_deleted()
    {
        var item = new ManagementReviewItem { TenantId = Tenant, ReviewId = Guid.NewGuid() }; Refused(item, () => item.ContentJson = "{\"tampered\":true}");
        var fact = new ManagementReviewFact { TenantId = Tenant, ReviewId = Guid.NewGuid(), Id = Guid.NewGuid(), Text = "FICTIONAL" }; Refused(fact, () => fact.Text = "FICTIONAL changed");
        var entry = new ManagementReviewEvent { TenantId = Tenant, ReviewId = Guid.NewGuid(), Revision = 1, ReasonCode = "CREATE" }; Refused(entry, () => entry.ReasonCode = "CANCEL");
    }

    [Fact]
    public void The_head_moves_one_revision_at_a_time_and_keeps_its_identity()
    {
        static ManagementReview Head() => new() { TenantId = Tenant, Id = Guid.NewGuid(), CompanyId = Guid.NewGuid(), ReviewNo = "FICTIONAL-MR", Revision = 2 };
        var skipped = Head(); Refused(skipped, () => skipped.Revision = 4);
        var silent = Head(); Refused(silent, () => silent.State = "IN_PROGRESS");
        var renamed = Head(); Refused(renamed, () => { renamed.Revision = 3; renamed.ReviewNo = "OTHER"; });
        var moved = Head(); Refused(moved, () => { moved.Revision = 3; moved.PeriodTo = new(2030, 1, 1); });
    }

    [Fact]
    public void The_model_ties_an_approved_or_closed_review_to_the_company_rules()
    {
        using var db = Context(); var model = db.GetService<IDesignTimeModel>().Model;
        string Checks<T>() => string.Join("\n", model.FindEntityType(typeof(T))!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("\"State\" NOT IN ('PLANNED','RECORD_REVIEW','APPROVED','FOLLOW_UP','CLOSED') OR \"ReviewRuleId\" IS NOT NULL", Checks<ManagementReview>());
        Assert.Contains("(\"Action\"='COMPLETE')=(\"Evidence\" IS NOT NULL)", Checks<ManagementReviewStep>());
        Assert.Contains("\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED')", Checks<ManagementReview>());
        Assert.Contains("(\"SupersedesId\" IS NULL)=(\"CorrectionReason\" IS NULL)", Checks<ManagementReviewFact>());
        Assert.Contains("\"OccurredAt\"<=\"RecordedAt\"", Checks<ManagementReviewFact>());
        Assert.Equal("governance", model.FindEntityType(typeof(ManagementReview))!.GetSchema());
    }

    [Fact]
    public async Task Fixture_refuses_a_normal_tenant_context()
    {
        using var db = Context();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ManagementReviewFixtures.AddMissingAsync(db, [], TestContext.Current.CancellationToken));
    }
}
