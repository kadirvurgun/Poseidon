using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-LOCAL-01 WP-D. Actual host, antiforgery, idempotency and real PostgreSQL (Integration, DEFERRED until the bundle gate).
// Administrator A ("synthetic") holds the identity administration rights; administrator C ("admin-c") is the second person for
// maker-checker; member B ("member-b") holds no identity right. Synthetic identities only: no password, credential or e-mail.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] IdentityAdminRights = ["identity.account.read", "identity.account.manage", "identity.title.manage", "identity.group.read",
        "identity.group.manage", "identity.policy.read", "identity.policy.manage", "identity.policy.approve", "platform.tenant.read", "platform.tenant.manage",
        "human.review.decide", "crew.read"];

    private WebApplicationFactory<Program> IdentityHost(string? tenancyMode = null)
    {
        var config = new Dictionary<string, string?>
        {
            ["Authentication:Oidc:Memberships:0:ActorKind"] = "Human",
            ["Authentication:Oidc:Memberships:2:ActorKind"] = "Human",
        };
        for (var i = 0; i < IdentityAdminRights.Length; i++)
        {
            config[$"Authentication:Oidc:Memberships:0:Permissions:{200 + i}"] = IdentityAdminRights[i];
            config[$"Authentication:Oidc:Memberships:2:Permissions:{200 + i}"] = IdentityAdminRights[i];
        }
        if (tenancyMode != null) config["Platform:TenancyMode"] = tenancyMode;
        return UserAdminHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(config)));
    }

    private async Task<HttpResponseMessage> Put(HttpClient client, string path, object body)
    {
        using var message = new HttpRequestMessage(HttpMethod.Put, "/api/v1/" + path) { Content = JsonContent.Create(body) };
        message.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client.SendAsync(message, Ct);
    }

    private async Task Refused(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            Assert.True(response.StatusCode == status, await response.Content.ReadAsStringAsync(Ct));
            Assert.Equal(code, await MembershipCode(response));
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Identity_administration_is_denied_without_an_identity_permission()
    {
        await using var host = IdentityHost();
        using var member = await Member(host, "member-b");
        foreach (var path in new[] { "identity/job-titles", "identity/groups", "identity/policy", "platform/settings", "platform/tenants" })
        {
            using var read = await member.GetAsync("/api/v1/" + path, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        }
        await Refused(await Post(member, "identity/groups", new { code = "NOPE", name = "Nope" }), HttpStatusCode.Forbidden, "permission_denied");
        await Refused(await Post(member, "identity/job-titles", new { code = "NOPE", name = "Nope" }), HttpStatusCode.Forbidden, "permission_denied");
        // A missing CSRF token is refused before the body is read.
        using var admin = await Member(host, "synthetic");
        admin.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        await Refused(await Post(admin, "identity/groups", new { code = "NOPE", name = "Nope" }), HttpStatusCode.Forbidden, "csrf_invalid");
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task A_group_never_carries_a_decision_authority_or_more_than_the_editor_holds()
    {
        await using var host = IdentityHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var group = (await Ok<UserGroupDetailDto>(await Post(admin, "identity/groups", new { code = "UAT_CREW_OFFICE", name = "Crew office" }))).Group;
        Assert.Equal("Active", group.Status);
        await Refused(await Post(admin, "identity/groups", new { code = "UAT_CREW_OFFICE", name = "Again" }), HttpStatusCode.Conflict, "duplicate_code");

        // Decision authority: refused even though the editor holds it; unknown permission is a field error; not held => exceeds.
        await Refused(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "human.review.decide" }), HttpStatusCode.BadRequest, UserGroupPolicy.DecisionAuthority);
        using (var unknown = await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "crew.everything" }))
        { Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode); Assert.Equal(UserGroupPolicy.UnknownPermission, await FieldError(unknown, "permission")); }
        await Refused(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "daily.noon.write" }), HttpStatusCode.Forbidden, UserGroupPolicy.ExceedsAuthority);

        var detail = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "crew.read" }));
        Assert.Equal(["crew.read"], detail.Permissions);
        Assert.Empty(detail.EditorMissing);

        // A configuration membership is operator-governed and never joins a group.
        var configMember = (await MembershipOf(admin, memberB)).Id;
        await Refused(await Post(admin, $"identity/groups/{group.Id}/members", new { membershipId = configMember }), HttpStatusCode.Conflict, UserGroupPolicy.ConfigurationManaged);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task A_group_member_gains_the_group_permissions_on_the_next_request_and_loses_them_when_the_group_is_retired()
    {
        await using var host = IdentityHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var tenant = seed.Tenants[0].Id;
        var view = await Created(host, admin, Create("group-member-g", ["read-only"]));
        var group = (await Ok<UserGroupDetailDto>(await Post(admin, "identity/groups", new { code = "UAT_GROUP_G", name = "Group G" }))).Group;
        await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "identity.group.read" }));
        using var member = await Provisioned(host, "group-member-g", tenant, view.Membership.AccountId);
        using (var before = await member.GetAsync("/api/v1/identity/groups", Ct)) Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);

        var joined = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/members", new { membershipId = view.Membership.Id }));
        Assert.Contains(joined.Members, m => m.MembershipId == view.Membership.Id);
        using (var after = await member.GetAsync("/api/v1/identity/groups", Ct)) Assert.Equal(HttpStatusCode.OK, after.StatusCode);

        var access = (await admin.GetFromJsonAsync<AccountAccessDto>($"/api/v1/identity/accounts/{view.Membership.AccountId}/access", Ct))!;
        Assert.Contains("identity.group.read", access.Effective);
        Assert.Contains(access.Groups, g => g.GroupId == group.Id && g.Grants.Contains("identity.group.read"));

        var retired = await Ok<UserGroupDetailDto>(await Put(admin, $"identity/groups/{group.Id}", new { expectedVersion = (long)joined.Group.Version, name = "Group G", status = "Retired" }));
        Assert.Equal("Retired", retired.Group.Status);
        using (var gone = await member.GetAsync("/api/v1/identity/groups", Ct)) Assert.Equal(HttpStatusCode.Forbidden, gone.StatusCode);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task A_member_cannot_add_itself_to_a_group_that_grants_more_than_it_holds()
    {
        await using var host = IdentityHost();
        using var admin = await Member(host, "synthetic");
        await Imported(admin);
        var tenant = seed.Tenants[0].Id;
        // P manages groups (and holds crew.read) but not identity.policy.read.
        var p = await Created(host, admin, Create("group-editor-p", ["read-only"], manage: true, permissions: ["identity.group.read", "identity.group.manage", "crew.read"]));
        var group = (await Ok<UserGroupDetailDto>(await Post(admin, "identity/groups", new { code = "UAT_POLICY_READERS", name = "Policy readers" }))).Group;
        await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "identity.policy.read" }));
        using var editor = await Provisioned(host, "group-editor-p", tenant, p.Membership.AccountId);
        await Refused(await Post(editor, $"identity/groups/{group.Id}/members", new { membershipId = p.Membership.Id }), HttpStatusCode.Forbidden, UserGroupPolicy.SelfElevation);
        await Refused(await Post(editor, $"identity/groups/{group.Id}/permissions", new { permission = "identity.policy.read" }), HttpStatusCode.Forbidden, UserGroupPolicy.ExceedsAuthority);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task The_identity_policy_author_never_approves_the_own_draft()
    {
        await using var host = IdentityHost();
        using var author = await Member(host, "synthetic");
        using var approver = await Member(host, "admin-c");
        var view = (await author.GetFromJsonAsync<IdentityPolicyViewDto>("/api/v1/identity/policy", Ct))!;
        Assert.Equal("default", view.Source);
        Assert.Null(view.Draft);

        // A partial settings object is refused: no silent default for a missing field.
        using (var partial = await Post(author, "identity/policy/draft", new { settings = new { passwordMinLength = 14 }, reason = "UAT" }))
        { Assert.Equal(HttpStatusCode.BadRequest, partial.StatusCode); Assert.Equal("required", await FieldError(partial, "settings")); }

        var settings = LocalIdentityPolicy.Defaults with { PasswordMinLength = 14 };
        var drafted = await Ok<IdentityPolicyViewDto>(await Post(author, "identity/policy/draft", new { settings, reason = "UAT: longer passwords" }));
        Assert.NotNull(drafted.Draft);
        Assert.Equal("default", drafted.Source);
        Assert.Equal(IdentityPolicyWorkflow.SeparationOfDuties, drafted.DecisionBlockedReason);

        // A second author cannot open another draft while one is open.
        await Refused(await Post(approver, "identity/policy/draft", new { settings, reason = "Other" }), HttpStatusCode.Conflict, IdentityPolicyWorkflow.DraftExists);
        var decision = new { revision = drafted.Draft!.Revision, expectedVersion = (long)drafted.Draft.Version };
        await Refused(await Post(author, "identity/policy/draft/approve", decision), HttpStatusCode.Forbidden, IdentityPolicyWorkflow.SeparationOfDuties);

        var approved = await Ok<IdentityPolicyViewDto>(await Post(approver, "identity/policy/draft/approve", decision));
        Assert.Equal("approved", approved.Source);
        Assert.Equal(14, approved.Effective.PasswordMinLength);
        Assert.Null(approved.Draft);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Single_tenant_mode_refuses_a_new_tenant_and_a_switch_with_several_tenants()
    {
        await using (var single = IdentityHost(TenancyPolicy.SingleTenant))
        {
            using var admin = await Member(single, "synthetic");
            var list = (await admin.GetFromJsonAsync<PlatformTenantListDto>("/api/v1/platform/tenants", Ct))!;
            Assert.False(list.CanCreate);
            await Refused(await Post(admin, "platform/tenants", new { code = "UAT_SECOND", name = "Second" }), HttpStatusCode.Conflict, TenancyPolicy.SingleTenantMode);
        }
        await using var multi = IdentityHost();
        using var operatorAdmin = await Member(multi, "synthetic");
        Assert.True(seed.Tenants.Count() > 1);
        await Refused(await Put(operatorAdmin, "platform/settings", new { tenancyMode = TenancyPolicy.SingleTenant, defaultTenantId = seed.Tenants[0].Id }),
            HttpStatusCode.Conflict, TenancyPolicy.MultipleTenants);
    }
}
