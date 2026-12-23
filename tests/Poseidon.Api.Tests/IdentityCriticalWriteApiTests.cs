using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-LOCAL-01 critical-write coverage (CI run 49137011593, commit c9ec22fb: 29 identity operations had no successful,
// audited HTTP request). Each test drives the actual host, antiforgery, idempotency and real PostgreSQL to a committed change
// and checks what the change did. Synthetic accounts, fictional names and run-time synthetic passwords only; nothing is seeded.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed class FakeLdapDirectory : ILdapDirectory
    {
        public string Password { get; } = SyntheticSecret.New();

        public Task<LdapResult> AuthenticateAsync(LdapProviderSettings settings, string username, string password, CancellationToken ct) =>
            Task.FromResult(password == Password ? new LdapResult(LdapOutcome.Success, "uid=" + username, null) : new LdapResult(LdapOutcome.InvalidCredentials));

        public Task<string> TestAsync(LdapProviderSettings settings, CancellationToken ct) => Task.FromResult("ok");
    }

    // A 1x1 PNG header is enough for the avatar check (content sniffing by signature, size bound).
    private static readonly byte[] SyntheticPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52, 0x00, 0x00, 0x00, 0x01];

    private async Task<T> Accepted<T>(HttpResponseMessage response)
    {
        using (response)
        {
            // The body is read once: a refusal reports its status and code, a success is parsed from the same text.
            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.True(response.IsSuccessStatusCode, response.StatusCode + " " + ProblemCode(body));
            return System.Text.Json.JsonSerializer.Deserialize<T>(body, System.Text.Json.JsonSerializerOptions.Web)!;
        }
    }

    // Directory sign-in body; the proof is a run-time synthetic value, never a literal.
    private static Dictionary<string, string> LdapProof(string username, string proof) => new() { ["username"] = username, ["password"] = proof };

    private static string? ProblemCode(string body)
    {
        // A success body may be an array (the sign-in security list): only an object carries a problem code.
        try { var root = System.Text.Json.JsonDocument.Parse(body).RootElement; return root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("code", out var code) ? code.GetString() : null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task An_administrator_manages_a_member_credential_and_sessions_through_audited_commands()
    {
        var mail = new RecordingIdentityMail();
        await using var host = LocalHost(mail);
        await LocalCredential(localOperator, "cred-operator@example.invalid");
        // The accepted target never opens its verification mail here: the tenant policy does not require a verified address.
        await ApprovedPolicy(p => p with { RequireVerifiedEmail = false });
        using var inviter = await Member(host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddAuthentication(o =>
        {
            o.DefaultAuthenticateScheme = "MembershipSynthetic"; o.DefaultChallengeScheme = "MembershipSynthetic"; o.DefaultForbidScheme = "MembershipSynthetic";
        }))), "synthetic");
        object ReadOnly() => new { bundles = new[] { "read-only" }, permissions = Array.Empty<string>(), tenantWideRead = true, tenantWideManage = false, vesselGrants = Array.Empty<object>() };
        // Target A accepts its invitation with a password (MembershipInvitationAccept); target B has no credential yet.
        var issuedA = await Invited(inviter, ReadOnly());
        using (var accepted = await LocalAccept(host, issuedA.InvitationToken, "cred-target@example.invalid")) Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var targetA = issuedA.Membership.Membership.AccountId;
        var targetB = (await Invited(inviter, ReadOnly())).Membership.Membership.AccountId;

        using var admin = Browser(host);
        using (var signedIn = await SignIn(admin, "cred-operator@example.invalid")) Assert.Equal(LocalSignInFlow.Done, await Next(signedIn));
        string Account(Guid id, string action) => $"/api/v1/identity/accounts/{id}/{action}";

        // A wrong password counts a failure; the administrator clears it.
        using (var wrong = await SignIn(Browser(host), "cred-target@example.invalid", SyntheticSecret.New())) Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        await using (var db = Db()) Assert.Equal(1, (await db.LocalCredentials.AsNoTracking().SingleAsync(c => c.AccountId == targetA, Ct)).FailedAttempts);
        var unlocked = await Accepted<AdminCredentialDto>(await LocalCommand(admin, Account(targetA, "unlock")));
        Assert.Equal((0, false), (unlocked.FailedAttempts, unlocked.Locked));
        // UXF-07 users-mfa grid: the tenant's local credentials in one read, without the e-mail; an account without a credential has no row.
        using (var list = await admin.GetAsync("/api/v1/identity/accounts/sign-in-security", Ct))
        {
            var text = await list.Content.ReadAsStringAsync(Ct);
            Assert.True(list.IsSuccessStatusCode, list.StatusCode + " " + ProblemCode(text));
            Assert.DoesNotContain("@example.invalid", text, StringComparison.Ordinal);
            var rows = System.Text.Json.JsonSerializer.Deserialize<AccountSignInSecurityDto[]>(text, System.Text.Json.JsonSerializerOptions.Web)!;
            Assert.Contains(rows, r => r.AccountId == targetA && !r.Locked && !r.TotpEnabled && !r.EmailOtpEnabled);
            Assert.DoesNotContain(rows, r => r.AccountId == targetB);
        }

        // MFA reset and "sign out everywhere" each end the target's open session.
        using var target = Browser(host);
        using (var a = await SignIn(target, "cred-target@example.invalid", SyntheticPassword)) Assert.Equal(LocalSignInFlow.Done, await Next(a));
        // A read-only member may not read the other accounts' sign-in security.
        using (var denied = await target.GetAsync("/api/v1/identity/accounts/sign-in-security", Ct)) Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await Accepted<AdminCredentialDto>(await LocalCommand(admin, Account(targetA, "reset-mfa")));
        Assert.False((await target.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.Authenticated);
        using (var b = await SignIn(target, "cred-target@example.invalid", SyntheticPassword)) Assert.Equal(LocalSignInFlow.Done, await Next(b));
        using (var revoked = await LocalCommand(admin, Account(targetA, "sessions/revoke-all"))) Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        Assert.False((await target.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.Authenticated);

        // A reset link is mailed through the outbox (202), never returned to the administrator.
        using (var reset = await LocalCommand(admin, Account(targetA, "send-password-reset")))
        {
            Assert.Equal(HttpStatusCode.Accepted, reset.StatusCode);
            Assert.DoesNotContain("#token=", await reset.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        }
        await using (var db = Db())
            Assert.Contains(await db.IdentityMails.AsNoTracking().Where(m => m.AccountId == targetA).Select(m => m.Kind).ToArrayAsync(Ct), k => k == "PasswordReset");

        // Disable, then enable again.
        var disabled = await Accepted<AdminCredentialDto>(await LocalCommand(admin, Account(targetA, "credential/status"), new { status = "Disabled" }));
        Assert.Equal("Disabled", disabled.Status);
        using (var refused = await SignIn(Browser(host), "cred-target@example.invalid", SyntheticPassword)) Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal("Active", (await Accepted<AdminCredentialDto>(await LocalCommand(admin, Account(targetA, "credential/status"), new { status = "Active" }))).Status);

        // A sign-in address for the account that has none: an invitation mail carries the first-password link.
        var created = await Accepted<AdminCredentialDto>(await LocalCommand(admin, Account(targetB, "credential"), new { email = "cred-second@example.invalid" }));
        Assert.Equal((true, false), (created.Exists, created.PasswordSet));
        await using (var db = Db())
            Assert.Contains(await db.IdentityMails.AsNoTracking().Where(m => m.AccountId == targetB).Select(m => m.Kind).ToArrayAsync(Ct), k => k == "Invitation");

        // Every change above is a current web command row attributed to the operator (S1 command provenance).
        await using (var db = Db())
        {
            var sources = await db.AuditEvents.AsNoTracking().Where(e => e.ActorId == localOperator.ToString() && e.EntityType == "LocalCredential")
                .Select(e => e.Source).Distinct().ToArrayAsync(Ct);
            Assert.Equal(["WebCommand"], sources);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Profiles_job_titles_policy_rejection_and_tenancy_are_committed_web_commands()
    {
        await using var host = IdentityHost();
        using var admin = await Member(host, "synthetic");
        using var approver = await Member(host, "admin-c");
        await Imported(admin);

        // Own profile and picture.
        var mine = await Accepted<AccountProfileDto>(await SendJson(admin, HttpMethod.Put, "/api/v1/account/profile", new { displayName = "Fictional Operator", language = "tr", timeZone = "UTC" }));
        Assert.Equal(("Fictional Operator", "tr"), (mine.DisplayName, mine.Language));
        using (var avatar = new HttpRequestMessage(HttpMethod.Put, "/api/v1/account/avatar") { Content = new ByteArrayContent(SyntheticPng) })
        {
            avatar.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            Assert.True((await Accepted<AccountProfileDto>(await admin.SendAsync(avatar, Ct))).HasAvatar);
        }
        using (var remove = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/account/avatar"))
            Assert.False((await Accepted<AccountProfileDto>(await admin.SendAsync(remove, Ct))).HasAvatar);

        // Job title catalog: create, rename; the title labels another account's profile.
        var title = await Accepted<JobTitleDto>(await Post(admin, "identity/job-titles", new { code = "FIC_MASTER", name = "Fictional master" }));
        var renamed = await Accepted<JobTitleDto>(await Put(admin, $"identity/job-titles/{title.Id}", new { expectedVersion = (long)title.Version, name = "Fictional captain", status = "Active" }));
        Assert.Equal("Fictional captain", renamed.Name);
        var profile = await Accepted<AccountProfileDto>(await Put(admin, $"identity/accounts/{memberB}/profile", new { displayName = "Fictional Crew", jobTitleId = title.Id }));
        Assert.Equal(title.Id, profile.JobTitle?.Id);

        // Identity policy: a draft rejected by another person changes nothing.
        var drafted = await Accepted<IdentityPolicyViewDto>(await Post(admin, "identity/policy/draft",
            new { settings = LocalIdentityPolicy.Defaults with { PasswordMinLength = 16 }, reason = "UAT: fictional stricter policy" }));
        var rejected = await Accepted<IdentityPolicyViewDto>(await Post(approver, "identity/policy/draft/reject",
            new { revision = drafted.Draft!.Revision, expectedVersion = (long)drafted.Draft.Version }));
        Assert.Null(rejected.Draft);
        Assert.Equal("default", rejected.Source);
        Assert.Contains(rejected.History, r => r.Revision == drafted.Draft.Revision && r.State == "Rejected");

        // Tenancy: the first save makes this tenant the operator tenant; a new tenant is created and renamed.
        var settings = await Accepted<PlatformSettingsDto>(await Put(admin, "platform/settings", new { tenancyMode = TenancyPolicy.MultiTenant, defaultTenantId = seed.Tenants[0].Id }));
        Assert.Equal(("stored", true), (settings.Source, settings.OperatorTenant));
        var tenants = await Accepted<PlatformTenantListDto>(await Post(admin, "platform/tenants", new { code = "FIC_HARBOUR", name = "Fictional harbour" }));
        var created = Assert.Single(tenants.Items, t => t.Code == "FIC_HARBOUR");
        var after = await Accepted<PlatformTenantListDto>(await Put(admin, $"platform/tenants/{created.Id}", new { expectedVersion = (long)created.Version, name = "Fictional harbour two" }));
        Assert.Equal("Fictional harbour two", Assert.Single(after.Items, t => t.Id == created.Id).Name);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task A_group_takes_and_drops_a_published_role_a_permission_and_a_member()
    {
        var config = new Dictionary<string, string?>();
        for (var i = 0; i < IdentityAdminRights.Length; i++)
        {
            config[$"Authentication:Oidc:Memberships:0:Permissions:{200 + i}"] = IdentityAdminRights[i];
            config[$"Authentication:Oidc:Memberships:2:Permissions:{200 + i}"] = IdentityAdminRights[i];
        }
        await using var host = RoleHost().WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(config)));
        using var admin = await Member(host, "synthetic");
        using var publisher = await Member(host, "admin-c");
        await Imported(admin);

        // A role published by another person.
        var draft = await Ok<TenantRoleDetailDto>(await Post(admin, "access/roles", new { code = "FIC_GROUP_ROLE", name = "Fictional group role",
            grants = RoleLevels((RoleModuleX, "View")), reason = "UAT role" }));
        var review = (await publisher.GetFromJsonAsync<TenantRoleDetailDto>($"/api/v1/access/roles/{draft.Role.Id}", Ct))!;
        await Ok<TenantRoleDetailDto>(await Post(publisher, $"access/roles/{draft.Role.Id}/publish",
            new { expectedVersion = (long)review.Draft!.Version, revision = review.Draft.Revision, contentHash = review.Draft.ContentHash }));

        var member = await Created(host, admin, Create("group-member-r", ["read-only"]));
        var group = (await Ok<UserGroupDetailDto>(await Post(admin, "identity/groups", new { code = "FIC_GROUP", name = "Fictional group" }))).Group;
        var withRole = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/roles", new { roleId = draft.Role.Id }));
        Assert.Contains(withRole.Roles, r => r.RoleId == draft.Role.Id);
        await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions", new { permission = "crew.read" }));
        var joined = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/members", new { membershipId = member.Membership.Id }));
        Assert.Contains(joined.Members, m => m.MembershipId == member.Membership.Id);

        var left = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/members/{member.Membership.Id}/remove", new { }));
        Assert.Empty(left.Members);
        var noRole = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/roles/{draft.Role.Id}/remove", new { }));
        Assert.Empty(noRole.Roles);
        var noPermission = await Ok<UserGroupDetailDto>(await Post(admin, $"identity/groups/{group.Id}/permissions/crew.read/remove", new { }));
        Assert.Empty(noPermission.Permissions);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task A_directory_login_is_linked_by_its_holder_and_removed_by_the_holder_or_an_administrator()
    {
        var idp = new ExternalIdentityProtocolTests.FakeIdp();
        var directory = new FakeLdapDirectory();
        await using var host = ExternalIdentityHost(idp, providerAdmin: true).WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<ILdapDirectory>();
            s.AddSingleton<ILdapDirectory>(directory);
        }));
        using var manager = await Member(host, "synthetic");
        await Imported(manager);
        async Task<IdentityProviderDto> Ldap(string code)
        {
            using var created = await SendJson(manager, HttpMethod.Post, "/api/v1/identity/providers", new { kind = LocalIdentityPolicy.ProviderLdap, code, displayName = "Fictional " + code,
                enabled = true, ldapHost = "ldap.fleet.example", ldapUseSsl = true, ldapBaseDn = "dc=fleet,dc=example" });
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            return (await created.Content.ReadFromJsonAsync<IdentityProviderDto>(Ct))!;
        }
        var first = await Ldap("FIC_LDAP_ONE");
        var second = await Ldap("FIC_LDAP_TWO");

        // The holder proves the directory password; a wrong one links nothing.
        using (var wrong = await SendJson(manager, HttpMethod.Post, $"/api/v1/account/external-logins/{first.Id}/ldap", LdapProof("fic.operator", SyntheticSecret.New())))
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        var linkOne = await Accepted<ExternalLoginDto>(await SendJson(manager, HttpMethod.Post, $"/api/v1/account/external-logins/{first.Id}/ldap",
            LdapProof("fic.operator", directory.Password)));
        await Accepted<ExternalLoginDto>(await SendJson(manager, HttpMethod.Post, $"/api/v1/account/external-logins/{second.Id}/ldap",
            LdapProof("fic.operator", directory.Password)));
        // Another sign-in method remains, so the holder may remove one link.
        using (var unlinked = await SendJson(manager, HttpMethod.Post, $"/api/v1/account/external-logins/{linkOne.Id}/unlink", new { }))
            Assert.Equal(HttpStatusCode.NoContent, unlinked.StatusCode);

        // An administrator removes a member's link (for example a lost directory account).
        using var member = await Member(host, "member-b");
        var memberLink = await Accepted<ExternalLoginDto>(await SendJson(member, HttpMethod.Post, $"/api/v1/account/external-logins/{first.Id}/ldap",
            LdapProof("fic.crew", directory.Password)));
        using (var removed = await SendJson(manager, HttpMethod.Post, $"/api/v1/identity/accounts/{memberB}/external-logins/{memberLink.Id}/unlink", new { }))
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await using var db = Db();
        Assert.False(await db.ExternalLogins.AsNoTracking().AnyAsync(l => l.Id == memberLink.Id || l.Id == linkOne.Id, Ct));
        Assert.Equal(1, await db.ExternalLogins.AsNoTracking().CountAsync(l => l.ProviderId == second.Id, Ct));
    }
}
