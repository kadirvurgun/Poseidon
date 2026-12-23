using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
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
    private async Task<int> AuditRows(Guid tenant, Guid id, string action)
    {
        await using var db = Db(tenant);
        return await db.AuditEvents.CountAsync(a => a.EntityType == nameof(PublicApiKey) && a.ResourceId == id && a.Action == action && a.AfterRevision != null && a.ActorType == "User", Ct);
    }
}
