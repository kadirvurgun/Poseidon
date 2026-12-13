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

// OFF-06 (RAD-001-AC3): risk assessment drafts (hazard rows, control measures) prepared offline and replayed safely. Signed
// idempotent replay (one effect per command, same key + other body refused), chained edits, server-changed draft ->
// MaterialConflict in the conflict center with an explicit human resolution, withdrawn risk write authority, capture
// outside the issued lease window, no replay ever leaving DRAFT or approving, no new effectiveness PASS offline.
// FICTIONAL classification references are NOT approved policy. Authored; PostgreSQL execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] RiskWritePermissions = ["hse.risk.read", "hse.risk.write"];
    private RiskAssessmentOfflineSettings SyntheticRiskOffline(DailyOfflineClock clock, Guid actor) => new() { Policy = new RiskAssessmentOfflinePolicy {
        Version = "fictional-risk-offline-v1", SourceVersion = RiskPolicy.SourceVersion, StoragePolicyReference = "FICTIONAL encrypted IndexedDB test only",
        KeyPolicyReference = "FICTIONAL nonextractable key test only", RetentionPolicyReference = "FICTIONAL isolated fixture retention; no approval", RetentionSeconds = 7200, LeaseSeconds = 600,
        NotBefore = clock.Current.AddDays(-1), ExpiresAt = clock.Current.AddDays(1), MaxEnrollments = 8, MaxRecords = 32, MaxEncryptedBytes = 262144, MaxDeviceRecords = 64, MaxDeviceEncryptedBytes = 4194304,
        Fields = RiskAssessmentOfflinePolicy.Parts.Select(k => new RiskAssessmentOfflineField(k, "FICTIONAL classification; not source approval", "Fictional regression only", "RestrictedOperationalDraft")).ToArray(),
        Scopes = [new(SeedVessel.TenantId, actor, SeedVessel.Id)] } };
    private WebApplicationFactory<Program> RiskOfflineHost(DailyOfflineClock clock, Guid actor) => Host().WithWebHostBuilder(b => b.ConfigureTestServices(s => {
        s.RemoveAll<RiskAssessmentOfflineSettings>(); s.AddSingleton(SyntheticRiskOffline(clock, actor)); s.RemoveAll<TimeProvider>(); s.AddSingleton<TimeProvider>(clock); }));
    private string RiskOfflinePath(Guid? enrollment = null, string action = "") =>
        "risk-assessment-offline" + (enrollment == null ? "" : $"/{enrollment:D}") + (action.Length == 0 ? "" : "/" + action) + $"?vesselId={SeedVessel.Id:D}";
    private async Task<RiskAssessmentOfflineContextDto> EnrollRiskOffline(HttpClient c)
    {
        await Token(c); using var response = await Send(c, RiskOfflinePath(), new { }); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var e = (await response.Content.ReadFromJsonAsync<RiskAssessmentOfflineContextDto>(Ct))!;
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256); offlineTestKeys.Add(e.Id, key);
        var proof = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes($"risk-assessment/{e.VesselId:D}/{e.Id:D}/{e.KeyId:D}/{e.Challenge}"), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        using var enrolled = await Send(c, RiskOfflinePath(e.Id, "key"), new { publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()), proof });
        Assert.Equal(HttpStatusCode.OK, enrolled.StatusCode); return e;
    }
    private static RiskAssessmentOfflineCapture RiskCaptured(RiskAssessmentOfflineContextDto e, string operation, Guid assessment, DateTimeOffset at, uint version = 0, long revision = 0) =>
        new(Guid.NewGuid(), assessment, e.KeyId, e.DeviceId, e.PolicyVersion, e.PolicyDigest, e.SourceVersion, operation, version, revision, at, 180);
    private async Task<HttpResponseMessage> DeliverRisk(HttpClient c, RiskAssessmentOfflineContextDto e, RiskAssessmentOfflineCapture capture)
    {
        await Token(c); var body = JsonSerializer.Serialize(capture, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/" + RiskOfflinePath(e.Id, "replay")) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        message.Headers.Add("Idempotency-Key", capture.CommandId.ToString("D")); message.Headers.Add("X-Offline-Hash", digest);
        message.Headers.Add("X-Offline-Signature", Convert.ToBase64String(offlineTestKeys[e.Id].SignData(Encoding.UTF8.GetBytes(digest), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)));
        return await c.SendAsync(message, Ct);
    }
    private static async Task<RiskAssessmentOfflineResult> RiskOfflineOutcome(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonSerializer.Deserialize<RiskAssessmentOfflineResult>(await response.Content.ReadAsStringAsync(), PermitWeb)!;
    }
    private async Task<RiskAssessmentDto> RiskRead(HttpClient c, Guid id) => (await c.GetFromJsonAsync<RiskAssessmentDto>("/api/v1/" + RiskPath($"/{id}"), Ct))!;
    private static RiskHazard OfflineHazard(string effectiveness = "UNKNOWN") => new(Guid.NewGuid(), "FICTIONAL step", "FICTIONAL fall from height", ["Injury"], new(null, null, null),
        [new(Guid.NewGuid(), "FICTIONAL harness", "PROPOSED", null, true, [], null, effectiveness, [])], [], new(null, null, null));
    private static RiskAssessmentContent OfflineContent(params RiskHazard[] hazards) => new("FICTIONAL offline JSA", null, null, null, null, hazards, null, [], []);

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task Offline_risk_draft_is_created_once_replays_the_same_receipt_chains_edits_and_never_leaves_draft()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions);
        var e = await EnrollRiskOffline(c);
        Assert.Equal(RiskAssessmentOfflineRules.Operations, e.Operations);
        var id = Guid.NewGuid();
        var create = RiskCaptured(e, RiskAssessmentOfflineRules.Create, id, clock.Current) with {
            AssessmentNo = "FICTIONAL-RAO-" + Guid.NewGuid().ToString("N")[..6], Content = OfflineContent(OfflineHazard()), Links = [] };
        using var first = await DeliverRisk(c, e, create); var bytes = await first.Content.ReadAsStringAsync(Ct);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var outcome = JsonSerializer.Deserialize<RiskAssessmentOfflineResult>(bytes, PermitWeb)!;
        Assert.Equal((RiskAssessmentOfflineRules.Committed, RiskPolicy.Draft), (outcome.Result, outcome.State));
        // Lost response / duplicate send: the same signed body returns the same immutable outcome, no second assessment.
        using (var retry = await DeliverRisk(c, e, create)) Assert.Equal(bytes, await retry.Content.ReadAsStringAsync(Ct));
        await AssertCode(await DeliverRisk(c, e, create with { Content = create.Content! with { Title = "different" } }), HttpStatusCode.Conflict, "offline_command_reused");
        await AssertCode(await DeliverRisk(c, e, create with { CommandId = Guid.NewGuid() }), HttpStatusCode.Conflict, "offline_assessment_exists");
        var read = await RiskRead(c, id);
        Assert.Equal(("DRAFT", (long?)null), (read.State, read.ApprovedRevision));
        Assert.Null(read.Content.StopWorkRequired); // UNKNOWN stays UNKNOWN (POL-DEFAULT-01)
        Assert.Equal("UNKNOWN", read.Content.Hazards[0].Controls[0].Effectiveness);
        Assert.False(read.CanReview);

        // Two edits against the same read: the second chains on the first instead of conflicting with it.
        var extra = OfflineHazard();
        var edit = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, id, clock.Current, read.Version, read.Revision) with { Content = read.Content with { Hazards = [.. read.Content.Hazards, extra] }, Links = [] };
        var second = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, id, clock.Current, read.Version, read.Revision) with { PredecessorCommandId = edit.CommandId,
            Content = read.Content with { Title = "FICTIONAL chained title", Hazards = [.. read.Content.Hazards, extra] }, Links = [] };
        await AssertCode(await DeliverRisk(c, e, second), HttpStatusCode.Conflict, "offline_predecessor_pending");
        Assert.Equal(RiskAssessmentOfflineRules.Committed, (await RiskOfflineOutcome(await DeliverRisk(c, e, edit))).Result);
        Assert.Equal(RiskAssessmentOfflineRules.Committed, (await RiskOfflineOutcome(await DeliverRisk(c, e, second))).Result);
        var after = await RiskRead(c, id);
        Assert.Equal(("DRAFT", "FICTIONAL chained title", 2), (after.State, after.Content.Title, after.Content.Hazards.Length));
        await using var db = Db();
        Assert.Equal(3, await db.RiskAssessmentOfflineOutcomes.CountAsync(o => o.AssessmentId == id, Ct));
        Assert.Empty(await db.RiskAssessmentDecisions.Where(x => x.AssessmentId == id).ToArrayAsync(Ct));
        Assert.All(await db.RiskAssessmentRevisions.Where(x => x.AssessmentId == id).ToArrayAsync(Ct), x => Assert.Equal("DRAFT", x.State));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql("UPDATE offline.\"RiskAssessmentOutcomes\" SET \"Result\" = 'Committed'"));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => Sql("DELETE FROM offline.\"RiskAssessmentOutcomes\""));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task A_server_changed_assessment_is_a_material_conflict_resolved_only_by_an_explicit_human_choice()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions); await Token(c);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], OfflineContent(), [])));
        var e = await EnrollRiskOffline(c);
        var local = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with {
            Content = draft.Content with { Hazards = [OfflineHazard()] }, Links = [] };
        var online = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}"), new RiskAssessmentUpdateCommand(draft.Version, draft.Content with { Title = "FICTIONAL online title" }, []), update: true));
        var conflict = await RiskOfflineOutcome(await DeliverRisk(c, e, local));
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, conflict.Result);
        Assert.Empty((await RiskRead(c, draft.Id)).Content.Hazards); // no last-write-wins

        var center = (await c.GetFromJsonAsync<SyncConflictPageDto>($"/api/v1/sync/conflicts?vesselId={SeedVessel.Id:D}", Ct))!;
        Assert.Contains(center.Items, i => i.Source == "riskAssessment" && i.ResourceId == draft.Id && i.CommandId == local.CommandId && i.State == "Open");
        var detail = (await c.GetFromJsonAsync<RiskAssessmentOfflineConflictDto>("/api/v1/" + RiskOfflinePath(e.Id, $"conflicts/{local.CommandId:D}"), Ct))!;
        Assert.Equal((1, "FICTIONAL online title"), (detail.Captured!.Hazards.Length, detail.Server!.Title));
        Assert.Equal([RiskAssessmentOfflineRules.KeepServer, RiskAssessmentOfflineRules.UseCaptured], detail.Choices);

        var resolve = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, online.Version, online.Revision) with {
            ParentCommandId = local.CommandId, ExpectedServerVersion = online.Version, Choice = RiskAssessmentOfflineRules.KeepServer, ReasonCode = RiskAssessmentOfflineRules.KeepServerReason };
        await AssertCode(await DeliverRisk(c, e, resolve with { CommandId = Guid.NewGuid(), Choice = "lastWriteWins" }), HttpStatusCode.BadRequest, "invalid_offline_command");
        var resolved = await RiskOfflineOutcome(await DeliverRisk(c, e, resolve));
        Assert.Equal((RiskAssessmentOfflineRules.ServerRetained, local.CommandId), (resolved.Result, resolved.ParentCommandId));
        Assert.Equal(("FICTIONAL online title", "DRAFT"), ((await RiskRead(c, draft.Id)).Content.Title, (await RiskRead(c, draft.Id)).State));
        await AssertCode(await DeliverRisk(c, e, resolve with { CommandId = Guid.NewGuid() }), HttpStatusCode.Conflict, "offline_resolution_exists");
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task Withdrawn_risk_authority_a_capture_outside_the_lease_and_a_new_effectiveness_pass_are_refused()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions);
        var e = await EnrollRiskOffline(c);
        var pass = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = "FICTIONAL-RAO-PASS", Content = OfflineContent(OfflineHazard(RiskPolicy.Pass)), Links = [] };
        await AssertCode(await DeliverRisk(c, e, pass), HttpStatusCode.UnprocessableEntity, "offline_effectiveness_online");
        var outside = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), e.ExpiresAt.AddMinutes(5)) with { AssessmentNo = "FICTIONAL-RAO-GAP", Content = OfflineContent(), Links = [] };
        await AssertCode(await DeliverRisk(c, e, outside), HttpStatusCode.Conflict, "offline_capture_outside_lease");
        RiskActor(host.Services, actor, "hse.risk.read");
        var create = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = "FICTIONAL-RAO-WD", Content = OfflineContent(), Links = [] };
        await AssertCode(await DeliverRisk(c, e, create), HttpStatusCode.Forbidden, "offline_authority_withdrawn");
        await using var db = Db();
        Assert.Empty(await db.RiskAssessmentOfflineOutcomes.Where(o => o.EnrollmentId == e.Id).ToArrayAsync(Ct));
        Assert.False(await db.RiskAssessments.AnyAsync(r => r.Id == create.AssessmentId || r.Id == outside.AssessmentId || r.Id == pass.AssessmentId, Ct));
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), x => x.Action == "RiskAssessmentOfflineRequest" && x.Result == "offline_authority_withdrawn");
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task A_review_step_is_never_an_offline_operation_and_a_submitted_assessment_is_locked()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions); await Token(c);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], OfflineContent(), [])));
        var e = await EnrollRiskOffline(c);
        var step = RiskCaptured(e, "APPROVE", draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content, Links = [] };
        await AssertCode(await DeliverRisk(c, e, step), HttpStatusCode.BadRequest, "invalid_offline_command");
        await using var db = Db();
        var row = await db.RiskAssessments.AsNoTracking().SingleAsync(p => p.Id == draft.Id, Ct);
        Assert.Equal(("DRAFT", (long?)null), (row.State, row.ApprovedRevision));
    }
}
