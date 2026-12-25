using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// PS-VDR-AN-01 phases 2-3 (G22), opened by the product owner on 23.12.2026; no expert sign-off is implied. Real host, antiforgery, owned
// PostgreSQL. Every export, digest, person and time is FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly VdrPolicy.SettingContent VdrAllOn = new(true, true, false, "FICTIONAL-CONSENT-1");
    private const string VdrCsv = "channel,seq,source_time,value,text,unit,quality\nSOG,1,2026-12-15T10:14:18Z,0,,kn,MEASURED\nHEADING,1,2026-12-15T10:14:18Z,,,deg,MISSING\n" +
        "ENGINE_ORDER,1,2026-12-15T10:14:19Z,,FULL AHEAD,,MEASURED\nBRIDGE_AUDIO,1,2026-12-15T10:14:19Z,,FICTIONAL spoken words,,MEASURED\n";

    // Proposed by one person, approved by another; returns the approved revision.
    private async Task<VdrSettingRevisionDto> VdrEnable(HttpClient c, IServiceProvider services, VdrPolicy.SettingContent content)
    {
        await VdrAs(c, services, Guid.NewGuid(), VdrPolicy.SettingDraftPermission, VdrPolicy.TimelineRead);
        var now = await c.GetFromJsonAsync<VdrSettingsDto>("/api/v1/vdr/settings", Ct);
        var proposed = await RiskOk<VdrSettingRevisionDto>(await Send(c, "vdr/settings", new VdrSettingProposeCommand(Guid.NewGuid(), now!.Approved?.Version, content, VdrWhy)));
        await VdrAs(c, services, Guid.NewGuid(), VdrPolicy.SettingApprovePermission, VdrPolicy.TimelineRead);
        return await RiskOk<VdrSettingRevisionDto>(await Send(c, $"vdr/settings/{proposed.Id}/decision", new VdrSettingDecisionCommand(proposed.Version, proposed.Hash, OfflinePolicySettingsPolicy.Approve, VdrWhy)));
    }
    private static VdrIntakeCommand VdrIntakeCmd(Guid device, string csv, string? declared = null) =>
        new(Guid.NewGuid(), device, declared ?? Sha(csv), null, Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)), "FICTIONAL onboard export /vdr/auto/1");

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public async Task Vdr_automation_setting_is_off_until_a_second_person_approves_it()
    {
        await using var host = Host(); using var c = Client(host);
        Guid maker = Guid.NewGuid(), checker = Guid.NewGuid();
        // Default: nothing approved, everything off; a reader without a setting right cannot propose.
        await VdrAs(c, host.Services, Guid.NewGuid(), VdrPolicy.TimelineRead);
        var empty = (await c.GetFromJsonAsync<VdrSettingsDto>("/api/v1/vdr/settings", Ct))!;
        Assert.Equal(VdrPolicy.SettingDefault, empty.Effective); Assert.Null(empty.Approved); Assert.False(empty.CanPropose);
        await VdrCode(await Send(c, "vdr/settings", new VdrSettingProposeCommand(Guid.NewGuid(), null, VdrAllOn, VdrWhy)), HttpStatusCode.Forbidden, "permission_denied");
        // Intake on without a share consent reference is refused.
        await VdrAs(c, host.Services, maker, VdrPolicy.SettingDraftPermission, VdrPolicy.SettingApprovePermission);
        await VdrCode(await Send(c, "vdr/settings", new VdrSettingProposeCommand(Guid.NewGuid(), null, VdrAllOn with { IntakeConsentRef = null }, VdrWhy)), HttpStatusCode.BadRequest, "share_consent_required");
        var proposed = await RiskOk<VdrSettingRevisionDto>(await Send(c, "vdr/settings", new VdrSettingProposeCommand(Guid.NewGuid(), null, VdrAllOn, VdrWhy)));
        Assert.Equal((OfflinePolicySettingsPolicy.Proposed, false, "separation_of_duties"), (proposed.State, proposed.CanApprove, proposed.ApproveBlockedReason));
        Assert.Equal(VdrPolicy.SettingDefault, (await c.GetFromJsonAsync<VdrSettingsDto>("/api/v1/vdr/settings", Ct))!.Effective);
        await VdrCode(await Send(c, "vdr/settings", new VdrSettingProposeCommand(Guid.NewGuid(), null, VdrAllOn, VdrWhy)), HttpStatusCode.Conflict, "pending_change_exists");
        // The proposer cannot approve; nor can a machine actor.
        await VdrCode(await Send(c, $"vdr/settings/{proposed.Id}/decision", new VdrSettingDecisionCommand(proposed.Version, proposed.Hash, OfflinePolicySettingsPolicy.Approve, VdrWhy)), HttpStatusCode.Forbidden, "separation_of_duties");
        await VdrAs(c, host.Services, checker, VdrPolicy.SettingApprovePermission);
        await VdrCode(await Send(c, $"vdr/settings/{proposed.Id}/decision", new VdrSettingDecisionCommand(proposed.Version, new string('0', 64), OfflinePolicySettingsPolicy.Approve, VdrWhy)), HttpStatusCode.Conflict, "version_conflict");
        var approved = await RiskOk<VdrSettingRevisionDto>(await Send(c, $"vdr/settings/{proposed.Id}/decision", new VdrSettingDecisionCommand(proposed.Version, proposed.Hash, OfflinePolicySettingsPolicy.Approve, VdrWhy)));
        Assert.Equal(OfflinePolicySettingsPolicy.Approved, approved.State);
        var on = (await c.GetFromJsonAsync<VdrSettingsDto>("/api/v1/vdr/settings", Ct))!;
        Assert.Equal(VdrAllOn, on.Effective); Assert.Equal(approved.Id, on.Approved!.Id);
        // A later approved revision supersedes it; the case view follows the approved content.
        var off = await VdrEnable(c, host.Services, VdrPolicy.SettingDefault);
        await using (var db = Db())
        {
            Assert.Equal(OfflinePolicySettingsPolicy.Superseded, (await db.VdrSettings.SingleAsync(s => s.Id == approved.Id, Ct)).State);
            Assert.Equal(1, await db.VdrSettings.CountAsync(s => s.State == OfflinePolicySettingsPolicy.Approved, Ct));
            var events = await db.AuditEvents.Where(e => e.ResourceId == proposed.Id || e.ResourceId == off.Id).ToArrayAsync(Ct);
            Assert.NotEmpty(events); Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(events));
        }
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public async Task Automatic_intake_is_read_only_checked_scanned_once_and_stays_unreviewed_until_another_person_decides()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-vdr-intake-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var peer = new ScanPeer("stream: OK\0", repeat: true); await using var host = FileHost(root, peer.Port); using var c = Client(host);
            var device = (await VdrDevice(c, host.Services)).Device!; var caseId = await VdrCase(); Guid uploader = Guid.NewGuid(), reviewer = Guid.NewGuid();
            await VdrAs(c, host.Services, uploader, VdrAll);
            // Default off: nothing is taken.
            await VdrCode(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, VdrCsv)), HttpStatusCode.UnprocessableEntity, "vdr_intake_disabled");
            await VdrEnable(c, host.Services, VdrAllOn);
            await VdrAs(c, host.Services, uploader, VdrAll);
            var taken = await RiskOk<VdrIntakeDto>(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, VdrCsv)));
            // Audio is never kept; HEADING is MISSING, not zero.
            Assert.Equal((VdrPolicy.IntakeUnreviewed, 3, 1, false), (taken.State, taken.SampleCount, taken.ExcludedCount, taken.CanDecide));
            // The same bytes again are refused; a differing declared digest is quarantined and makes no package.
            await VdrCode(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, VdrCsv)), HttpStatusCode.Conflict, "intake_duplicate");
            var bad = await RiskOk<VdrIntakeDto>(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, VdrCsv + "SOG,2,2026-12-15T10:14:20Z,1,,kn,MEASURED\n", Sha("FICTIONAL other"))));
            Assert.Equal((VdrPolicy.IntakeQuarantined, "HASH_MISMATCH", (Guid?)null), (bad.State, bad.ErrorCode, bad.PackageId));
            await VdrCode(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, "not,a,vdr,export\n")), HttpStatusCode.UnprocessableEntity, "intake_format_invalid");
            // The timeline carries the mark; the case view says it is on.
            var line = await VdrGet<VdrTimelineDto>(c, $"timeline?caseId={caseId}&fromUtc=2026-12-15T10:14:00Z&toUtc=2026-12-15T10:15:00Z");
            Assert.All(line.Items.Where(i => i.Kind == "SAMPLE"), i => Assert.Equal(VdrPolicy.IntakeUnreviewed, i.Intake));
            Assert.Equal(0m, line.Items.Single(i => i.Channel == "SOG").Value); Assert.Null(line.Items.Single(i => i.Channel == "HEADING").Value);
            var view = await VdrGet<VdrCaseDto>(c, $"cases/{caseId}");
            Assert.True(view.AutomaticIntake); Assert.Equal(2, view.Intakes.Length);
            // The uploader cannot accept their own intake; another person can, once.
            await VdrCode(await Send(c, Vdr($"intakes/{taken.Id}/decision"), new VdrIntakeDecisionCommand(taken.Version, VdrPolicy.IntakeAccept, null)), HttpStatusCode.Forbidden, "separation_of_duties");
            await VdrAs(c, host.Services, reviewer, VdrAll);
            await VdrCode(await Send(c, Vdr($"intakes/{taken.Id}/decision"), new VdrIntakeDecisionCommand(taken.Version, VdrPolicy.IntakeReject, null)), HttpStatusCode.BadRequest, "invalid_request");
            var reviewed = await RiskOk<VdrIntakeDto>(await Send(c, Vdr($"intakes/{taken.Id}/decision"), new VdrIntakeDecisionCommand(taken.Version, VdrPolicy.IntakeAccept, null)));
            Assert.Equal(VdrPolicy.IntakeReviewed, reviewed.State);
            await VdrCode(await Send(c, Vdr($"intakes/{bad.Id}/decision"), new VdrIntakeDecisionCommand(bad.Version, VdrPolicy.IntakeAccept, null)), HttpStatusCode.Conflict, "invalid_state");
            // QA VDR-PHASE23: a rejected intake's package is never copied by hand into the review path.
            await VdrAs(c, host.Services, uploader, VdrAll);
            var other = await RiskOk<VdrIntakeDto>(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, VdrCsv + "SOG,9,2026-12-15T10:14:30Z,2,,kn,MEASURED\n")));
            await VdrCode(await Send(c, Vdr($"packages/{other.PackageId}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG"], "FICTIONAL-CONSENT")), HttpStatusCode.UnprocessableEntity, "intake_not_reviewed");
            await VdrAs(c, host.Services, reviewer, VdrAll);
            await RiskOk<VdrIntakeDto>(await Send(c, Vdr($"intakes/{other.Id}/decision"), new VdrIntakeDecisionCommand(other.Version, VdrPolicy.IntakeReject, "FICTIONAL export of another voyage")));
            await VdrCode(await Send(c, Vdr($"packages/{other.PackageId}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG"], "FICTIONAL-CONSENT")), HttpStatusCode.UnprocessableEntity, "intake_not_reviewed");
            Assert.Equal(VdrPolicy.IntakeRejected, (await VdrGet<VdrCaseDto>(c, $"cases/{caseId}")).Packages.Single(p => p.Id == other.PackageId).Intake);
            var queue = (await c.GetFromJsonAsync<VdrIntakeListDto>("/api/v1/vdr/intakes", Ct))!;
            Assert.True(queue.AutomaticIntake); Assert.Contains(queue.Items, i => i.Id == taken.Id && i.State == VdrPolicy.IntakeReviewed);
            await using var db = Db();
            var package = await db.VdrSourcePackages.SingleAsync(p => p.Id == taken.PackageId, Ct);
            Assert.Equal((VdrPolicy.ReadyForReview, VdrPolicy.Audio), (package.State, package.ContentClass));
            Assert.DoesNotContain(await db.VdrTimelineSamples.Where(s => s.CopyId == taken.CopyId).Select(s => s.ValueText).ToArrayAsync(Ct), t => t != null && t.Contains("spoken"));
            var events = await db.AuditEvents.Where(e => e.ResourceId == taken.Id || e.ResourceId == bad.Id).ToArrayAsync(Ct);
            Assert.NotEmpty(events); Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(events));
        }
        finally { Directory.Delete(root, true); }
    }

    // Answers a VDR summary by quoting the first record; Cut makes the service stop at its length limit.
    private sealed class VdrCopilot(bool cut = false) : ICopilotProvider
    {
        public List<CopilotPolicy.Record[]> Sent { get; } = [];
        public string Name => CopilotPolicy.TestExtract;
        public Task<CopilotReply> Answer(string question, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new InvalidOperationException();
        public Task<CopilotChatReply> Chat(IReadOnlyList<CopilotChat.Turn> turns, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct) => throw new InvalidOperationException();
        public Task<CopilotChatReply> Summarize(string instructions, string request, IReadOnlyList<CopilotPolicy.Record> records, string? model, CancellationToken ct)
        {
            Sent.Add([.. records]);
            return Task.FromResult(new CopilotChatReply(false, cut, "FICTIONAL draft of " + records.Count + " records", records.Count == 0 ? [] : [new(0, records[0].Text)]));
        }
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public async Task Ai_summary_is_a_labelled_draft_of_the_timeline_only_withholds_statements_and_changes_nothing()
    {
        var service = new VdrCopilot();
        await using var host = CopilotHost(Host(), service);
        using var c = Client(host);
        var caseId = await VdrCase(); var reader = Guid.NewGuid();
        await VdrAs(c, host.Services, reader, VdrAll);
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.MasterStatement, null, "2026-12-15T10:14:26Z", VdrPolicy.Approximate, "FICTIONAL Ahmet Yilmaz said the line parted", null, null, null)));
        var path = Vdr($"cases/{caseId}/ai-summary");
        // Off by default.
        await VdrCode(await Send(c, path, new VdrAiSummaryCommand("tr"), ""), HttpStatusCode.UnprocessableEntity, "vdr_ai_disabled");
        await VdrEnable(c, host.Services, VdrAllOn with { AiObservationText = true });
        await VdrAs(c, host.Services, reader, VdrAll);
        // The company's assistant consent switch closes it too.
        await using (var db = Db()) { db.TenantAiSettings.Add(new() { TenantId = SeedVessel.TenantId, TranslationEnabled = false, ChatEnabled = false, UpdatedBy = Guid.NewGuid(), UpdatedAt = DateTimeOffset.UtcNow, Revision = 1 }); await db.SaveChangesAsync(Ct); }
        await VdrCode(await Send(c, path, new VdrAiSummaryCommand("tr"), ""), HttpStatusCode.UnprocessableEntity, AiTranslationPolicy.ChatDisabled);
        await using (var db = Db()) { var s = await db.TenantAiSettings.SingleAsync(Ct); s.ChatEnabled = true; s.Revision = 2; s.UpdatedAt = DateTimeOffset.UtcNow; await db.SaveChangesAsync(Ct); }
        var before = await VdrGet<VdrCaseDto>(c, $"cases/{caseId}");
        VdrAiSummaryDto draft;
        using (var r = await Send(c, path, new VdrAiSummaryCommand("tr"), "")) { Assert.Equal(HttpStatusCode.OK, r.StatusCode); draft = (await r.Content.ReadFromJsonAsync<VdrAiSummaryDto>(Ct))!; }
        Assert.Equal((CopilotChat.Answer, VdrPolicy.AiLabel, false), (draft.Status, draft.Label, draft.ObservationTextSent));
        // A master statement is personal: listed with its time, never its words; no name leaves the server.
        var sent = Assert.Single(service.Sent); Assert.DoesNotContain(sent, r => r.Text.Contains("Ahmet") || r.Text.Contains("line parted"));
        Assert.True(draft.RowsWithheld >= 1); Assert.Equal("ENTRY", Assert.Single(draft.Citations).Kind);
        // Nothing changes on the case.
        var after = await VdrGet<VdrCaseDto>(c, $"cases/{caseId}");
        Assert.Equal(before.Reviews.Length, after.Reviews.Length); Assert.Equal(before.Entries.Length, after.Entries.Length);
        await using (var db = Db())
        {
            var events = await db.Set<SecurityEvent>().Where(e => e.Action == "VdrAiSummary" || e.Action == "VdrAiSend").Select(e => e.Action + ":" + e.Result).ToArrayAsync(Ct);
            Assert.Contains("VdrAiSummary:Attempted", events); Assert.Contains("VdrAiSummary:Success", events);
            Assert.Contains("VdrAiSend:" + CopilotPolicy.Sent(CopilotPolicy.TestExtract, VdrPolicy.AiTimelineGroup), events);
            Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.Set<SecurityEvent>().Where(e => e.Action == "VdrAiSummary" || e.Action == "VdrAiSend").ToArrayAsync(Ct)));
        }
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public async Task Ai_summary_cut_by_the_length_limit_is_incomplete_and_a_reader_without_timeline_right_is_refused()
    {
        var service = new VdrCopilot(cut: true);
        await using var host = CopilotHost(Host(), service);
        using var c = Client(host);
        var caseId = await VdrCase();
        await VdrEnable(c, host.Services, VdrAllOn with { AiObservationText = true });
        await VdrAs(c, host.Services, Guid.NewGuid(), VdrAll);
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.OtherSource, null, "2026-12-15T10:12:00Z", VdrPolicy.Exact, "FICTIONAL Mehmet Demir on +90 532 000 00 00 reported the line parted", null, null, null)));
        using (var r = await Send(c, Vdr($"cases/{caseId}/ai-summary"), new VdrAiSummaryCommand("en"), ""))
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var cut = (await r.Content.ReadFromJsonAsync<VdrAiSummaryDto>(Ct))!;
            Assert.Equal((CopilotChat.Incomplete, "CUT", true), (cut.Status, cut.IncompleteReason, cut.ObservationTextSent));
        }
        // Observation text of a non-personal source leaves only after minimisation.
        var text = Assert.Single(Assert.Single(service.Sent)).Text;
        Assert.Contains("line parted", text); Assert.DoesNotContain("Mehmet", text); Assert.DoesNotContain("532", text);
        await VdrAs(c, host.Services, Guid.NewGuid(), SafetyEventPolicy.ReadPermission, VdrPolicy.ProfileRead);
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/ai-summary"), new VdrAiSummaryCommand("en"), ""), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G22")]
    public async Task Ai_summary_never_sends_free_text_of_an_unreviewed_intake()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-vdr-ai-intake-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var service = new VdrCopilot();
            using var peer = new ScanPeer("stream: OK\0", repeat: true); await using var host = CopilotHost(FileHost(root, peer.Port), service); using var c = Client(host);
            var device = (await VdrDevice(c, host.Services)).Device!; var caseId = await VdrCase();
            await VdrEnable(c, host.Services, VdrAllOn with { AiObservationText = true });
            await VdrAs(c, host.Services, Guid.NewGuid(), VdrAll);
            await RiskOk<VdrIntakeDto>(await Send(c, Vdr($"cases/{caseId}/intakes"), VdrIntakeCmd(device.Id, VdrCsv.Replace("FULL AHEAD", "Ahmet Yilmaz ordered"))));
            VdrAiSummaryDto draft;
            using (var r = await Send(c, Vdr($"cases/{caseId}/ai-summary"), new VdrAiSummaryCommand("en"), "")) { Assert.Equal(HttpStatusCode.OK, r.StatusCode); draft = (await r.Content.ReadFromJsonAsync<VdrAiSummaryDto>(Ct))!; }
            var sent = string.Join('\n', Assert.Single(service.Sent).Select(x => x.Text));
            Assert.DoesNotContain("Ahmet", sent); Assert.Contains("[text withheld]", sent); Assert.Contains("automatic intake, not reviewed", sent);
            Assert.True(draft.UnreviewedIncluded); Assert.False(draft.Partial); Assert.True(draft.RowsWithheld >= 1); Assert.False(draft.ObservationTextSent);
        }
        finally { Directory.Delete(root, true); }
    }
}
