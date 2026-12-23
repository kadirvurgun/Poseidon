using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-08 read-only public API and NP-08 ERP templates, NP-15 AIS status over the real host and an owned PostgreSQL. The critical writes ApiKeyIssue
// and ApiKeyRevoke each leave an attributed audit row; a key is shown once, only its hash is stored, a missing scope is 403 and a revoked key 401.
// Synthetic people and FICTIONAL names only; no key value is kept after the test.
public sealed partial class DirectoryWorkspaceTests
{
    private const string KeyRoute = "integration/api-keys";
    private static HttpClient KeyClient(WebApplicationFactory<Program> host, string? token)
    {
        var client = Client(host, authenticated: false);
        if (token != null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    [Trait("Requirement", "NP-08")]
    public async Task An_api_key_is_shown_once_reads_only_its_scopes_and_stops_at_once_when_revoked()
    {
        await using var host = Host(); using var c = Client(host);
        await DefinitionActor(host, c, Guid.NewGuid(), [IntegrationPolicy.ConnectorRead]);
        await AssertCode(await Send(c, KeyRoute, new ApiKeyIssueCommand(Guid.NewGuid(), "FICTIONAL ERP reader", null, [PublicApiPolicy.VesselsRead], 30)), HttpStatusCode.Forbidden, "permission_denied");

        await DefinitionActor(host, c, Guid.NewGuid(), DefinitionWriter);
        var issued = await RiskOk<ApiKeyDto>(await Send(c, KeyRoute, new ApiKeyIssueCommand(Guid.NewGuid(), "FICTIONAL ERP reader", SeedVessel.CompanyId, [PublicApiPolicy.VesselsRead], 30)));
        Assert.NotNull(issued.Secret);
        Assert.True(PublicApiPolicy.TryParse(issued.Secret, out var tenant, out var secret));
        Assert.Equal(PublicApiPolicy.Active, issued.State);
        var list = (await c.GetFromJsonAsync<ApiKeysDto>("/api/v1/" + KeyRoute, Ct))!;
        Assert.Null(list.Items.Single(k => k.Id == issued.Id).Secret);
        Assert.Null((await c.GetFromJsonAsync<ApiKeyDto>($"/api/v1/{KeyRoute}/{issued.Id}", Ct))!.Secret);
        await using (var db = Db(tenant))
        {
            var row = await db.PublicApiKeys.SingleAsync(k => k.Id == issued.Id, Ct);
            Assert.Equal(PublicApiPolicy.Hash(secret), row.SecretHash);
            Assert.DoesNotContain(secret, row.SecretHash + row.Hint + row.Name, StringComparison.Ordinal);
        }
        Assert.Equal(1, await AuditRows(tenant, issued.Id, "Added"));

        using (var key = KeyClient(host, issued.Secret))
        {
            var vessels = await key.GetAsync("/api/v1/public/vessels?limit=5", Ct);
            Assert.Equal(HttpStatusCode.OK, vessels.StatusCode);
            Assert.Contains("no-store", vessels.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
            var page = (await vessels.Content.ReadFromJsonAsync<PublicVesselsDto>(Ct))!;
            Assert.All(page.Items, v => Assert.Equal(SeedVessel.CompanyId, v.CompanyId));
            await AssertCode(await key.GetAsync("/api/v1/public/purchase-orders", Ct), HttpStatusCode.Forbidden, PublicApiPolicy.ScopeDenied);
            // A key is no session: the cookie surface stays closed to it.
            Assert.Equal(HttpStatusCode.Unauthorized, (await key.GetAsync("/api/v1/" + KeyRoute, Ct)).StatusCode);
        }
        // The session is no key, and nothing under /public answers anonymously.
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/v1/public/vessels", Ct)).StatusCode);
        using (var none = KeyClient(host, null)) Assert.Equal(HttpStatusCode.Unauthorized, (await none.GetAsync("/api/v1/public/vessels", Ct)).StatusCode);
        using (var forged = KeyClient(host, PublicApiPolicy.NewKey(tenant).Token)) await AssertCode(await forged.GetAsync("/api/v1/public/vessels", Ct), HttpStatusCode.Unauthorized, PublicApiPolicy.KeyInvalid);

        var current = (await c.GetFromJsonAsync<ApiKeyDto>($"/api/v1/{KeyRoute}/{issued.Id}", Ct))!;
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, $"{KeyRoute}/{issued.Id}/revoke", new ApiKeyRevokeCommand(current.Version, " "))).StatusCode);
        var revoked = await RiskOk<ApiKeyDto>(await Send(c, $"{KeyRoute}/{issued.Id}/revoke", new ApiKeyRevokeCommand(current.Version, "FICTIONAL contract ended")));
        Assert.Equal((PublicApiPolicy.Revoked, false), (revoked.State, revoked.CanRevoke));
        Assert.Equal(1, await AuditRows(tenant, issued.Id, "Modified"));
        using (var key = KeyClient(host, issued.Secret)) await AssertCode(await key.GetAsync("/api/v1/public/vessels", Ct), HttpStatusCode.Unauthorized, PublicApiPolicy.KeyInvalid);
    }

