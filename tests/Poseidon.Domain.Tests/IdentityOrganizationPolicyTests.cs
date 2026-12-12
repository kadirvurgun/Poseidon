using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// IDENTITY-LOCAL-01 WP-D: user-group escalation rules (52.02 Rev3 ACC05, §9 decision authority), account profile validation,
// identity-policy maker-checker and the tenancy mode rules.
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class IdentityOrganizationPolicyTests
{
    private static readonly HashSet<string> Known = ["crew.read", "crew.write", "certificate.read", "human.review.decide", "certificate.verify.record"];

    [Fact]
    public void A_group_permission_must_be_known_groupable_and_held_by_the_editor()
    {
        string[] editor = ["crew.read", "human.review.decide", "certificate.verify.record"];
        Assert.Null(UserGroupPolicy.PermissionRefusal("crew.read", Known, editor));
        Assert.Equal(UserGroupPolicy.UnknownPermission, UserGroupPolicy.PermissionRefusal("crew.everything", Known, editor));
        Assert.Equal(UserGroupPolicy.UnknownPermission, UserGroupPolicy.PermissionRefusal(null, Known, editor));
        Assert.Equal(UserGroupPolicy.UnknownPermission, UserGroupPolicy.PermissionRefusal("", Known, editor));
        // Decision authority is refused even when the editor holds it.
        Assert.Equal(UserGroupPolicy.DecisionAuthority, UserGroupPolicy.PermissionRefusal("human.review.decide", Known, editor));
        Assert.Equal(UserGroupPolicy.DecisionAuthority, UserGroupPolicy.PermissionRefusal("certificate.verify.record", Known, editor));
        Assert.Equal(UserGroupPolicy.ExceedsAuthority, UserGroupPolicy.PermissionRefusal("crew.write", Known, editor));
    }

    [Fact]
    public void A_retired_group_grants_nothing_and_never_a_decision_authority()
    {
        string[][] roles = [["crew.read", "human.review.decide"], ["certificate.read"]];
        Assert.Equal(["certificate.read", "crew.read", "crew.write"], UserGroupPolicy.GroupGrants(true, roles, ["crew.write", "crew.read", "x.approve"]));
        Assert.Empty(UserGroupPolicy.GroupGrants(false, roles, ["crew.write"]));
        Assert.Empty(UserGroupPolicy.GroupGrants(true, [], []));
    }

    [Fact]
    public void A_role_link_needs_a_published_role_whose_groupable_permissions_the_editor_holds()
    {
        Assert.Equal(UserGroupPolicy.RoleNotPublished, UserGroupPolicy.RoleRefusal(false, ["crew.read"], ["crew.read"]));
        // The decision authority of the role never flows through the group, so the editor need not hold it.
        Assert.Null(UserGroupPolicy.RoleRefusal(true, ["crew.read", "human.review.decide"], ["crew.read"]));
        Assert.Equal(UserGroupPolicy.ExceedsAuthority, UserGroupPolicy.RoleRefusal(true, ["crew.read", "crew.write"], ["crew.read"]));
    }

    [Fact]
    public void Adding_a_member_never_hands_out_more_than_the_editor_holds_and_self_addition_is_self_elevation()
    {
        string[] grants = ["crew.read", "crew.write"];
        Assert.Null(UserGroupPolicy.MemberRefusal(false, grants, ["crew.read", "crew.write", "identity.group.manage"]));
        Assert.Null(UserGroupPolicy.MemberRefusal(true, grants, ["crew.read", "crew.write"]));
        Assert.Equal(UserGroupPolicy.ExceedsAuthority, UserGroupPolicy.MemberRefusal(false, grants, ["crew.read"]));
        Assert.Equal(UserGroupPolicy.SelfElevation, UserGroupPolicy.MemberRefusal(true, grants, ["crew.read"]));
        Assert.Null(UserGroupPolicy.MemberRefusal(true, [], []));
    }

    [Theory]
    [InlineData("Filo ofisi", true)]
    [InlineData("", false)]
    [InlineData(" padded", false)]
    [InlineData("tab\tname", false)]
    public void Group_names_are_trimmed_bounded_and_control_free(string name, bool valid)
    {
        Assert.Equal(valid, UserGroupPolicy.ValidName(name));
        Assert.False(UserGroupPolicy.ValidName(new string('a', 121)));
        Assert.True(UserGroupPolicy.ValidDescription(null));
        Assert.True(UserGroupPolicy.ValidDescription("line one\nline two"));
        Assert.False(UserGroupPolicy.ValidDescription(new string('a', 501)));
        Assert.True(UserGroupPolicy.ValidStatus("Retired"));
        Assert.False(UserGroupPolicy.ValidStatus("Deleted"));
    }

    [Fact]
    public void Profile_preferences_are_validated_and_the_sign_in_address_is_only_shown_masked()
    {
        Assert.Empty(AccountProfilePolicy.ValidatePreferences("Deniz Kaptan", null, null));
        Assert.Empty(AccountProfilePolicy.ValidatePreferences(null, LocalIdentityPolicy.Languages[0], "Europe/Istanbul"));
        var errors = AccountProfilePolicy.ValidatePreferences(" x", "xx-XX", "Mars/Olympus");
        Assert.Equal(["displayName", "language", "timeZone"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("a***@e***.com", AccountProfilePolicy.MaskEmail("alice@example.com"));
        Assert.DoesNotContain("example", AccountProfilePolicy.MaskEmail("alice@example.com"));
        Assert.Equal("***", AccountProfilePolicy.MaskEmail("@nohost"));
        Assert.Null(AccountProfilePolicy.MaskEmail(null));
    }

    [Fact]
    public void The_policy_author_never_decides_the_own_revision()
    {
        var author = Guid.NewGuid().ToString("D");
        Assert.Equal(IdentityPolicyWorkflow.SeparationOfDuties, IdentityPolicyWorkflow.DecisionRefusal(author, author));
        Assert.Null(IdentityPolicyWorkflow.DecisionRefusal(author, Guid.NewGuid().ToString("D")));
        Assert.False(IdentityPolicyWorkflow.ValidReason(null));
        Assert.False(IdentityPolicyWorkflow.ValidReason("   "));
        Assert.False(IdentityPolicyWorkflow.ValidReason(new string('r', 1001)));
        Assert.True(IdentityPolicyWorkflow.ValidReason("Minimum length raised after audit finding"));
    }

    [Fact]
    public void The_full_settings_names_cover_every_policy_field_and_the_defaults_pass_the_floors()
    {
        Assert.Contains(nameof(IdentityPolicySettings.PasswordMinLength), IdentityPolicyWorkflow.SettingNames);
        Assert.Contains(nameof(IdentityPolicySettings.MfaMode), IdentityPolicyWorkflow.SettingNames);
        Assert.DoesNotContain("EqualityContract", IdentityPolicyWorkflow.SettingNames);
        Assert.Equal(typeof(IdentityPolicySettings).GetProperties().Count(p => p.GetMethod?.IsPublic == true), IdentityPolicyWorkflow.SettingNames.Length);
        Assert.Empty(LocalIdentityPolicy.ValidateSettings(LocalIdentityPolicy.Defaults));
        Assert.NotEmpty(LocalIdentityPolicy.ValidateSettings(LocalIdentityPolicy.Defaults with { PasswordMinLength = 4 }));
    }

    [Fact]
    public void Single_tenant_mode_refuses_new_tenants_and_needs_exactly_one_tenant()
    {
        Assert.Equal(TenancyPolicy.SingleTenantMode, TenancyPolicy.CreateRefusal(TenancyPolicy.SingleTenant));
        Assert.Null(TenancyPolicy.CreateRefusal(TenancyPolicy.MultiTenant));
        Assert.Equal(TenancyPolicy.MultipleTenants, TenancyPolicy.SwitchRefusal(TenancyPolicy.SingleTenant, 2, false));
        Assert.Equal(TenancyPolicy.MultipleTenants, TenancyPolicy.SwitchRefusal(TenancyPolicy.SingleTenant, 1, false));
        Assert.Null(TenancyPolicy.SwitchRefusal(TenancyPolicy.SingleTenant, 1, true));
        Assert.Null(TenancyPolicy.SwitchRefusal(TenancyPolicy.MultiTenant, 5, false));
        Assert.False(TenancyPolicy.ValidMode("Hybrid"));
        Assert.False(TenancyPolicy.ValidTenantCode("lower"));
        Assert.True(TenancyPolicy.ValidTenantCode("FLEET_A"));
    }

    [Theory]
    [InlineData(true, false, "MultiTenant", true)]
    [InlineData(true, false, "SingleTenant", false)]
    [InlineData(true, true, "SingleTenant", true)]
    [InlineData(false, false, "MultiTenant", false)]
    public void Platform_administration_is_hidden_in_single_tenant_mode_unless_the_actor_manages_it(bool read, bool manage, string mode, bool shown) =>
        Assert.Equal(shown, TenancyPolicy.ShowsPlatformAdministration(read, manage, mode));
}
