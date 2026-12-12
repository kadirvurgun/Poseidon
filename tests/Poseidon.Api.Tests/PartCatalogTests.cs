using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-04 "Tanımlamalar › Parça kataloğu": tenant part catalog with grid, create/edit, deactivate/reactivate and delete while
// unused. Real host and owned PostgreSQL; synthetic FICTIONAL rows only. AUTHORED; execution DEFERRED when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<PartCatalogItemDto> CreatePart(HttpClient client, string code)
    {
        using var created = await Send(client, "part-catalog", new { code, name = "FICTIONAL " + code, maker = "FICTIONAL Works", makerPartNumber = "FICT-" + code, unit = "pcs" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<PartCatalogItemDto>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Part_catalog_is_created_edited_deactivated_reactivated_and_deleted_with_receipts_and_versions()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var part = await CreatePart(client, "md04-flt");
        Assert.Equal(("MD04-FLT", "Active", 1L, true, true), (part.Code, part.Status, part.Revision, part.CanManage, part.CanDelete));
        using (var duplicate = await Send(client, "part-catalog", new { code = "MD04-Flt", name = "Other", unit = "pcs" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode); Assert.Equal("duplicate_code", await RegistryCode(duplicate));
        }
        using (var invalid = await Send(client, "part-catalog", new { code = "has space", name = "", unit = "" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode); Assert.Equal("validation_failed", await RegistryCode(invalid));
        }
        using (var stale = await Send(client, $"part-catalog/{part.Id}", new { code = "MD04-FLT", name = "Renamed", unit = "pcs", expectedVersion = part.Version + 1000 }, update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var editKey = Guid.NewGuid().ToString();
        var edit = new { code = "MD04-FLT", name = "FICTIONAL filter", maker = (string?)null, makerPartNumber = (string?)null, unit = "set", equipmentType = "Main engine", notes = (string?)null, expectedVersion = part.Version };
        using var edited = await Send(client, $"part-catalog/{part.Id}", edit, editKey, update: true);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var afterEdit = (await edited.Content.ReadFromJsonAsync<PartCatalogItemDto>(Ct))!;
        Assert.Equal(("set", "Main engine", 2L), (afterEdit.Unit, afterEdit.EquipmentType, afterEdit.Revision));
        using (var replay = await Send(client, $"part-catalog/{part.Id}", edit, editKey, update: true))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }

        // Grid: search, status filter, sort; another id is 404; closed query keys.
        Assert.Equal([part.Id], (await client.GetFromJsonAsync<PartCatalogPageDto>("/api/v1/part-catalog?q=md04-&sort=name", Ct))!.Items.Select(x => x.Id));
        using (var missing = await client.GetAsync($"/api/v1/part-catalog/{Guid.NewGuid()}", Ct)) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        foreach (var refused in new[] { "?sort=tenantId", "?status=Retired", "?limit=101" })
        {
            using var bad = await client.GetAsync("/api/v1/part-catalog" + refused, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        using (var noReason = await Send(client, $"part-catalog/{part.Id}/status", new { status = "Inactive", reason = "ab", expectedVersion = afterEdit.Version }))
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using var deactivate = await Send(client, $"part-catalog/{part.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = afterEdit.Version });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var inactive = (await deactivate.Content.ReadFromJsonAsync<PartCatalogItemDto>(Ct))!;
        Assert.Equal(("Inactive", "FICTIONAL superseded"), (inactive.Status, inactive.StatusReason)); Assert.NotNull(inactive.StatusChangedAt);
        using (var again = await Send(client, $"part-catalog/{part.Id}/status", new { status = "Inactive", reason = "FICTIONAL again", expectedVersion = inactive.Version }))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Equal("status_unchanged", await RegistryCode(again));
        }
        Assert.Equal([part.Id], (await client.GetFromJsonAsync<PartCatalogPageDto>("/api/v1/part-catalog?q=MD04-&status=Inactive", Ct))!.Items.Select(x => x.Id));
        using var reactivate = await Send(client, $"part-catalog/{part.Id}/status", new { status = "Active", reason = (string?)null, expectedVersion = inactive.Version });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var active = (await reactivate.Content.ReadFromJsonAsync<PartCatalogItemDto>(Ct))!;

        // Nothing references a catalog part yet: delete works, its receipt replays 204, the row is gone.
        using (var staleDelete = await SendDelete(client, $"part-catalog/{part.Id}", active.Version + 1000))
            Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode);
        var deleteKey = Guid.NewGuid().ToString();
        using (var deleted = await SendDelete(client, $"part-catalog/{part.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var replayDelete = await SendDelete(client, $"part-catalog/{part.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, replayDelete.StatusCode);
        await using var db = Db();
        Assert.False(await db.PartCatalogItems.AnyAsync(x => x.Id == part.Id, Ct));
        var audits = await db.AuditEvents.Where(a => a.ResourceId == part.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct);
        Assert.Contains(audits, a => a.Contains("PartStatus", StringComparison.Ordinal));
        Assert.DoesNotContain(audits, a => a.Contains("FICTIONAL superseded", StringComparison.Ordinal) || a.Contains("FICTIONAL Works", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Part_catalog_writes_need_the_tenant_wide_manager_and_stay_inside_the_tenant()
    {
        PartCatalogItemDto part;
        await using (var manager = Host()) { using var client = Client(manager); await Token(client); part = await CreatePart(client, "MD04-TEN"); }
        await using var reader = Host(manage: false); using var limited = Client(reader); await Token(limited);
        using (var denied = await Send(limited, "part-catalog", new { code = "MD04-NO", name = "FICTIONAL", unit = "pcs" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var row = (await limited.GetFromJsonAsync<PartCatalogItemDto>($"/api/v1/part-catalog/{part.Id}", Ct))!;
        Assert.Equal((false, false), (row.CanManage, row.CanDelete));
        await using var other = Db(seed.Tenants[1].Id);
        Assert.False(await other.PartCatalogItems.AnyAsync(x => x.Id == part.Id, Ct));
    }
}
