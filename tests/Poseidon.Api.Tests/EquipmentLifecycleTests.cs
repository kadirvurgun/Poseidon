using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-04 equipment lifecycle against the real host and owned PostgreSQL: Draft → Active (identity required, 422 otherwise),
// Active ⇄ Inactive with a reason, revision snapshot per change, receipt replay, stale version, write right and audit.
// AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private Task<HttpResponseMessage> EquipmentStatus(HttpClient client, Guid id, string targetStatus, string? reason, uint version, string? key = null) =>
        Send(client, $"{EquipmentUrl}/{id}/status", new { targetStatus, reason, expectedVersion = version }, key);

    private async Task<Asset> SavedEquipment(HttpClient client, EquipmentCommand command)
    {
        using var saved = await Send(client, EquipmentUrl, command);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        return (await client.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Items.Single(x => x.Id == command.Id);
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Equipment_is_activated_with_identity_deactivated_with_a_reason_and_kept_in_lists_and_history()
    {
        using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); await Token(client);
        var command = NewEquipment() with { Code = null };
        var draft = await SavedEquipment(client, command);
        Assert.Equal(("Draft", (DateTimeOffset?)null), (draft.Status, draft.StatusChangedAt));

        // A draft without a code is not activated: 422 names the missing field.
        using (var missing = await EquipmentStatus(client, draft.Id, "Active", null, draft.Version))
        {
            Assert.Equal((HttpStatusCode)422, missing.StatusCode);
            var body = JsonDocument.Parse(await missing.Content.ReadAsStringAsync(Ct)).RootElement;
            Assert.Equal("required_fields_missing", body.GetProperty("code").GetString());
            Assert.True(body.GetProperty("errors").TryGetProperty("code", out _));
        }
        var complete = await SavedEquipment(client, command with { Code = "MD04-ME-01", BaseVersion = draft.Version });
        using (var stale = await EquipmentStatus(client, complete.Id, "Active", null, complete.Version + 1000))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }
        var key = Guid.NewGuid().ToString();
        using var activate = await EquipmentStatus(client, complete.Id, "Active", null, complete.Version, key);
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        var active = (await activate.Content.ReadFromJsonAsync<Asset>(Ct))!;
        Assert.Equal(("Active", complete.Revision + 1), (active.Status, active.Revision)); Assert.NotNull(active.StatusChangedAt);
        using (var replay = await EquipmentStatus(client, complete.Id, "Active", null, complete.Version, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }
        using (var reused = await EquipmentStatus(client, complete.Id, "Inactive", "FICTIONAL other", complete.Version, key))
        {
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode); Assert.Equal("idempotency_key_reused", await RegistryCode(reused));
        }
        using (var same = await EquipmentStatus(client, complete.Id, "Active", null, active.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, same.StatusCode); Assert.Equal("status_unchanged", await RegistryCode(same));
        }
        using (var back = await EquipmentStatus(client, complete.Id, "Draft", "FICTIONAL back", active.Version))
        {
            Assert.Equal(HttpStatusCode.Conflict, back.StatusCode); Assert.Equal("transition_not_allowed", await RegistryCode(back));
        }
        using (var noReason = await EquipmentStatus(client, complete.Id, "Inactive", "ab", active.Version))
        {
            Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode); Assert.Equal("validation_failed", await RegistryCode(noReason));
        }
        // An activated record cannot lose its identity through the save.
        using (var blanked = await Send(client, EquipmentUrl, command with { Code = null, BaseVersion = active.Version }))
            Assert.Equal((HttpStatusCode)422, blanked.StatusCode);

        using var deactivate = await EquipmentStatus(client, complete.Id, "Inactive", "FICTIONAL unit landed ashore", active.Version);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        var inactive = (await deactivate.Content.ReadFromJsonAsync<Asset>(Ct))!;
        Assert.Equal(("Inactive", "FICTIONAL unit landed ashore"), (inactive.Status, inactive.StatusReason));

        // Inactive equipment stays in the snapshot and its history shows every state.
        var listed = (await client.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Items.Single(x => x.Id == complete.Id);
        Assert.Equal("Inactive", listed.Status);
        await using var db = Db();
        var states = (await db.AssetRevisions.Where(r => r.AssetId == complete.Id).OrderBy(r => r.Revision).ToArrayAsync(Ct))
            .Select(r => JsonSerializer.Deserialize<Asset>(r.ContentJson)!.Status).ToArray();
        Assert.Equal(["Draft", "Draft", "Active", "Inactive"], states);
        Assert.Equal(2, await db.CommandReceipts.CountAsync(r => r.Action == "EquipmentStatusChange" && r.ResourceId == complete.Id, Ct));
        var audits = await db.AuditEvents.Where(a => a.ResourceId == complete.Id).Select(a => a.ChangeSummary ?? "").ToArrayAsync(Ct);
        Assert.Contains(audits, a => a.Contains("EquipmentStatus", StringComparison.Ordinal));
        Assert.DoesNotContain(audits, a => a.Contains("landed ashore", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Equipment_status_needs_the_equipment_write_right_and_the_vessel_scope()
    {
        Asset draft;
        using (var writer = Host(technicalRead: true, technicalWrite: true))
        {
            using var client = Client(writer); await Token(client);
            draft = await SavedEquipment(client, NewEquipment() with { Code = "MD04-RO-01" });
        }
        using var readOnly = Host(technicalRead: true); using var reader = Client(readOnly); await Token(reader);
        using (var denied = await EquipmentStatus(reader, draft.Id, "Active", null, draft.Version))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var outside = Host(scope: false, technicalRead: true, technicalWrite: true); using var foreign = Client(outside); await Token(foreign);
        using (var hidden = await EquipmentStatus(foreign, draft.Id, "Active", null, draft.Version))
            Assert.Contains(hidden.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.NotFound });
        await using var db = Db();
        Assert.Equal("Draft", (await db.Assets.SingleAsync(a => a.Id == draft.Id, Ct)).Status);
    }

    // SEC-HARDENING-07 OE-01: the write right is re-resolved from the current membership immediately before commit.
    // A right revoked while the request is inside its write transaction rolls back the status, the revision and the receipt.
    [Fact]
    [Trait("Requirement", "MD-04")]
    public async Task Equipment_status_revoked_inside_transaction_rolls_back_status_history_and_receipt()
    {
        var barrier = new ReceiptInsertBarrier();
        await using var host = Host(technicalRead: true, technicalWrite: true, interceptor: barrier); using var client = Client(host); await Token(client);
        var draft = await SavedEquipment(client, NewEquipment() with { Code = "MD04-RV-01" });
        int revisions; await using (var count = Db()) revisions = await count.AssetRevisions.CountAsync(r => r.AssetId == draft.Id, Ct);
        barrier.Arm();
        var pending = EquipmentStatus(client, draft.Id, "Active", null, draft.Version);
        using var response = await RevokeWhilePaused(host, barrier, pending, m => m with { TenantWideManage = false, VesselGrants = [new(SeedVessel.Id, false)] });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("permission_denied", await RegistryCode(response));
        await using var db = Db();
        var asset = await db.Assets.SingleAsync(a => a.Id == draft.Id, Ct);
        Assert.Equal(("Draft", draft.Version), (asset.Status, asset.Version));
        Assert.Equal(revisions, await db.AssetRevisions.CountAsync(r => r.AssetId == draft.Id, Ct));
        Assert.Equal(0, await db.CommandReceipts.CountAsync(r => r.Action == "EquipmentStatusChange" && r.ResourceId == draft.Id, Ct));
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), x => x.Action == "EquipmentStatusChange" && x.Result == "permission_denied");
    }
}
