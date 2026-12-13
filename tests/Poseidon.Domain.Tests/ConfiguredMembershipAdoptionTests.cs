using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// IDENTITY-ADOPT (PO 13.12.2026, IDENTITY-LOCAL-01): the mapping of an operator configuration membership to a database grant.
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class ConfiguredMembershipAdoptionTests
{
    private static readonly Guid Tenant = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Actor = Guid.Parse("6f1b7c3e-0d8a-4a59-9a55-7f1f2b1e6c01");
    private static readonly string[] Admin = [.. MembershipRoleBundles.Find("tenant-admin")!.Permissions, .. MembershipRoleBundles.Find("read-only")!.Permissions,
        "crew.read", "hr.person.read", "tug.read", "mode.tug"];

    private static ConfiguredMembershipEntry Entry(string[]? permissions = null, bool manage = true, string kind = "Human", bool systemAdministrator = false,
        string? subject = null, string issuer = LocalIdentityPolicy.LocalIssuer, Guid? tenant = null, bool read = true, VesselAccess[]? vessels = null) =>
        new(issuer, subject ?? Actor.ToString("D"), Actor, tenant ?? Tenant, permissions ?? Admin, read, manage, vessels,
            Guid.Parse("20000000-0000-0000-0000-000000000001"), kind, systemAdministrator);

    [Fact]
    public void An_administrator_keeps_exactly_its_configured_permissions_under_the_tenant_admin_bundle()
    {
        var plan = ConfiguredMembershipAdoption.Plan(Entry(), Tenant);
        Assert.True(plan.Adoptable);
        Assert.Equal(["tenant-admin"], plan.Bundles);
        Assert.Equal(Admin.Distinct().Order(StringComparer.Ordinal), plan.EffectivePermissions);
        Assert.DoesNotContain("membership.manage", plan.IndividualPermissions);
        Assert.Contains("crew.read", plan.IndividualPermissions);
        Assert.True(plan.Administrator);
        Assert.True(plan.TenantWideRead && plan.TenantWideManage);
        Assert.Equal(Guid.Parse("20000000-0000-0000-0000-000000000001"), plan.ActiveCompanyId);
    }

    [Fact]
    public void A_non_administrator_gets_the_largest_bundle_inside_its_permissions_and_never_more()
    {
        string[] po = [.. MembershipRoleBundles.Find("read-only")!.Permissions, "membership.read", "crew.read"];
        var plan = ConfiguredMembershipAdoption.Plan(Entry(po, manage: false), Tenant);
        Assert.True(plan.Adoptable);
        Assert.Equal(["read-only"], plan.Bundles);
        Assert.Equal(po.Distinct().Order(StringComparer.Ordinal), plan.EffectivePermissions);
        Assert.False(plan.Administrator);
    }

    [Fact]
    public void The_chosen_bundle_always_lies_inside_the_configured_permissions()
    {
        var bundle = ConfiguredMembershipAdoption.ChooseBundle(Admin, tenantWideManage: false);
        Assert.NotNull(bundle);
        Assert.All(bundle!.Permissions, p => Assert.Contains(p, Admin));
        Assert.Equal("tenant-admin", ConfiguredMembershipAdoption.ChooseBundle(Admin, tenantWideManage: true)!.Code);
    }

    [Theory]
    [InlineData("other_tenant")]
    [InlineData("not_local_issuer")]
    [InlineData("subject_not_account_id")]
    [InlineData("not_human")]
    [InlineData("directory_read_required")]
    [InlineData("scope_required")]
    [InlineData("no_role_bundle")]
    [InlineData("invalid_permissions")]
    public void Entries_that_cannot_be_adopted_stay_in_the_configuration_with_a_closed_reason(string reason)
    {
        var entry = reason switch
        {
            "other_tenant" => Entry(tenant: Guid.NewGuid()),
            "not_local_issuer" => Entry(issuer: "https://keycloak.invalid/realms/x"),
            "subject_not_account_id" => Entry(subject: "kc-subject-1"),
            "not_human" => Entry(kind: "Service"),
            "directory_read_required" => Entry(["crew.read", "tug.read"]),
            "scope_required" => Entry(manage: false, read: false),
            "no_role_bundle" => Entry(["directory.read", "crew.read"]),
            _ => Entry(["directory.read", "Not A Permission"]),
        };
        var plan = ConfiguredMembershipAdoption.Plan(entry, Tenant);
        Assert.False(plan.Adoptable);
        Assert.Equal(reason, plan.Skip);
        Assert.Contains(reason, ConfiguredMembershipAdoption.SkipReasons);
        Assert.Empty(plan.EffectivePermissions);
    }

    [Fact]
    public void Vessel_grants_are_copied_once_each_and_edit_survives_only_when_every_copy_allows_it()
    {
        var vessel = Guid.Parse("30000000-0000-0000-0000-000000000001");
        var plan = ConfiguredMembershipAdoption.Plan(Entry(manage: false, read: false,
            permissions: MembershipRoleBundles.Find("read-only")!.Permissions,
            vessels: [new(vessel, true), new(vessel, false), new(Guid.Empty, true)]), Tenant);
        Assert.True(plan.Adoptable);
        Assert.Equal([new VesselAccess(vessel, false)], plan.Vessels);
    }

    [Fact]
    public void An_adopted_administrator_grant_stays_editable_within_the_individual_permission_bound()
    {
        var many = Enumerable.Range(0, 300).Select(i => $"synthetic.p{i:000}.read").Concat(Admin).ToArray();
        var plan = ConfiguredMembershipAdoption.Plan(Entry(many), Tenant);
        Assert.True(plan.Adoptable);
        Assert.True(plan.IndividualPermissions.Length <= MembershipGrantPolicy.MaximumPermissions);
    }

    // Follow-up 13.12.2026: an approval account (appointments in the configuration) is adopted like any other; appointments are
    // no skip reason any more (they move to an appointments overlay, never into the grant).
    [Fact]
    public void Appointments_are_no_reason_to_stay_in_the_configuration()
    {
        Assert.DoesNotContain("appointments_in_configuration", ConfiguredMembershipAdoption.SkipReasons);
        Assert.True(ConfiguredMembershipAdoption.Plan(Entry(), Tenant).Adoptable);
    }

    // SYSADMIN-01 switch -> system-admin bundle; the excluded permissions the operator configured stay individual, so the
    // effective set is exactly the configured one (the runtime adds the same catalog expansion to both).
    [Fact]
    public void The_system_administrator_switch_becomes_the_system_admin_bundle_without_widening_the_grant()
    {
        string[] configured = [.. Admin, "uat.release.gate", "regulatory.review.verdict", "membership.manage"];
        var plan = ConfiguredMembershipAdoption.Plan(Entry(configured, systemAdministrator: true), Tenant);
        Assert.True(plan.Adoptable);
        Assert.Equal([MembershipRoleBundles.SystemAdministratorCode], plan.Bundles);
        Assert.Equal(configured.Distinct().Order(StringComparer.Ordinal), plan.EffectivePermissions);
        Assert.Equal(["regulatory.review.verdict", "uat.release.gate"], plan.IndividualPermissions);
        Assert.All(plan.IndividualPermissions, p => Assert.True(MembershipRoleBundles.SystemAdministratorExcluded(p)));
        Assert.True(plan.Administrator);
    }

    [Fact]
    public void Without_the_switch_the_catalog_resolved_bundle_is_never_chosen()
    {
        // Its fixed list is empty, so "contained in the configured permissions" would be vacuous and widen the grant to the catalog.
        Assert.Null(ConfiguredMembershipAdoption.ChooseBundle(["directory.read", "crew.read"], tenantWideManage: true));
        Assert.NotEqual(MembershipRoleBundles.SystemAdministratorCode, ConfiguredMembershipAdoption.ChooseBundle(Admin, tenantWideManage: true)!.Code);
        var plan = ConfiguredMembershipAdoption.Plan(Entry(["directory.read", "crew.read"]), Tenant);
        Assert.Equal("no_role_bundle", plan.Skip);
    }

    [Fact]
    public void The_switch_does_not_count_for_a_non_human_entry()
    {
        Assert.Equal("not_human", ConfiguredMembershipAdoption.Plan(Entry(kind: "Service", systemAdministrator: true), Tenant).Skip);
    }

    // infra/uat/manage.py bundle_role_id gives screen-managed UAT users their menu lens by these ids (test_uat_deploy checks the same vectors).
    [Fact]
    public void Bundle_role_ids_match_the_uat_navigation_catalog()
    {
        Assert.Equal(Guid.Parse("e108751f-c59e-1f4c-c168-1c26309b6c6b"), MembershipRoleBundles.Find("tenant-admin")!.RoleId);
        Assert.Equal(Guid.Parse("2cd5297a-7eef-5cea-c322-3d197ddbde94"), MembershipRoleBundles.Find("read-only")!.RoleId);
    }
}
