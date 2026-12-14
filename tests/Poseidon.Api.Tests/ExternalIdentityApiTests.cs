using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-LOCAL-01 WP-C (IDN-07): provider administration authorization and "an unlinked external subject cannot sign in",
// through the actual host, antiforgery and PostgreSQL; the IdP is a local fake (discovery, JWKS, token endpoint), no network.
public sealed partial class DirectoryWorkspaceTests
{
    private WebApplicationFactory<Program> ExternalIdentityHost(ExternalIdentityProtocolTests.FakeIdp idp, bool providerAdmin) =>
        MembershipHost(services: s =>
        {
            s.RemoveAll<ExternalIdentityBackchannel>();
            s.AddSingleton(new ExternalIdentityBackchannel(idp, TimeSpan.FromSeconds(5)));
        }).WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:External:PublicBaseUrl"] = "https://localhost",
            ["Platform:TenancyMode"] = "MultiTenant",
            ["Authentication:Oidc:Memberships:0:Permissions:45"] = providerAdmin ? "identity.provider.manage" : "unused",
        })));

    private async Task<HttpResponseMessage> SendJson(HttpClient client, HttpMethod method, string path, object body, string? ifMatch = null)
    {
        using var message = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        if (ifMatch != null) message.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return await client.SendAsync(message, Ct);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Provider_administration_requires_identity_provider_manage_and_never_returns_secrets()
    {
        var idp = new ExternalIdentityProtocolTests.FakeIdp();
        var clientSecret = SyntheticSecret.New();
        var google = new { kind = "Google", code = "GOOGLE", displayName = "Google", enabled = true, clientId = "client-1", clientSecret };
        await using (var denied = ExternalIdentityHost(idp, providerAdmin: false))
        {
            using var admin = await Member(denied, "synthetic");
            Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/v1/identity/providers", Ct)).StatusCode);
            using var create = await SendJson(admin, HttpMethod.Post, "/api/v1/identity/providers", google);
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
            Assert.Equal("permission_denied", await MembershipCode(create));
            // A member without the permission is refused as well.
            using var member = await Member(denied, "member-b");
            Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync("/api/v1/identity/providers", Ct)).StatusCode);
        }
        await using var host = ExternalIdentityHost(idp, providerAdmin: true);
        using var manager = await Member(host, "synthetic");
        // CSRF is required for every change.
        using (var anonymousCsrf = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false }))
        {
            anonymousCsrf.DefaultRequestHeaders.Add("X-Membership-Subject", "synthetic");
            Assert.Equal(HttpStatusCode.Forbidden, (await SendJson(anonymousCsrf, HttpMethod.Post, "/api/v1/identity/providers", google)).StatusCode);
        }
        using var created = await SendJson(manager, HttpMethod.Post, "/api/v1/identity/providers", google);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var raw = await created.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(clientSecret, raw);
        var dto = JsonSerializer.Deserialize<IdentityProviderDto>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.True(dto.SecretSet);
        Assert.Equal("https://accounts.google.com", dto.Authority);
        Assert.Equal("https://localhost/api/v1/auth/external/callback", dto.CallbackUrl);
        using var duplicate = await SendJson(manager, HttpMethod.Post, "/api/v1/identity/providers", google);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        using var insecure = await SendJson(manager, HttpMethod.Post, "/api/v1/identity/providers",
            new { kind = "Oidc", code = "PLAIN", displayName = "Plain", clientId = "c", authority = "http://idp.test" });
        Assert.Equal(HttpStatusCode.BadRequest, insecure.StatusCode);
        // Edits need the current version.
        var update = new { kind = "Google", code = "GOOGLE", displayName = "Google Workspace", enabled = false, clientId = "client-1" };
        Assert.Equal((HttpStatusCode)428, (await SendJson(manager, HttpMethod.Put, $"/api/v1/identity/providers/{dto.Id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendJson(manager, HttpMethod.Put, $"/api/v1/identity/providers/{dto.Id}", update, $"\"{dto.Version + 1}\"")).StatusCode);
        using var updated = await SendJson(manager, HttpMethod.Put, $"/api/v1/identity/providers/{dto.Id}", update, $"\"{dto.Version}\"");
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var after = (await updated.Content.ReadFromJsonAsync<IdentityProviderDto>(Ct))!;
        Assert.Equal(("Google Workspace", false, true), (after.DisplayName, after.Enabled, after.SecretSet)); // omitted secret is kept
        var list = (await manager.GetFromJsonAsync<IdentityProviderDto[]>("/api/v1/identity/providers", Ct))!;
        Assert.Single(list, p => p.Id == dto.Id);
        // Another tenant's administrator never sees this tenant's providers.
        using var other = await Member(host, "other-tenant-admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/v1/identity/providers", Ct)).StatusCode);
        // Administrators cannot link an identity to someone else's account: the route does not exist.
        using var adminLink = await SendJson(manager, HttpMethod.Post, $"/api/v1/identity/accounts/{memberB}/external-logins", new { providerId = dto.Id, subject = "victim" });
        Assert.True(adminLink.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task An_unlinked_external_subject_cannot_sign_in_and_state_is_bound_to_the_browser()
    {
        var idp = new ExternalIdentityProtocolTests.FakeIdp();
        await using var host = ExternalIdentityHost(idp, providerAdmin: true);
        using var manager = await Member(host, "synthetic");
        using var created = await SendJson(manager, HttpMethod.Post, "/api/v1/identity/providers",
            new { kind = "Oidc", code = "FAKE", displayName = "Fake IdP", enabled = true, authority = "https://idp.test", clientId = "client-1", clientSecret = SyntheticSecret.New() });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var provider = (await created.Content.ReadFromJsonAsync<IdentityProviderDto>(Ct))!;
        var options = (await host.CreateClient(new() { BaseAddress = new("https://localhost") }).GetFromJsonAsync<SignInOptionsDto>(
            "/api/v1/auth/sign-in-options?org=" + seed.Tenants[0].Code, Ct))!;
        Assert.Contains(options.Providers, p => p.Id == provider.Id && p.Kind == "Oidc");

        using var browser = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false, HandleCookies = true });
        using var start = await browser.GetAsync($"/api/v1/auth/external/{provider.Id}/start?returnUrl=/app/work", Ct);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var authorize = start.Headers.Location!;
        Assert.StartsWith("https://idp.test/authorize?", authorize.ToString());
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(authorize.Query);
        Assert.Equal("S256", query["code_challenge_method"].ToString());
        Assert.Equal("https://localhost/api/v1/auth/external/callback", query["redirect_uri"].ToString());
        var state = query["state"].ToString();
        idp.IdToken = idp.Token(new() { ["sub"] = "never-linked-subject", ["nonce"] = query["nonce"].ToString(), ["email"] = "someone@fleet.example" },
            now: DateTimeOffset.UtcNow);

        // A forged state is refused before any token exchange.
        using var forged = await browser.GetAsync($"/api/v1/auth/external/callback?code=abc&state=forged", Ct);
        Assert.Equal("/app/sign-in?error=external_failed", forged.Headers.Location!.OriginalString);
        Assert.Equal(0, idp.TokenCalls);
        // The forged attempt consumed the single-use flow cookie: start again.
        using var again = await browser.GetAsync($"/api/v1/auth/external/{provider.Id}/start?returnUrl=/app/work", Ct);
        query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(again.Headers.Location!.Query);
        state = query["state"].ToString();
        idp.IdToken = idp.Token(new() { ["sub"] = "never-linked-subject", ["nonce"] = query["nonce"].ToString(), ["email"] = "someone@fleet.example" },
            now: DateTimeOffset.UtcNow);
        // Another browser (no flow cookie) cannot complete the flow with the right state.
        using (var otherBrowser = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false }))
            Assert.Equal("/app/sign-in?error=external_failed",
                (await otherBrowser.GetAsync($"/api/v1/auth/external/callback?code=abc&state={Uri.EscapeDataString(state)}", Ct)).Headers.Location!.OriginalString);

        using var callback = await browser.GetAsync($"/api/v1/auth/external/callback?code=abc&state={Uri.EscapeDataString(state)}", Ct);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal("/app/sign-in?error=external_unlinked", callback.Headers.Location!.OriginalString);
        Assert.Contains("code_verifier=", idp.LastTokenRequest);
        Assert.DoesNotContain(callback.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [], c => c.StartsWith("__Host-poseidon-session=", StringComparison.Ordinal) && !c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
        var session = (await browser.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!;
        Assert.False(session.Authenticated);

        // A disabled provider refuses to start.
        var current = (await manager.GetFromJsonAsync<IdentityProviderDto[]>("/api/v1/identity/providers", Ct))!.Single(p => p.Id == provider.Id);
        using var disable = await SendJson(manager, HttpMethod.Put, $"/api/v1/identity/providers/{provider.Id}",
            new { kind = "Oidc", code = "FAKE", displayName = "Fake IdP", enabled = false, authority = "https://idp.test", clientId = "client-1" }, $"\"{current.Version}\"");
        Assert.Equal(HttpStatusCode.OK, disable.StatusCode);
        using var refused = await browser.GetAsync($"/api/v1/auth/external/{provider.Id}/start", Ct);
        Assert.Equal("/app/sign-in?error=provider_disabled", refused.Headers.Location!.OriginalString);
    }
}
