using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-02 "Tanımlamalar › Filo grupları / Gemi tipleri": tenant catalogs with grid, create/edit, retire/reactivate, delete only
// when unused, and the vessel classification command. Real host and owned PostgreSQL; synthetic FICTIONAL rows only.
// AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private const string CatalogRetireReason = "FICTIONAL group merged into another";

    private async Task<HttpResponseMessage> SendDelete(HttpClient client, string path, uint version, string? key = null)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/" + path) { Content = JsonContent.Create(new { expectedVersion = version }) };
        if (key != "") message.Headers.Add("Idempotency-Key", key ?? Guid.NewGuid().ToString());
        return await client.SendAsync(message, Ct);
    }

    private async Task<FleetGroupDto> CreateGroup(HttpClient client, string code, string? description = null, string? name = null)
    {
        using var created = await Send(client, "fleet-groups", new { code, name = name ?? "FICTIONAL " + code, description });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<FleetGroupDto>(Ct))!;
    }

    private async Task<VesselTypeDto> CreateType(HttpClient client, string code, string kind)
    {
        using var created = await Send(client, "vessel-types", new { code, name = "FICTIONAL " + code, kind });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<VesselTypeDto>(Ct))!;
    }

    private Task<HttpResponseMessage> Classify(HttpClient client, Guid vessel, Guid? fleetGroupId, Guid? vesselTypeId, uint version, string? key = null) =>
        Send(client, $"vessels/{vessel}/classification", new { fleetGroupId, vesselTypeId, expectedVersion = version }, key);

    private async Task<string> CatalogFieldError(HttpResponseMessage response, string field) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors").GetProperty(field)[0].GetString()!;

    private async Task<uint> VesselVersion(Guid id) { await using var db = Db(); return (await db.Vessels.SingleAsync(v => v.Id == id, Ct)).Version; }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public async Task Fleet_group_is_created_edited_retired_and_deleted_only_while_unused()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var group = await CreateGroup(client, "md02-north", "FICTIONAL line one\nline two");
        Assert.Equal(("MD02-NORTH", "Active", 0, true, true), (group.Code, group.Status, group.VesselCount, group.CanManage, group.CanDelete));
        using (var duplicate = await Send(client, "fleet-groups", new { code = "MD02-North", name = "Other" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode); Assert.Equal("duplicate_code", await RegistryCode(duplicate));
        }
        using (var invalid = await Send(client, "fleet-groups", new { code = "has space", name = "" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Equal("invalid_code", await CatalogFieldError(invalid, "code")); Assert.Equal("required", await CatalogFieldError(invalid, "name"));
        }

        using (var stale = await Send(client, $"fleet-groups/{group.Id}", new { code = "MD02-NORTH", name = "Renamed", expectedVersion = group.Version + 1000 }, update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var editKey = Guid.NewGuid().ToString();
        using var edit = await Send(client, $"fleet-groups/{group.Id}", new { code = "MD02-NORTH", name = "FICTIONAL North", description = (string?)null, expectedVersion = group.Version }, editKey, update: true);
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        var edited = (await edit.Content.ReadFromJsonAsync<FleetGroupDto>(Ct))!;
        Assert.Equal(("FICTIONAL North", (string?)null), (edited.Name, edited.Description)); Assert.NotEqual(group.Version, edited.Version);
        using (var replay = await Send(client, $"fleet-groups/{group.Id}", new { code = "MD02-NORTH", name = "FICTIONAL North", description = (string?)null, expectedVersion = group.Version }, editKey, update: true))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }

        // Grid: search, status filter, sort and a single row; another id is 404.
        var page = (await client.GetFromJsonAsync<FleetGroupPageDto>("/api/v1/fleet-groups?q=md02-&sort=name", Ct))!;
        Assert.Equal([group.Id], page.Items.Select(x => x.Id));
        Assert.Equal(group.Id, (await client.GetFromJsonAsync<FleetGroupDto>($"/api/v1/fleet-groups/{group.Id}", Ct))!.Id);
        using (var missing = await client.GetAsync($"/api/v1/fleet-groups/{Guid.NewGuid()}", Ct)) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        foreach (var refused in new[] { "?sort=tenantId", "?status=Deleted", "?limit=101", "?kind=Ship&q=" + new string('x', 101) })
        {
            using var bad = await client.GetAsync("/api/v1/fleet-groups" + refused, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        // A used group cannot be deleted: retire it instead.
        var vessel = await RegistryVessel(client, "MD02-V1", "Ship");
        using (var assign = await Classify(client, vessel.Id, group.Id, null, vessel.Version))
        {
            Assert.Equal(HttpStatusCode.OK, assign.StatusCode);
            var row = (await assign.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!;
            Assert.Equal(("MD02-NORTH", "FICTIONAL North", "Active"), (row.FleetGroup!.Code, row.FleetGroup.Name, row.FleetGroup.Status));
        }
        var used = (await client.GetFromJsonAsync<FleetGroupDto>($"/api/v1/fleet-groups/{group.Id}", Ct))!;
        Assert.Equal((1, false), (used.VesselCount, used.CanDelete));
        using (var inUse = await SendDelete(client, $"fleet-groups/{group.Id}", used.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode); Assert.Equal("resource_in_use", await RegistryCode(inUse));
        }
        using (var noReason = await Send(client, $"fleet-groups/{group.Id}/status", new { status = "Retired", reason = " ", expectedVersion = used.Version }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode); Assert.Equal("reason_required", await CatalogFieldError(noReason, "reason"));
        }
        using var retire = await Send(client, $"fleet-groups/{group.Id}/status", new { status = "Retired", reason = CatalogRetireReason, expectedVersion = used.Version });
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        var retired = (await retire.Content.ReadFromJsonAsync<FleetGroupDto>(Ct))!;
        Assert.Equal(("Retired", CatalogRetireReason), (retired.Status, retired.StatusReason)); Assert.NotNull(retired.StatusChangedAt);
        using (var again = await Send(client, $"fleet-groups/{group.Id}/status", new { status = "Retired", reason = CatalogRetireReason, expectedVersion = retired.Version }))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Equal("status_unchanged", await RegistryCode(again));
        }
        Assert.Equal([group.Id], (await client.GetFromJsonAsync<FleetGroupPageDto>("/api/v1/fleet-groups?q=MD02-&status=Retired", Ct))!.Items.Select(x => x.Id));

        // A retired group is not offered to another vessel; the vessel that carries it keeps it.
        var other = await RegistryVessel(client, "MD02-V2", "Ship");
        using (var refusedRetired = await Classify(client, other.Id, group.Id, null, other.Version))
        {
            Assert.Equal(HttpStatusCode.BadRequest, refusedRetired.StatusCode); Assert.Equal("retired", await CatalogFieldError(refusedRetired, "fleetGroupId"));
        }
        using (var kept = await Classify(client, vessel.Id, group.Id, null, await VesselVersion(vessel.Id)))
            Assert.Equal(HttpStatusCode.OK, kept.StatusCode);

        // Cleared, the group is unused and may be deleted; a lost-reply retry of the delete replays.
        using (var clear = await Classify(client, vessel.Id, null, null, await VesselVersion(vessel.Id)))
        {
            Assert.Equal(HttpStatusCode.OK, clear.StatusCode); Assert.Null((await clear.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!.FleetGroup);
        }
        using (var staleDelete = await SendDelete(client, $"fleet-groups/{group.Id}", group.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode); Assert.Equal("version_conflict", await RegistryCode(staleDelete));
        }
        var deleteKey = Guid.NewGuid().ToString();
        using (var delete = await SendDelete(client, $"fleet-groups/{group.Id}", retired.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        using (var replayDelete = await SendDelete(client, $"fleet-groups/{group.Id}", retired.Version, deleteKey))
        {
            Assert.Equal(HttpStatusCode.NoContent, replayDelete.StatusCode); Assert.Equal("true", replayDelete.Headers.GetValues("Idempotency-Replayed").Single());
        }
        using (var gone = await SendDelete(client, $"fleet-groups/{group.Id}", retired.Version)) Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        using (var after = await client.GetAsync($"/api/v1/fleet-groups/{group.Id}", Ct)) Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);

        await using var db = Db();
        Assert.Equal(1, await db.CommandReceipts.CountAsync(r => r.Action == "FleetGroupDelete" && r.ResourceId == group.Id, Ct));
        var audit = await db.AuditEvents.Where(e => e.EntityType == "FleetGroup" && e.ResourceId == group.Id).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.Action == "Added"); Assert.Contains(audit, e => e.Action == "Deleted");
        Assert.Contains(audit, e => e.ChangeSummary != null && e.ChangeSummary.Contains("DefinitionStatus", StringComparison.Ordinal));
        Assert.Contains(await db.AuditEvents.Where(e => e.EntityType == "Vessel" && e.ResourceId == vessel.Id).ToArrayAsync(Ct),
            e => e.ChangeSummary != null && e.ChangeSummary.Contains("FleetGroupId", StringComparison.Ordinal));
        // Free texts never reach audit or security events.
        var everything = JsonSerializer.Serialize(await db.AuditEvents.ToArrayAsync(Ct)) + JsonSerializer.Serialize(await db.Set<SecurityEvent>().ToArrayAsync(Ct));
        Assert.DoesNotContain("FICTIONAL group merged", everything); Assert.DoesNotContain("FICTIONAL North", everything);
    }

    // QA B5 (13.12.2026): the SQL name search folds Turkish dotted/dotless i on both sides (upper + replace İ/ı → I).
    [Fact]
    [Trait("Requirement", "MD-02")]
    public async Task Catalog_name_search_matches_Turkish_dotted_and_dotless_i()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var dotted = await CreateGroup(client, "md02-ist", name: "FICTIONAL İstanbul hattı");
        var dotless = await CreateGroup(client, "md02-kiz", name: "FICTIONAL Kızıl Irmak");
        async Task<Guid[]> Search(string q) => (await client.GetFromJsonAsync<FleetGroupPageDto>("/api/v1/fleet-groups?q=" + Uri.EscapeDataString(q) + "&sort=code", Ct))!.Items.Select(x => x.Id).ToArray();
        Assert.Equal([dotted.Id], await Search("istanbul"));
        Assert.Equal([dotted.Id], await Search("İSTANBUL"));
        Assert.Equal([dotless.Id], await Search("kizil"));
        Assert.Equal([dotless.Id], await Search("KIZIL"));
        Assert.Empty(await Search("izmir"));
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public async Task Vessel_type_kind_must_match_the_vessel_and_the_registry_filters_by_classification()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        using (var noKind = await Send(client, "vessel-types", new { code = "MD02-X", name = "No kind" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noKind.StatusCode); Assert.Equal("explicit_ship_or_tug_required", await CatalogFieldError(noKind, "kind"));
        }
        var bulk = await CreateType(client, "MD02-BULK", "Ship");
        var asd = await CreateType(client, "MD02-ASD", "Tug");
        Assert.Equal(("Ship", "Tug"), (bulk.Kind, asd.Kind));
        // The kind is fixed: an update carrying it is an unknown member.
        using (var kindChange = await Send(client, $"vessel-types/{bulk.Id}", new { code = "MD02-BULK", name = "Bulk", kind = "Tug", expectedVersion = bulk.Version }, update: true))
            Assert.Equal(HttpStatusCode.BadRequest, kindChange.StatusCode);
        using (var rename = await Send(client, $"vessel-types/{bulk.Id}", new { code = "md02-bulk", name = "FICTIONAL Bulk carrier", expectedVersion = bulk.Version }, update: true))
            Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        Assert.Equal([asd.Id], (await client.GetFromJsonAsync<VesselTypePageDto>("/api/v1/vessel-types?q=MD02-&kind=Tug", Ct))!.Items.Select(x => x.Id));

        var ship = await RegistryVessel(client, "MD02-SHIP", "Ship");
        var tug = await RegistryVessel(client, "MD02-TUG", "Tug");
        using (var mismatch = await Classify(client, ship.Id, null, asd.Id, ship.Version))
        {
            Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode); Assert.Equal("kind_mismatch", await CatalogFieldError(mismatch, "vesselTypeId"));
        }
        using (var unknown = await Classify(client, ship.Id, Guid.NewGuid(), null, ship.Version))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode); Assert.Equal("unknown_reference", await CatalogFieldError(unknown, "fleetGroupId"));
        }
        var key = Guid.NewGuid().ToString();
        using (var classify = await Classify(client, ship.Id, null, bulk.Id, ship.Version, key))
        {
            Assert.Equal(HttpStatusCode.OK, classify.StatusCode);
            Assert.Equal("MD02-BULK", (await classify.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!.VesselType!.Code);
        }
        using (var replay = await Classify(client, ship.Id, null, bulk.Id, ship.Version, key))
            Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        using (var stale = await Classify(client, ship.Id, null, null, ship.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        using (var tugClassified = await Classify(client, tug.Id, null, asd.Id, tug.Version)) Assert.Equal(HttpStatusCode.OK, tugClassified.StatusCode);

        Assert.Equal([ship.Id], (await Registry(client, $"?q=MD02-&vesselType={bulk.Id}")).Items.Select(r => r.Id));
        Assert.Equal([tug.Id, ship.Id], (await Registry(client, "?q=MD02-&sort=vesselType")).Items.Select(r => r.Id));
        Assert.Empty((await Registry(client, "?q=MD02-&vesselType=none")).Items);
        Assert.Equal(2, (await Registry(client, "?q=MD02-&fleetGroup=none")).Total);
        foreach (var invalid in new[] { "?fleetGroup=bulk", "?vesselType=NONE", $"?fleetGroup={Guid.Empty}", "?sort=fleetgroup" })
        {
            using var refused = await client.GetAsync("/api/v1/vessel-registry" + invalid, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        var typeRow = (await client.GetFromJsonAsync<VesselTypeDto>($"/api/v1/vessel-types/{bulk.Id}", Ct))!;
        Assert.Equal((1, false), (typeRow.VesselCount, typeRow.CanDelete));
        using (var inUse = await SendDelete(client, $"vessel-types/{bulk.Id}", typeRow.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode); Assert.Equal("resource_in_use", await RegistryCode(inUse));
        }
        // The regulatory profile is not touched: the catalog type is the company classification only.
        await using var db = Db();
        Assert.False(await db.RegulatoryDrafts.AnyAsync(d => d.VesselId == ship.Id, Ct));
        var stored = await db.Vessels.SingleAsync(v => v.Id == ship.Id, Ct);
        Assert.Equal(((Guid?)bulk.Id, (Guid?)null), (stored.VesselTypeId, stored.FleetGroupId));
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselClassificationChange" && e.Result == "validation_failed");
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public async Task Unused_vessel_type_is_retired_reactivated_and_deleted_with_audit()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var type = await CreateType(client, "md02-lifecycle", "Tug");
        Assert.Equal(("MD02-LIFECYCLE", "Active", true), (type.Code, type.Status, type.CanDelete));
        using (var noReason = await Send(client, $"vessel-types/{type.Id}/status", new { status = "Retired", reason = " ", expectedVersion = type.Version }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode); Assert.Equal("reason_required", await CatalogFieldError(noReason, "reason"));
        }
        using var retire = await Send(client, $"vessel-types/{type.Id}/status", new { status = "Retired", reason = CatalogRetireReason, expectedVersion = type.Version });
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        var retired = (await retire.Content.ReadFromJsonAsync<VesselTypeDto>(Ct))!;
        Assert.Equal(("Retired", CatalogRetireReason), (retired.Status, retired.StatusReason)); Assert.NotNull(retired.StatusChangedAt);
        Assert.NotEqual(type.Version, retired.Version);
        using var reactivate = await Send(client, $"vessel-types/{type.Id}/status", new { status = "Active", expectedVersion = retired.Version });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var active = (await reactivate.Content.ReadFromJsonAsync<VesselTypeDto>(Ct))!;
        Assert.Equal("Active", active.Status);

        using (var stale = await SendDelete(client, $"vessel-types/{type.Id}", type.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var deleteKey = Guid.NewGuid().ToString();
        using (var delete = await SendDelete(client, $"vessel-types/{type.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        using (var replay = await SendDelete(client, $"vessel-types/{type.Id}", active.Version, deleteKey))
        {
            Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }
        using (var gone = await client.GetAsync($"/api/v1/vessel-types/{type.Id}", Ct)) Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);

        await using var db = Db();
        Assert.Equal(1, await db.CommandReceipts.CountAsync(r => r.Action == "VesselTypeDelete" && r.ResourceId == type.Id, Ct));
        var audit = await db.AuditEvents.Where(e => e.EntityType == "VesselType" && e.ResourceId == type.Id).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.Action == "Added"); Assert.Contains(audit, e => e.Action == "Deleted");
        Assert.True(audit.Count(e => e.Action == "Modified" && e.ChangeSummary != null && e.ChangeSummary.Contains("DefinitionStatus", StringComparison.Ordinal)) >= 2);
        var everything = JsonSerializer.Serialize(await db.AuditEvents.ToArrayAsync(Ct));
        Assert.DoesNotContain(CatalogRetireReason, everything);
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public async Task Only_a_tenant_wide_directory_manager_with_csrf_may_change_catalogs_and_tenants_never_mix()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var group = await CreateGroup(client, "MD02-OWN");
        using (var noCsrf = Client(host))
        using (var refused = await Send(noCsrf, "fleet-groups", new { code = "MD02-NOCSRF", name = "x" }))
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using (var noKey = await Send(client, "vessel-types", new { code = "MD02-NOKEY", name = "x", kind = "Ship" }, ""))
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        using (var mass = await Send(client, "fleet-groups", new { code = "MD02-MASS", name = "x", tenantId = Guid.NewGuid() }))
            Assert.Equal(HttpStatusCode.BadRequest, mass.StatusCode);

        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { TenantWideManage = false };
        await Token(client);
        using (var denied = await Send(client, "fleet-groups", new { code = "MD02-DENIED", name = "x" }))
        {
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode); Assert.Equal("permission_denied", await RegistryCode(denied));
        }
        using (var deniedClassify = await Classify(client, SeedVessel.Id, group.Id, null, await VesselVersion(SeedVessel.Id)))
            Assert.Equal(HttpStatusCode.Forbidden, deniedClassify.StatusCode);
        var readable = (await client.GetFromJsonAsync<FleetGroupDto>($"/api/v1/fleet-groups/{group.Id}", Ct))!;
        Assert.Equal((false, false), (readable.CanManage, readable.CanDelete));

        // Another tenant sees neither the group nor can use it.
        settings.Memberships[0] = member with { TenantId = seed.Tenants[1].Id };
        await Token(client);
        Assert.DoesNotContain((await client.GetFromJsonAsync<FleetGroupPageDto>("/api/v1/fleet-groups?limit=100", Ct))!.Items, g => g.Id == group.Id);
        using (var foreign = await client.GetAsync($"/api/v1/fleet-groups/{group.Id}", Ct)) Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        var foreignVessel = seed.Vessels.First(v => v.TenantId == seed.Tenants[1].Id);
        await using (var other = Db(seed.Tenants[1].Id))
        {
            var version = (await other.Vessels.SingleAsync(v => v.Id == foreignVessel.Id, Ct)).Version;
            using var crossTenant = await Classify(client, foreignVessel.Id, group.Id, null, version);
            Assert.Equal(HttpStatusCode.BadRequest, crossTenant.StatusCode); Assert.Equal("unknown_reference", await CatalogFieldError(crossTenant, "fleetGroupId"));
        }

        await using var db = Db();
        Assert.False(await db.FleetGroups.AnyAsync(g => g.Code == "MD02-DENIED" || g.Code == "MD02-NOCSRF" || g.Code == "MD02-MASS", Ct));
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "FleetGroupCreate" && e.Result == "permission_denied");
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "FleetGroupCreate" && e.Result == "csrf_invalid");
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "FleetGroupRead" && e.Result == "Success");
    }
}
