using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// UAT5-ACCESS: published role content is frozen, the effective pointer only moves forward, roles/revisions/assignments are never deleted,
// a synthetic role is never published (54.02 Rev4 paragraphs 54, 204, 210, 220).
[Trait("Category", "Unit")]
[Trait("Requirement", "UAT5-ACCESS")]
public sealed class TenantRoleStorageGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-0000000ad501");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));
    private static TenantRoleRevision Revision(string state, string author = "author") => new() { TenantId = Tenant, RoleId = Guid.NewGuid(), Revision = 1, State = state,
        Grants = "fleet=View", Permissions = "directory.read", ContentHash = new string('a', 64), Reason = "reason", AuthorId = author,
        PublishedBy = state is "Published" or "Superseded" ? "publisher" : null, PublishedAt = state is "Published" or "Superseded" ? DateTimeOffset.UnixEpoch : null };

    [Fact]
    public void Published_content_is_frozen_and_only_moves_to_superseded()
    {
        using var db = Context();
        var published = Revision("Published");
        db.Attach(published); published.Grants = "fleet=Manage";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var again = Revision("Published");
        db.Attach(again); again.State = "Draft";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var removed = Revision("Superseded");
        db.Attach(removed); db.Remove(removed);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void A_draft_is_never_published_by_its_author_and_a_revision_starts_as_a_draft()
    {
        using var db = Context();
        var draft = Revision("Draft");
        db.Attach(draft); draft.State = "Published"; draft.PublishedBy = "author"; draft.PublishedAt = DateTimeOffset.UnixEpoch;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.Add(Revision("Published"));
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var bad = Revision("Draft"); bad.Grants = "fleet=Root";
        db.Add(bad);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Role_identity_is_immutable_and_a_synthetic_role_is_never_published()
    {
        using var db = Context();
        var role = new TenantRole { TenantId = Tenant, Id = Guid.NewGuid(), Code = "CAPTAIN", Name = "Captain", CreatedBy = "author", Provenance = "SyntheticUnverified" };
        db.Attach(role); role.PublishedRevision = 1;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var other = new TenantRole { TenantId = Tenant, Id = Guid.NewGuid(), Code = "CAPTAIN", Name = "Captain", CreatedBy = "author", PublishedRevision = 2 };
        db.Attach(other); other.Automated = true;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var back = new TenantRole { TenantId = Tenant, Id = Guid.NewGuid(), Code = "CAPTAIN", Name = "Captain", CreatedBy = "author", PublishedRevision = 2 };
        db.Attach(back); back.PublishedRevision = 1;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.Add(new TenantRole { TenantId = Tenant, Id = Guid.NewGuid(), Code = "captain", Name = "Captain", CreatedBy = "author" });
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void An_assignment_is_removed_once_and_never_deleted_or_reopened()
    {
        using var db = Context();
        var removed = new TenantRoleAssignment { TenantId = Tenant, Id = Guid.NewGuid(), RoleId = Guid.NewGuid(), MembershipId = Guid.NewGuid(), Status = "Removed",
            AssignedBy = "admin", RemovedBy = "admin", RemovedAt = DateTimeOffset.UnixEpoch };
        db.Attach(removed); removed.Status = "Active";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        var active = new TenantRoleAssignment { TenantId = Tenant, Id = Guid.NewGuid(), RoleId = Guid.NewGuid(), MembershipId = Guid.NewGuid(), Status = "Active", AssignedBy = "admin" };
        db.Attach(active); db.Remove(active);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.Add(new TenantRoleAssignment { TenantId = Tenant, Id = Guid.NewGuid(), RoleId = Guid.NewGuid(), MembershipId = Guid.NewGuid(), Status = "Removed", AssignedBy = "admin" });
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }
}
