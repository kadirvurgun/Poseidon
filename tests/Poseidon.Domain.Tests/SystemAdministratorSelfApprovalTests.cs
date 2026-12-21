using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SYSADMIN-02 (PO request 13.12.2026): the tenant setting waives only "the author cannot approve" for the covered administrative
// configuration commands; every other rule of those commands stays, and four-eyes stays the default.
[Trait("Requirement", "SYSADMIN-02")]
public sealed class SystemAdministratorSelfApprovalTests
{
    private static readonly Guid Admin = Guid.NewGuid(), Other = Guid.NewGuid();
    private const string Reason = "SYNTHETIC reason text";

    [Fact]
    public void Self_approval_needs_the_setting_the_profile_a_person_and_no_impersonation()
    {
        Assert.True(SystemAdministratorSelfApproval.Applies(true, true, true, false));
        Assert.False(SystemAdministratorSelfApproval.Applies(false, true, true, false));
        Assert.False(SystemAdministratorSelfApproval.Applies(true, false, true, false));
        Assert.False(SystemAdministratorSelfApproval.Applies(true, true, false, false));
        Assert.False(SystemAdministratorSelfApproval.Applies(true, true, true, true));
        Assert.False(new IdentityPolicySettings().SystemAdministratorSelfApproval);
        Assert.False(LocalIdentityPolicy.Defaults.SystemAdministratorSelfApproval);
        Assert.Contains(nameof(IdentityPolicySettings.SystemAdministratorSelfApproval), IdentityPolicyWorkflow.SettingNames);
        Assert.Equal(4, SystemAdministratorSelfApproval.CoveredCommands.Length);
    }

    [Fact]
    public void Tenant_role_publication_waives_only_the_author_rule()
    {
        var held = new HashSet<string>(["reporting.run.export"], StringComparer.Ordinal);
        Assert.Equal(TenantRolePolicy.PublisherIsAuthor, TenantRolePolicy.PublishRefusal(Admin, Admin, true, false, false, ["reporting.run.export"], held));
        Assert.Null(TenantRolePolicy.PublishRefusal(Admin, Admin, true, false, false, ["reporting.run.export"], held, selfApproval: true));
        // Still refused: not a person, a beneficiary of an increase, a permission the publisher does not hold.
        Assert.Equal(TenantRolePolicy.PublisherNotHuman, TenantRolePolicy.PublishRefusal(Admin, Admin, false, false, false, ["reporting.run.export"], held, true));
        Assert.Equal(TenantRolePolicy.SelfElevation, TenantRolePolicy.PublishRefusal(Admin, Admin, true, true, true, ["reporting.run.export"], held, true));
        Assert.Equal(TenantRolePolicy.ExceedsAuthority, TenantRolePolicy.PublishRefusal(Admin, Admin, true, false, false, ["hse.ptw.approve"], held, true));
    }

    [Fact]
    public void Identity_policy_company_rules_and_definitions_waive_only_the_author_rule()
    {
        Assert.Equal(IdentityPolicyWorkflow.SeparationOfDuties, IdentityPolicyWorkflow.DecisionRefusal(Admin.ToString("D"), Admin.ToString("D")));
        Assert.Null(IdentityPolicyWorkflow.DecisionRefusal(Admin.ToString("D"), Admin.ToString("D"), selfApproval: true));
        Assert.Null(IdentityPolicyWorkflow.DecisionRefusal(Admin.ToString("D"), Other.ToString("D")));

        Assert.Equal("separation_of_duties", CompanyRulePolicy.Decide(CompanyRulePolicy.Draft, "APPROVE", Reason, Admin, [Admin], []));
        Assert.Null(CompanyRulePolicy.Decide(CompanyRulePolicy.Draft, "APPROVE", Reason, Admin, [Admin], [], selfApproval: true));
        Assert.Equal("rule_incomplete", CompanyRulePolicy.Decide(CompanyRulePolicy.Draft, "APPROVE", Reason, Admin, [Admin], ["items"], selfApproval: true));
        Assert.Equal("separation_of_duties", CompanyRulePolicy.Decide(CompanyRulePolicy.Draft, "APPROVE", Reason, Guid.Empty, [], [], selfApproval: true));

        var now = DateTimeOffset.UtcNow;
        Assert.Equal("separation_of_duties", TenantDefinitionPolicy.Decide(TenantDefinitionPolicy.Draft, "PUBLISH", Reason, Admin, [Admin], [], null, now));
        Assert.Null(TenantDefinitionPolicy.Decide(TenantDefinitionPolicy.Draft, "PUBLISH", Reason, Admin, [Admin], [], null, now, selfApproval: true));
        Assert.Equal("definition_incomplete", TenantDefinitionPolicy.Decide(TenantDefinitionPolicy.Draft, "PUBLISH", Reason, Admin, [Admin], ["code"], null, now, true));
        Assert.Equal("invalid_state", TenantDefinitionPolicy.Decide(TenantDefinitionPolicy.Published, "PUBLISH", Reason, Admin, [Admin], [], null, now, true));
    }

    // The limits that stop a departure or a towage are never one person's word, whatever the company allows its administrator elsewhere.
    [Fact]
    public void Safety_limits_always_need_a_second_person() =>
        Assert.Equal(new[] { CompanyRulePolicy.TugWeather, CompanyRulePolicy.CrewRest, CompanyRulePolicy.Drills, CompanyRulePolicy.Certificates }.Order(), CompanyRulePolicy.Kinds.Where(CompanyRulePolicy.SecondPersonOnly).Order());
}
