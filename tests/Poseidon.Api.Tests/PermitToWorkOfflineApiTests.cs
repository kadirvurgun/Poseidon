using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OFF-05 (RAD-001-AC2): permit-to-work drafts prepared offline and replayed safely. Signed idempotent replay (one effect
// per command, same key + other body refused), server-changed draft -> MaterialConflict in the conflict center with an
// explicit human resolution, withdrawn PTW write authority, capture outside the issued lease window, offline gas /
// isolation stored as "captured offline, not verified", and no replay ever leaving DRAFT. FICTIONAL classification
// references are NOT approved policy. Authored; PostgreSQL execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private PermitToWorkOfflineSettings SyntheticPermitOffline(DailyOfflineClock clock, Guid actor) => new() { Policy = new PermitToWorkOfflinePolicy {
        Version = "fictional-ptw-offline-v1", SourceVersion = PermitToWorkPolicy.SourceVersion, StoragePolicyReference = "FICTIONAL encrypted IndexedDB test only",
        KeyPolicyReference = "FICTIONAL nonextractable key test only", RetentionPolicyReference = "FICTIONAL isolated fixture retention; no approval", RetentionSeconds = 7200, LeaseSeconds = 600,
        NotBefore = clock.Current.AddDays(-1), ExpiresAt = clock.Current.AddDays(1), MaxEnrollments = 8, MaxRecords = 32, MaxEncryptedBytes = 262144, MaxDeviceRecords = 64, MaxDeviceEncryptedBytes = 4194304,
        Fields = PermitToWorkOfflinePolicy.Parts.Select(k => new PermitToWorkOfflineField(k, "FICTIONAL classification; not source approval", "Fictional regression only", "RestrictedOperationalDraft")).ToArray(),
        Scopes = [new(SeedVessel.TenantId, actor, SeedVessel.Id)] } };
    private WebApplicationFactory<Program> PermitOfflineHost(DailyOfflineClock clock, Guid actor) => Host().WithWebHostBuilder(b => b.ConfigureTestServices(s => {
        s.RemoveAll<PermitToWorkOfflineSettings>(); s.AddSingleton(SyntheticPermitOffline(clock, actor)); s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
    private string PermitOfflinePath(Guid? enrollment = null, string action = "") =>
        "permit-to-work-offline" + (enrollment == null ? "" : $"/{enrollment:D}") + (action.Length == 0 ? "" : "/" + action) + $"?vesselId={SeedVessel.Id:D}";
    private async Task<PermitToWorkOfflineContextDto> EnrollPermitOffline(HttpClient c)
    {
        await Token(c); using var response = await Send(c, PermitOfflinePath(), new { }); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var e = (await response.Content.ReadFromJsonAsync<PermitToWorkOfflineContextDto>(Ct))!;
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256); offlineTestKeys.Add(e.Id, key);
        var proof = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes($"permit-to-work/{e.VesselId:D}/{e.Id:D}/{e.KeyId:D}/{e.Challenge}"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        using var enrolled = await Send(c, PermitOfflinePath(e.Id, "key"), new { publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), proof });
        Assert.Equal(HttpStatusCode.OK, enrolled.StatusCode); return e;
    }
    // The server judges a claimed capture time against its own receipt time at PostgreSQL precision (microseconds): a device claim
    // from the same instant is pinned to that precision, else its sub-microsecond remainder is a claim from the future (InvalidTime).
    private static PermitToWorkOfflineCapture PermitCaptured(PermitToWorkOfflineContextDto e, string operation, Guid permit, DateTimeOffset at, uint version = 0, long revision = 0) =>
        new(Guid.NewGuid(), permit, e.KeyId, e.DeviceId, e.PolicyVersion, e.PolicyDigest, e.SourceVersion, operation, version, revision, PostgresInstant(at), 180);
    // The X-Offline-Hash of a capture body: what a chained draft edit declares as PredecessorDigest (QA OFF-06 #8).
    private static string PermitDigest(PermitToWorkOfflineCapture capture) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(capture, new JsonSerializerOptions(JsonSerializerDefaults.Web)))));
    private async Task<HttpResponseMessage> DeliverPermit(HttpClient c, PermitToWorkOfflineContextDto e, PermitToWorkOfflineCapture capture)
    {
        await Token(c); var body = JsonSerializer.Serialize(capture, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/" + PermitOfflinePath(e.Id, "replay")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        message.Headers.Add("Idempotency-Key", capture.CommandId.ToString("D")); message.Headers.Add("X-Offline-Hash", digest);
        message.Headers.Add("X-Offline-Signature", Convert.ToBase64String(offlineTestKeys[e.Id].SignData(Encoding.UTF8.GetBytes(digest), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
        return await c.SendAsync(message, Ct);
    }
    private static readonly JsonSerializerOptions PermitWeb = new(JsonSerializerDefaults.Web);
    private static async Task<PermitToWorkOfflineResult> PermitOutcome(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonSerializer.Deserialize<PermitToWorkOfflineResult>(await response.Content.ReadAsStringAsync(), PermitWeb)!;
    }
    private async Task<PermitDto> PermitRead(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PermitDto>("/api/v1/" + PtwPath($"/{id}"), Ct))!;

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task Offline_permit_draft_is_created_once_replays_the_same_receipt_and_never_leaves_draft()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions);
        var e = await EnrollPermitOffline(c);
        Assert.Equal(PermitToWorkOfflineRules.Operations, e.Operations); Assert.Equal(PermitToWorkOfflinePolicy.Parts.Order(), e.AllowedParts.Order());
        var permit = Guid.NewGuid();
        var create = PermitCaptured(e, PermitToWorkOfflineRules.Create, permit, clock.Current) with {
            PermitNo = "FICTIONAL-OFF-" + Guid.NewGuid().ToString("N")[..6], Content = PermitContent.Empty with { Title = "FICTIONAL offline hot work", IsolationRequired = "UNKNOWN" } };
        using var first = await DeliverPermit(c, e, create); var bytes = await first.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var outcome = JsonSerializer.Deserialize<PermitToWorkOfflineResult>(bytes, PermitWeb)!;
        Assert.Equal((PermitToWorkOfflineRules.Committed, PermitToWorkPolicy.Draft), (outcome.Result, outcome.State));
        // Lost response / duplicate send: the same signed body returns the same immutable outcome, no second permit.
        using (var retry = await DeliverPermit(c, e, create)) Assert.Equal(bytes, await retry.Content.ReadAsStringAsync(Ct));
        await AssertCode(await DeliverPermit(c, e, create with { Content = create.Content! with { Title = "different" } }), HttpStatusCode.Conflict, "offline_command_reused");
        // A different command for the same id never creates a second permit.
        await AssertCode(await DeliverPermit(c, e, create with { CommandId = Guid.NewGuid() }), HttpStatusCode.Conflict, "offline_permit_exists");
        var read = await PermitRead(c, permit);
        Assert.Equal(("DRAFT", "UNCONFIRMED"), (read.State, read.Authorization));
        Assert.Equal("UNKNOWN", read.Content.IsolationRequired); // UNKNOWN stays UNKNOWN (POL-DEFAULT-01)
        Assert.DoesNotContain("APPROVE", read.Actions);

        // Edit, gas and isolation offline: each committed, the permit stays DRAFT, records are "captured offline".
        var edit = PermitCaptured(e, PermitToWorkOfflineRules.Edit, permit, clock.Current, read.Version, read.Revision) with { Content = read.Content with { Location = "FICTIONAL engine room" } };
        var edited = await PermitOutcome(await DeliverPermit(c, e, edit));
        Assert.Equal((PermitToWorkOfflineRules.Committed, PermitToWorkPolicy.Draft), (edited.Result, edited.State));
        // Later captures against the same read chain on their predecessor instead of conflicting with it.
        var gas = PermitCaptured(e, PermitToWorkOfflineRules.Gas, permit, clock.Current, read.Version, read.Revision) with { PredecessorCommandId = edit.CommandId,
            Gas = new(Guid.NewGuid(), clock.Current.AddMinutes(-2), "FICTIONAL tank top", 20.9m, 0m, 0m, 0m, "FICTIONAL meter", DateOnly.FromDateTime(clock.Current.UtcDateTime).AddDays(30)) };
        var isolation = PermitCaptured(e, PermitToWorkOfflineRules.Isolation, permit, clock.Current, read.Version, read.Revision) with { PredecessorCommandId = gas.CommandId,
            Isolation = new(Guid.NewGuid(), "FICTIONAL breaker 3", "FICTIONAL lock 12", null) };
        await AssertCode(await DeliverPermit(c, e, isolation), HttpStatusCode.Conflict, "offline_predecessor_pending");
        Assert.Equal(PermitToWorkOfflineRules.Committed, (await PermitOutcome(await DeliverPermit(c, e, gas))).Result);
        Assert.Equal(PermitToWorkOfflineRules.Committed, (await PermitOutcome(await DeliverPermit(c, e, isolation))).Result);
        var after = await PermitRead(c, permit);
        Assert.Equal("DRAFT", after.State);
        Assert.True(Assert.Single(after.GasReadings).CapturedOffline);
        var point = Assert.Single(after.Isolations); Assert.True(point.CapturedOffline); Assert.Equal("PLANNED", point.State);
        Assert.NotEqual("OK", after.Gate.Single(g => g.Key == "gas").State); // offline reading is never gate evidence
        await using var db = Db();
        Assert.Equal(4, await db.PermitToWorkOfflineOutcomes.CountAsync(o => o.PermitId == permit, Ct));
        Assert.All(await db.WorkPermitEvents.Where(x => x.PermitId == permit).ToArrayAsync(Ct), x => Assert.Equal("DRAFT", x.State));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql("UPDATE offline.\"PermitToWorkOutcomes\" SET \"Result\" = 'Committed'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql("DELETE FROM offline.\"PermitToWorkOutcomes\""));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task A_server_changed_permit_is_a_material_conflict_resolved_only_by_an_explicit_human_choice()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions); await Token(c);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        var e = await EnrollPermitOffline(c);
        var local = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content with { Title = "FICTIONAL offline title" } };
        // The server copy moves while the device is offline.
        var online = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(draft.Version, draft.Content with { Title = "FICTIONAL online title" }), update: true));
        var conflict = await PermitOutcome(await DeliverPermit(c, e, local));
        Assert.Equal(PermitToWorkOfflineRules.MaterialConflict, conflict.Result);
        Assert.Equal("FICTIONAL online title", (await PermitRead(c, draft.Id)).Content.Title); // no last-write-wins

        var center = (await c.GetFromJsonAsync<SyncConflictPageDto>($"/api/v1/sync/conflicts?vesselId={SeedVessel.Id:D}", Ct))!;
        Assert.Contains(center.Items, i => i.Source == "permitToWork" && i.ResourceId == draft.Id && i.CommandId == local.CommandId && i.State == "Open");
        Assert.Contains(center.Sources, s => s.Source == "permitToWork" && s.State == "Included");
        var detail = (await c.GetFromJsonAsync<PermitToWorkOfflineConflictDto>("/api/v1/" + PermitOfflinePath(e.Id, $"conflicts/{local.CommandId:D}"), Ct))!;
        Assert.Equal(("FICTIONAL offline title", "FICTIONAL online title"), (detail.Captured!.Title, detail.Server!.Title));
        Assert.Equal([PermitToWorkOfflineRules.KeepServer, PermitToWorkOfflineRules.UseCaptured], detail.Choices);

        var resolve = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, online.Version, online.Revision) with {
            ParentCommandId = local.CommandId, ExpectedServerVersion = online.Version, Choice = PermitToWorkOfflineRules.UseCaptured, ReasonCode = PermitToWorkOfflineRules.UseCapturedReason };
        await AssertCode(await DeliverPermit(c, e, resolve with { CommandId = Guid.NewGuid(), Choice = "lastWriteWins" }), HttpStatusCode.BadRequest, "invalid_offline_command");
        var resolved = await PermitOutcome(await DeliverPermit(c, e, resolve));
        Assert.Equal((PermitToWorkOfflineRules.Committed, local.CommandId), (resolved.Result, resolved.ParentCommandId));
        var current = await PermitRead(c, draft.Id);
        Assert.Equal(("FICTIONAL offline title", "DRAFT"), (current.Content.Title, current.State));
        await AssertCode(await DeliverPermit(c, e, resolve with { CommandId = Guid.NewGuid(), ExpectedServerVersion = current.Version, BaseVersion = current.Version }),
            HttpStatusCode.Conflict, "offline_resolution_exists");
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task Withdrawn_ptw_authority_and_a_capture_outside_the_issued_lease_are_refused_and_kept_on_the_device()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions);
        var e = await EnrollPermitOffline(c);
        var outside = PermitCaptured(e, PermitToWorkOfflineRules.Create, Guid.NewGuid(), e.ServerTime.AddMinutes(-5)) with { PermitNo = "FICTIONAL-OFF-GAP", Content = PermitContent.Empty };
        await AssertCode(await DeliverPermit(c, e, outside), HttpStatusCode.Conflict, "offline_capture_outside_lease");
        // The write grant is withdrawn while the device is offline: the replay is refused, nothing is written.
        HseActor(host.Services, actor, PermitToWorkPolicy.ReadPermission);
        var create = PermitCaptured(e, PermitToWorkOfflineRules.Create, Guid.NewGuid(), clock.Current) with { PermitNo = "FICTIONAL-OFF-WD", Content = PermitContent.Empty };
        await AssertCode(await DeliverPermit(c, e, create), HttpStatusCode.Forbidden, "offline_authority_withdrawn");
        await using var db = Db();
        Assert.Empty(await db.PermitToWorkOfflineOutcomes.Where(o => o.EnrollmentId == e.Id).ToArrayAsync(Ct));
        Assert.False(await db.WorkPermits.AnyAsync(p => p.Id == create.PermitId || p.Id == outside.PermitId, Ct));
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), x => x.Action == "PermitToWorkOfflineRequest" && x.Result == "offline_authority_withdrawn");
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task A_workflow_step_is_never_accepted_as_an_offline_operation()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions); await Token(c);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        var e = await EnrollPermitOffline(c);
        await using (var db = Db())
        {
            // A step name is never an offline operation (closed operation set, 400 before any effect).
            var step = PermitCaptured(e, "APPROVE", draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content };
            await AssertCode(await DeliverPermit(c, e, step), HttpStatusCode.BadRequest, "invalid_offline_command");
            Assert.Equal("DRAFT", (await db.WorkPermits.AsNoTracking().SingleAsync(p => p.Id == draft.Id, Ct)).State);
        }
    }

    // ---- QA OFF-05 follow-up (authored; PostgreSQL execution DEFERRED) -------------------------------------------------

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task A_revoked_or_lost_enrollment_never_replays_a_capture()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions);
        foreach (var action in new[] { "revoke", "lost" })
        {
            var e = await EnrollPermitOffline(c);
            await Token(c); using (var done = await Send(c, PermitOfflinePath(e.Id, action), new { })) Assert.Equal(HttpStatusCode.OK, done.StatusCode);
            var create = PermitCaptured(e, PermitToWorkOfflineRules.Create, Guid.NewGuid(), clock.Current) with { PermitNo = "FICTIONAL-OFF-" + action.ToUpperInvariant(), Content = PermitContent.Empty };
            await AssertCode(await DeliverPermit(c, e, create), HttpStatusCode.Forbidden, "offline_policy_denied");
            await using var db = Db();
            Assert.False(await db.PermitToWorkOfflineOutcomes.AnyAsync(o => o.EnrollmentId == e.Id, Ct));
            Assert.False(await db.WorkPermits.AnyAsync(p => p.Id == create.PermitId, Ct));
        }
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task Renew_issues_a_new_audited_lease_window_and_cleanup_follows_a_lost_key()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions);
        var e = await EnrollPermitOffline(c);
        // Renew returns a fresh context for the same enrollment and key; revoke then ends capture.
        await Token(c);
        using (var renewed = await Send(c, PermitOfflinePath(e.Id, "renew"), new { }))
        {
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
            var context = (await renewed.Content.ReadFromJsonAsync<PermitToWorkOfflineContextDto>(Ct))!;
            Assert.Equal((e.Id, e.KeyId), (context.Id, context.KeyId)); Assert.True(context.ExpiresAt >= e.ExpiresAt);
        }
        using (var revoked = await Send(c, PermitOfflinePath(e.Id, "revoke"), new { })) Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        var create = PermitCaptured(e, PermitToWorkOfflineRules.Create, Guid.NewGuid(), clock.Current) with { PermitNo = "FICTIONAL-OFF-RNW", Content = PermitContent.Empty };
        await AssertCode(await DeliverPermit(c, e, create), HttpStatusCode.Forbidden, "offline_policy_denied");
        // Lost key and cleanup on a second enrollment (cleanup is data protection, not a write grant).
        var second = await EnrollPermitOffline(c); await Token(c);
        using (var lost = await Send(c, PermitOfflinePath(second.Id, "lost"), new { })) Assert.Equal(HttpStatusCode.OK, lost.StatusCode);
        using (var cleanup = await Send(c, PermitOfflinePath(second.Id, "cleanup"), new { }))
        {
            Assert.Equal(HttpStatusCode.OK, cleanup.StatusCode);
            Assert.Equal(second.Id, JsonDocument.Parse(await cleanup.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("id").GetGuid());
        }
        await using var db = Db();
        Assert.Contains("Renewed", await db.PermitToWorkOfflineLifecycles.Where(l => l.EnrollmentId == e.Id).Select(l => l.Action).ToArrayAsync(Ct));
        Assert.Equal(new[] { "CleanupAllowed", "Enrolled", "KeyEnrolled", "KeyLost" },
            (await db.PermitToWorkOfflineLifecycles.Where(l => l.EnrollmentId == second.Id).Select(l => l.Action).ToArrayAsync(Ct)).Order());
        // The renewal appended one window (never rewrote the enrollment's) and its audit row carries closed provenance only.
        var windows = await db.OfflineLeaseWindows.Where(w => w.Module == "PermitToWork" && (w.EnrollmentId == e.Id || w.EnrollmentId == second.Id)).ToArrayAsync(Ct);
        Assert.Equal(windows.Count(w => w.EnrollmentId == second.Id) + 1, windows.Count(w => w.EnrollmentId == e.Id));
        var windowAudit = await db.AuditEvents.Where(a => a.EntityType == nameof(OfflineLeaseWindowRecord) && a.ResourceId == e.Id).ToArrayAsync(Ct);
        Assert.NotEmpty(windowAudit);
        Assert.All(windowAudit, a => { Assert.Equal("Added", a.Action); Assert.Contains("ServerOwnedContext", a.ChangeSummary); Assert.DoesNotContain(e.AuthorityDigest, a.ChangeSummary); });
        Assert.False(await db.WorkPermits.AnyAsync(p => p.Id == create.PermitId, Ct));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task A_permit_or_asset_of_another_vessel_in_the_payload_is_refused_and_writes_nothing()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, [.. PtwPermissions, "equipment.read"]); await Token(c);
        // A permit of the second vessel of the same tenant (the enrollment is bound to SeedVessel).
        var foreign = await RiskOk<PermitDto>(await Send(c, $"hse/permits?vesselId={SecondVessel.Id}", new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-X" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        var own = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        var e = await EnrollPermitOffline(c);
        var edit = PermitCaptured(e, PermitToWorkOfflineRules.Edit, foreign.Id, clock.Current, foreign.Version, foreign.Revision) with { Content = foreign.Content with { Title = "FICTIONAL cross-vessel" } };
        await AssertCode(await DeliverPermit(c, e, edit), HttpStatusCode.NotFound, "resource_unavailable");
        var create = PermitCaptured(e, PermitToWorkOfflineRules.Create, foreign.Id, clock.Current) with { PermitNo = "FICTIONAL-OFF-XV", Content = PermitContent.Empty };
        await AssertCode(await DeliverPermit(c, e, create), HttpStatusCode.Conflict, "offline_permit_exists");
        // An isolation point naming an asset of another vessel (or an unknown asset) is a closed 422, never a stored link.
        await using var db = Db();
        var asset = await db.Assets.AsNoTracking().Where(a => a.VesselId == SecondVessel.Id).Select(a => (Guid?)a.Id).FirstOrDefaultAsync(Ct) ?? Guid.NewGuid();
        var isolation = PermitCaptured(e, PermitToWorkOfflineRules.Isolation, own.Id, clock.Current, own.Version, own.Revision) with {
            Isolation = new(Guid.NewGuid(), "FICTIONAL breaker 9", "FICTIONAL lock 9", asset) };
        await AssertCode(await DeliverPermit(c, e, isolation), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        var unchanged = (await c.GetFromJsonAsync<PermitDto>($"/api/v1/hse/permits/{foreign.Id}?vesselId={SecondVessel.Id}", Ct))!;
        Assert.Equal((foreign.Version, (string?)null), (unchanged.Version, unchanged.Content.Title));
        Assert.False(await db.WorkPermitIsolations.AnyAsync(p => p.PermitId == own.Id, Ct));
        Assert.False(await db.PermitToWorkOfflineOutcomes.AnyAsync(o => o.EnrollmentId == e.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task A_hazard_added_online_is_shown_in_the_conflict_and_use_captured_applies_the_offline_copy_and_stays_draft()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions); await Token(c);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6],
            PermitContent.Empty with { Title = "FICTIONAL base title" })));
        var e = await EnrollPermitOffline(c);
        var first = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content with { Title = "FICTIONAL offline title" } };
        var second = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { PredecessorCommandId = first.CommandId,
            PredecessorDigest = PermitDigest(first), Content = first.Content! with { Location = "FICTIONAL offline location" } };
        // Online, only a hazard (with its control) is added: every scalar field stays equal.
        var hazard = new PermitHazard(Guid.NewGuid(), "FICTIONAL online-only hazard", null, [new PermitControl(Guid.NewGuid(), "FICTIONAL online control", true, null)]);
        var online = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(draft.Version, draft.Content with { Hazards = [hazard] }), update: true));
        Assert.Equal(PermitToWorkOfflineRules.MaterialConflict, (await PermitOutcome(await DeliverPermit(c, e, first))).Result);
        Assert.Equal(PermitToWorkOfflineRules.MaterialConflict, (await PermitOutcome(await DeliverPermit(c, e, second))).Result);
        var detail = (await c.GetFromJsonAsync<PermitToWorkOfflineConflictDto>("/api/v1/" + PermitOfflinePath(e.Id, $"conflicts/{first.CommandId:D}"), Ct))!;
        // The full content travels: the server-only hazard and its control are visible, the offline copy has none.
        var shown = Assert.Single(detail.Server!.Hazards); Assert.Equal(("FICTIONAL online-only hazard", "FICTIONAL online control"), (shown.Description, Assert.Single(shown.Controls).Description));
        Assert.Empty(detail.Captured!.Hazards); Assert.Empty(detail.Base!.Hazards);
        // QA OFF-05 #6: the chained capture's base is what its predecessor left (its own offline copy), not the original read.
        var chained = (await c.GetFromJsonAsync<PermitToWorkOfflineConflictDto>("/api/v1/" + PermitOfflinePath(e.Id, $"conflicts/{second.CommandId:D}"), Ct))!;
        Assert.Equal(("FICTIONAL offline title", "FICTIONAL offline location"), (chained.Base!.Title, chained.Captured!.Location));
        // An explicit, reasoned human choice applies the offline copy (removing the online hazard knowingly); the permit stays DRAFT.
        var resolve = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, online.Version, online.Revision) with {
            ParentCommandId = first.CommandId, ExpectedServerVersion = online.Version, Choice = PermitToWorkOfflineRules.UseCaptured, ReasonCode = PermitToWorkOfflineRules.UseCapturedReason };
        var resolved = await PermitOutcome(await DeliverPermit(c, e, resolve));
        Assert.Equal((PermitToWorkOfflineRules.Committed, PermitToWorkPolicy.Draft), (resolved.Result, resolved.State));
        var current = await PermitRead(c, draft.Id);
        Assert.Equal(("FICTIONAL offline title", "DRAFT"), (current.Content.Title, current.State)); Assert.Empty(current.Content.Hazards);
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task An_offline_outside_reading_blocks_activation_even_after_a_later_offline_reading_within_limits()
    {
        // The offline policy scope is bound to the author.
        var clock = new DailyOfflineClock(); var author = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, author); using var c = Client(host);
        var approver = Guid.NewGuid(); const string why = "FICTIONAL recorded reason";
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        async Task As(Guid who, params string[] permissions) { HseActor(host.Services, who, [.. RiskPermissions, .. permissions]); await Token(c); }
        Task<HttpResponseMessage> Step(PermitDto p, string action, string? reason = null) => Send(c, PtwPath($"/{p.Id}/steps"), new PermitStepCommand(p.Version, p.Hash, action, reason, null));
        var now = clock.Current; var calibration = DateOnly.FromDateTime(now.UtcDateTime).AddDays(30);
        await As(author, PtwPermissions);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        await OpenRule(c, host.Services, CompanyRulePolicy.PtwWorkTypes); await OpenRule(c, host.Services, CompanyRulePolicy.PtwGasLimits);
        await As(author, PtwPermissions);
        var content = new PermitContent("HOT_WORK", "FICTIONAL welding", "FICTIONAL engine room", null, "FICTIONAL weld a bracket", now.AddMinutes(-30), now.AddHours(6), risk.Id,
            [new(author, "PERFORMER"), new(author, "SUPERVISOR")], "NO", "YES", [new(Guid.NewGuid(), "FICTIONAL fire", null, [new(Guid.NewGuid(), "FICTIONAL fire watch", true, "YES")])]);
        var filled = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(draft.Version, content), update: true));
        var within = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/gas-readings"), new PermitGasCommand(filled.Version, Guid.NewGuid(), now.AddMinutes(-20), "FICTIONAL tank top",
            20.9m, 0m, 0m, 0m, "FICTIONAL meter", calibration)));
        var submitted = await RiskOk<PermitDto>(await Step(within, "SUBMIT"));
        await As(approver, PtwDecisionPermissions);
        var issued = await RiskOk<PermitDto>(await Step(submitted, "APPROVE", why));
        Assert.Equal("ISSUED", issued.State);

        // Offline: 10 min ago OUTSIDE (LEL 15 %), 5 min ago within limits. Both stored "captured offline"; the gate stays blocked.
        await As(author, PtwPermissions);
        var e = await EnrollPermitOffline(c);
        var outside = PermitCaptured(e, PermitToWorkOfflineRules.Gas, issued.Id, clock.Current, issued.Version, issued.Revision) with {
            Gas = new(Guid.NewGuid(), now.AddMinutes(-10), "FICTIONAL tank top", 20.9m, 15m, 0m, 0m, "FICTIONAL meter", calibration) };
        var later = PermitCaptured(e, PermitToWorkOfflineRules.Gas, issued.Id, clock.Current, issued.Version, issued.Revision) with { PredecessorCommandId = outside.CommandId,
            Gas = new(Guid.NewGuid(), now.AddMinutes(-5), "FICTIONAL tank top", 20.9m, 0m, 0m, 0m, "FICTIONAL meter", calibration) };
        Assert.Equal(PermitToWorkOfflineRules.Committed, (await PermitOutcome(await DeliverPermit(c, e, outside))).Result);
        var l = await PermitOutcome(await DeliverPermit(c, e, later));
        Assert.Equal((PermitToWorkOfflineRules.Committed, "ISSUED"), (l.Result, l.State));
        await Token(c);
        var blocked = await PermitRead(c, issued.Id);
        Assert.Equal("BLOCKED", blocked.Gate.Single(g => g.Key == "gas").State);
        await AssertCode(await Step(blocked, "ACTIVATE"), HttpStatusCode.UnprocessableEntity, "permit_prerequisites_open");
        Assert.Equal("ISSUED", (await PermitRead(c, issued.Id)).State);
        // Only a person measuring again online after the OUTSIDE reading opens the gas row.
        var remeasured = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{issued.Id}/gas-readings"), new PermitGasCommand(blocked.Version, Guid.NewGuid(), now.AddMinutes(-1), "FICTIONAL tank top",
            20.9m, 0m, 0m, 0m, "FICTIONAL meter", calibration)));
        Assert.Equal("OK", remeasured.Gate.Single(g => g.Key == "gas").State);
        Assert.Equal("ACTIVE", (await RiskOk<PermitDto>(await Step(remeasured, "ACTIVATE"))).State);
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC2")]
    public async Task A_second_permit_edit_made_from_the_server_copy_never_erases_the_queued_first_edit()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = PermitOfflineHost(clock, actor); using var c = Client(host);
        HseActor(host.Services, actor, PtwPermissions); await Token(c);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-PTW-" + Guid.NewGuid().ToString("N")[..6], PermitContent.Empty)));
        var e = await EnrollPermitOffline(c);
        var hazard = new PermitHazard(Guid.NewGuid(), "FICTIONAL offline hazard", null, [new PermitControl(Guid.NewGuid(), "FICTIONAL offline control", true, null)]);
        var first = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content with { Hazards = [hazard] } };
        var fromServer = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { PredecessorCommandId = first.CommandId,
            Content = draft.Content with { Title = "FICTIONAL server-copy title" } };
        var fromQueue = PermitCaptured(e, PermitToWorkOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { PredecessorCommandId = first.CommandId,
            PredecessorDigest = PermitDigest(first), Content = first.Content! with { Title = "FICTIONAL queued-copy title" } };
        Assert.Equal(PermitToWorkOfflineRules.Committed, (await PermitOutcome(await DeliverPermit(c, e, first))).Result);
        Assert.Equal(PermitToWorkOfflineRules.MaterialConflict, (await PermitOutcome(await DeliverPermit(c, e, fromServer))).Result);
        Assert.Equal(hazard.Id, Assert.Single((await PermitRead(c, draft.Id)).Content.Hazards).Id);
        Assert.Equal(PermitToWorkOfflineRules.Committed, (await PermitOutcome(await DeliverPermit(c, e, fromQueue))).Result);
        var after = await PermitRead(c, draft.Id);
        Assert.Equal(("FICTIONAL queued-copy title", hazard.Id), (after.Content.Title, Assert.Single(after.Content.Hazards).Id));
    }
}
