using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-03 "Tanımlamalar › Eğitim tipleri": tenant training type catalog with grid, create/edit, deactivate/reactivate, delete while
// unused, and a real "in use" check through the code that competence matrix requirements refer to. Real host and owned
// PostgreSQL; synthetic FICTIONAL rows only. AUTHORED; execution DEFERRED when Docker is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<TrainingTypeDto> CreateTrainingType(HttpClient client, string code, string category = "Company", int? validityMonths = null)
    {
        using var created = await Send(client, "training-types", new { code, name = "FICTIONAL " + code, category, validityMonths });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<TrainingTypeDto>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Training_type_is_created_edited_deactivated_reactivated_and_deleted_with_receipts_and_versions()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var type = await CreateTrainingType(client, "md03-trn");
        // Unknown validity stays null; nothing defaults it.
        Assert.Equal(("MD03-TRN", "Company", (int?)null, "Active", 1L, true, true), (type.Code, type.Category, type.ValidityMonths, type.Status, type.Revision, type.CanManage, type.CanDelete));
        using (var duplicate = await Send(client, "training-types", new { code = "MD03-Trn", name = "Other", category = "Other" }))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode); Assert.Equal("duplicate_code", await RegistryCode(duplicate));
        }
        using (var invalid = await Send(client, "training-types", new { code = "has space", name = "", category = "STCW", validityMonths = 0 }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode); Assert.Equal("validation_failed", await RegistryCode(invalid));
        }
        using (var stale = await Send(client, $"training-types/{type.Id}", new { code = "MD03-TRN", name = "Renamed", category = "Company", expectedVersion = type.Version + 1000 }, update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var editKey = Guid.NewGuid().ToString();
        var edit = new { code = "MD03-TRN", name = "FICTIONAL training", category = "Stcw", validityMonths = (int?)60, notes = (string?)null, expectedVersion = type.Version };
        using var edited = await Send(client, $"training-types/{type.Id}", edit, editKey, update: true);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var afterEdit = (await edited.Content.ReadFromJsonAsync<TrainingTypeDto>(Ct))!;
        Assert.Equal(("Stcw", (int?)60, 2L), (afterEdit.Category, afterEdit.ValidityMonths, afterEdit.Revision));
        using (var replay = await Send(client, $"training-types/{type.Id}", edit, editKey, update: true))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }

        // Grid: search, category and status filters, sort; another id is 404; closed query keys.
        Assert.Equal([type.Id], (await client.GetFromJsonAsync<TrainingTypePageDto>("/api/v1/training-types?q=md03-&category=Stcw&sort=validityMonths", Ct))!.Items.Select(x => x.Id));
        Assert.Empty((await client.GetFromJsonAsync<TrainingTypePageDto>("/api/v1/training-types?q=md03-&category=Company", Ct))!.Items);
        using (var missing = await client.GetAsync($"/api/v1/training-types/{Guid.NewGuid()}", Ct)) Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        foreach (var refused in new[] { "?sort=tenantId", "?status=Retired", "?category=STCW", "?limit=101" })
        {
            using var bad = await client.GetAsync("/api/v1/training-types" + refused, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        using (var noReason = await Send(client, $"training-types/{type.Id}/status", new { status = "Inactive", reason = "ab", expectedVersion = afterEdit.Version }))
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        using var deactivate = await Send(client, $"training-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL superseded", expectedVersion = afterEdit.Version });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var inactive = (await deactivate.Content.ReadFromJsonAsync<TrainingTypeDto>(Ct))!;
        Assert.Equal(("Inactive", "FICTIONAL superseded"), (inactive.Status, inactive.StatusReason)); Assert.NotNull(inactive.StatusChangedAt);
        using (var again = await Send(client, $"training-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL again", expectedVersion = inactive.Version }))
        {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Equal("status_unchanged", await RegistryCode(again));
        }
        using var reactivate = await Send(client, $"training-types/{type.Id}/status", new { status = "Active", reason = (string?)null, expectedVersion = inactive.Version });
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        var active = (await reactivate.Content.ReadFromJsonAsync<TrainingTypeDto>(Ct))!;

        // Nothing references this code: delete works, its receipt replays 204, the row is gone; audit keeps texts out.
        using (var staleDelete = await SendDelete(client, $"training-types/{type.Id}", active.Version + 1000))
            Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode);
        var deleteKey = Guid.NewGuid().ToString();
        using (var deleted = await SendDelete(client, $"training-types/{type.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using (var replayDelete = await SendDelete(client, $"training-types/{type.Id}", active.Version, deleteKey)) Assert.Equal(HttpStatusCode.NoContent, replayDelete.StatusCode);
        await using var db = Db();
        Assert.False(await db.TrainingTypes.AnyAsync(x => x.Id == type.Id, Ct));
        var audits = await db.AuditEvents.Where(a => a.ResourceId == type.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct);
        Assert.Contains(audits, a => a.Contains("TrainingTypeStatus", StringComparison.Ordinal));
        Assert.DoesNotContain(audits, a => a.Contains("FICTIONAL superseded", StringComparison.Ordinal) || a.Contains("FICTIONAL training", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Training_type_referenced_by_a_matrix_requirement_is_not_deleted_and_keeps_its_code_but_can_be_deactivated()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var type = await CreateTrainingType(client, "MD03-USED", "Familiarization");
        // The matrix refers to the type by a code text (compared case-insensitively): that is a real reference.
        await Accepted(client, CrewBase + "/competence-matrix", new CrewCompetenceRequirementCommand(Guid.NewGuid(), null, SeedVessel.Id,
            CrewRequirementTypes.Familiarization, "md03-used", true, null, null, null, null, null, "ACTIVE"));
        var used = (await client.GetFromJsonAsync<TrainingTypeDto>($"/api/v1/training-types/{type.Id}", Ct))!;
        Assert.False(used.CanDelete);
        using (var inUse = await SendDelete(client, $"training-types/{type.Id}", used.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode); Assert.Equal("resource_in_use", await RegistryCode(inUse));
        }
        using (var recode = await Send(client, $"training-types/{type.Id}", new { code = "MD03-OTHER", name = "FICTIONAL", category = "Familiarization", expectedVersion = used.Version }, update: true))
        {
            Assert.Equal(HttpStatusCode.Conflict, recode.StatusCode); Assert.Equal("code_in_use", await RegistryCode(recode));
        }
        // Renaming without changing the code is allowed; deactivation keeps the row for the records that use it.
        using var renamed = await Send(client, $"training-types/{type.Id}", new { code = "MD03-USED", name = "FICTIONAL renamed", category = "Familiarization", expectedVersion = used.Version }, update: true);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var afterRename = (await renamed.Content.ReadFromJsonAsync<TrainingTypeDto>(Ct))!;
        using var deactivate = await Send(client, $"training-types/{type.Id}/status", new { status = "Inactive", reason = "FICTIONAL retired", expectedVersion = afterRename.Version });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        await using var db = Db();
        Assert.True(await db.TrainingTypes.AnyAsync(x => x.Id == type.Id && x.Status == "Inactive", Ct));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public async Task Training_type_writes_need_the_tenant_wide_manager_and_stay_inside_the_tenant()
    {
        TrainingTypeDto type;
        await using (var manager = Host()) { using var client = Client(manager); await Token(client); type = await CreateTrainingType(client, "MD03-TEN"); }
        await using var reader = Host(manage: false); using var limited = Client(reader); await Token(limited);
        using (var denied = await Send(limited, "training-types", new { code = "MD03-NO", name = "FICTIONAL", category = "Other" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var row = (await limited.GetFromJsonAsync<TrainingTypeDto>($"/api/v1/training-types/{type.Id}", Ct))!;
        Assert.Equal((false, false), (row.CanManage, row.CanDelete));
        await using var other = Db(seed.Tenants[1].Id);
        Assert.False(await other.TrainingTypes.AnyAsync(x => x.Id == type.Id, Ct));
    }
}
