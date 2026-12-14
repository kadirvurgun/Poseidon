using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// USER-ADMIN-02 / UA2-AC-05..UA2-AC-14, IDENTITY-LOCAL-01 WP-B. Invitation + acceptance by setting a password on the actual
// host with real PostgreSQL (DEFERRED: needs Docker). Synthetic identities and synthetic passwords only, created at run time.
public sealed partial class DirectoryWorkspaceTests
{
    // Both tenant administrators (synthetic in tenant 0, other-tenant-admin in tenant 1) can grant the read-only bundle.
    private WebApplicationFactory<Program> InvitationHost(MembershipClock? clock = null) => MembershipHost(clock).WithWebHostBuilder(b =>
        b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(AdminExtra.Select((p, i) =>
                new KeyValuePair<string, string?>($"Authentication:Oidc:Memberships:0:Permissions:{50 + i}", p))
            .Concat(AdminExtra.Select((p, i) => new KeyValuePair<string, string?>($"Authentication:Oidc:Memberships:4:Permissions:{10 + i}", p))))));

    private async Task<MembershipInvitationIssueDto> Invited(HttpClient admin, object body)
    {
        using var response = await Post(admin, "memberships", body);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var issued = (await response.Content.ReadFromJsonAsync<MembershipInvitationIssueDto>(Ct))!;
        Assert.Equal(("Invited", "Pending"), (issued.Membership.Membership.Status, issued.Membership.Membership.InvitationState));
        Assert.NotNull(issued.InvitationToken);
        return issued;
    }

    private static object Invite(string[]? bundles = null) => new
    {
        bundles = bundles ?? ["read-only"], permissions = Array.Empty<string>(), tenantWideRead = true,
        tenantWideManage = false, vesselGrants = Array.Empty<object>()
    };

    private async Task<HttpResponseMessage> AnonymousPreview(WebApplicationFactory<Program> host, string? token, bool csrf = true)
    {
        var client = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        var session = await client.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct);
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/invitations/preview") { Content = JsonContent.Create(new { token }) };
        if (csrf) message.Headers.Add("X-CSRF-TOKEN", session!.CsrfToken);
        return await client.SendAsync(message, Ct);
    }

    // Fixture-owned audit connection: invitation-session events carry no tenant until the invitation is identified.
    private async Task<SecurityEvent[]> SecurityEvents()
    {
        await using var audit = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>().UseNpgsql(postgres.GetConnectionString()).Options);
        return await audit.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == "MembershipInvitation").ToArrayAsync(Ct);
    }

    private async Task AssertNeutral(HttpResponseMessage response)
    {
        Assert.True(response.StatusCode == HttpStatusCode.Conflict, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        Assert.Equal("invitation_unavailable", await MembershipCode(response));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task An_anonymous_holder_previews_and_accepts_by_setting_a_password_and_the_link_works_once()
    {
        await using var host = InvitationHost();
        using var admin = await Member(host, "synthetic");
        var tenant = seed.Tenants[0].Id;
        var issued = await Invited(admin, Invite());
        var account = issued.Membership.Membership.AccountId;

        using (var preview = await AnonymousPreview(host, issued.InvitationToken))
        {
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
            var grant = (await preview.Content.ReadFromJsonAsync<InvitationGrantDto>(Ct))!;
            Assert.Equal(["read-only"], grant.Bundles);
        }
        using (var noCsrf = await AnonymousPreview(host, issued.InvitationToken, csrf: false))
            Assert.Equal(HttpStatusCode.Forbidden, noCsrf.StatusCode);
        // Invited grants nothing until accepted.
        using (var early = await Provisioned(host, "holder", tenant, account))
            Assert.Equal(HttpStatusCode.Unauthorized, (await early.GetAsync("/api/v1/vessels", Ct)).StatusCode);

        using (var weak = await LocalAccept(host, issued.InvitationToken, password: "short"))
        { Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode); Assert.Equal("password_policy", await MembershipCode(weak)); }
        using (var badEmail = await LocalAccept(host, issued.InvitationToken, email: "not-an-address"))
            Assert.Equal(HttpStatusCode.BadRequest, badEmail.StatusCode);
        using (var accepted = await LocalAccept(host, issued.InvitationToken, "holder@example.invalid"))
        {
            Assert.True(accepted.StatusCode == HttpStatusCode.OK, await accepted.Content.ReadAsStringAsync(Ct));
            var text = await accepted.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain(SyntheticPassword, text);
            Assert.DoesNotContain("holder@example.invalid", text);
        }
        // Used: the same link again is refused neutrally.
        await AssertNeutral(await LocalAccept(host, issued.InvitationToken));

        await using var db = Db();
        var bound = await db.UserAccounts.AsNoTracking().SingleAsync(a => a.Id == account, Ct);
        Assert.Equal((Poseidon.Domain.LocalIdentityPolicy.LocalIssuer, account.ToString("D")), (bound.Issuer, bound.Subject));
        var credential = await db.LocalCredentials.AsNoTracking().SingleAsync(c => c.AccountId == account, Ct);
        Assert.Equal("holder@example.invalid", credential.LoginName);
        Assert.Null(credential.EmailVerifiedAt); // verified only through the mailed link
        Assert.StartsWith("AQAAAA", credential.PasswordHash); // Identity PasswordHasher v3, never the clear text
        Assert.Equal(1, await db.PasswordHistory.AsNoTracking().CountAsync(h => h.AccountId == account, Ct));
        using var member = await Provisioned(host, "holder", tenant, account);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/v1/vessels", Ct)).StatusCode);
        Assert.All(await SecurityEvents(), e => Assert.DoesNotContain("holder@example.invalid", System.Text.Json.JsonSerializer.Serialize(e), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Expired_reissued_revoked_unknown_and_malformed_invitations_are_refused_neutrally()
    {
        var clock = new MembershipClock(new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero));
        await using var host = InvitationHost(clock);
        using var admin = await Member(host, "synthetic");

        var open = await Invited(admin, Invite());
        await AssertNeutral(await LocalAccept(host, "not-a-token"));
        await AssertNeutral(await LocalAccept(host, open.InvitationToken![..^4] + "AAAA"));
        await AssertNeutral(await AnonymousPreview(host, "not-a-token"));

        // Expiry (server time): the link is refused, a reissue issues a working link and the old link stays dead.
        clock.Now = clock.Now.AddDays(7).AddMinutes(1);
        await AssertNeutral(await LocalAccept(host, open.InvitationToken));
        var expiredView = (await admin.GetFromJsonAsync<MembershipAccessDto>($"/api/v1/memberships/{open.Membership.Membership.Id}/access", Ct))!;
        Assert.Equal(("Invited", "Expired"), (expiredView.Membership.Status, expiredView.Membership.InvitationState));
        using var reissue = await Post(admin, $"memberships/{open.Membership.Membership.Id}/invitation", new { expectedVersion = expiredView.Membership.Version });
        Assert.Equal(HttpStatusCode.OK, reissue.StatusCode);
        var fresh = (await reissue.Content.ReadFromJsonAsync<MembershipInvitationIssueDto>(Ct))!;
        await AssertNeutral(await LocalAccept(host, open.InvitationToken));
        using (var accepted = await LocalAccept(host, fresh.InvitationToken))
            Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        // Revoked: revoking the Invited membership closes its link.
        var revoked = await Invited(admin, Invite());
        using (var revoke = await Post(admin, $"memberships/{revoked.Membership.Membership.Id}/revoke", new { expectedVersion = revoked.Membership.Membership.Version }))
            Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        await AssertNeutral(await LocalAccept(host, revoked.InvitationToken));

        var results = (await SecurityEvents()).Select(e => e.Result).ToArray();
        Assert.Contains("invitation_expired", results);
        Assert.Contains("invitation_token_invalid", results);
        Assert.Contains("invitation_closed", results);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Concurrent_acceptance_binds_exactly_once_and_a_login_is_used_by_one_account()
    {
        await using var host = InvitationHost();
        using var admin = await Member(host, "synthetic");
        using var foreignAdmin = await Member(host, "other-tenant-admin");

        var open = await Invited(admin, Invite());
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => LocalAccept(host, open.InvitationToken, $"racer-{i}@example.invalid")));
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        await using (var db = Db())
            Assert.Equal(1, await db.LocalCredentials.AsNoTracking().CountAsync(c => c.AccountId == open.Membership.Membership.AccountId, Ct));

        // One login races to accept invitations of two tenants: it ends with exactly one credential.
        var t1 = await Invited(admin, Invite());
        var t2 = await Invited(foreignAdmin, Invite());
        var both = await Task.WhenAll(LocalAccept(host, t1.InvitationToken, "traveller@example.invalid"), LocalAccept(host, t2.InvitationToken, "traveller@example.invalid"));
        Assert.Equal(1, both.Count(r => r.StatusCode == HttpStatusCode.OK));
        var loser = both.Single(r => r.StatusCode != HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.Conflict, loser.StatusCode);
        Assert.Contains(await MembershipCode(loser), new[] { "identity_unavailable", "invitation_unavailable" });
        await using (var locator = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(postgres.GetConnectionString()).Options,
            Guid.Empty, new("test", "System", "test"), administrativeImport: true))
            Assert.Equal(1, await locator.LocalCredentials.AsNoTracking().CountAsync(c => c.LoginName == "traveller@example.invalid", Ct));
        foreach (var r in responses.Concat(both)) r.Dispose();
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Anonymous_invitation_attempts_are_rate_limited_per_client_network()
    {
        await using var host = InvitationHost();
        using var admin = await Member(host, "synthetic");
        var issued = await Invited(admin, Invite());
        for (var i = 0; i < InvitationAttemptLimiter.NetworkAttemptsPerWindow; i++)
            await AssertNeutral(await AnonymousPreview(host, "not-a-token"));
        using var limited = await AnonymousPreview(host, issued.InvitationToken);
        Assert.Equal((HttpStatusCode)429, limited.StatusCode);
        Assert.Equal("request_limit", await MembershipCode(limited));
        Assert.InRange(limited.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0, 1, 900);
    }
}
