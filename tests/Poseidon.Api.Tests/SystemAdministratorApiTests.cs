using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SYSADMIN-01 / SYSADMIN-02 (product owner request 13.12.2026). Actual host and real PostgreSQL. The built-in system administrator holds the
// product catalog (minus platform, release gates and expert verdicts), comes first from the operator configuration (Human only), is granted
// only by a holder of everything it expands to, and approves its own administrative configuration only where the tenant opted in.
public sealed partial class DirectoryWorkspaceTests
{
    // "synthetic" (index 0) is a Human system administrator; "admin-c" (index 2) carries the switch without a Human ActorKind, so it is ignored.
    private WebApplicationFactory<Program> SystemAdminHost(bool selfApproval) => UserAdminHost().WithWebHostBuilder(b =>
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Oidc:Memberships:0:ActorKind"] = "Human",
            ["Authentication:Oidc:Memberships:0:SystemAdministrator"] = "true",
            ["Authentication:Oidc:Memberships:2:SystemAdministrator"] = "true",
            ["Authentication:Oidc:Memberships:2:TenantWideRead"] = "true",
            ["Authentication:Oidc:Memberships:2:Permissions:2"] = "membership.read",
            ["Identity:SystemAdministratorSelfApprovalDefault"] = selfApproval ? "true" : "false",
        })));

    [Fact]
    [Trait("Requirement", "SYSADMIN-01")]
    public async Task The_system_administrator_comes_from_the_operator_for_a_person_and_is_granted_only_by_a_holder_of_everything()
    {
        await using var host = SystemAdminHost(selfApproval: false);
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        using var other = await Member(host, "admin-c");
        var tenant = seed.Tenants[0].Id;

        var own = (await admin.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!;
        Assert.Empty(ActorResolver.SystemAdministratorPermissions.Except(own.Permissions));
        Assert.Contains("role.publish", own.Permissions);
        Assert.Contains("identity.policy.approve", own.Permissions);
        // The switch without a Human ActorKind grants nothing.
        var ignored = (await other.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!;
        Assert.DoesNotContain("role.publish", ignored.Permissions);

        // The bundle is offered as grantable only to a holder of all its permissions; the role editor caps nothing for it.
        var catalog = (await admin.GetFromJsonAsync<MembershipCatalogDto>("/api/v1/memberships/catalog", Ct))!;
        var bundle = Assert.Single(catalog.Bundles, b => b.Code == MembershipRoleBundles.SystemAdministratorCode);
        Assert.True(bundle.Grantable);
        Assert.Equal(ActorResolver.SystemAdministratorPermissions, bundle.Permissions);
        Assert.DoesNotContain(bundle.Permissions, p => p.StartsWith("uat.", StringComparison.Ordinal) || p.StartsWith("pilot.", StringComparison.Ordinal) ||
            p.StartsWith("platform.", StringComparison.Ordinal) || p == "regulatory.review.verdict");
        Assert.False(Assert.Single((await other.GetFromJsonAsync<MembershipCatalogDto>("/api/v1/memberships/catalog", Ct))!.Bundles,
            b => b.Code == MembershipRoleBundles.SystemAdministratorCode).Grantable);
        var roles = (await admin.GetFromJsonAsync<TenantRoleCatalogDto>("/api/v1/access/roles", Ct))!;
        Assert.All(TenantRolePolicy.Modules, m => Assert.Equal("Manage", roles.AuthorMaxLevels[m]));

        // A membership administrator without the whole catalog is refused, and the bundle is named.
        using (var refused = await Post(other, "memberships", Create("sysadmin-refused", [MembershipRoleBundles.SystemAdministratorCode], manage: true)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal(MembershipGrantPolicy.ExceedsGrantorAuthority, await FieldError(refused, "bundles." + MembershipRoleBundles.SystemAdministratorCode));
        }

        // The system administrator grants it; the member's next request carries the profile.
        var granted = await Created(host, admin, Create("sysadmin-second", [MembershipRoleBundles.SystemAdministratorCode], manage: true));
        Assert.Equal([MembershipRoleBundles.SystemAdministratorCode], granted.Membership.Bundles);
        using var second = await Provisioned(host, "sysadmin-second", tenant, granted.Membership.AccountId);
        var secondAccess = (await second.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!;
        Assert.Empty(ActorResolver.SystemAdministratorPermissions.Except(secondAccess.Permissions));
    }

    [Fact]
    [Trait("Requirement", "SYSADMIN-02")]
    public async Task Without_the_tenant_setting_the_system_administrator_still_cannot_approve_its_own_configuration()
    {
        await using var host = SystemAdminHost(selfApproval: false);
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var created = await Ok<TenantRoleDetailDto>(await Post(admin, "access/roles",
            new { code = "SYSADMIN_FOUR_EYES", name = "Four eyes", grants = RoleLevels(("reports", "Create")), reason = "SYNTHETIC role" }));
        Assert.Equal(TenantRolePolicy.PublisherIsAuthor, created.PublishBlockedReason);
        using (var own = await Post(admin, $"access/roles/{created.Role.Id}/publish",
            new { expectedVersion = (long)created.Draft!.Version, revision = created.Draft.Revision, contentHash = created.Draft.ContentHash }))
        { Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode); Assert.Equal(TenantRolePolicy.PublisherIsAuthor, await MembershipCode(own)); }

        var draft = await Ok<IdentityPolicyViewDto>(await Post(admin, "identity/policy/draft",
            new { settings = LocalIdentityPolicy.Defaults with { PasswordMinLength = 14 }, reason = "SYNTHETIC stronger passwords" }));
        Assert.False(draft.Effective.SystemAdministratorSelfApproval);
        Assert.Equal(IdentityPolicyWorkflow.SeparationOfDuties, draft.DecisionBlockedReason);
        using (var approve = await Post(admin, "identity/policy/draft/approve", new { revision = draft.Draft!.Revision, expectedVersion = (long)draft.Draft.Version }))
            Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "SYSADMIN-02")]
    public async Task With_the_tenant_setting_the_system_administrator_publishes_its_own_configuration_and_it_is_recorded()
    {
        await using var host = SystemAdminHost(selfApproval: true);
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var actor = (await admin.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!.ActorId;

        var created = await Ok<TenantRoleDetailDto>(await Post(admin, "access/roles",
            new { code = "SYSADMIN_SELF", name = "Self approved", grants = RoleLevels(("reports", "Create")), reason = "SYNTHETIC role" }));
        Assert.Null(created.PublishBlockedReason);
        var published = await Ok<TenantRoleDetailDto>(await Post(admin, $"access/roles/{created.Role.Id}/publish",
            new { expectedVersion = (long)created.Draft!.Version, revision = created.Draft.Revision, contentHash = created.Draft.ContentHash }));
        Assert.Equal(actor, published.Published!.PublishedBy);
        Assert.Equal(actor, published.Published.AuthorId);
        await using (var db = Db())
        {
            Assert.True(await db.TenantRoleRevisions.IgnoreQueryFilters().AnyAsync(r => r.RoleId == created.Role.Id && r.Revision == 1 && r.SelfApproved, Ct));
            Assert.True(await db.Set<Poseidon.Persistence.SecurityEvent>().IgnoreQueryFilters().AnyAsync(e => e.Result == SystemAdministratorSelfApproval.Outcome, Ct));
        }

        // The identity policy shows the operator preset and the administrator decides its own draft; the decision is marked as a self-approval.
        var draft = await Ok<IdentityPolicyViewDto>(await Post(admin, "identity/policy/draft",
            new { settings = LocalIdentityPolicy.Defaults with { PasswordMinLength = 14, SystemAdministratorSelfApproval = true }, reason = "SYNTHETIC stronger passwords" }));
        Assert.True(draft.Effective.SystemAdministratorSelfApproval);
        Assert.Null(draft.DecisionBlockedReason);
        var approved = await Ok<IdentityPolicyViewDto>(await Post(admin, "identity/policy/draft/approve", new { revision = draft.Draft!.Revision, expectedVersion = (long)draft.Draft.Version }));
        Assert.Equal("approved", approved.Source);
        Assert.Equal(14, approved.Effective.PasswordMinLength);
        await using (var db = Db())
            Assert.True(await db.IdentityPolicyRevisions.IgnoreQueryFilters().AnyAsync(r => r.Revision == draft.Draft.Revision && r.State == "Approved" && r.SelfApproved, Ct));

        // The limits that stop a departure or a towage stay the word of two people: the administrator neither may nor can approve the own ones.
        foreach (var kind in new[] { CompanyRulePolicy.VoyageClosure, CompanyRulePolicy.TugWeather, CompanyRulePolicy.CrewRest, CompanyRulePolicy.Drills, CompanyRulePolicy.Certificates })
        {
            var rule = await Ok<CompanyRuleDto>(await Post(admin, "company-rules", new CompanyRuleCommand(Guid.NewGuid(), kind, null, Poseidon.Persistence.Seeding.CompanyRuleFixtures.Example(kind)))); Assert.Empty(rule.Missing);
            using var own = await Post(admin, $"company-rules/{rule.Id}/decision", new CompanyRuleDecisionCommand(rule.Version, rule.Hash, "APPROVE", "SYNTHETIC own approval"));
            if (kind == CompanyRulePolicy.VoyageClosure) { Assert.True(rule.CanApprove); Assert.True(own.IsSuccessStatusCode, await own.Content.ReadAsStringAsync(Ct)); }
            else { Assert.False(rule.CanApprove, kind); Assert.Equal((kind, HttpStatusCode.Forbidden), (kind, own.StatusCode)); Assert.Contains("separation_of_duties", await own.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal); }
        }
    }
}
