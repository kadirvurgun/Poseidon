using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT5-ACCESS: the documented module/level mapping covers the whole server allow-list. Every permission is either in exactly one module or in
// the reviewed exclusion list; a new permission therefore fails here until it is placed deliberately.
[Trait("Category", "Unit")]
[Trait("Requirement", "UAT5-ACCESS")]
public sealed class TenantRoleCatalogTests
{
    private static readonly string[] Excluded = ["audit.read", "identity.account.manage", "identity.account.read", "identity.group.manage",
        "identity.group.read", "identity.impersonate", "identity.policy.approve", "identity.policy.manage", "identity.policy.read",
        "identity.provider.manage", "identity.session.manage", "identity.title.manage", "import.reconciliation.sign", "membership.manage",
        "membership.read", "membership.security.suspend", "mode.cross", "mode.tug", "pilot.gate.decide", "pilot.gate.read",
        "pilot.gate.support.record", "pilot.metrics.contribute", "pilot.metrics.read", "pilot.program.decide", "pilot.program.manage",
        "pilot.program.read", "pilot.program.record", "pilot.program.triage", "platform.tenant.manage", "platform.tenant.read",
        "record.purge.approve", "regulatory.facts.attest", "regulatory.qualify", "regulatory.review.verdict", "remoteops.ingest", "role.draft", "role.publish",
        "uat.attest", "uat.read", "uat.record", "uat.threshold.record"];

    [Fact]
    public void Every_trusted_permission_is_mapped_or_explicitly_excluded()
    {
        var unmapped = ActorResolver.KnownPermissions.Where(p => TenantRolePolicy.Classify(p) == null).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(Excluded, unmapped);
        Assert.All(ActorResolver.KnownPermissions.Where(p => TenantRolePolicy.Classify(p) != null),
            p => Assert.Contains(TenantRolePolicy.Classify(p)!.Value.Module, TenantRolePolicy.Modules));
    }

    [Fact]
    public void Every_decision_authority_of_the_catalog_needs_approve_or_manage()
    {
        foreach (var permission in ActorResolver.KnownPermissions.Where(p => MembershipRoleBundles.IsDecisionAuthority(p) || TenantRolePolicy.IsApproval(p)))
            if (TenantRolePolicy.Classify(permission) is { } c) Assert.True(c.Level >= AccessLevel.Approve, permission);
        var create = TenantRolePolicy.Permissions(TenantRolePolicy.Modules.ToDictionary(m => m, _ => AccessLevel.Create), ActorResolver.KnownPermissions, false);
        Assert.DoesNotContain(create, MembershipRoleBundles.IsDecisionAuthority);
        Assert.NotEmpty(create);
    }

    [Fact]
    public void Role_publication_is_a_decision_right_outside_every_bundle_and_drafting_is_in_the_tenant_admin_bundle()
    {
        Assert.True(MembershipRoleBundles.IsDecisionAuthority("role.publish"));
        Assert.DoesNotContain(MembershipRoleBundles.All, b => b.Permissions.Contains("role.publish"));
        Assert.Contains("role.draft", MembershipRoleBundles.Find("tenant-admin")!.Permissions);
        Assert.Contains("role.draft", ActorResolver.KnownPermissions);
    }
}