    [Fact]
    [Trait("Requirement", "NP-08")]
    public async Task Erp_templates_are_listed_as_not_verified_and_an_erp_profile_keeps_its_system()
    {
        await using var host = Host(); using var c = Client(host);
        await DefinitionActor(host, c, Guid.NewGuid(), DefinitionWriter);
        var templates = await c.GetFromJsonAsync<JsonElement>("/api/v1/integration/erp-templates", Ct);
        var items = templates.GetProperty("templates").EnumerateArray().ToArray();
        Assert.Equal(ErpMappingTemplates.Codes, items.Select(t => t.GetProperty("code").GetString()).ToArray());
        Assert.All(items, t => Assert.Equal(ErpMappingTemplates.NotVerified, t.GetProperty("verification").GetString()));

        var erp = new IntegrationProfileCommand("FICTIONAL SAP orders", SeedVessel.CompanyId, IntegrationProfilePolicy.Erp, IntegrationProfilePolicy.Outbound, null, IntegrationProfilePolicy.NoAuth,
            null, null, [], "DAILY", null, null, null, ErpMappingTemplates.Sap);
        var saved = await RiskOk<IntegrationProfileDto>(await Send(c, ProfileRoute, erp));
        Assert.Equal((ErpMappingTemplates.Sap, IntegrationProfilePolicy.Draft), (saved.ErpSystem, saved.Status));
        Assert.Equal(HttpStatusCode.BadRequest, (await Send(c, ProfileRoute, erp with { ConnectorType = IntegrationProfilePolicy.RestApi, Name = "FICTIONAL REST" })).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "NP-15")]
    public async Task Without_an_ais_provider_the_map_says_not_configured_and_shows_no_position()
    {
        await using var host = Host(); using var c = Client(host);
        var status = (await c.GetFromJsonAsync<AisStatusDto>("/api/v1/ais/status", Ct))!;
        Assert.Equal((AisPolicy.NotConfigured, false), (status.State, status.Map.TilesEnabled));
        Assert.Null(status.Map.TileUrlTemplate);
        var positions = (await c.GetFromJsonAsync<AisPositionsDto>("/api/v1/ais/positions", Ct))!;
        Assert.Equal(AisPolicy.NotConfigured, positions.State);
        Assert.Empty(positions.Items);
        using var none = Client(host, authenticated: false);
        Assert.Equal(HttpStatusCode.Unauthorized, (await none.GetAsync("/api/v1/ais/positions", Ct)).StatusCode);
    }

