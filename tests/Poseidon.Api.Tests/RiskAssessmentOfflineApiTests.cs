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
        new(Guid.NewGuid(), assessment, e.KeyId, e.DeviceId, e.PolicyVersion, e.PolicyDigest, e.SourceVersion, operation, version, revision, PostgresInstant(at), 180);
    // The X-Offline-Hash of a capture body: what a chained capture declares as PredecessorDigest (QA OFF-06 #1).
    private static string RiskDigest(RiskAssessmentOfflineCapture capture) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(capture, new JsonSerializerOptions(JsonSerializerDefaults.Web)))));
    private async Task<HttpResponseMessage> DeliverRisk(HttpClient c, RiskAssessmentOfflineContextDto e, RiskAssessmentOfflineCapture capture)
    {
        await Token(c); return await SendRisk(c, e, capture);
    }
    // No token refresh: Token(c) rewrites the shared HttpClient.DefaultRequestHeaders (Remove + Add), which is not safe while
    // other requests on the same client are being sent. Concurrent deliveries refresh once beforehand and use this.
    private async Task<HttpResponseMessage> SendRisk(HttpClient c, RiskAssessmentOfflineContextDto e, RiskAssessmentOfflineCapture capture)
    {
        var body = JsonSerializer.Serialize(capture, new JsonSerializerOptions(JsonSerializerDefaults.Web));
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

        // Two edits against the same read: the second, edited from the first's queued content (declared digest), chains on it.
        var extra = OfflineHazard();
        var edit = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, id, clock.Current, read.Version, read.Revision) with { Content = read.Content with { Hazards = [.. read.Content.Hazards, extra] }, Links = [] };
        var second = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, id, clock.Current, read.Version, read.Revision) with { PredecessorCommandId = edit.CommandId, PredecessorDigest = RiskDigest(edit),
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
        var outside = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), e.ServerTime.AddMinutes(-5)) with { AssessmentNo = "FICTIONAL-RAO-GAP", Content = OfflineContent(), Links = [] };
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

    // ---- Independent QA OFF-06 follow-up (authored; PostgreSQL execution DEFERRED, no local Docker) ----------------------

    private static RiskHazard PassHazard(Guid control) => new(Guid.NewGuid(), "FICTIONAL step", "FICTIONAL fall from height", ["Injury"], new(null, null, null),
        [new(control, "FICTIONAL harness", "PROPOSED", null, true, [], null, RiskPolicy.Pass, [])], [], new(null, null, null));

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task A_second_offline_edit_made_from_the_server_copy_never_erases_the_queued_first_edit()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions); await Token(c);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], OfflineContent(), [])));
        var e = await EnrollRiskOffline(c);
        var added = OfflineHazard();
        var first = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { Content = draft.Content with { Hazards = [added] }, Links = [] };
        // Edited from the SERVER copy (no H2) although the first edit was queued: no digest, or a digest of another body.
        var fromServer = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with { PredecessorCommandId = first.CommandId,
            Content = draft.Content with { Title = "FICTIONAL server-copy title" }, Links = [] };
        var wrongDigest = fromServer with { CommandId = Guid.NewGuid(), PredecessorDigest = new string('A', 64) };
        Assert.Equal(RiskAssessmentOfflineRules.Committed, (await RiskOfflineOutcome(await DeliverRisk(c, e, first))).Result);
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, (await RiskOfflineOutcome(await DeliverRisk(c, e, fromServer))).Result);
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, (await RiskOfflineOutcome(await DeliverRisk(c, e, wrongDigest))).Result);
        var read = await RiskRead(c, draft.Id);
        Assert.Equal(added.Id, Assert.Single(read.Content.Hazards).Id); // the first edit is not erased (no last-write-wins)
        Assert.NotEqual("FICTIONAL server-copy title", read.Content.Title);
        var detail = (await c.GetFromJsonAsync<RiskAssessmentOfflineConflictDto>("/api/v1/" + RiskOfflinePath(e.Id, $"conflicts/{fromServer.CommandId:D}"), Ct))!;
        Assert.Equal(added.Id, Assert.Single(detail.Server!.Hazards).Id); Assert.Empty(detail.Captured!.Hazards);
        await AssertCode(await DeliverRisk(c, e, fromServer with { CommandId = Guid.NewGuid(), PredecessorDigest = "not-a-digest" }), HttpStatusCode.BadRequest, "invalid_offline_command");
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task An_edit_chained_to_an_offline_create_committed_long_ago_is_judged_on_its_own_read()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions);
        var e = await EnrollRiskOffline(c); var id = Guid.NewGuid();
        var create = RiskCaptured(e, RiskAssessmentOfflineRules.Create, id, clock.Current) with { AssessmentNo = "FICTIONAL-RAO-" + Guid.NewGuid().ToString("N")[..6], Content = OfflineContent(), Links = [] };
        Assert.Equal(RiskAssessmentOfflineRules.Committed, (await RiskOfflineOutcome(await DeliverRisk(c, e, create))).Result);
        var created = await RiskRead(c, id);
        var online = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{id}"), new RiskAssessmentUpdateCommand(created.Version, created.Content with { Title = "FICTIONAL online title" }, []), update: true));
        // The device read the newer copy and edits it; an old client still names the committed create as predecessor.
        var edit = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, id, clock.Current, online.Version, online.Revision) with { PredecessorCommandId = create.CommandId,
            PredecessorDigest = RiskDigest(create), Content = online.Content with { Hazards = [OfflineHazard()] }, Links = [] };
        Assert.Equal(RiskAssessmentOfflineRules.Committed, (await RiskOfflineOutcome(await DeliverRisk(c, e, edit))).Result);
        var after = await RiskRead(c, id);
        Assert.Equal(("FICTIONAL online title", 1), (after.Content.Title, after.Content.Hazards.Length));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task Reusing_a_pass_control_id_for_changed_content_is_refused_offline_and_use_captured_never_restores_a_withdrawn_pass()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions); await Token(c);
        var control = Guid.NewGuid();
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], OfflineContent(PassHazard(control)), [])));
        var e = await EnrollRiskOffline(c);
        var hazard = draft.Content.Hazards[0]; var stated = hazard.Controls[0];
        var reused = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with {
            Content = draft.Content with { Hazards = [hazard with { Controls = [stated with { Description = "FICTIONAL different barrier" }] }] }, Links = [] };
        await AssertCode(await DeliverRisk(c, e, reused), HttpStatusCode.UnprocessableEntity, "offline_effectiveness_online");
        // Keeping the same PASS statement unchanged is allowed; the edit conflicts after the server withdrew the PASS online.
        var kept = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, draft.Version, draft.Revision) with {
            Content = draft.Content with { Title = "FICTIONAL offline title" }, Links = [] };
        var withdrawn = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}"), new RiskAssessmentUpdateCommand(draft.Version,
            draft.Content with { Hazards = [hazard with { Controls = [stated with { Effectiveness = RiskPolicy.Unknown }] }] }, []), update: true));
        Assert.Equal(RiskAssessmentOfflineRules.MaterialConflict, (await RiskOfflineOutcome(await DeliverRisk(c, e, kept))).Result);
        var useCaptured = RiskCaptured(e, RiskAssessmentOfflineRules.Edit, draft.Id, clock.Current, withdrawn.Version, withdrawn.Revision) with {
            ParentCommandId = kept.CommandId, ExpectedServerVersion = withdrawn.Version, Choice = RiskAssessmentOfflineRules.UseCaptured, ReasonCode = RiskAssessmentOfflineRules.UseCapturedReason };
        await AssertCode(await DeliverRisk(c, e, useCaptured), HttpStatusCode.UnprocessableEntity, "offline_effectiveness_online");
        Assert.Equal(RiskPolicy.Unknown, (await RiskRead(c, draft.Id)).Content.Hazards[0].Controls[0].Effectiveness);
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task A_rejected_offline_create_is_recovered_as_a_new_draft_with_a_new_number()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions); await Token(c);
        var number = "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6];
        await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), number, OfflineContent(), [])));
        var e = await EnrollRiskOffline(c);
        var duplicate = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = number, Content = OfflineContent(OfflineHazard()), Links = [] };
        await AssertCode(await DeliverRisk(c, e, duplicate), HttpStatusCode.Conflict, "duplicate_code");
        // The device reopens the captured content as a new draft: new id, new number, same hazards.
        var reopened = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = number + "-R", Content = duplicate.Content, Links = [] };
        Assert.Equal(RiskAssessmentOfflineRules.Committed, (await RiskOfflineOutcome(await DeliverRisk(c, e, reopened))).Result);
        Assert.Equal(duplicate.Content!.Hazards[0].Id, (await RiskRead(c, reopened.AssessmentId)).Content.Hazards[0].Id);
        await using var db = Db();
        Assert.False(await db.RiskAssessments.AnyAsync(r => r.Id == duplicate.AssessmentId, Ct));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task Concurrent_replays_of_the_same_command_make_exactly_one_effect()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions);
        var e = await EnrollRiskOffline(c);
        var create = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = "FICTIONAL-RAO-" + Guid.NewGuid().ToString("N")[..6], Content = OfflineContent(), Links = [] };
        await Token(c);
        // Four requests on one client at once: the CSRF header is set once above, never rewritten while they are in flight.
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SendRisk(c, e, create)));
        foreach (var answer in answers)
        {
            using (answer)
            {
                var text = await answer.Content.ReadAsStringAsync(Ct);
                if (answer.StatusCode == HttpStatusCode.OK) { Assert.Equal(RiskAssessmentOfflineRules.Committed, JsonSerializer.Deserialize<RiskAssessmentOfflineResult>(text, PermitWeb)!.Result); continue; }
                // Code first: the API gate prints expected/actual only for listed result codes and status names, so a failure names the refusal.
                Assert.Equal("offline_retry", JsonSerializer.Deserialize<JsonElement>(text).GetProperty("code").GetString());
                Assert.Equal(HttpStatusCode.Conflict, answer.StatusCode);
            }
        }
        Assert.Contains(answers, a => a.StatusCode == HttpStatusCode.OK);
        await using var db = Db();
        Assert.Equal(1, await db.RiskAssessmentOfflineOutcomes.CountAsync(o => o.CommandId == create.CommandId, Ct));
        Assert.Equal(1, await db.RiskAssessments.CountAsync(r => r.Id == create.AssessmentId, Ct));
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task A_revoked_or_lost_risk_enrollment_never_replays_a_capture()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions);
        foreach (var action in new[] { "revoke", "lost" })
        {
            var e = await EnrollRiskOffline(c);
            await Token(c); using (var done = await Send(c, RiskOfflinePath(e.Id, action), new { })) Assert.Equal(HttpStatusCode.OK, done.StatusCode);
            var create = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = "FICTIONAL-RAO-" + action.ToUpperInvariant(), Content = OfflineContent(), Links = [] };
            await AssertCode(await DeliverRisk(c, e, create), HttpStatusCode.Forbidden, "offline_policy_denied");
            await using var db = Db();
            Assert.False(await db.RiskAssessmentOfflineOutcomes.AnyAsync(o => o.EnrollmentId == e.Id, Ct));
            Assert.False(await db.RiskAssessments.AnyAsync(r => r.Id == create.AssessmentId, Ct));
        }
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC3")]
    public async Task Risk_renew_issues_a_new_audited_lease_window_and_cleanup_follows_a_lost_key()
    {
        var clock = new DailyOfflineClock(); var actor = Guid.NewGuid(); await using var host = RiskOfflineHost(clock, actor); using var c = Client(host);
        RiskActor(host.Services, actor, RiskWritePermissions);
        var e = await EnrollRiskOffline(c);
        // Renew returns a fresh context for the same enrollment and key; revoke then ends capture.
        await Token(c);
        using (var renewed = await Send(c, RiskOfflinePath(e.Id, "renew"), new { }))
        {
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
            var context = (await renewed.Content.ReadFromJsonAsync<RiskAssessmentOfflineContextDto>(Ct))!;
            Assert.Equal((e.Id, e.KeyId), (context.Id, context.KeyId)); Assert.True(context.ExpiresAt >= e.ExpiresAt);
        }
        using (var revoked = await Send(c, RiskOfflinePath(e.Id, "revoke"), new { })) Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);
        var create = RiskCaptured(e, RiskAssessmentOfflineRules.Create, Guid.NewGuid(), clock.Current) with { AssessmentNo = "FICTIONAL-RAO-RNW", Content = OfflineContent(), Links = [] };
        await AssertCode(await DeliverRisk(c, e, create), HttpStatusCode.Forbidden, "offline_policy_denied");
        // Lost key and cleanup on a second enrollment (cleanup is data protection, not a write grant).
        var second = await EnrollRiskOffline(c); await Token(c);
        using (var lost = await Send(c, RiskOfflinePath(second.Id, "lost"), new { })) Assert.Equal(HttpStatusCode.OK, lost.StatusCode);
        using (var cleanup = await Send(c, RiskOfflinePath(second.Id, "cleanup"), new { }))
        {
            Assert.Equal(HttpStatusCode.OK, cleanup.StatusCode);
            Assert.Equal(second.Id, JsonDocument.Parse(await cleanup.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("id").GetGuid());
        }
        await using var db = Db();
        Assert.Contains("Renewed", await db.RiskAssessmentOfflineLifecycles.Where(l => l.EnrollmentId == e.Id).Select(l => l.Action).ToArrayAsync(Ct));
        Assert.Equal(new[] { "CleanupAllowed", "Enrolled", "KeyEnrolled", "KeyLost" },
            (await db.RiskAssessmentOfflineLifecycles.Where(l => l.EnrollmentId == second.Id).Select(l => l.Action).ToArrayAsync(Ct)).Order());
        // The renewal appended one window (never rewrote the enrollment's) and its audit row carries closed provenance only.
        var windows = await db.OfflineLeaseWindows.Where(w => w.Module == "RiskAssessment" && (w.EnrollmentId == e.Id || w.EnrollmentId == second.Id)).ToArrayAsync(Ct);
        Assert.Equal(windows.Count(w => w.EnrollmentId == second.Id) + 1, windows.Count(w => w.EnrollmentId == e.Id));
        var windowAudit = await db.AuditEvents.Where(a => a.EntityType == nameof(OfflineLeaseWindowRecord) && a.ResourceId == e.Id).ToArrayAsync(Ct);
        Assert.NotEmpty(windowAudit);
        Assert.All(windowAudit, a => { Assert.Equal("Added", a.Action); Assert.Contains("ServerOwnedContext", a.ChangeSummary); Assert.DoesNotContain(e.AuthorityDigest, a.ChangeSummary); });
        Assert.False(await db.RiskAssessments.AnyAsync(r => r.Id == create.AssessmentId, Ct));
    }
}
