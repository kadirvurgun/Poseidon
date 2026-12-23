using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// 50.01 Rev3 §14-15: history and decisions are immutable in the audited SaveChanges path before any database access;
// the model carries the human-gate CHECK constraints.
[Trait("Category", "Unit")]
[Trait("Requirement", "SCREENS-SAFETY")]
public sealed class MocStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000c50c");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static MocRecord Head() => new() { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), MocNo = "FICTIONAL-MOC", Revision = 2 };

    [Fact]
    public void Revisions_decisions_and_vessel_links_cannot_be_rewritten()
    {
        using var db = Context();
        var revision = new MocRevision { TenantId = Tenant, VesselId = Guid.NewGuid(), MocId = Guid.NewGuid(), Revision = 3, State = "APPROVED", ReasonCode = "APPROVE" };
        db.Attach(revision); revision.ContentJson = "{\"tampered\":true}";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var decision = new MocDecision { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), MocId = Guid.NewGuid(), SubmittedRevision = 2, ReviewType = "SAFETY", Decision = "RETURN", Reason = "FICTIONAL reason" };
        db.Attach(decision); decision.Decision = "APPROVE";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear(); db.Attach(decision); db.Remove(decision);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var link = new MocVessel { TenantId = Tenant, MocId = Guid.NewGuid(), VesselId = Guid.NewGuid(), LeadVesselId = Guid.NewGuid() };
        db.Attach(link); link.LeadVesselId = Guid.NewGuid();
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        foreach (var row in new object[] { new MocStep { TenantId = Tenant, VesselId = Guid.NewGuid(), MocId = Guid.NewGuid(), Revision = 3, Action = "APPLY" }, new MocImpactAssessment { TenantId = Tenant, VesselId = Guid.NewGuid(), Id = Guid.NewGuid(), MocId = Guid.NewGuid() } })
        {
            db.Entry(row).State = EntityState.Deleted; Assert.Throws<InvalidOperationException>(() => db.SaveChanges()); db.ChangeTracker.Clear();
        }
        Assert.Empty(db.ChangeTracker.Entries<AuditEvent>());
    }

    [Fact]
    public void The_head_appends_exactly_one_revision_and_keeps_its_vessel_and_number()
    {
        using var db = Context();
        var skipped = Head(); db.Attach(skipped); skipped.Revision = 4;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var silent = Head(); db.Attach(silent); silent.State = "APPROVED";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var renamed = Head(); db.Attach(renamed); renamed.Revision = 3; renamed.MocNo = "OTHER";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var deleted = Head(); db.Attach(deleted); db.Remove(deleted);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Model_declares_the_human_gate_constraints()
    {
        using var db = Context();
        var model = db.GetService<IDesignTimeModel>().Model;
        string Checks<T>() => string.Join("\n", model.FindEntityType(typeof(T))!.GetCheckConstraints().Select(c => c.Sql));
        Assert.Contains("\"ApprovedRevision\"=\"Revision\"", Checks<MocRecord>());
        Assert.Contains("\"SubmittedBy\"<>\"ActorId\"", Checks<MocRecord>());
        Assert.Contains("\"Provenance\"<>'SyntheticUnverified' OR \"State\" IN ('DRAFT','CANCELLED')", Checks<MocRecord>());
        Assert.Contains("\"ReviewType\"<>'APPROVAL' OR \"Decision\"='APPROVE'", Checks<MocDecision>());
        Assert.Equal("hse", model.FindEntityType(typeof(MocRecord))!.GetSchema());
        Assert.Contains(model.FindEntityType(typeof(MocDecision))!.GetIndexes(),
            i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(["TenantId", "MocId", "SubmittedRevision", "ReviewType"]));
    }

    [Fact]
    public async Task Fixture_refuses_a_normal_tenant_context()
    {
        using var db = Context();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => MocFixtures.AddMissingAsync(db, [], TestContext.Current.CancellationToken));
    }
}