    // The attributed write-audit row of the key, with its revision on the after side.
    private async Task<long> SecurityRows(string actor, string result)
    {
        await using var connection = new Npgsql.NpgsqlConnection(postgres.GetConnectionString()); await connection.OpenAsync(Ct);
        await using var command = new Npgsql.NpgsqlCommand("""SELECT count(*) FROM audit."SecurityEvents" WHERE "Action" = 'PublicApiRead' AND "ActorId" = @actor AND "Result" = @result""", connection);
        command.Parameters.AddWithValue("actor", actor); command.Parameters.AddWithValue("result", result);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
    private void PurchaseRights(WebApplicationFactory<Program> host, bool granted)
    {
        var settings = host.Services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        string[] purchase = [PurchasePolicy.ReadPermission, PurchasePolicy.PricePermission];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => !purchase.Contains(p)), .. granted ? purchase : []] };
    }

    // QA findings 1-3: a key reads no more than its issuer, a replay never shows the secret again, another tenant's prefix, an expired key and the
    // per-key limit are refused, and every public read (granted, scope refusal, wrong key) leaves a security row attributed to the key.
    [Fact]
    [Trait("Requirement", "NP-08")]
    public async Task A_key_reads_no_more_than_its_issuer_and_every_public_read_and_refusal_is_audited()
    {
        await using var plain = Host();
        await using var host = plain.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton(new PublicApiSettings { RequestsPerMinute = 3 })));
        using var c = Client(host);
        await DefinitionActor(host, c, Guid.NewGuid(), DefinitionWriter);
        PurchaseRights(host, false); await Token(c);
        await AssertCode(await Send(c, KeyRoute, new ApiKeyIssueCommand(Guid.NewGuid(), "FICTIONAL order reader", null, [PublicApiPolicy.PurchaseOrdersRead], 30)), HttpStatusCode.Forbidden, "permission_denied");

        PurchaseRights(host, true); await Token(c);
        var command = new ApiKeyIssueCommand(Guid.NewGuid(), "FICTIONAL order reader", SeedVessel.CompanyId, [PublicApiPolicy.PurchaseOrdersRead], 30); var idempotency = Guid.NewGuid().ToString();
        var issued = await RiskOk<ApiKeyDto>(await Send(c, KeyRoute, command, idempotency));
        Assert.NotNull(issued.Secret);
        Assert.Null((await RiskOk<ApiKeyDto>(await Send(c, KeyRoute, command, idempotency))).Secret);
        Assert.True(PublicApiPolicy.TryParse(issued.Secret, out var tenant, out var secret));
        var actor = PublicApiAuthentication.Actor(issued.Id);

        using (var key = KeyClient(host, issued.Secret))
        {
            var orders = await key.GetAsync("/api/v1/public/purchase-orders?limit=50", Ct);
            Assert.Equal(HttpStatusCode.OK, orders.StatusCode);
            var page = (await orders.Content.ReadFromJsonAsync<PublicPurchaseOrdersDto>(Ct))!;
            string[] exposed = [PurchasePolicy.Approved, PurchasePolicy.Issued, PurchasePolicy.PartlyReceived, PurchasePolicy.Received, PurchasePolicy.Closed];
            await using (var db = Db(tenant))
            {
                var vessels = await db.Vessels.Where(v => v.CompanyId == SeedVessel.CompanyId).Select(v => v.Id).ToArrayAsync(Ct);
                Assert.All(page.Items, o => { Assert.Contains(o.State, exposed); Assert.Contains(o.VesselId, vessels); });
            }
            await AssertCode(await key.GetAsync("/api/v1/public/vessels", Ct), HttpStatusCode.Forbidden, PublicApiPolicy.ScopeDenied);
            await key.GetAsync("/api/v1/public/purchase-orders", Ct);
            var limited = await key.GetAsync("/api/v1/public/purchase-orders", Ct);
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.NotNull(limited.Headers.RetryAfter);
            Assert.Equal("request_limit", (await limited.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
        }
        Assert.True(await SecurityRows(actor, "Success") >= 2);
        Assert.Equal(1, await SecurityRows(actor, PublicApiPolicy.ScopeDenied));
        Assert.Equal(1, await SecurityRows(actor, "request_limit"));

        // The real secret under another tenant's name finds nothing there.
        var other = seed.Tenants.Length > 1 ? seed.Tenants[1].Id : Guid.NewGuid();
        using (var swapped = KeyClient(host, $"{PublicApiPolicy.TokenPrefix}.{other:N}.{secret}"))
            await AssertCode(await swapped.GetAsync("/api/v1/public/purchase-orders", Ct), HttpStatusCode.Unauthorized, PublicApiPolicy.KeyInvalid);

        // An expired key (stored by the synthetic inspector with its end in the past) gets the same neutral refusal and an attributed row.
        var (token, hash, hint) = PublicApiPolicy.NewKey(tenant); var expired = Guid.NewGuid();
        await using (var db = Db(tenant))
        {
            db.PublicApiKeys.Add(new PublicApiKey { TenantId = tenant, Id = expired, Name = "FICTIONAL expired reader", SecretHash = hash, Hint = hint, ScopesJson = "[\"vessels.read\"]",
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-10), ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1), CreatedBy = Guid.NewGuid() });
            await db.SaveChangesAsync(Ct);
        }
        using (var old = KeyClient(host, token)) await AssertCode(await old.GetAsync("/api/v1/public/vessels", Ct), HttpStatusCode.Unauthorized, PublicApiPolicy.KeyInvalid);
        Assert.Equal(1, await SecurityRows(PublicApiAuthentication.Actor(expired), PublicApiPolicy.KeyInvalid));
    }

    private async Task<int> AuditRows(Guid tenant, Guid id, string action)
    {
        await using var db = Db(tenant);
        return await db.AuditEvents.CountAsync(a => a.EntityType == nameof(PublicApiKey) && a.ResourceId == id && a.Action == action && a.AfterRevision != null && a.ActorType == "User", Ct);
    }
}
