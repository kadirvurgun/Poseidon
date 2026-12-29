using System.Net;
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

// RAD-007-S2 over the actual host, current migrations and real PostgreSQL (CI; locally DEFERRED without Docker). The AI service is an
// in-process fake that answers a fixed JSON text; nothing leaves the process. All data FICTIONAL; no verified evidence is seeded.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed class PhotoDescriber(string? answer) : ICopilotProvider
    {
        public string? Answer { get; set; } = answer;
        public int Calls { get; private set; }
        public bool Down { get; set; }
        public string Name => CopilotPolicy.TestExtract;
        public bool SeesImages => true;
        Task<CopilotReply> ICopilotProvider.Answer(string question, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new NotSupportedException();
        public Task<CopilotChatReply> Chat(IReadOnlyList<CopilotChat.Turn> turns, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> DescribePhoto(byte[] image, string mime, string instructions, string? model, CancellationToken ct) { Calls++; if (Down) throw new CopilotUnavailableException(); return Task.FromResult(Answer); }
    }

    private static readonly string[] DefectPhotoPermissions = ["file.read", "file.write", "equipment.read", "defect.read", "defect.write",
        CopilotPolicy.ReadPermission, CompanyRulePolicy.ApprovePermission];
    private string DefectDrafts => $"defect-photo-drafts/{SeedVessel.Id}";

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-007")]
    public async Task A_photo_defect_draft_is_a_suggestion_until_a_person_declares_the_defect()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-photo-defect-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var peer = new ScanPeer("stream: OK\0");
        var describer = new PhotoDescriber("""{"status":"OBSERVED","kind":"LEAK","observation":"FICTIONAL oil film below the pump seal.","confidence":0.91}""");
        await using var host = FileHost(root, peer.Port).WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]));
            b.ConfigureServices(s => s.AddSingleton<ICopilotProvider>(describer));
        });
        using var client = Client(host); var actor = Guid.NewGuid(); PmsActor(host.Services, actor, DefectPhotoPermissions); await Token(client);
        var file = await PhotoFile(client);

        // Off by default: the company has not chosen to send photos to an AI service.
        var page = await PmsOk<PhotoDefectPage>(await client.GetAsync("/api/v1/" + DefectDrafts, Ct));
        Assert.False(page.VisionEnabled); Assert.True(page.ProviderReady); Assert.True(page.CanRequest); Assert.True(page.CanDecide); Assert.Empty(page.Items);
        Assert.Equal(PhotoDefectPolicy.Kinds, page.Kinds);
        await PmsCode(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.UnprocessableEntity, PhotoReadingPolicy.VisionDisabled);
        await PmsOk<AiSettingsDto>(await Send(client, "ai-settings", new AiSettingCommand(false, null, null, true), update: true));

        // A file that is not a vessel photo of this tenant is indistinguishable from a missing one.
        await PmsCode(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), Guid.NewGuid())), HttpStatusCode.NotFound, PhotoReadingPolicy.FileNotUsable);

        // Create is idempotent by key: one PENDING draft pinned to the file revision and checksum. A pending draft cannot be confirmed.
        var create = new PhotoDefectCreateCommand(Guid.NewGuid(), file); var key = Guid.NewGuid().ToString();
        var pending = (await PmsOk<PhotoDefectOutcome>(await Send(client, DefectDrafts, create, key))).Draft;
        Assert.Equal((PhotoDefectPolicy.Pending, file, 1L, SeedVessel.Id), (pending.State, pending.FileId, pending.FileRevision, pending.VesselId));
        Assert.Equal(pending.Id, (await PmsOk<PhotoDefectOutcome>(await Send(client, DefectDrafts, create, key))).Draft.Id);
        await PmsCode(await Send(client, $"{DefectDrafts}/{pending.Id}/confirm", new PhotoDefectConfirmCommand(pending.Version, Guid.NewGuid(), "FICTIONAL text")),
            HttpStatusCode.Conflict, PhotoReadingPolicy.DraftNotPending);
        Assert.Equal(0, describer.Calls);

        // A stale version is refused without a call; the service answers once and a repeat returns the stored answer.
        await PmsCode(await Send(client, $"{DefectDrafts}/{pending.Id}/read", new PhotoDefectReadCommand(pending.Version + 1)), HttpStatusCode.Conflict, "version_conflict");
        var suggested = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{pending.Id}/read", new PhotoDefectReadCommand(pending.Version)))).Draft;
        Assert.Equal((PhotoDefectPolicy.Suggested, "OBSERVED", "LEAK", 0.91m, false), (suggested.State, suggested.ObservationStatus, suggested.SuggestedKind, suggested.Confidence, suggested.LowConfidence));
        Assert.Null(suggested.DefectId); Assert.Equal("AiSuggestionUnverified", suggested.Provenance);
        await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{pending.Id}/read", new PhotoDefectReadCommand(pending.Version)));
        Assert.Equal(1, describer.Calls);
        await using (var db = Db()) Assert.False(await db.Defects.AnyAsync(d => d.VesselId == SeedVessel.Id && d.FieldsJson.Contains("FICTIONAL oil film"), Ct));

        // The person's text is required; a confirmation creates one declaration with only that text and time, every assessment Missing.
        await PmsCode(await Send(client, $"{DefectDrafts}/{pending.Id}/confirm", new PhotoDefectConfirmCommand(suggested.Version, Guid.NewGuid(), "  ")),
            HttpStatusCode.UnprocessableEntity, PhotoDefectPolicy.NotesRequired);
        var defectId = Guid.NewGuid(); var observed = DateTimeOffset.UtcNow.AddMinutes(-10); var confirmKey = Guid.NewGuid().ToString();
        var confirm = new PhotoDefectConfirmCommand(suggested.Version, defectId, "FICTIONAL person text: oil below pump P-1 seal.", observed, "FICTIONAL checked on site");
        var confirmed = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{pending.Id}/confirm", confirm, confirmKey))).Draft;
        Assert.Equal((PhotoDefectPolicy.Confirmed, (Guid?)actor, (Guid?)defectId), (confirmed.State, confirmed.DecidedBy, confirmed.DefectId));
        var defect = await PmsOk<DefectRecordDto>(await client.GetAsync($"/api/v1/defects/{defectId}?vessel={SeedVessel.Id}", Ct));
        Assert.Equal(("UserDeclaredUnverified", "REVIEW_REQUIRED"), (defect.Provenance, defect.Qualification));
        Assert.Equal(new DefectFact("Known", "FICTIONAL person text: oil below pump P-1 seal."), defect.Fields["notes"]);
        Assert.Equal("Known", defect.Fields["record_datetime"].State);
        Assert.Equal(new DefectFact("Missing", null), defect.Fields["criticality"]);
        Assert.Equal(new DefectFact("Missing", null), defect.Fields["safeguard"]);
        // Replay of the same key: the committed outcome, no second declaration. A decided draft takes no further decision.
        Assert.Equal(defectId, (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{pending.Id}/confirm", confirm, confirmKey))).Draft.DefectId);
        await PmsCode(await Send(client, $"{DefectDrafts}/{pending.Id}/reject", new PhotoDefectRejectCommand(confirmed.Version, "FICTIONAL")), HttpStatusCode.Conflict, PhotoReadingPolicy.DraftDecided);
        await using (var db = Db()) Assert.Equal(1, await db.PhotoDefectDrafts.CountAsync(d => d.DefectId == defectId, Ct));

        // NOTHING_VISIBLE is no "no defect": it carries no text; the person may still declare one, but not under an id already taken.
        describer.Answer = """{"status":"NOTHING_VISIBLE","kind":null,"observation":null,"confidence":0.4}""";
        var second = (await PmsOk<PhotoDefectOutcome>(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), file)))).Draft;
        second = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{second.Id}/read", new PhotoDefectReadCommand(second.Version)))).Draft;
        Assert.Equal((PhotoDefectPolicy.NothingFound, (string?)null, (string?)null), (second.State, second.SuggestedKind, second.SuggestedText));
        await PmsCode(await Send(client, $"{DefectDrafts}/{second.Id}/confirm", new PhotoDefectConfirmCommand(second.Version, defectId, "FICTIONAL")), HttpStatusCode.Conflict, PhotoDefectPolicy.DefectExists);
        await PmsCode(await Send(client, $"{DefectDrafts}/{second.Id}/reject", new PhotoDefectRejectCommand(second.Version, " ")), HttpStatusCode.BadRequest, "invalid_request");
        var rejected = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{second.Id}/reject", new PhotoDefectRejectCommand(second.Version, "FICTIONAL wrong pump")))).Draft;
        Assert.Equal((PhotoDefectPolicy.Rejected, (Guid?)null), (rejected.State, rejected.DefectId));

        // An answer outside the schema (here: a severity) keeps no text: FAILED.
        describer.Answer = """{"status":"OBSERVED","kind":"LEAK","observation":"FICTIONAL leak","confidence":0.9,"severity":"Critical"}""";
        var third = (await PmsOk<PhotoDefectOutcome>(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), file)))).Draft;
        third = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{third.Id}/read", new PhotoDefectReadCommand(third.Version)))).Draft;
        Assert.Equal((PhotoDefectPolicy.Failed, PhotoReadingPolicy.OutputInvalid, (string?)null), (third.State, third.FailureCode, third.SuggestedText));

        // Closed audit codes only; never the suggested or the person's text.
        await using (var db = Db())
        {
            var sent = await db.Set<SecurityEvent>().Where(e => e.Action == "PhotoDefectSend").Select(e => e.Result).ToArrayAsync(Ct);
            Assert.Equal(3, sent.Count(r => r == PhotoDefectPolicy.Sent(CopilotPolicy.TestExtract)));
            var drafts = await db.AuditEvents.Where(e => e.EntityType == "PhotoDefectDraft").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
            Assert.NotEmpty(drafts);
            Assert.DoesNotContain(drafts, s => s != null && (s.Contains("oil film") || s.Contains("FICTIONAL")));
        }
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-007")]
    public async Task Asking_for_a_photo_defect_needs_a_seeing_service_and_the_ai_right_and_deciding_is_human()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-photo-defect-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        // Two hosts upload one photo each: the scanner answers every connection (CI 52425722891: a one-shot peer left the second upload 503).
        using var peer = new ScanPeer("stream: OK\0", repeat: true);
        // QA RAD-007-S1 #1: the built-in TEST_EXTRACT service cannot see a photo, so photo drafts are "not configured", never an UNREADABLE answer.
        await using (var blind = FileHost(root, peer.Port).WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]))))
        {
            using var c = Client(blind); PmsActor(blind.Services, Guid.NewGuid(), DefectPhotoPermissions); await Token(c);
            var f = await PhotoFile(c);
            Assert.False((await PmsOk<PhotoDefectPage>(await c.GetAsync("/api/v1/" + DefectDrafts, Ct))).ProviderReady);
            await PmsCode(await Send(c, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), f)), HttpStatusCode.ServiceUnavailable, PhotoReadingPolicy.VisionUnavailable);
        }

        var describer = new PhotoDescriber("""{"status":"UNREADABLE","kind":null,"observation":null,"confidence":null}""");
        await using var host = FileHost(root, peer.Port).WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]));
            b.ConfigureServices(s => s.AddSingleton<ICopilotProvider>(describer));
        });
        using var client = Client(host); PmsActor(host.Services, Guid.NewGuid(), DefectPhotoPermissions); await Token(client);
        var file = await PhotoFile(client);
        await PmsOk<AiSettingsDto>(await Send(client, "ai-settings", new AiSettingCommand(false, null, null, true), update: true));
        var draft = (await PmsOk<PhotoDefectOutcome>(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), file)))).Draft;
        // An outage is not an answer: 503 and the draft stays PENDING.
        describer.Down = true;
        await PmsCode(await Send(client, $"{DefectDrafts}/{draft.Id}/read", new PhotoDefectReadCommand(draft.Version)), HttpStatusCode.ServiceUnavailable, PhotoReadingPolicy.VisionUnavailable);
        Assert.Equal(PhotoDefectPolicy.Pending, (await PmsOk<PhotoDefectOutcome>(await client.GetAsync($"/api/v1/{DefectDrafts}/{draft.Id}", Ct))).Draft.State);
        describer.Down = false;
        draft = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{draft.Id}/read", new PhotoDefectReadCommand(draft.Version)))).Draft;
        Assert.Equal((PhotoDefectPolicy.Unreadable, (string?)null), (draft.State, draft.SuggestedText));
        var other = (await PmsOk<PhotoDefectOutcome>(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), file)))).Draft;

        // Without the assistant right the service cannot be asked, but the person can still declare the defect from the photo draft.
        PmsActorWithout(host.Services, Guid.NewGuid(), CopilotPolicy.ReadPermission, [.. DefectPhotoPermissions.Where(p => p != CopilotPolicy.ReadPermission)]); await Token(client);
        await PmsCode(await Send(client, DefectDrafts, new PhotoDefectCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.Forbidden, "permission_denied");
        await PmsCode(await Send(client, $"{DefectDrafts}/{other.Id}/read", new PhotoDefectReadCommand(other.Version)), HttpStatusCode.Forbidden, "permission_denied");
        var page = await PmsOk<PhotoDefectPage>(await client.GetAsync("/api/v1/" + DefectDrafts, Ct));
        Assert.False(page.CanRequest); Assert.True(page.CanDecide);
        var typed = (await PmsOk<PhotoDefectOutcome>(await Send(client, $"{DefectDrafts}/{draft.Id}/confirm", new PhotoDefectConfirmCommand(draft.Version, Guid.NewGuid(), "FICTIONAL typed by a person")))).Draft;
        Assert.Equal(PhotoDefectPolicy.Confirmed, typed.State);

        // An AI principal never decides: the declaration is a human record.
        PmsActorOfKind(host.Services, Guid.NewGuid(), "AI", DefectPhotoPermissions); await Token(client);
        var machine = await PmsOk<PhotoDefectPage>(await client.GetAsync("/api/v1/" + DefectDrafts, Ct));
        Assert.False(machine.CanRequest); Assert.False(machine.CanDecide);
        await PmsCode(await Send(client, $"{DefectDrafts}/{other.Id}/reject", new PhotoDefectRejectCommand(other.Version, "FICTIONAL")), HttpStatusCode.Forbidden, "human_actor_required");

        // Without the defect write right nothing can be decided; without the read right nothing is listed.
        PmsActorWithout(host.Services, Guid.NewGuid(), "defect.write", [.. DefectPhotoPermissions.Where(p => p != "defect.write")]); await Token(client);
        await PmsCode(await Send(client, $"{DefectDrafts}/{other.Id}/reject", new PhotoDefectRejectCommand(other.Version, "FICTIONAL")), HttpStatusCode.Forbidden, "permission_denied");
        PmsActorWithout(host.Services, Guid.NewGuid(), "defect.read", [.. DefectPhotoPermissions.Where(p => p != "defect.read")]); await Token(client);
        await PmsCode(await client.GetAsync("/api/v1/" + DefectDrafts, Ct), HttpStatusCode.Forbidden, "permission_denied");
        Directory.Delete(root, true);
    }
}
