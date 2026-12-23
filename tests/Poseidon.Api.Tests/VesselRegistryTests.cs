using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-01 "Tanımlamalar › Gemiler ve römorkörler": registry grid and retire/reactivate. Real host and owned PostgreSQL;
// synthetic FICTIONAL vessels only. AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private const string RetireReason = "FICTIONAL vessel sold for scrap";

    private async Task<VesselDto> RegistryVessel(HttpClient client, string code, string kind)
    {
        using var created = await Send(client, "vessels", new { code, name = "FICTIONAL " + code, kind, companyId = SeedVessel.CompanyId });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<VesselDto>(Ct))!;
    }

    private Task<HttpResponseMessage> SendStatus(HttpClient client, Guid id, string? status, string? reason, uint version, string? key = null) =>
        Send(client, $"vessels/{id}/status", new { status, reason, expectedVersion = version }, key);

    private async Task<VesselRegistryPageDto> Registry(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<VesselRegistryPageDto>("/api/v1/vessel-registry" + query, Ct))!;

    private async Task<string> RegistryCode(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("code").GetString()!;

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Registry_pages_sorts_filters_and_counts_only_the_tenant_vessels()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var a = await RegistryVessel(client, "MD01-A", "Ship");
        var b = await RegistryVessel(client, "MD01-B", "Tug");
        var c = await RegistryVessel(client, "MD01-C", "Ship");
        int own; await using (var db = Db()) own = await db.Vessels.CountAsync(Ct);

        var first = await Registry(client, "?limit=2&sort=code");
        Assert.Equal(own, first.Total); Assert.Equal(2, first.Items.Length); Assert.Equal((0, 2), (first.Offset, first.Limit));
        Assert.True(string.CompareOrdinal(first.Items[0].Code, first.Items[1].Code) < 0);
        var all = await Registry(client, "?limit=100");
        var foreign = seed.Vessels.Where(v => v.TenantId != seed.Tenants[0].Id).Select(v => v.Id).ToHashSet();
        Assert.DoesNotContain(all.Items, r => foreign.Contains(r.Id));
        Assert.All(all.Items, r => Assert.Equal("Active", r.Status));
        Assert.All(all.Items, r => Assert.True(r.CanManage));
        Assert.NotNull(all.Items.Single(r => r.Id == a.Id).CompanyCode);

        var search = await Registry(client, "?q=md01-&sort=code&dir=desc");
        Assert.Equal(3, search.Total);
        Assert.Equal([c.Id, b.Id, a.Id], search.Items.Select(r => r.Id));
        var tugs = await Registry(client, "?q=MD01-&kind=Tug");
        Assert.Equal([b.Id], tugs.Items.Select(r => r.Id));
        var paged = await Registry(client, "?q=MD01-&sort=name&offset=1&limit=1");
        Assert.Equal((3, b.Id), (paged.Total, paged.Items.Single().Id));
        var company = await Registry(client, $"?companyId={Guid.NewGuid()}");
        Assert.Equal(0, company.Total); Assert.Empty(company.Items);

        var single = (await client.GetFromJsonAsync<VesselRegistryRowDto>($"/api/v1/vessel-registry/{a.Id}", Ct))!;
        Assert.Equal(("MD01-A", "Ship", a.CompanyId, false), (single.Code, single.Kind, single.CompanyId, single.ParticularsWithheld));
        Assert.Null(single.Imo); Assert.Null(single.GrossTonnage);
        var other = seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id);
        using (var missing = await client.GetAsync($"/api/v1/vessel-registry/{other.Id}", Ct))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            Assert.Equal("resource_not_found", await RegistryCode(missing));
        }

        foreach (var invalid in new[] { "?sort=tenantId", "?dir=up", "?status=Deleted", "?kind=Barge", "?limit=101", "?limit=0", "?offset=-1", "?q=" + new string('x', 101), "?q=a%0Ab" })
        {
            using var refused = await client.GetAsync("/api/v1/vessel-registry" + invalid, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
        await using var check = Db();
        Assert.Contains(await check.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselRegistryRead" && e.Result == "Success");
        Assert.Contains(await check.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselRegistryRead" && e.Result == "Invalid");
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Retire_needs_a_reason_keeps_the_vessel_and_reactivation_is_versioned_and_idempotent()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var vessel = await RegistryVessel(client, "MD01-RETIRE", "Ship");

        using (var noReason = await SendStatus(client, vessel.Id, "Retired", " ", vessel.Version))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
            Assert.Equal("reason_required", JsonDocument.Parse(await noReason.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors").GetProperty("reason")[0].GetString());
        }
        using (var stale = await SendStatus(client, vessel.Id, "Retired", RetireReason, vessel.Version + 1000))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        using (var unchanged = await SendStatus(client, vessel.Id, "Active", null, vessel.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, unchanged.StatusCode); Assert.Equal("status_unchanged", await RegistryCode(unchanged));
        }

        var key = Guid.NewGuid().ToString();
        using var retire = await SendStatus(client, vessel.Id, "Retired", RetireReason, vessel.Version, key);
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        var retired = (await retire.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!;
        Assert.Equal(("Retired", RetireReason), (retired.Status, retired.StatusReason));
        Assert.NotNull(retired.StatusChangedAt); Assert.NotEqual(vessel.Version, retired.Version);

        // Lost-reply retry: same key and body replays without a second effect; another body on the key is refused.
        using (var replay = await SendStatus(client, vessel.Id, "Retired", RetireReason, vessel.Version, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
            Assert.Equal(retired.Version, (await replay.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!.Version);
        }
        using (var reused = await SendStatus(client, vessel.Id, "Retired", RetireReason + " changed", vessel.Version, key))
        {
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode); Assert.Equal("idempotency_key_reused", await RegistryCode(reused));
        }
        // Stale reactivation (the pre-retirement version) is a conflict, never a silent overwrite.
        using (var staleBack = await SendStatus(client, vessel.Id, "Active", null, vessel.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleBack.StatusCode); Assert.Equal("version_conflict", await RegistryCode(staleBack));
        }

        // The retired vessel stays in the directory and in the registry's Retired filter.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/vessels/{vessel.Id}", Ct)).StatusCode);
        Assert.Equal([vessel.Id], (await Registry(client, "?q=MD01-RETIRE&status=Retired")).Items.Select(r => r.Id));
        Assert.Empty((await Registry(client, "?q=MD01-RETIRE&status=Active")).Items);

        using var reactivate = await SendStatus(client, vessel.Id, "Active", null, retired.Version);
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var active = (await reactivate.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!;
        Assert.Equal("Active", active.Status); Assert.Null(active.StatusReason);

        await using var db = Db();
        Assert.Equal(2, await db.CommandReceipts.CountAsync(r => r.Action == "VesselStatusChange" && r.ResourceId == vessel.Id, Ct));
        var audit = await db.AuditEvents.Where(e => e.EntityType == "Vessel" && e.ResourceId == vessel.Id).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.ChangeSummary != null && e.ChangeSummary.Contains("RegistryStatus", StringComparison.Ordinal));
        Assert.DoesNotContain("FICTIONAL vessel sold", JsonSerializer.Serialize(await db.AuditEvents.ToArrayAsync(Ct)));
        Assert.DoesNotContain("FICTIONAL vessel sold", JsonSerializer.Serialize(await db.Set<SecurityEvent>().ToArrayAsync(Ct)));
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Only_a_tenant_wide_directory_manager_with_csrf_may_change_status()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var vessel = await RegistryVessel(client, "MD01-DENY", "Ship");
        using (var noCsrf = Client(host))
        using (var refused = await SendStatus(noCsrf, vessel.Id, "Retired", RetireReason, vessel.Version))
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using (var noKey = await Send(client, $"vessels/{vessel.Id}/status", new { status = "Retired", reason = RetireReason, expectedVersion = vessel.Version }, ""))
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        using (var mass = await Send(client, $"vessels/{vessel.Id}/status", new { status = "Retired", reason = RetireReason, expectedVersion = vessel.Version, tenantId = Guid.NewGuid() }))
            Assert.Equal(HttpStatusCode.BadRequest, mass.StatusCode);

        // A vessel-level editor without tenant-wide manage cannot retire, and the grid says so.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { TenantWideManage = false };
        await Token(client);
        using (var denied = await SendStatus(client, vessel.Id, "Retired", RetireReason, vessel.Version))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode); Assert.Equal("permission_denied", await RegistryCode(denied));
        }
        Assert.All((await Registry(client, "?q=MD01-DENY")).Items, r => Assert.False(r.CanManage));
        await using var db = Db();
        Assert.Equal("Active", (await db.Vessels.SingleAsync(v => v.Id == vessel.Id, Ct)).Status);
        Assert.False(await db.CommandReceipts.AnyAsync(r => r.Action == "VesselStatusChange", Ct));
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselStatusChange" && e.Result == "permission_denied");
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselStatusChange" && e.Result == "csrf_invalid");
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Status_and_classification_commands_on_another_tenants_vessel_are_not_found_and_change_nothing()
    {
        // MD-01/02 QA test gap: a vessel id of another tenant behaves like an unknown id (404, no existence leak) on both commands.
        await using var host = Host(); using var client = Client(host); await Token(client);
        var foreign = seed.Vessels.First(v => v.TenantId != seed.Tenants[0].Id);
        using (var status = await SendStatus(client, foreign.Id, "Retired", RetireReason, 1))
        {
            Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        }
        using (var unknown = await SendStatus(client, Guid.NewGuid(), "Retired", RetireReason, 1))
        {
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }
        using (var classify = await Send(client, $"vessels/{foreign.Id}/classification", new { fleetGroupId = (Guid?)null, vesselTypeId = (Guid?)null, expectedVersion = 1u }))
        {
            Assert.Equal(HttpStatusCode.NotFound, classify.StatusCode);
        }
        await using var db = Db();
        var stored = await db.Vessels.IgnoreQueryFilters().SingleAsync(v => v.Id == foreign.Id, Ct);
        Assert.Equal(("Active", (Guid?)null, (Guid?)null), (stored.Status, stored.FleetGroupId, stored.VesselTypeId));
        Assert.False(await db.CommandReceipts.IgnoreQueryFilters().AnyAsync(r => r.ResourceId == foreign.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Registry_shows_known_particulars_and_withholds_a_file_bound_profile_without_file_read()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-md01-registry-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var scanner = new ScanPeer("stream: OK\0", repeat: true);
            await using var host = FileHost(root, scanner.Port); using var client = Client(host); FilePermissions(host.Services); await Token(client);
            var before = await Profile(client);
            var known = await SaveProfile(client, before, before.Content with
            {
                Imo = new("Known", "9000001"), Flag = new("Unknown"), ShipType = new("Known", "FICTIONAL tanker"), Gt = new("Known", "4200.5")
            });
            var row = (await client.GetFromJsonAsync<VesselRegistryRowDto>($"/api/v1/vessel-registry/{SeedVessel.Id}", Ct))!;
            Assert.Equal(("9000001", (string?)null, "FICTIONAL tanker", (string?)null, (decimal?)4200.5m, false),
                (row.Imo, row.Flag, row.ShipType, row.ClassSociety, row.GrossTonnage, row.ParticularsWithheld));
            Assert.Contains((await Registry(client, "?q=9000001")).Items, r => r.Id == SeedVessel.Id);
            // Unknown particulars sort after known ones; they are never treated as empty or zero.
            var byImo = (await Registry(client, "?sort=imo&limit=100")).Items;
            Assert.NotNull(byImo[0].Imo); Assert.Contains(byImo, r => r.Id == SeedVessel.Id);
            Assert.True(byImo.SkipWhile(r => r.Imo != null).All(r => r.Imo == null));

            var stage = await StagePng(client); using var uploaded = await PutPng(client, stage.Id);
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode); var file = (await uploaded.Content.ReadFromJsonAsync<FileDto>(Ct))!;
            await SaveProfile(client, known, known.Content with { ConstructionRecord = new(file.Id, file.Revision!.Value, file.Checksum!), Flag = new("Known", "FICTIONAL-PRIVATE") });
            var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
            settings.Memberships[0] = member with { Permissions = member.Permissions.Where(p => p != "file.read").ToArray() };

            using var withheld = await client.GetAsync($"/api/v1/vessel-registry/{SeedVessel.Id}", Ct);
            Assert.Equal(HttpStatusCode.OK, withheld.StatusCode);
            var text = await withheld.Content.ReadAsStringAsync(Ct);
            Assert.DoesNotContain("FICTIONAL-PRIVATE", text); Assert.DoesNotContain("9000001", text);
            var hidden = JsonSerializer.Deserialize<VesselRegistryRowDto>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.True(hidden.ParticularsWithheld); Assert.Null(hidden.Imo); Assert.Null(hidden.GrossTonnage);
            // A restricted IMO is not searchable: no oracle on withheld content.
            Assert.DoesNotContain((await Registry(client, "?q=9000001")).Items, r => r.Id == SeedVessel.Id);
            Assert.DoesNotContain("FICTIONAL-PRIVATE", await client.GetStringAsync("/api/v1/vessel-registry?limit=100", Ct));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
