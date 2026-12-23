using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-03 "Tanımlamalar › Şirketler": read-only company registry grid and the vessel registry company filter.
// Real host and owned PostgreSQL; synthetic FICTIONAL data only. AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<CompanyRegistryPageDto> CompanyRegistry(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<CompanyRegistryPageDto>("/api/v1/company-registry" + query, Ct))!;

    private async Task<string> CompanyRegistryCode(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("code").GetString()!;

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Company_registry_lists_only_the_tenant_company_with_status_filter_sort_total_and_vessel_count()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var company = SeedVessel.CompanyId;
        await RegistryVessel(client, "MD03-A", "Ship");
        Company stored; int vessels;
        await using (var db = Db())
        {
            stored = await db.Companies.AsNoTracking().SingleAsync(c => c.Id == company, Ct);
            vessels = await db.Vessels.CountAsync(v => v.CompanyId == company, Ct);
        }

        var all = await CompanyRegistry(client, "?limit=100&sort=vessels&dir=desc");
        Assert.Equal((0, 100), (all.Offset, all.Limit));
        Assert.Equal(all.Items.Length, all.Total);
        var foreign = seed.Tenants.Where(t => t.Id != seed.Tenants[0].Id).Select(t => t.Id).ToHashSet();
        Assert.DoesNotContain(all.Items, r => foreign.Contains(r.Id));
        var row = all.Items.Single(r => r.Id == company);
        Assert.Equal((stored.Code, stored.Name, stored.LegalName, stored.CountryCode, stored.LegalEntityStatus, stored.Version),
            (row.Code, row.Name, row.LegalName, row.CountryCode, row.Status, row.Version));
        Assert.Equal((stored.EffectiveFrom, stored.EffectiveTo), (row.EffectiveFrom, row.EffectiveTo));
        Assert.Equal(vessels, row.VesselCount); Assert.True(row.VesselCount >= 2);
        // canEdit equals CompanyDto.CanEdit; canChangeStatus is the HR legal-entity command gate (no hr.legal_entity.write here).
        Assert.Equal((true, false), (row.CanEdit, row.CanChangeStatus));

        Assert.Contains((await CompanyRegistry(client, "?status=" + stored.LegalEntityStatus)).Items, r => r.Id == company);
        foreach (var other in new[] { "Draft", "Active", "Inactive" }.Where(s => s != stored.LegalEntityStatus))
        {
            var none = await CompanyRegistry(client, "?status=" + other);
            Assert.DoesNotContain(none.Items, r => r.Id == company);
        }
        Assert.Contains((await CompanyRegistry(client, "?status=all&q=" + Uri.EscapeDataString(stored.Code.ToLowerInvariant()))).Items, r => r.Id == company);
        var miss = await CompanyRegistry(client, "?q=MD03-NO-SUCH-COMPANY");
        Assert.Equal(0, miss.Total); Assert.Empty(miss.Items);
        var paged = await CompanyRegistry(client, "?sort=name&offset=1&limit=1");
        Assert.Equal(all.Total, paged.Total); Assert.Equal(Math.Max(0, Math.Min(1, all.Total - 1)), paged.Items.Length);

        var single = (await client.GetFromJsonAsync<CompanyRegistryRowDto>($"/api/v1/company-registry/{company}", Ct))!;
        Assert.Equal(row, single);
        using (var missing = await client.GetAsync($"/api/v1/company-registry/{seed.Tenants[1].Id}", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Equal("resource_not_found", await CompanyRegistryCode(missing));
        }

        foreach (var invalid in new[] { "?sort=tenantId", "?dir=up", "?status=Deleted", "?status=active", "?limit=101", "?limit=0", "?offset=-1",
                     "?q=" + new string('x', 101), "?q=a%0Ab", "?tenantId=" + seed.Tenants[1].Id, "?q=a&q=b", "?kind=Ship" })
        {
            using var refused = await client.GetAsync("/api/v1/company-registry" + invalid, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        // The HR legal-entity write permission turns canChangeStatus on, with the same predicate the HR status command uses.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { Permissions = [.. member.Permissions, "hr.legal_entity.write"] };
        await Token(client);
        Assert.True((await client.GetFromJsonAsync<CompanyRegistryRowDto>($"/api/v1/company-registry/{company}", Ct))!.CanChangeStatus);

        await using var check = Db();
        var events = await check.Set<SecurityEvent>().ToArrayAsync(Ct);
        Assert.Contains(events, e => e.Action == "CompanyRegistryRead" && e.Result == "Success");
        Assert.Contains(events, e => e.Action == "CompanyRegistryRead" && e.Result == "Invalid");
        Assert.Contains(events, e => e.Action == "CompanyRegistryRead" && e.Result == "NotFound");
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Company_registry_is_refused_to_a_reader_without_tenant_wide_scope_and_never_crosses_tenants()
    {
        await using (var host = Host(manage: false, read: false))
        {
            using var client = Client(host); await Token(client);
            using (var list = await client.GetAsync("/api/v1/company-registry", Ct))
            {
                Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode); Assert.Equal("permission_denied", await CompanyRegistryCode(list));
            }
            using (var one = await client.GetAsync($"/api/v1/company-registry/{SeedVessel.CompanyId}", Ct))
                Assert.Equal(HttpStatusCode.Forbidden, one.StatusCode);
        }
        await using (var host = Host())
        {
            using var client = Client(host);
            var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
            settings.Memberships[0] = member with { TenantId = seed.Tenants[1].Id };
            await Token(client);
            var page = await CompanyRegistry(client, "?limit=100");
            Assert.DoesNotContain(page.Items, r => r.Id == SeedVessel.CompanyId);
            using var foreign = await client.GetAsync($"/api/v1/company-registry/{SeedVessel.CompanyId}", Ct);
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        }
        await using var check = Db();
        Assert.Contains(await check.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "CompanyRegistryRead" && e.Result == "Denied");
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Vessel_registry_company_filter_lists_the_company_vessels_and_refuses_an_invalid_value()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var vessel = await RegistryVessel(client, "MD03-FILTER", "Tug");
        int own; await using (var db = Db()) own = await db.Vessels.CountAsync(v => v.CompanyId == vessel.CompanyId, Ct);
        var owned = await Registry(client, $"?company={vessel.CompanyId}&limit=100");
        Assert.Equal(own, owned.Total);
        Assert.Contains(owned.Items, r => r.Id == vessel.Id);
        Assert.All(owned.Items, r => Assert.Equal(vessel.CompanyId, r.CompanyId));
        var other = await Registry(client, $"?company={Guid.NewGuid()}");
        Assert.Equal(0, other.Total); Assert.Empty(other.Items);
        foreach (var invalid in new[] { "none", "bulk", Guid.Empty.ToString("D"), vessel.CompanyId.ToString("N") })
        {
            using var refused = await client.GetAsync("/api/v1/vessel-registry?company=" + invalid, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
            Assert.Equal("invalid_filter", await CompanyRegistryCode(refused));
        }
    }
}
