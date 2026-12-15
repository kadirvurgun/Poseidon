using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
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
    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Part_catalog_chooses_an_active_equipment_type_keeps_a_deactivated_one_and_never_retypes_by_text()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var pump = await CreateEquipmentType(client, "MD04-EQ-PUMP"); var winch = await CreateEquipmentType(client, "MD04-EQ-WINCH");
        async Task<PartCatalogItemDto> Read(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<PartCatalogItemDto>(Ct))!;
        object Body(PartCatalogItemDto? p, string? text, Guid? typeId) => p == null
            ? new { code = "MD04-TYPED", name = "FICTIONAL typed part", unit = "pcs", equipmentType = text, equipmentTypeId = typeId }
            : new { code = p.Code, name = p.Name, unit = p.Unit, equipmentType = text, equipmentTypeId = typeId, expectedVersion = p.Version };
        object Legacy(PartCatalogItemDto p, string? text) => new { code = p.Code, name = p.Name, unit = p.Unit, equipmentType = text, expectedVersion = p.Version };

        // A chosen Active type links the part and stores its name; an unknown id or a text naming another type is refused.
        using (var unknown = await Send(client, "part-catalog", Body(null, null, Guid.NewGuid())))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode); Assert.Equal("linked_resource_unavailable", await RegistryCode(unknown));
        }
        using (var mismatch = await Send(client, "part-catalog", Body(null, "Generator", pump.Id)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode); Assert.Equal("validation_failed", await RegistryCode(mismatch));
        }
        using var created = await Send(client, "part-catalog", Body(null, null, pump.Id));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var part = await Read(created);
        Assert.Equal((pump.Id, pump.Name, "Linked"), (part.EquipmentTypeId, part.EquipmentType, part.EquipmentTypeLinkState));

        // A deactivated type is refused as a new choice (409) but stays on the part that already carries it.
        using (var off = await Send(client, $"equipment-types/{winch.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = winch.Version }))
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        using (var inactive = await Send(client, $"part-catalog/{part.Id}", Body(part, null, winch.Id), update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, inactive.StatusCode); Assert.Equal("equipment_type_inactive", await RegistryCode(inactive));
        }
        var pumpNow = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{pump.Id}", Ct))!;
        using (var off = await Send(client, $"equipment-types/{pump.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = pumpNow.Version }))
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        using var kept = await Send(client, $"part-catalog/{part.Id}", Body(part, part.EquipmentType, pump.Id), update: true);
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        part = await Read(kept);
        Assert.Equal(pump.Id, part.EquipmentTypeId);

        // After a rename the form resends the stored (old) text with the same id: accepted and refreshed to the current name.
        pumpNow = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{pump.Id}", Ct))!;
        using (var rename = await Send(client, $"equipment-types/{pump.Id}", new { name = "FICTIONAL renamed pump", category = (string?)null, description = (string?)null, expectedVersion = pumpNow.Version }, update: true))
            Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        using var afterRename = await Send(client, $"part-catalog/{part.Id}", Body(part, part.EquipmentType, pump.Id), update: true);
        Assert.Equal(HttpStatusCode.OK, afterRename.StatusCode);
        part = await Read(afterRename);
        Assert.Equal((pump.Id, "FICTIONAL renamed pump"), (part.EquipmentTypeId, part.EquipmentType));

        // An older client without the id keeps the link while its text still names the type; another text unlinks (review required).
        using var legacyKept = await Send(client, $"part-catalog/{part.Id}", Legacy(part, "MD04-EQ-PUMP"), update: true);
        Assert.Equal(HttpStatusCode.OK, legacyKept.StatusCode);
        part = await Read(legacyKept);
        Assert.Equal((pump.Id, "Linked"), (part.EquipmentTypeId, part.EquipmentTypeLinkState));
        using var legacyDropped = await Send(client, $"part-catalog/{part.Id}", Legacy(part, "FICTIONAL generator"), update: true);
        Assert.Equal(HttpStatusCode.OK, legacyDropped.StatusCode);
        part = await Read(legacyDropped);
        Assert.Equal(((Guid?)null, "FICTIONAL generator", "ReviewRequired"), (part.EquipmentTypeId, part.EquipmentType, part.EquipmentTypeLinkState));

        // In use: a linked part or an unlinked part text that is exactly a type's code pins the type (no delete, 409).
        // The unlinked part no longer carries the deactivated pump type, so choosing it again is a new choice: refused until reactivated.
        using (var inactiveAgain = await Send(client, $"part-catalog/{part.Id}", Body(part, null, pump.Id), update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, inactiveAgain.StatusCode); Assert.Equal("equipment_type_inactive", await RegistryCode(inactiveAgain));
        }
        pumpNow = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{pump.Id}", Ct))!;
        using (var on = await Send(client, $"equipment-types/{pump.Id}/status", new { status = "Active", reason = (string?)null, expectedVersion = pumpNow.Version }))
            Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        using var relinked = await Send(client, $"part-catalog/{part.Id}", Body(part, null, pump.Id), update: true);
        Assert.Equal(HttpStatusCode.OK, relinked.StatusCode);
        Assert.False((await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{pump.Id}", Ct))!.CanDelete);
        var free = await CreateEquipmentType(client, "MD04-EQ-FREE");
        using (var text = await Send(client, "part-catalog", new { code = "MD04-FREE", name = "FICTIONAL free text part", unit = "pcs", equipmentType = "MD04-EQ-FREE" }))
        {
            Assert.Equal(HttpStatusCode.OK, text.StatusCode);
            var textPart = await Read(text);
            Assert.Equal(((Guid?)null, "ReviewRequired"), (textPart.EquipmentTypeId, textPart.EquipmentTypeLinkState));
        }
        using (var used = await SendDelete(client, $"equipment-types/{free.Id}", free.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, used.StatusCode); Assert.Equal("resource_in_use", await RegistryCode(used));
        }
        await using var db = Db();
        Assert.Contains(await db.AuditEvents.Where(a => a.ResourceId == part.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct),
            a => a.Contains("EquipmentTypeId", StringComparison.Ordinal));
        // The database enforces the reference too.
        db.EquipmentTypes.Remove(await db.EquipmentTypes.SingleAsync(t => t.Id == pump.Id, Ct));
        // Any refused write counts (a FK violation, or an RLS/row-version miss); what matters is that the referenced row survives.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        await using (var survivor = Db()) Assert.True(await survivor.EquipmentTypes.AnyAsync(t => t.Id == pump.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Equipment_type_backfill_links_exact_part_texts_of_the_same_tenant_only_and_is_idempotent()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var exact = await CreatePart(client, "MD04-BF-1"); var lower = await CreatePart(client, "MD04-BF-2");
        async Task<PartCatalogItemDto> Typed(PartCatalogItemDto p, string text)
        {
            using var r = await Send(client, $"part-catalog/{p.Id}", new { code = p.Code, name = p.Name, unit = p.Unit, equipmentType = text, expectedVersion = p.Version }, update: true);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<PartCatalogItemDto>(Ct))!;
        }
        // Free text written before the type exists: exact code, and a lower-case variant that is never guessed.
        exact = await Typed(exact, "MD04-EQ-BF"); lower = await Typed(lower, "md04-eq-bf");
        Assert.Equal("ReviewRequired", exact.EquipmentTypeLinkState);
        var type = await CreateEquipmentType(client, "MD04-EQ-BF");
        async Task<EquipmentTypeLinkBackfill.Result> Run()
        {
            await using var admin = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty,
                new("system:equipment-type-link-backfill", "System", "md04-part-backfill-" + Guid.NewGuid().ToString("N")), administrativeImport: true);
            await using var tx = await admin.Database.BeginTransactionAsync(Ct);
            var result = await EquipmentTypeLinkBackfill.RunAsync(admin, Ct);
            await tx.CommitAsync(Ct);
            return result;
        }
        var first = await Run();
        Assert.True(first.PartsLinked >= 1); Assert.True(first.PartsUnmatched >= 1);
        await using (var db = Db())
        {
            var rows = await db.PartCatalogItems.Where(p => p.Id == exact.Id || p.Id == lower.Id).ToDictionaryAsync(p => p.Id, Ct);
            Assert.Equal(type.Id, rows[exact.Id].EquipmentTypeId);
            Assert.Null(rows[lower.Id].EquipmentTypeId);
            // Reference metadata only: the text and the revision stay; the link is audited.
            Assert.Equal(("MD04-EQ-BF", exact.Revision), (rows[exact.Id].EquipmentType, rows[exact.Id].Revision));
            Assert.Contains(await db.AuditEvents.Where(a => a.ResourceId == exact.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct),
                a => a.Contains("EquipmentTypeId", StringComparison.Ordinal));
        }
        Assert.Equal(0, (await Run()).PartsLinked);
    }
}
