using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Persistence.Tests;

// IDENTITY-LOCAL-01 WP-D: the audited SaveChanges path refuses group/catalog/policy/platform rows that break the closed rules,
// before any database access (second line behind the API checks).
[Trait("Category", "Unit")]
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class LocalIdentityOrganizationGuardTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-4000-8000-00000000d0d0");
    private static readonly string Author = Guid.Parse("11111111-1111-4111-8111-111111111111").ToString("D");
    private static PoseidonDbContext Context() => new(
        SeedImporter.Options("Host=127.0.0.1;Port=1;Database=unreachable_guard_test;Username=unused"), Tenant, new ActorContext("user", "User", "request"));

    private static void RefusedModify(object row, Action change)
    {
        using var db = Context();
        db.Attach(row); change();
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    private static void RefusedDelete(object row)
    {
        using var db = Context();
        db.Attach(row); db.Remove(row);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    private static void RefusedAdd(object row)
    {
        using var db = Context();
        db.Add(row);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    private static IdentityPolicyRevision Revision(string state, string? decidedBy = null)
    {
        var r = new IdentityPolicyRevision { TenantId = Tenant, Revision = 1, State = state, MfaMode = "Optional", Reason = "FICTIONAL", AuthorId = Author, DecidedBy = decidedBy };
        r.Apply(Poseidon.Domain.LocalIdentityPolicy.Defaults);
        return r;
    }

    [Fact]
    public void Job_titles_and_groups_are_retired_never_deleted()
    {
        RefusedDelete(new JobTitle { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FLEET_MANAGER", Name = "FICTIONAL", Status = "Active", CreatedBy = Author });
        RefusedDelete(new UserGroup { TenantId = Tenant, Id = Guid.NewGuid(), Code = "FICTIONAL_GROUP", Name = "FICTIONAL", Status = "Active", CreatedBy = Author });
    }

    [Fact]
    public void Group_links_are_added_or_removed_never_edited()
    {
        var member = new UserGroupMember { TenantId = Tenant, GroupId = Guid.NewGuid(), MembershipId = Guid.NewGuid(), AddedBy = Author };
        RefusedModify(member, () => member.AddedBy = "someone-else");
        var role = new UserGroupRole { TenantId = Tenant, GroupId = Guid.NewGuid(), RoleId = Guid.NewGuid(), AddedBy = Author };
        RefusedModify(role, () => role.AddedAt = DateTimeOffset.UnixEpoch);
        var permission = new UserGroupPermission { TenantId = Tenant, GroupId = Guid.NewGuid(), Permission = "crew.read", AddedBy = Author };
        RefusedModify(permission, () => permission.AddedBy = "someone-else");
    }

    [Theory]
    [InlineData("human.review.decide")]
    [InlineData("certificate.verify.record")]
    [InlineData("identity.policy.approve")]
    public void A_decision_authority_never_enters_a_group(string permission) =>
        RefusedAdd(new UserGroupPermission { TenantId = Tenant, GroupId = Guid.NewGuid(), Permission = permission, AddedBy = Author });

    [Fact]
    public void A_policy_revision_starts_as_a_draft_and_its_author_never_decides_it()
    {
        RefusedAdd(Revision("Approved", Guid.NewGuid().ToString("D")));
        var draft = Revision("Draft");
        RefusedModify(draft, () => { draft.State = "Approved"; draft.DecidedBy = Author; });
        var unattributed = Revision("Draft");
        RefusedModify(unattributed, () => unattributed.State = "Rejected");
        RefusedDelete(Revision("Draft"));
    }

    [Fact]
    public void An_approved_revision_only_becomes_superseded_and_a_rejected_one_never_changes()
    {
        var approved = Revision("Approved", Guid.NewGuid().ToString("D"));
        RefusedModify(approved, () => { approved.State = "Superseded"; approved.PasswordMinLength = 8; });
        var reopened = Revision("Approved", Guid.NewGuid().ToString("D"));
        RefusedModify(reopened, () => reopened.State = "Draft");
        var rejected = Revision("Rejected", Guid.NewGuid().ToString("D"));
        RefusedModify(rejected, () => rejected.Reason = "rewritten");
    }

    [Fact]
    public void The_platform_setting_is_one_closed_row()
    {
        RefusedAdd(new PlatformSetting { TenantId = Tenant, TenancyMode = "Hybrid", DefaultTenantId = Tenant, UpdatedBy = Author });
        RefusedAdd(new PlatformSetting { TenantId = Tenant, Singleton = false, TenancyMode = "MultiTenant", DefaultTenantId = Tenant, UpdatedBy = Author });
        RefusedDelete(new PlatformSetting { TenantId = Tenant, TenancyMode = "SingleTenant", DefaultTenantId = Tenant, UpdatedBy = Author });
    }
}
