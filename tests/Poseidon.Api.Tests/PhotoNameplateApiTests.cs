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

// RAD-007-S3 over the actual host, current migrations and real PostgreSQL (CI; locally DEFERRED without Docker). The AI service is an
// in-process fake that answers a fixed JSON text; nothing leaves the process. All data FICTIONAL; no verified evidence is seeded.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed class PlateReader(string? answer) : ICopilotProvider
    {
        public string? Answer { get; set; } = answer;
        public int Calls { get; private set; }
        public bool Down { get; set; }
        public string Name => CopilotPolicy.TestExtract;
        public bool SeesImages => true;
        Task<CopilotReply> ICopilotProvider.Answer(string question, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new NotSupportedException();
        public Task<CopilotChatReply> Chat(IReadOnlyList<CopilotChat.Turn> turns, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> ReadNameplate(byte[] image, string mime, string instructions, string? model, CancellationToken ct) { Calls++; if (Down) throw new CopilotUnavailableException(); return Task.FromResult(Answer); }
    }

    private static readonly string[] NameplatePhotoPermissions = ["file.read", "file.write", "equipment.read", "equipment.write",
        CopilotPolicy.ReadPermission, CompanyRulePolicy.ApprovePermission];
    private string NameplateDrafts => $"equipment-photo-drafts/{SeedVessel.Id}";

    private async Task<(Guid Matching, Guid Other, Guid Foreign)> NameplateAssets(string serial)
    {
        Guid matching = Guid.NewGuid(), other = Guid.NewGuid(), foreign = Guid.NewGuid();
        await using var add = Db();
        add.Assets.AddRange(
            new Asset { TenantId = add.TenantId, VesselId = SeedVessel.Id, Id = matching, Level = "Equipment", Code = "FIC-PUMP-" + serial, Name = "FICTIONAL pump", Maker = "FICTIONAL Maker", Model = "FX-1", SerialNumber = serial.ToLowerInvariant() },
            new Asset { TenantId = add.TenantId, VesselId = SeedVessel.Id, Id = other, Level = "Equipment", Code = "FIC-FAN-" + serial, Name = "FICTIONAL fan" },
            // The same serial on another vessel is never a candidate and cannot be linked.
            new Asset { TenantId = add.TenantId, VesselId = SecondVessel.Id, Id = foreign, Level = "Equipment", Code = "FIC-FOREIGN-" + serial, SerialNumber = serial });
        await add.SaveChangesAsync(Ct);
        return (matching, other, foreign);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-007")]
    public async Task A_nameplate_reading_only_suggests_equipment_and_a_person_links_it_and_types_the_values()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-photo-nameplate-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var peer = new ScanPeer("stream: OK\0");
        var serial = "FIC" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var reader = new PlateReader($$"""{"status":"READ","maker":"FICTIONAL Maker","model":"FX-2","serial":"{{serial}}","confidence":0.62}""");
        await using var host = FileHost(root, peer.Port).WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]));
            b.ConfigureServices(s => s.AddSingleton<ICopilotProvider>(reader));
        });
        using var client = Client(host); var actor = Guid.NewGuid(); PmsActor(host.Services, actor, NameplatePhotoPermissions); await Token(client);
        var file = await PhotoFile(client);
        var (matching, other, foreign) = await NameplateAssets(serial);

        // Off by default: the company has not chosen to send photos to an AI service.
        var page = await PmsOk<PhotoNameplatePage>(await client.GetAsync("/api/v1/" + NameplateDrafts, Ct));
        Assert.False(page.VisionEnabled); Assert.True(page.ProviderReady); Assert.True(page.CanRequest); Assert.True(page.CanDecide); Assert.Empty(page.Items);
        await PmsCode(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.UnprocessableEntity, PhotoReadingPolicy.VisionDisabled);
        await PmsOk<AiSettingsDto>(await Send(client, "ai-settings", new AiSettingCommand(false, null, null, true), update: true));
        await PmsCode(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), Guid.NewGuid())), HttpStatusCode.NotFound, PhotoReadingPolicy.FileNotUsable);

        // Create is idempotent by key; a pending draft cannot be confirmed and no service call happened yet.
        var create = new PhotoNameplateCreateCommand(Guid.NewGuid(), file); var key = Guid.NewGuid().ToString();
        var pending = (await PmsOk<PhotoNameplateOutcome>(await Send(client, NameplateDrafts, create, key))).Draft;
        Assert.Equal((PhotoNameplatePolicy.Pending, file, SeedVessel.Id), (pending.State, pending.FileId, pending.VesselId));
        Assert.Equal(pending.Id, (await PmsOk<PhotoNameplateOutcome>(await Send(client, NameplateDrafts, create, key))).Draft.Id);
        await PmsCode(await Send(client, $"{NameplateDrafts}/{pending.Id}/confirm", new PhotoNameplateConfirmCommand(pending.Version, matching, 0)),
            HttpStatusCode.Conflict, PhotoReadingPolicy.DraftNotPending);
        Assert.Equal(0, reader.Calls);

        // The service answers once; a repeat returns the stored answer. The reading is low confidence and changes no equipment.
        var suggested = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{pending.Id}/read", new PhotoNameplateReadCommand(pending.Version)))).Draft;
        Assert.Equal((PhotoNameplatePolicy.Suggested, "READ", serial, true), (suggested.State, suggested.ReadStatus, suggested.SuggestedSerial, suggested.LowConfidence));
        Assert.Equal("AiSuggestionUnverified", suggested.Provenance); Assert.Null(suggested.AssetId);
        await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{pending.Id}/read", new PhotoNameplateReadCommand(pending.Version)));
        Assert.Equal(1, reader.Calls);
        // Only this vessel's equipment with the same serial (case-folded) is suggested; the other vessel's equipment never appears.
        var candidate = Assert.Single(suggested.Candidates, c => c.AssetId == matching);
        Assert.Equal(PhotoNameplatePolicy.SerialMatch, candidate.Match);
        Assert.DoesNotContain(suggested.Candidates, c => c.AssetId == foreign || c.AssetId == other);
        await using (var db = Db())
        {
            var untouched = await db.Assets.AsNoTracking().SingleAsync(a => a.Id == matching, Ct);
            Assert.Equal(("FX-1", serial.ToLowerInvariant(), 1L), (untouched.Model, untouched.SerialNumber, untouched.Revision));
        }

        // The person must name equipment of this vessel at the version seen, and typed values must be plate text.
        await PmsCode(await Send(client, $"{NameplateDrafts}/{pending.Id}/confirm", new PhotoNameplateConfirmCommand(suggested.Version, foreign, candidate.Version)),
            HttpStatusCode.UnprocessableEntity, PhotoNameplatePolicy.AssetRequired);
        await PmsCode(await Send(client, $"{NameplateDrafts}/{pending.Id}/confirm", new PhotoNameplateConfirmCommand(suggested.Version, matching, candidate.Version + 1)),
            HttpStatusCode.Conflict, "version_conflict");
        await PmsCode(await Send(client, $"{NameplateDrafts}/{pending.Id}/confirm", new PhotoNameplateConfirmCommand(suggested.Version, matching, candidate.Version, Model: "<script>")),
            HttpStatusCode.UnprocessableEntity, PhotoNameplatePolicy.ValueInvalid);

        // Confirmation: only the values the person typed and that differ are written, as one equipment revision in the same transaction.
        var confirmKey = Guid.NewGuid().ToString();
        var confirm = new PhotoNameplateConfirmCommand(suggested.Version, matching, candidate.Version, Maker: "FICTIONAL Maker", Model: "FX-2", Serial: serial, Reason: "FICTIONAL checked on board");
        var confirmed = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{pending.Id}/confirm", confirm, confirmKey))).Draft;
        Assert.Equal((PhotoNameplatePolicy.Confirmed, (Guid?)actor, (Guid?)matching, "MODEL,SERIAL", (long?)2), (confirmed.State, confirmed.DecidedBy, confirmed.AssetId, confirmed.AppliedFields, confirmed.AssetRevision));
        Assert.Empty(confirmed.Candidates);
        await using (var db = Db())
        {
            var asset = await db.Assets.AsNoTracking().SingleAsync(a => a.Id == matching, Ct);
            Assert.Equal(("FICTIONAL Maker", "FX-2", serial, 2L, "UserDeclaredUnverified"), (asset.Maker, asset.Model, asset.SerialNumber, asset.Revision, asset.Provenance));
            Assert.Equal(1, await db.AssetRevisions.CountAsync(r => r.AssetId == matching && r.Revision == 2, Ct));
        }
        // Replay of the same key: the committed outcome, no second revision. A decided draft takes no further decision.
        Assert.Equal(matching, (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{pending.Id}/confirm", confirm, confirmKey))).Draft.AssetId);
        await PmsCode(await Send(client, $"{NameplateDrafts}/{pending.Id}/reject", new PhotoNameplateRejectCommand(confirmed.Version, "FICTIONAL")), HttpStatusCode.Conflict, PhotoReadingPolicy.DraftDecided);
        await using (var db = Db()) Assert.Equal(2L, (await db.Assets.AsNoTracking().SingleAsync(a => a.Id == matching, Ct)).Revision);

        // No plate in the photo: no values, no candidates; the person may still link the photo to equipment without typing anything.
        reader.Answer = """{"status":"NOT_PRESENT","maker":null,"model":null,"serial":null,"confidence":0.3}""";
        var second = (await PmsOk<PhotoNameplateOutcome>(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), file)))).Draft;
        second = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{second.Id}/read", new PhotoNameplateReadCommand(second.Version)))).Draft;
        Assert.Equal((PhotoNameplatePolicy.NotFound, (string?)null), (second.State, second.SuggestedSerial)); Assert.Empty(second.Candidates);
        uint otherVersion; await using (var db = Db()) otherVersion = (await db.Assets.AsNoTracking().SingleAsync(a => a.Id == other, Ct)).Version;
        var linked = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{second.Id}/confirm", new PhotoNameplateConfirmCommand(second.Version, other, otherVersion)))).Draft;
        Assert.Equal(("", (long?)1), (linked.AppliedFields, linked.AssetRevision));
        await using (var db = Db()) Assert.Equal(1L, (await db.Assets.AsNoTracking().SingleAsync(a => a.Id == other, Ct)).Revision);

        // An answer outside the schema (here: a safety judgement) keeps no value: FAILED. A rejection needs a reason.
        reader.Answer = $$"""{"status":"READ","maker":null,"model":null,"serial":"{{serial}}","confidence":0.9,"safe":true}""";
        var third = (await PmsOk<PhotoNameplateOutcome>(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), file)))).Draft;
        third = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{third.Id}/read", new PhotoNameplateReadCommand(third.Version)))).Draft;
        Assert.Equal((PhotoNameplatePolicy.Failed, PhotoReadingPolicy.OutputInvalid, (string?)null), (third.State, third.FailureCode, third.SuggestedSerial));
        await PmsCode(await Send(client, $"{NameplateDrafts}/{third.Id}/reject", new PhotoNameplateRejectCommand(third.Version, " ")), HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(PhotoNameplatePolicy.Rejected,
            (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{third.Id}/reject", new PhotoNameplateRejectCommand(third.Version, "FICTIONAL wrong photo")))).Draft.State);

        // Closed audit codes only; never a plate value, the person's reason or the answer.
        await using (var db = Db())
        {
            var sent = await db.Set<SecurityEvent>().Where(e => e.Action == "PhotoNameplateSend").Select(e => e.Result).ToArrayAsync(Ct);
            Assert.True(sent.Count(r => r == PhotoNameplatePolicy.Sent(CopilotPolicy.TestExtract)) >= 3);
            var drafts = await db.AuditEvents.Where(e => e.EntityType == "PhotoNameplateDraft").Select(e => e.ChangeSummary).ToArrayAsync(Ct);
            Assert.NotEmpty(drafts);
            Assert.DoesNotContain(drafts, s => s != null && (s.Contains(serial) || s.Contains("FICTIONAL") || s.Contains("FX-2")));
        }
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Category", "Integration")]
    [Trait("Requirement", "RAD-007")]
    public async Task Asking_for_a_nameplate_needs_the_ai_right_and_deciding_is_human_with_the_equipment_write_right()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-photo-nameplate-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var peer = new ScanPeer("stream: OK\0", repeat: true);
        var reader = new PlateReader("""{"status":"UNREADABLE","maker":null,"model":null,"serial":null,"confidence":null}""");
        await using var host = FileHost(root, peer.Port).WithWebHostBuilder(b =>
        {
            b.ConfigureAppConfiguration((_, x) => x.AddInMemoryCollection([new("Copilot:Enabled", "true"), new("Copilot:Provider", CopilotPolicy.TestExtract)]));
            b.ConfigureServices(s => s.AddSingleton<ICopilotProvider>(reader));
        });
        using var client = Client(host); PmsActor(host.Services, Guid.NewGuid(), NameplatePhotoPermissions); await Token(client);
        var file = await PhotoFile(client);
        var (matching, _, _) = await NameplateAssets("FIC" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant());
        await PmsOk<AiSettingsDto>(await Send(client, "ai-settings", new AiSettingCommand(false, null, null, true), update: true));
        var draft = (await PmsOk<PhotoNameplateOutcome>(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), file)))).Draft;
        // An outage is not an answer: 503 and the draft stays PENDING.
        reader.Down = true;
        await PmsCode(await Send(client, $"{NameplateDrafts}/{draft.Id}/read", new PhotoNameplateReadCommand(draft.Version)), HttpStatusCode.ServiceUnavailable, PhotoReadingPolicy.VisionUnavailable);
        Assert.Equal(PhotoNameplatePolicy.Pending, (await PmsOk<PhotoNameplateOutcome>(await client.GetAsync($"/api/v1/{NameplateDrafts}/{draft.Id}", Ct))).Draft.State);
        reader.Down = false;
        draft = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{draft.Id}/read", new PhotoNameplateReadCommand(draft.Version)))).Draft;
        Assert.Equal((PhotoNameplatePolicy.Unreadable, (string?)null), (draft.State, draft.SuggestedMaker));
        var other = (await PmsOk<PhotoNameplateOutcome>(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), file)))).Draft;

        // Without the assistant right the service cannot be asked, but the person can still link the photo and type the plate values.
        PmsActorWithout(host.Services, Guid.NewGuid(), CopilotPolicy.ReadPermission, [.. NameplatePhotoPermissions.Where(p => p != CopilotPolicy.ReadPermission)]); await Token(client);
        await PmsCode(await Send(client, NameplateDrafts, new PhotoNameplateCreateCommand(Guid.NewGuid(), file)), HttpStatusCode.Forbidden, "permission_denied");
        await PmsCode(await Send(client, $"{NameplateDrafts}/{other.Id}/read", new PhotoNameplateReadCommand(other.Version)), HttpStatusCode.Forbidden, "permission_denied");
        var page = await PmsOk<PhotoNameplatePage>(await client.GetAsync("/api/v1/" + NameplateDrafts, Ct));
        Assert.False(page.CanRequest); Assert.True(page.CanDecide);
        uint version; await using (var db = Db()) version = (await db.Assets.AsNoTracking().SingleAsync(a => a.Id == matching, Ct)).Version;
        var typed = (await PmsOk<PhotoNameplateOutcome>(await Send(client, $"{NameplateDrafts}/{draft.Id}/confirm", new PhotoNameplateConfirmCommand(draft.Version, matching, version, Serial: "FIC-TYPED-1")))).Draft;
        Assert.Equal((PhotoNameplatePolicy.Confirmed, "SERIAL"), (typed.State, typed.AppliedFields));

        // An AI principal never decides.
        PmsActorOfKind(host.Services, Guid.NewGuid(), "AI", NameplatePhotoPermissions); await Token(client);
        var machine = await PmsOk<PhotoNameplatePage>(await client.GetAsync("/api/v1/" + NameplateDrafts, Ct));
        Assert.False(machine.CanRequest); Assert.False(machine.CanDecide);
        await PmsCode(await Send(client, $"{NameplateDrafts}/{other.Id}/reject", new PhotoNameplateRejectCommand(other.Version, "FICTIONAL")), HttpStatusCode.Forbidden, "human_actor_required");

        // Without the equipment write right nothing can be decided; without the read right nothing is listed.
        PmsActorWithout(host.Services, Guid.NewGuid(), "equipment.write", [.. NameplatePhotoPermissions.Where(p => p != "equipment.write")]); await Token(client);
        await PmsCode(await Send(client, $"{NameplateDrafts}/{other.Id}/reject", new PhotoNameplateRejectCommand(other.Version, "FICTIONAL")), HttpStatusCode.Forbidden, "permission_denied");
        PmsActorWithout(host.Services, Guid.NewGuid(), "equipment.read", [.. NameplatePhotoPermissions.Where(p => p != "equipment.read")]); await Token(client);
        await PmsCode(await client.GetAsync("/api/v1/" + NameplateDrafts, Ct), HttpStatusCode.Forbidden, "permission_denied");
        Directory.Delete(root, true);
    }
}
