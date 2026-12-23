using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// USER-ADMIN-01 / UA-AC-02..05: least privilege (grant ≤ grantor), closed bundles, no decision authority in bundles,
// self-modification and the administrator predicate used by the last-admin guard (13.03 §9 paragraph:102-104).
[Trait("Requirement", "USER-ADMIN-01")]
public sealed class MembershipGrantPolicyTests
{
    private static readonly HashSet<string> Known = new(MembershipRoleBundles.All.SelectMany(b => b.Permissions)
        .Concat(["membership.security.suspend", "departure.decide", "crew.write"]), StringComparer.Ordinal);
    private static readonly Guid Admin = Guid.NewGuid();
    private static Grantor Holding(params string[] permissions) => new(Admin, permissions, true, true);
    private static Grantor All() => Holding([.. Known]);
    private static GrantRequest Request(string[]? bundles, string[]? permissions = null, bool read = true, bool manage = false, VesselAccess[]? vessels = null) =>
        new(bundles, permissions, read, manage, vessels);

    [Fact]
    public void Bundles_are_closed_distinct_and_carry_no_decision_authority()
    {
        Assert.Equal(10, MembershipRoleBundles.All.Count);
        Assert.Equal(MembershipRoleBundles.Codes.Length, MembershipRoleBundles.Codes.Distinct().Count());
        Assert.Equal(MembershipRoleBundles.All.Count, MembershipRoleBundles.All.Select(b => b.RoleId).Distinct().Count());
        // SYSADMIN-01: the system administrator is the one catalog-resolved bundle; the 13.03 bundles stay decision-free.
        Assert.Equal([MembershipRoleBundles.SystemAdministratorCode], MembershipRoleBundles.All.Where(b => b.CatalogResolved).Select(b => b.Code));
        foreach (var bundle in MembershipRoleBundles.All.Where(b => !b.CatalogResolved))
        {
            Assert.Contains("directory.read", bundle.Permissions);
            Assert.Equal(bundle.Permissions.Length, bundle.Permissions.Distinct().Count());
            Assert.StartsWith("13.03", bundle.Locator);
            Assert.DoesNotContain(bundle.Permissions, MembershipRoleBundles.IsDecisionAuthority);
        }
        Assert.True(MembershipRoleBundles.IsDecisionAuthority("departure.decide"));
        Assert.True(MembershipRoleBundles.IsDecisionAuthority("membership.security.suspend"));
        Assert.True(MembershipRoleBundles.IsDecisionAuthority("human.verify"));
        Assert.True(MembershipRoleBundles.IsDecisionAuthority("reward.program.publish"));
        Assert.False(MembershipRoleBundles.IsDecisionAuthority("human.review.read"));
        Assert.Contains("membership.manage", MembershipRoleBundles.Find("tenant-admin")!.Permissions);
        Assert.DoesNotContain(MembershipRoleBundles.All.Where(b => b.Code != "tenant-admin" && !b.CatalogResolved), b => b.Permissions.Any(p => p.StartsWith("membership.", StringComparison.Ordinal)));
        Assert.Equal("membership", MembershipRoleBundles.Module("membership.manage"));
    }

