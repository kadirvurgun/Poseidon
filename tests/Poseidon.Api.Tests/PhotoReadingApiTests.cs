using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-007-S1 over the actual host, current migrations and real PostgreSQL (CI; locally DEFERRED without Docker). The AI service is an
// in-process fake that answers a fixed JSON text; nothing leaves the process. All data FICTIONAL; no verified evidence is seeded.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed class PhotoReader(string? answer) : ICopilotProvider
    {
        public string? Answer { get; set; } = answer;
        public int Calls { get; private set; }
        public bool Down { get; set; }
        public string Name => CopilotPolicy.TestExtract;
        public bool SeesImages => true;
        Task<CopilotReply> ICopilotProvider.Answer(string question, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new NotSupportedException();
        public Task<CopilotChatReply> Chat(IReadOnlyList<CopilotChat.Turn> turns, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> ReadPhoto(byte[] image, string mime, string instructions, string? model, CancellationToken ct) { Calls++; if (Down) throw new CopilotUnavailableException(); return Task.FromResult(Answer); }
    }

    private static readonly string[] PhotoPermissions = ["file.read", "file.write", "equipment.read", "equipment.write", "maintenance.read", "maintenance.write",
        "maintenance.measurement.write", CopilotPolicy.ReadPermission, CompanyRulePolicy.ApprovePermission];

    private async Task<Guid> PhotoFile(HttpClient client)
    {
        var staged = await StagePng(client);
        using var put = await PutPng(client, staged.Id); Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        return staged.Id;
    }
    private async Task<MeasurementPointSaveCommand> PhotoPoint(HttpClient client, string source = "MANUAL")
    {
        var asset = await PmsAsset(client, null); var id = Guid.NewGuid();
        var point = new MeasurementPointSaveCommand(id, null, asset, "FICTIONAL-PRESS-" + id.ToString("N")[..6], "PRESSURE", "BAR", source, 2);
        await PmsOk<MeasurementPointOutcome>(await Send(client, PointsUrl, point));
        return point;
    }
    // PmsActor keeps the base membership's rights and only adds; this one really removes a right (CI 52411408572: ai.copilot.read stayed in the base).
    private void PmsActorWithout(IServiceProvider services, Guid actor, string removed, params string[] extra)
    {
        PmsActor(services, actor, extra);
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => p != removed)] };
    }
    private string Drafts(Guid point) => $"{PointsUrl}/{point}/photo-drafts";

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-007")]
    public async Task A_photo_draft_is_a_suggestion_until_a_person_confirms_the_value()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-photo-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var peer = new ScanPeer("stream: OK\0"); var reader = new PhotoReader("""{"status":"READ","value":"12.5","unit":"BAR","confidence":0.95}""");
        await using var host = FileHost(root, peer.Port).WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]));
            b.ConfigureServices(s => s.AddSingleton<ICopilotProvider>(reader));
        });
        using var client = Client(host); var actor = Guid.NewGuid(); PmsActor(host.Services, actor, PhotoPermissions); await Token(client);
        var file = await PhotoFile(client); var point = await PhotoPoint(client);

        // Off by default: the company has not chosen to send photos to an AI service.
        var page = await PmsOk<PhotoReadingPage>(await client.GetAsync("/api/v1/" + Drafts(point.Id), Ct));
        Assert.False(page.VisionEnabled); Assert.True(page.ProviderReady); Assert.Empty(page.Items);
        await PmsCode(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.UnprocessableEntity, PhotoReadingPolicy.VisionDisabled);
        var settings = await PmsOk<AiSettingsDto>(await Send(client, "ai-settings", new AiSettingCommand(false, null, null, true), update: true));
        Assert.True(settings.VisionEnabled); Assert.Equal(true, settings.VisionChoice);

        // A file that is not a vessel photo of this tenant is indistinguishable from a missing one; a DEVICE point is fed by its device.
        await PmsCode(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), Guid.NewGuid())), HttpStatusCode.NotFound, PhotoReadingPolicy.FileNotUsable);
        var device = await PhotoPoint(client, "DEVICE");
        await PmsCode(await Send(client, Drafts(device.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.UnprocessableEntity, PhotoReadingPolicy.PointNotManual);

        // Create is idempotent by key: one PENDING draft pinned to the file revision and checksum.
        var create = new PhotoReadingCreateCommand(Guid.NewGuid(), file); var key = Guid.NewGuid().ToString();
        var pending = (await PmsOk<PhotoReadingOutcome>(await Send(client, Drafts(point.Id), create, key))).Draft;
        Assert.Equal((PhotoReadingPolicy.Pending, file, 1L), (pending.State, pending.FileId, pending.FileRevision));
        Assert.Equal(pending.Id, (await PmsOk<PhotoReadingOutcome>(await Send(client, Drafts(point.Id), create, key))).Draft.Id);
        Assert.Equal(0, reader.Calls);

        // The service answers once; a repeat returns the stored answer without a second call.
        var suggested = (await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{pending.Id}/read", new PhotoReadingReadCommand(pending.Version)))).Draft;
        Assert.Equal((PhotoReadingPolicy.Suggested, "READ", "12.5", "BAR", 0.95m, false), (suggested.State, suggested.ReadStatus, suggested.SuggestedValue, suggested.SuggestedUnit, suggested.Confidence, suggested.LowConfidence));
        Assert.Null(suggested.ReadingId); Assert.Equal("AiSuggestionUnverified", suggested.Provenance);
        await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{pending.Id}/read", new PhotoReadingReadCommand(pending.Version)));
        Assert.Equal(1, reader.Calls);
        await using (var db = Db()) Assert.False(await db.MeasurementReadings.AnyAsync(r => r.PointId == point.Id, Ct));

        // A stale version is refused; the person corrects the value and confirms it: one PHOTO_CONFIRMED reading with the person's value.
        var at = DateTimeOffset.UtcNow.AddMinutes(-5);
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{pending.Id}/confirm", new PhotoReadingConfirmCommand(pending.Version, "12.40", at)), HttpStatusCode.Conflict, "version_conflict");
        var confirmKey = Guid.NewGuid().ToString(); var confirm = new PhotoReadingConfirmCommand(suggested.Version, "12.40", at, "FICTIONAL corrected last digit");
        var confirmed = await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{pending.Id}/confirm", confirm, confirmKey));
        Assert.Equal(PhotoReadingPolicy.Confirmed, confirmed.Draft.State); Assert.Equal(actor, confirmed.Draft.DecidedBy);
        Assert.Equal(("12.40", PhotoReadingPolicy.PhotoConfirmed, (Guid?)file), (confirmed.Reading!.Value, confirmed.Reading.SourceType, confirmed.Reading.EvidenceFileId));
        Assert.Equal(confirmed.Reading.Id, confirmed.Draft.ReadingId);
        // Replay of the same key: the committed outcome, no second reading. A new decision on a decided draft is refused.
        Assert.Equal(confirmed.Reading.Id, (await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{pending.Id}/confirm", confirm, confirmKey))).Reading!.Id);
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{pending.Id}/reject", new PhotoReadingRejectCommand(confirmed.Draft.Version, "FICTIONAL")), HttpStatusCode.Conflict, PhotoReadingPolicy.DraftDecided);
        await using (var db = Db()) Assert.Equal(1, await db.MeasurementReadings.CountAsync(r => r.PointId == point.Id, Ct));

        // Another unit than the point's is never converted: the confirmation is refused, the draft can be rejected with a reason.
        reader.Answer = """{"status":"READ","value":"1240","unit":"KPA","confidence":0.6}""";
        var second = (await PmsOk<PhotoReadingOutcome>(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)))).Draft;
        second = (await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{second.Id}/read", new PhotoReadingReadCommand(second.Version)))).Draft;
        Assert.True(second.LowConfidence);
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{second.Id}/confirm", new PhotoReadingConfirmCommand(second.Version, "12.40", DateTimeOffset.UtcNow)), HttpStatusCode.UnprocessableEntity, PhotoReadingPolicy.UnitMismatch);
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{second.Id}/reject", new PhotoReadingRejectCommand(second.Version, " ")), HttpStatusCode.BadRequest, "invalid_request");
        var rejected = (await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{second.Id}/reject", new PhotoReadingRejectCommand(second.Version, "FICTIONAL wrong gauge")))).Draft;
        Assert.Equal((PhotoReadingPolicy.Rejected, (Guid?)null), (rejected.State, rejected.ReadingId));

        // An answer outside the schema keeps no value: FAILED; the photo stays the evidence and the person may type the value.
        reader.Answer = "The gauge shows about 12 bar and looks normal.";
        var third = (await PmsOk<PhotoReadingOutcome>(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)))).Draft;
        third = (await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{third.Id}/read", new PhotoReadingReadCommand(third.Version)))).Draft;
        Assert.Equal((PhotoReadingPolicy.Failed, PhotoReadingPolicy.OutputInvalid, (string?)null), (third.State, third.FailureCode, third.SuggestedValue));
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{third.Id}/confirm", new PhotoReadingConfirmCommand(third.Version, "", DateTimeOffset.UtcNow)), HttpStatusCode.UnprocessableEntity, PhotoReadingPolicy.ValueRequired);
        var typed = await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{third.Id}/confirm", new PhotoReadingConfirmCommand(third.Version, "12.45", DateTimeOffset.UtcNow.AddMinutes(-1))));
        Assert.Equal("12.45", typed.Reading!.Value);

        // Closed audit codes only: which service got which photo task; never the suggested or confirmed value.
        await using (var db = Db())
        {
            var sent = await db.Set<SecurityEvent>().Where(e => e.Action == "PhotoReadingSend").Select(e => e.Result).ToArrayAsync(Ct);
            Assert.Equal(3, sent.Count(r => r == PhotoReadingPolicy.Sent(CopilotPolicy.TestExtract, PhotoReadingPolicy.MeterReading)));
            var drafts = await db.AuditEvents.Where(e => e.EntityType == "PhotoReadingDraft").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
            Assert.NotEmpty(drafts);
            Assert.DoesNotContain(drafts, s => s != null && (s.Contains("12.5") || s.Contains("1240") || s.Contains("FICTIONAL")));
        }
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-007")]
    public async Task Asking_the_service_needs_the_ai_right_and_deciding_does_not()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-photo-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var peer = new ScanPeer("stream: OK\0"); var reader = new PhotoReader("""{"status":"UNREADABLE","value":null,"unit":null,"confidence":0.3}""");
        await using var host = FileHost(root, peer.Port).WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]));
            b.ConfigureServices(s => s.AddSingleton<ICopilotProvider>(reader));
        });
        using var client = Client(host); PmsActor(host.Services, Guid.NewGuid(), PhotoPermissions); await Token(client);
        var file = await PhotoFile(client); var point = await PhotoPoint(client);
        await PmsOk<AiSettingsDto>(await Send(client, "ai-settings", new AiSettingCommand(false, null, null, true), update: true));
        var draft = (await PmsOk<PhotoReadingOutcome>(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)))).Draft;
        // An outage is not an answer: 503 and the draft stays PENDING for a later attempt.
        reader.Down = true;
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{draft.Id}/read", new PhotoReadingReadCommand(draft.Version)), HttpStatusCode.ServiceUnavailable, PhotoReadingPolicy.VisionUnavailable);
        Assert.Equal(PhotoReadingPolicy.Pending, (await PmsOk<PhotoReadingOutcome>(await client.GetAsync($"/api/v1/{Drafts(point.Id)}/{draft.Id}", Ct))).Draft.State);
        reader.Down = false;
        draft = (await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{draft.Id}/read", new PhotoReadingReadCommand(draft.Version)))).Draft;
        // UNREADABLE carries no value and is never shown as a reading.
        Assert.Equal((PhotoReadingPolicy.Unreadable, "UNREADABLE", (string?)null), (draft.State, draft.ReadStatus, draft.SuggestedValue));
        var other = (await PmsOk<PhotoReadingOutcome>(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)))).Draft;

        // Without the assistant right the service cannot be asked, but the person can still decide on the draft.
        PmsActorWithout(host.Services, Guid.NewGuid(), CopilotPolicy.ReadPermission, [.. PhotoPermissions.Where(p => p != CopilotPolicy.ReadPermission)]); await Token(client);
        await PmsCode(await Send(client, Drafts(point.Id), new PhotoReadingCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.Forbidden, "permission_denied");
        var page = await PmsOk<PhotoReadingPage>(await client.GetAsync("/api/v1/" + Drafts(point.Id), Ct));
        Assert.False(page.CanRequest); Assert.True(page.CanDecide);
        var typed = await PmsOk<PhotoReadingOutcome>(await Send(client, $"{Drafts(point.Id)}/{draft.Id}/confirm", new PhotoReadingConfirmCommand(draft.Version, "9.80", DateTimeOffset.UtcNow.AddMinutes(-1))));
        Assert.Equal(PhotoReadingPolicy.Confirmed, typed.Draft.State);

        // An AI principal never decides: the confirmation is a human record.
        PmsActorOfKind(host.Services, Guid.NewGuid(), "AI", PhotoPermissions); await Token(client);
        var machine = await PmsOk<PhotoReadingPage>(await client.GetAsync("/api/v1/" + Drafts(point.Id), Ct));
        Assert.False(machine.CanRequest); Assert.False(machine.CanDecide);
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{other.Id}/reject", new PhotoReadingRejectCommand(other.Version, "FICTIONAL")), HttpStatusCode.Forbidden, "human_actor_required");

        // Without the reading write right nothing can be decided.
        PmsActor(host.Services, Guid.NewGuid(), [.. PhotoPermissions.Where(p => p != "maintenance.measurement.write")]); await Token(client);
        await PmsCode(await Send(client, $"{Drafts(point.Id)}/{other.Id}/reject", new PhotoReadingRejectCommand(other.Version, "FICTIONAL")), HttpStatusCode.Forbidden, "permission_denied");
        Directory.Delete(root, true);
    }
}
