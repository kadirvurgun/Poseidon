using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-03 "Tanımlamalar › Ekipman tipleri": tenant equipment type catalog with grid, create/edit (code fixed), deactivate/reactivate,
// delete while unused; equipment records choose an Active type by id (RESTRICT tenant-composite foreign key), keep a deactivated
// one, and the DbMigrator backfill links only exact, unambiguous texts of the same tenant. Real host and owned PostgreSQL;
// synthetic FICTIONAL rows only. AUTHORED; execution DEFERRED when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<EquipmentTypeDto> CreateEquipmentType(HttpClient client, string code, string? category = null)
    {
        using var created = await Send(client, "equipment-types", new { code, name = "FICTIONAL " + code, category, description = (string?)null });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<EquipmentTypeDto>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Equipment_type_is_created_edited_deactivated_reactivated_and_deleted_with_receipts_and_a_fixed_code()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var type = await CreateEquipmentType(client, "md03-eqt", "Deck");
        Assert.Equal(("MD03-EQT", "Deck", "Active", 1L, true, true), (type.Code, type.Category, type.Status, type.Revision, type.CanManage, type.CanDelete));
        using (var duplicate = await Send(client, "equipment-types", new { code = "MD03-Eqt", name = "Other" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode); Assert.Equal("duplicate_code", await RegistryCode(duplicate));
        }
        using (var invalid = await Send(client, "equipment-types", new { code = "has space", name = "" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode); Assert.Equal("validation_failed", await RegistryCode(invalid));
        }
        // The code is fixed: an update that names a code is refused as an unknown member.
        using (var recode = await Send(client, $"equipment-types/{type.Id}", new { code = "MD03-OTHER", name = "FICTIONAL", expectedVersion = type.Version }, update: true))
        {
            Assert.Equal(HttpStatusCode.BadRequest, recode.StatusCode); Assert.Equal("invalid_request", await RegistryCode(recode));
        }
        using (var stale = await Send(client, $"equipment-types/{type.Id}", new { name = "Renamed", category = (string?)null, description = (string?)null, expectedVersion = type.Version + 1000 }, update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var editKey = Guid.NewGuid().ToString();
        var edit = new { name = "FICTIONAL crane", category = "  ", description = "line one\nline two", expectedVersion = type.Version };
        using var edited = await Send(client, $"equipment-types/{type.Id}", edit, editKey, update: true);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var afterEdit = (await edited.Content.ReadFromJsonAsync<EquipmentTypeDto>(Ct))!;
        // A blank category stays "not recorded".
        Assert.Equal(("MD03-EQT", (string?)null, 2L), (afterEdit.Code, afterEdit.Category, afterEdit.Revision));
        using (var replay = await Send(client, $"equipment-types/{type.Id}", edit, editKey, update: true))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }

        // Grid: search, status filter, sort, paging total; another id is 404; closed query keys and values.
        var page = (await client.GetFromJsonAsync<EquipmentTypePageDto>("/api/v1/equipment-types?q=md03-eqt&status=Active&sort=name&dir=desc&offset=0&limit=10", Ct))!;
        Assert.Equal([type.Id], page.Items.Select(x => x.Id)); Assert.Equal(1, page.Total);
        using (var missing = await client.GetAsync($"/api/v1/equipment-types/{Guid.NewGuid()}", Ct)) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        foreach (var refused in new[] { "?sort=tenantId", "?status=Retired", "?limit=101", "?dir=up", "?page=2", "?tenantId=x", "?q=a&q=b" })
        {
            using var bad = await client.GetAsync("/api/v1/equipment-types" + refused, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        using (var noReason = await Send(client, $"equipment-types/{type.Id}/status", new { status = "Inactive", reason = "ab", expectedVersion = afterEdit.Version }))
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using var deactivate = await Send(client, $"equipment-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = afterEdit.Version });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var inactive = (await deactivate.Content.ReadFromJsonAsync<EquipmentTypeDto>(Ct))!;
        Assert.Equal(("Inactive", "FICTIONAL superseded"), (inactive.Status, inactive.StatusReason)); Assert.NotNull(inactive.StatusChangedAt);
        using (var again = await Send(client, $"equipment-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL again", expectedVersion = inactive.Version }))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Equal("status_unchanged", await RegistryCode(again));
        }
        using var reactivate = await Send(client, $"equipment-types/{type.Id}/status", new { status = "Active", reason = (string?)null, expectedVersion = inactive.Version });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var active = (await reactivate.Content.ReadFromJsonAsync<EquipmentTypeDto>(Ct))!;

        // Nothing references this type: delete works, its receipt replays 204, the row is gone; audit keeps texts out.
        using (var staleDelete = await SendDelete(client, $"equipment-types/{type.Id}", active.Version + 1000))
            Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode);
        var deleteKey = Guid.NewGuid().ToString();
        using (var deleted = await SendDelete(client, $"equipment-types/{type.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var replayDelete = await SendDelete(client, $"equipment-types/{type.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, replayDelete.StatusCode);
        await using var db = Db();
        Assert.False(await db.EquipmentTypes.AnyAsync(x => x.Id == type.Id, Ct));
        var audits = await db.AuditEvents.Where(a => a.ResourceId == type.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct);
        Assert.Contains(audits, a => a.Contains("EquipmentTypeStatus", StringComparison.Ordinal));
        Assert.DoesNotContain(audits, a => a.Contains("FICTIONAL superseded", StringComparison.Ordinal) || a.Contains("FICTIONAL crane", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Equipment_chooses_an_active_type_keeps_a_deactivated_one_and_the_used_type_is_never_deleted()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); await Token(client);
        var type = await CreateEquipmentType(client, "MD03-EQ-LNK");
        var command = NewEquipment() with { Code = "MD03-EQ-1", EquipmentTypeId = type.Id };
        var saved = await SavedEquipment(client, command);
        // A blank text becomes the type's name; the record is linked.
        Assert.Equal((type.Id, "FICTIONAL MD03-EQ-LNK"), (saved.EquipmentTypeId, saved.EquipmentType));

        // Refusals: an unknown id, a text that names something else, another tenant's type (unknown, no existence leak).
        using (var unknown = await Send(client, EquipmentUrl, NewEquipment() with { EquipmentTypeId = Guid.NewGuid() }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode); Assert.Equal("linked_resource_unavailable", await RegistryCode(unknown));
        }
        using (var mismatch = await Send(client, EquipmentUrl, NewEquipment() with { EquipmentType = "Generator", EquipmentTypeId = type.Id }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode); Assert.Equal("validation_failed", await RegistryCode(mismatch));
        }
        Guid foreign;
        await using (var other = Db(seed.Tenants[1].Id))
        {
            foreign = Guid.NewGuid();
            other.EquipmentTypes.Add(new EquipmentType { TenantId = seed.Tenants[1].Id, Id = foreign, Code = "MD03-EQ-F", Name = "FICTIONAL other tenant type" });
            await other.SaveChangesAsync(Ct);
        }
        using (var cross = await Send(client, EquipmentUrl, NewEquipment() with { EquipmentTypeId = foreign }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, cross.StatusCode); Assert.Equal("linked_resource_unavailable", await RegistryCode(cross));
        }

        var used = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{type.Id}", Ct))!;
        Assert.False(used.CanDelete);
        using (var inUse = await SendDelete(client, $"equipment-types/{type.Id}", used.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode); Assert.Equal("resource_in_use", await RegistryCode(inUse));
        }
        using var deactivate = await Send(client, $"equipment-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = used.Version });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        // A deactivated type is not a new choice (409) but the record that carries it keeps it on edit, also when an import omits the id.
        using (var refused = await Send(client, EquipmentUrl, NewEquipment() with { EquipmentTypeId = type.Id }))
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode); Assert.Equal("equipment_type_inactive", await RegistryCode(refused));
        }
        var kept = await SavedEquipment(client, command with { BaseVersion = saved.Version, Name = "FICTIONAL equipment (rev)", EquipmentType = saved.EquipmentType });
        Assert.Equal(type.Id, kept.EquipmentTypeId);
        var omitted = await SavedEquipment(client, command with { BaseVersion = kept.Version, EquipmentType = kept.EquipmentType, EquipmentTypeId = null });
        Assert.Equal(type.Id, omitted.EquipmentTypeId);
        // A different free text without a type drops the link: the record is review required, never silently re-typed.
        var unlinked = await SavedEquipment(client, command with { BaseVersion = omitted.Version, EquipmentType = "FICTIONAL other text", EquipmentTypeId = null });
        Assert.Null(unlinked.EquipmentTypeId);
        // Unlinked, the record no longer carries the deactivated type: choosing it again is a new choice, refused until it is reactivated.
        using (var inactiveAgain = await Send(client, EquipmentUrl, command with { BaseVersion = unlinked.Version, EquipmentType = null, EquipmentTypeId = type.Id }))
        {
            Assert.Equal(HttpStatusCode.Conflict, inactiveAgain.StatusCode); Assert.Equal("equipment_type_inactive", await RegistryCode(inactiveAgain));
        }
        var inactiveType = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{type.Id}", Ct))!;
        using (var reactivate = await Send(client, $"equipment-types/{type.Id}/status", new { status = "Active", reason = (string?)null, expectedVersion = inactiveType.Version }))
            Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var relinked = await SavedEquipment(client, command with { BaseVersion = unlinked.Version, EquipmentType = null, EquipmentTypeId = type.Id });
        Assert.Equal(type.Id, relinked.EquipmentTypeId);

        // QA M1: after the type is renamed, the form resends the record's stored (old) text with the same id; the save is accepted
        // and the text becomes the current name. An import that omits the id with the old text keeps the link as well.
        var current = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{type.Id}", Ct))!;
        using (var rename = await Send(client, $"equipment-types/{type.Id}", new { name = "FICTIONAL renamed type", category = (string?)null, description = (string?)null, expectedVersion = current.Version }, update: true))
            Assert.Equal(HttpStatusCode.OK, rename.StatusCode);
        var afterRename = await SavedEquipment(client, command with { BaseVersion = relinked.Version, EquipmentType = relinked.EquipmentType, EquipmentTypeId = type.Id, Maker = "FICTIONAL maker" });
        Assert.Equal((type.Id, "FICTIONAL renamed type"), (afterRename.EquipmentTypeId, afterRename.EquipmentType));
        current = (await client.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{type.Id}", Ct))!;
        using (var renameAgain = await Send(client, $"equipment-types/{type.Id}", new { name = "FICTIONAL second name", category = (string?)null, description = (string?)null, expectedVersion = current.Version }, update: true))
            Assert.Equal(HttpStatusCode.OK, renameAgain.StatusCode);
        var staleImport = await SavedEquipment(client, command with { BaseVersion = afterRename.Version, EquipmentType = "FICTIONAL renamed type", EquipmentTypeId = null });
        Assert.Equal((type.Id, "FICTIONAL second name"), (staleImport.EquipmentTypeId, staleImport.EquipmentType));

        // The database enforces the reference too: a delete outside the endpoint fails on the RESTRICT foreign key.
        await using var db = Db();
        db.EquipmentTypes.Remove(await db.EquipmentTypes.SingleAsync(t => t.Id == type.Id, Ct));
        // Any refused write counts (a FK violation, or an RLS/row-version miss); what matters is that the referenced row survives.
        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
        await using (var survivor = Db()) Assert.True(await survivor.EquipmentTypes.AnyAsync(t => t.Id == type.Id, Ct));
        await using var audit = Db();
        Assert.Contains(await audit.AuditEvents.Where(a => a.ResourceId == command.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct),
            a => a.Contains("EquipmentTypeId", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Equipment_type_backfill_links_exact_unambiguous_texts_of_the_same_tenant_only_and_is_idempotent()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); await Token(client);
        // Free-text records written as before the catalog: an exact code, an exact name, a lower-case variant, a text only another
        // tenant defines, and a name two types share.
        var byCode = NewEquipment() with { Code = "MD03-BF-1", EquipmentType = "MD03-EQ-BF" };
        var byName = NewEquipment() with { Code = "MD03-BF-2", EquipmentType = "FICTIONAL MD03-EQ-BF2" };
        var lower = NewEquipment() with { Code = "MD03-BF-3", EquipmentType = "md03-eq-bf" };
        var foreign = NewEquipment() with { Code = "MD03-BF-4", EquipmentType = "MD03-EQ-BF-F" };
        var shared = NewEquipment() with { Code = "MD03-BF-5", EquipmentType = "FICTIONAL shared name" };
        foreach (var command in new[] { byCode, byName, lower, foreign, shared }) await SavedEquipment(client, command);
        var bf = await CreateEquipmentType(client, "MD03-EQ-BF"); var bf2 = await CreateEquipmentType(client, "MD03-EQ-BF2");
        await using (var db = Db())
        {
            db.EquipmentTypes.Add(new EquipmentType { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), Code = "MD03-EQ-S1", Name = "FICTIONAL shared name" });
            db.EquipmentTypes.Add(new EquipmentType { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), Code = "MD03-EQ-S2", Name = "FICTIONAL shared name" });
            await db.SaveChangesAsync(Ct);
        }
        await using (var other = Db(seed.Tenants[1].Id))
        {
            other.EquipmentTypes.Add(new EquipmentType { TenantId = seed.Tenants[1].Id, Id = Guid.NewGuid(), Code = "MD03-EQ-BF-F", Name = "FICTIONAL other tenant" });
            await other.SaveChangesAsync(Ct);
        }
        async Task<EquipmentTypeLinkBackfill.Result> Run()
        {
            await using var admin = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty,
                new("system:equipment-type-link-backfill", "System", "md03-eq-backfill-" + Guid.NewGuid().ToString("N")), administrativeImport: true);
            await using var tx = await admin.Database.BeginTransactionAsync(Ct);
            var result = await EquipmentTypeLinkBackfill.RunAsync(admin, Ct);
            await tx.CommitAsync(Ct);
            return result;
        }
        var first = await Run();
        Assert.True(first.Linked >= 2); Assert.True(first.Unmatched >= 3);
        await using (var db = Db())
        {
            var ids = new[] { byCode.Id, byName.Id, lower.Id, foreign.Id, shared.Id };
            var rows = await db.Assets.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, Ct);
            Assert.Equal(bf.Id, rows[byCode.Id].EquipmentTypeId);
            Assert.Equal(bf2.Id, rows[byName.Id].EquipmentTypeId);
            Assert.Null(rows[lower.Id].EquipmentTypeId);
            Assert.Null(rows[foreign.Id].EquipmentTypeId);
            Assert.Null(rows[shared.Id].EquipmentTypeId);
            // Reference metadata only: the text and the revision are unchanged and the link is audited.
            Assert.Equal(("MD03-EQ-BF", 1L), (rows[byCode.Id].EquipmentType, rows[byCode.Id].Revision));
            Assert.Contains(await db.AuditEvents.Where(a => a.ResourceId == byCode.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct),
                a => a.Contains("EquipmentTypeId", StringComparison.Ordinal));
            Assert.False(await db.EquipmentTypes.AnyAsync(t => t.Code == "MD03-EQ-BF-F", Ct));
        }
        var second = await Run();
        Assert.Equal(0, second.Linked);
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Equipment_type_writes_need_the_tenant_wide_manager_and_stay_inside_the_tenant()
    {
        EquipmentTypeDto type;
        await using (var manager = Host()) { using var client = Client(manager); await Token(client); type = await CreateEquipmentType(client, "MD03-EQ-TEN"); }
        await using var reader = Host(manage: false); using var limited = Client(reader); await Token(limited);
        using (var denied = await Send(limited, "equipment-types", new { code = "MD03-EQ-NO", name = "FICTIONAL" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var row = (await limited.GetFromJsonAsync<EquipmentTypeDto>($"/api/v1/equipment-types/{type.Id}", Ct))!;
        Assert.Equal((false, false), (row.CanManage, row.CanDelete));
        await using var other = Db(seed.Tenants[1].Id);
        Assert.False(await other.EquipmentTypes.AnyAsync(x => x.Id == type.Id, Ct));
    }
}