    [Fact]
    public void A_grant_never_exceeds_the_grantor_authority()
    {
        var limited = Holding([.. MembershipRoleBundles.Find("read-only")!.Permissions]);
        var bundle = MembershipGrantPolicy.Validate(Request(["master"]), limited, Known);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], bundle.Errors["bundles"]);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], bundle.Errors["bundles.master"]);
        var individual = MembershipGrantPolicy.Validate(Request(["read-only"], ["crew.write"]), limited, Known);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], individual.Errors["permissions"]);
        var scope = MembershipGrantPolicy.Validate(Request(["read-only"], manage: true), new Grantor(Admin, [.. Known], true, false), Known);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], scope.Errors["tenantWideManage"]);
        var ok = MembershipGrantPolicy.Validate(Request(["read-only"]), limited, Known);
        Assert.True(ok.Valid);
        Assert.False(ok.Administrator);
    }

    [Fact]
    public void Bundles_and_individual_permissions_are_closed_and_canonical()
    {
        Assert.Equal(["required"], MembershipGrantPolicy.Validate(Request([]), All(), Known).Errors["bundles"]);
        Assert.Equal(["unknown_bundle"], MembershipGrantPolicy.Validate(Request(["captain"]), All(), Known).Errors["bundles"]);
        Assert.Equal(["duplicate"], MembershipGrantPolicy.Validate(Request(["master", "master"]), All(), Known).Errors["bundles"]);
        Assert.Equal(["unknown_permission"], MembershipGrantPolicy.Validate(Request(["master"], ["root.all"]), All(), Known).Errors["permissions"]);
        Assert.Equal(["duplicate"], MembershipGrantPolicy.Validate(Request(["master"], ["crew.write", "crew.write"]), All(), Known).Errors["permissions"]);
        var outcome = MembershipGrantPolicy.Validate(Request(["tug-master", "master"], ["departure.decide"]), All(), Known);
        Assert.True(outcome.Valid);
        Assert.Equal(["master", "tug-master"], outcome.Bundles);
        Assert.Equal(["departure.decide"], outcome.IndividualPermissions);
        Assert.Equal(outcome.EffectivePermissions.Order(StringComparer.Ordinal), outcome.EffectivePermissions);
        Assert.Contains("mode.tug", outcome.EffectivePermissions);
        Assert.Contains("departure.decide", outcome.EffectivePermissions);
    }

    [Fact]
    public void Scope_is_required_and_vessel_grants_are_distinct()
    {
        Assert.Equal(["required"], MembershipGrantPolicy.Validate(Request(["read-only"], read: false), All(), Known).Errors["scope"]);
        var vessel = Guid.NewGuid();
        Assert.True(MembershipGrantPolicy.Validate(Request(["read-only"], read: false, vessels: [new(vessel, false)]), All(), Known).Valid);
        Assert.Equal(["duplicate"], MembershipGrantPolicy.Validate(Request(["read-only"], vessels: [new(vessel, false), new(vessel, true)]), All(), Known).Errors["vesselGrants"]);
        Assert.Equal(["invalid"], MembershipGrantPolicy.Validate(Request(["read-only"], vessels: [new(Guid.Empty, false)]), All(), Known).Errors["vesselGrants"]);
    }

    [Fact]
    public void Administrator_predicate_requires_manage_scope_permission_and_bundle()
    {
        var admin = MembershipGrantPolicy.Validate(Request(["tenant-admin"], manage: true), All(), Known);
        Assert.True(admin.Valid);
        Assert.True(admin.Administrator);
        Assert.False(MembershipGrantPolicy.Validate(Request(["tenant-admin"], manage: false), All(), Known).Administrator);
        Assert.False(MembershipGrantPolicy.Validate(Request(["read-only"], manage: true), All(), Known).Administrator);
        Assert.False(MembershipGrantPolicy.IsAdministrator(["membership.manage", "directory.read"], true, 0));
    }

    [Fact]
    public void Own_membership_is_never_self_editable()
    {
        Assert.True(MembershipGrantPolicy.IsSelf(Admin, Admin));
        Assert.False(MembershipGrantPolicy.IsSelf(Admin, Guid.NewGuid()));
    }

    // SYSADMIN-01 (PO request 13.12.2026): the system administrator expands to the whole catalog minus platform, release gates and expert verdicts.
    [Fact]
    public void The_system_administrator_expands_to_the_catalog_without_release_gates_or_expert_verdicts()
    {
        string[] catalog = ["directory.read", "membership.manage", "role.publish", "identity.policy.approve", "identity.impersonate", "departure.decide",
            "hse.ptw.approve", "platform.tenant.manage", "uat.attest", "uat.read", "pilot.gate.decide", "regulatory.review.verdict", "regulatory.qualify",
            "regulatory.facts.attest", "regulatory.draft.read", "directory.read"];
        var bundle = MembershipRoleBundles.Find(MembershipRoleBundles.SystemAdministratorCode)!;
        Assert.True(bundle.CatalogResolved);
        Assert.Empty(bundle.Permissions);
        Assert.Equal(["departure.decide", "directory.read", "hse.ptw.approve", "identity.impersonate", "identity.policy.approve", "membership.manage",
            "regulatory.draft.read", "role.publish"], bundle.Expand(catalog));
        Assert.Equal(MembershipRoleBundles.Find("master")!.Permissions, MembershipRoleBundles.Find("master")!.Expand(catalog));
        Assert.True(MembershipRoleBundles.IsSystemAdministrator(["read-only", "system-admin"]));
        Assert.False(MembershipRoleBundles.IsSystemAdministrator(["tenant-admin"]));
        Assert.False(MembershipRoleBundles.IsSystemAdministrator(null));
    }

    [Fact]
    public void Only_a_grantor_holding_everything_the_system_administrator_expands_to_can_grant_it()
    {
        var known = new HashSet<string>(Known.Concat(["role.publish", "identity.policy.approve", "uat.attest", "platform.tenant.manage"]), StringComparer.Ordinal);
        var expansion = MembershipRoleBundles.SystemAdministratorPermissions(known);
        Assert.DoesNotContain("uat.attest", expansion);
        Assert.DoesNotContain("platform.tenant.manage", expansion);
        // A tenant administrator (membership.manage without the module and decision rights) is refused and the bundle is named.
        var tenantAdmin = Holding([.. MembershipRoleBundles.Find("tenant-admin")!.Permissions]);
        var refused = MembershipGrantPolicy.Validate(Request([MembershipRoleBundles.SystemAdministratorCode]), tenantAdmin, known);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], refused.Errors["bundles"]);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], refused.Errors["bundles.system-admin"]);
        // Missing one single permission of the expansion is enough to refuse.
        var almost = Holding([.. expansion.Where(p => p != "role.publish")]);
        Assert.False(MembershipGrantPolicy.Validate(Request([MembershipRoleBundles.SystemAdministratorCode]), almost, known).Valid);
        // A system administrator (operator bootstrap) can grant it; the release gates it does not hold are not needed.
        var granted = MembershipGrantPolicy.Validate(Request([MembershipRoleBundles.SystemAdministratorCode], manage: true), Holding(expansion), known);
        Assert.True(granted.Valid);
        Assert.Equal(expansion, granted.EffectivePermissions);
        Assert.True(granted.Administrator);
        // It never carries what the grantor did not hold, and individual permissions still follow the ceiling.
        var withGate = MembershipGrantPolicy.Validate(Request([MembershipRoleBundles.SystemAdministratorCode], ["uat.attest"]), Holding(expansion), known);
        Assert.Equal([MembershipGrantPolicy.ExceedsGrantorAuthority], withGate.Errors["permissions"]);
    }
}
