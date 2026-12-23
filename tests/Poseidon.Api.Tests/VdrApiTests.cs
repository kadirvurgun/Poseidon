using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// PS-VDR-AN-01 Phase 1 acceptance (test-po/5, T01-T23 where software-testable). Real host, antiforgery and owned PostgreSQL. Every case, package,
// digest, person and time is FICTIONAL; no recording content exists.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] VdrAll = [SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReviewPermission, SafetyEventPolicy.InvestigatePermission, "mode.tug", "mode.cross", "tug.read", .. VdrPolicy.Permissions];
    private static readonly string[] VdrMaster = [SafetyEventPolicy.ReadPermission, VdrPolicy.ProfileRead, VdrPolicy.TaskOpen, VdrPolicy.TaskReport, VdrPolicy.TimelineRead];
    private const string VdrWhy = "FICTIONAL reason for the test";

    private void VdrActor(IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => !p.StartsWith("hse.", StringComparison.Ordinal) && !p.StartsWith("vdr.", StringComparison.Ordinal) && p is not ("mode.tug" or "mode.cross" or "tug.read")), .. permissions] };
    }
    private async Task VdrAs(HttpClient c, IServiceProvider services, Guid actor, params string[] permissions) { VdrActor(services, actor, permissions); await Token(c); }
    private string Vdr(string path, Guid? vessel = null) => "vdr/" + path + (path.Contains('?') ? "&" : "?") + "vesselId=" + (vessel ?? SeedVessel.Id);
    private async Task<T> VdrGet<T>(HttpClient c, string path) => (await c.GetFromJsonAsync<T>("/api/v1/" + Vdr(path), Ct))!;
    private async Task VdrCode(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response) { Assert.Equal(status, response.StatusCode); Assert.Contains($"\"{code}\"", await response.Content.ReadAsStringAsync(Ct)); }
    }
    private async Task<Guid> VdrCase(string mode = SafetyEventPolicy.Named)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow; var id = Guid.NewGuid();
        db.SafetyEvents.Add(new() { TenantId = SeedVessel.TenantId, VesselId = SeedVessel.Id, Id = id, EventNo = "RK-SYNTH-" + id.ToString("N")[..8].ToUpperInvariant(), State = SafetyEventPolicy.Submitted,
            ReportingMode = mode, Category = "NEAR_MISS", Hash = new string('a', 64), ReportedBy = mode == SafetyEventPolicy.Named ? Guid.NewGuid() : null, CreatedAt = now, SavedAt = now, SubmittedAt = now });
        await db.SaveChangesAsync(Ct); return id;
    }
    private static VdrDeviceCommand VdrDeviceCmd(uint? version, string status = VdrPolicy.Vdr) => status is VdrPolicy.Vdr or VdrPolicy.SVdr
        ? new(version, status, null, null, null, "FICTIONAL maker", "FICTIONAL VR-1", "FICT-001", new DateOnly(2020, 5, 1), VdrPolicy.SyntheticCsv, "1",
            [new("SOG", VdrPolicy.ChannelPresent), new("HEADING", VdrPolicy.ChannelPresent), new("ENGINE_ORDER", VdrPolicy.ChannelPresent), new("RUDDER_FEEDBACK", VdrPolicy.ChannelUnverified), new("STW", VdrPolicy.ChannelAbsent)], null)
        : new(version, status, "FICTIONAL explanation of the status", new DateOnly(2026, 12, 1), null, null, null, null, null, null, null, [], null);
    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    private async Task<VdrDeviceViewDto> VdrDevice(HttpClient c, IServiceProvider services)
    {
        await VdrAs(c, services, Guid.NewGuid(), VdrAll);
        var view = await VdrGet<VdrDeviceViewDto>(c, "device");
        return await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(view.Device?.Version)));
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G01")] // T09, T10, T01
    public async Task Device_profile_never_turns_no_device_into_exemption_and_keeps_one_open_test_task()
    {
        await using var host = Host(); using var c = Client(host);
        var technical = Guid.NewGuid(); await VdrAs(c, host.Services, technical, VdrAll);
        var before = await VdrGet<VdrDeviceViewDto>(c, "device");
        // T09: "no device" on a vessel without an applicability decision stays REVIEW_REQUIRED; no exemption appears.
        var none = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(before.Device?.Version, VdrPolicy.NoDevice)));
        Assert.Equal((VdrPolicy.NoDevice, VdrPolicy.ReviewRequired), (none.Device!.DeviceStatus, none.Device.Applicability));
        await VdrCode(await Send(c, Vdr("device/applicability"), new VdrApplicabilityCommand(none.Device.Version, VdrPolicy.Exempted, "FICTIONAL reasoned basis text", null)), HttpStatusCode.UnprocessableEntity, "exemption_document_required");
        // The person who described the device does not decide its applicability.
        await VdrCode(await Send(c, Vdr("device/applicability"), new VdrApplicabilityCommand(none.Device.Version, VdrPolicy.OutOfScope, "FICTIONAL reasoned basis text", null)), HttpStatusCode.Forbidden, "separation_of_duties");
        var present = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(none.Device.Version)));
        Assert.Empty(present.Device!.Missing); Assert.True(present.Device.AutomaticReading); Assert.Equal("DUE_DATE_UNKNOWN", present.TestDueState);
        // A second person decides applicability with a reasoned basis; the decision carries its decider and keeps the device revision chain.
        var assessor = Guid.NewGuid(); await VdrAs(c, host.Services, assessor, VdrAll);
        var assessed = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device/applicability"), new VdrApplicabilityCommand(present.Device.Version, VdrPolicy.Required, "FICTIONAL reasoned basis text", null)));
        Assert.Equal((VdrPolicy.Required, (Guid?)assessor, present.Device.Revision + 1), (assessed.Device!.Applicability, assessed.Device.ApplicabilityBy, assessed.Device.Revision));
        await VdrAs(c, host.Services, technical, VdrAll);
        // T10: one open annual test task per device.
        var period = DateTime.UtcNow.Year.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var planned = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device/test-tasks"), new VdrTestTaskCommand(Guid.NewGuid(), period, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)))));
        Assert.Equal("DUE_SOON", planned.TestDueState);
        await VdrCode(await Send(c, Vdr("device/test-tasks"), new VdrTestTaskCommand(Guid.NewGuid(), period, null)), HttpStatusCode.Conflict, "test_task_open");
        // T01: a future test date is refused; a test without certificate is MISSING, never valid; a failed test asks for technical review.
        await VdrCode(await Send(c, Vdr("device/tests"), new VdrTestCommand(Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)), VdrPolicy.TestPassed, "FICTIONAL org", null, null, null)), HttpStatusCode.UnprocessableEntity, "test_date_in_future");
        var failed = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device/tests"), new VdrTestCommand(Guid.NewGuid(), DateOnly.FromDateTime(DateTime.UtcNow), VdrPolicy.TestFailed, "FICTIONAL org", null, null, null)));
        Assert.Equal((VdrPolicy.CertificateMissing, true), (failed.Tests[0].CertificateState, failed.Tests[0].TechnicalReviewRequired));
        Assert.Null(failed.OpenTestTask);
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G03")] // T02, T11, T12
    public async Task Preservation_task_waits_for_independent_confirmation_and_keeps_an_unpreserved_gap()
    {
        await using var host = Host(); using var c = Client(host);
        var device = (await VdrDevice(c, host.Services)).Device!; var caseId = await VdrCase();
        Guid master = Guid.NewGuid(), verifier = Guid.NewGuid(), dpa = Guid.NewGuid();
        await VdrAs(c, host.Services, master, [.. VdrMaster, VdrPolicy.TaskVerify]);
        // T02: without a company rule the task starts in ASSESSMENT; one open task per case and source.
        var opened = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/tasks"), new VdrTaskOpenCommand(Guid.NewGuid(), device.Id, null, VdrWhy, null, null)));
        var task = Assert.Single(opened.Tasks); Assert.Equal(VdrPolicy.Assessment, task.State);
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/tasks"), new VdrTaskOpenCommand(Guid.NewGuid(), device.Id, null, VdrWhy, null, null)), HttpStatusCode.Conflict, "task_open");
        var waiting = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.ConfirmNeed, null, null, null, null, null)));
        task = waiting.Tasks[0]; Assert.Equal(VdrPolicy.Awaiting, task.State);
        // A report names when (with zone), how and the evidence.
        using (var incomplete = await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.Report, null, null, null, null, null)))
        { Assert.Equal(HttpStatusCode.UnprocessableEntity, incomplete.StatusCode); var body = await incomplete.Content.ReadAsStringAsync(Ct); Assert.Contains("occurred_at", body); Assert.Contains("evidence_ref", body); }
        var occurred = DateTimeOffset.UtcNow.AddMinutes(-30).ToOffset(TimeSpan.FromHours(3)).ToString("yyyy-MM-ddTHH:mm:sszzz", System.Globalization.CultureInfo.InvariantCulture);
        var reported = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.Report, occurred, "MANUFACTURER_SAVE_FUNCTION", "FICTIONAL-EV-1", null, null)));
        task = reported.Tasks[0]; Assert.Equal(VdrPolicy.Reported, task.State); Assert.DoesNotContain(VdrPolicy.Verify, task.Allowed);
        // T11: the same person, with a second (verifier) role, cannot verify his own report.
        await VdrCode(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.Verify, null, null, null, null, null)), HttpStatusCode.Forbidden, "separation_of_duties");
        await VdrAs(c, host.Services, verifier, [SafetyEventPolicy.ReadPermission, VdrPolicy.TaskVerify]);
        var returned = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.Return, null, null, null, VdrWhy, null)));
        task = returned.Tasks[0]; Assert.Equal(VdrPolicy.Awaiting, task.State);
        // T12: not preserved needs a reason and an alternative source; the DPA reviews it once; a new attempt keeps the old outcome.
        await VdrAs(c, host.Services, master, VdrMaster);
        await VdrCode(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.DeclareNotPreserved, null, null, null, VdrWhy, null)), HttpStatusCode.UnprocessableEntity, "statement_incomplete");
        var gap = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.DeclareNotPreserved, null, null, null, VdrWhy, "FICTIONAL ECDIS log request")));
        task = gap.Tasks[0]; Assert.Equal(VdrPolicy.NotPreserved, task.State);
        await VdrAs(c, host.Services, dpa, [SafetyEventPolicy.ReadPermission, VdrPolicy.ExceptionReviewPermission, VdrPolicy.DashboardRead]);
        var reviewed = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.ExceptionReview, null, null, null, VdrWhy, null)));
        Assert.True(reviewed.Tasks[0].ExceptionReviewed); Assert.Equal(VdrPolicy.NotPreserved, reviewed.Tasks[0].State);
        await VdrAs(c, host.Services, master, VdrMaster);
        var again = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/tasks"), new VdrTaskOpenCommand(Guid.NewGuid(), device.Id, "FICTIONAL-SMS-RULE", VdrWhy, null, null)));
        Assert.Equal(2, again.Tasks.Length); Assert.Equal((2, VdrPolicy.Awaiting, task.Id), (again.Tasks[1].AttemptNo, again.Tasks[1].State, again.Tasks[1].PreviousTaskId));
        Assert.Equal(VdrPolicy.NotPreserved, again.Tasks[0].State);
        Assert.Equal(5, again.Tasks[0].Statements.Length);
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G05")] // T06, T15, T16, T13, T14, T04
    public async Task Package_is_one_per_digest_quarantined_on_difference_and_feeds_a_timeline_without_inventing_values()
    {
        await using var host = Host(); using var c = Client(host);
        var device = (await VdrDevice(c, host.Services)).Device!; var caseId = await VdrCase(); var otherCase = await VdrCase();
        await VdrAs(c, host.Services, Guid.NewGuid(), VdrAll);
        var digest = Sha("FICTIONAL package " + Guid.NewGuid());
        VdrPackageCommand Package(string sha, string? source) => new(Guid.NewGuid(), device.Id, sha, source, 1024, VdrPolicy.NoAudio, VdrPolicy.SyntheticCsv, "1", "2026-12-15T10:00:00Z", "2026-12-15T11:00:00Z", "CLEAN", "FICTIONAL onboard store /vdr/1", VdrWhy);
        var first = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/packages"), Package(digest, digest)));
        var package = Assert.Single(first.Packages); Assert.Equal((VdrPolicy.ReadyForReview, VdrPolicy.SourceMatched), (package.State, package.HashBasis));
        // T06: the same bytes again are the same package; another case gets a link, not a second package.
        Assert.Equal(package.Id, Assert.Single((await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/packages"), Package(digest, null)))).Packages).Id);
        Assert.Equal(package.Id, Assert.Single((await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{otherCase}/packages"), Package(digest, null)))).Packages).Id);
        await using (var db = Db()) Assert.Equal(1, await db.VdrSourcePackages.CountAsync(p => p.DeviceId == device.Id && p.Sha256 == digest, Ct));
        // One changed byte with the source digest unchanged: quarantine, never ready.
        var bad = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/packages"), Package(Sha("FICTIONAL changed byte " + Guid.NewGuid()), digest)));
        var quarantined = bad.Packages.Single(p => p.Id != package.Id); Assert.Equal((VdrPolicy.Quarantined, "HASH_MISMATCH"), (quarantined.State, quarantined.ErrorCode));
        await VdrCode(await Send(c, Vdr($"packages/{quarantined.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG"], "FICTIONAL-CONSENT")), HttpStatusCode.UnprocessableEntity, "package_quarantined");
        // Copies: audio never, an ABSENT channel never, consent required.
        await VdrCode(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG", "VHF_AUDIO"], "FICTIONAL-CONSENT")), HttpStatusCode.UnprocessableEntity, "channel_not_convertible");
        await VdrCode(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG", "STW"], "FICTIONAL-CONSENT")), HttpStatusCode.UnprocessableEntity, "channel_absent_on_device");
        var copyId = Guid.NewGuid();
        var copy = await RiskOk<VdrCopyDto>(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(copyId, VdrPolicy.SyntheticCsv + "/r1", ["SOG", "HEADING", "ENGINE_ORDER", "RUDDER_FEEDBACK"], "FICTIONAL-CONSENT")));
        // T15: zero stays zero, missing stays empty, an undefined channel is counted and not converted; T13: +03:00 lands on the same UTC instant.
        VdrSampleInput[] chunk1 = [new("SOG", 1, "2026-12-15T13:14:18+03:00", 0m, null, "kn", VdrPolicy.Measured), new("RUDDER_FEEDBACK", 1, "2026-12-15T10:14:18Z", null, null, "deg", VdrPolicy.Missing),
            new("FICTIONAL_CHANNEL", 1, "2026-12-15T10:14:18Z", 5m, null, null, VdrPolicy.Measured), new("ENGINE_ORDER", 1, "2026-12-15T10:14:18Z", null, "FULL AHEAD", null, VdrPolicy.Measured)];
        VdrSampleInput[] chunk2 = [new("HEADING", 1, "2026-12-15T13:14:20", 92m, null, "deg", VdrPolicy.Measured)];
        var after1 = await RiskOk<VdrCopyDto>(await Send(c, Vdr($"copies/{copyId}/chunks"), new VdrChunkCommand(1, chunk1)));
        Assert.Equal((3, 1), (after1.SampleCount, after1.UnmappedCount));
        // A resent chunk is accepted once; another content under the same number is a conflict.
        Assert.Equal(3, (await RiskOk<VdrCopyDto>(await Send(c, Vdr($"copies/{copyId}/chunks"), new VdrChunkCommand(1, chunk1)))).SampleCount);
        await VdrCode(await Send(c, Vdr($"copies/{copyId}/chunks"), new VdrChunkCommand(1, chunk2)), HttpStatusCode.Conflict, "chunk_conflict");
        await VdrCode(await Send(c, Vdr($"copies/{copyId}/seal"), new VdrSealCommand(after1.Version, 2)), HttpStatusCode.UnprocessableEntity, "chunks_missing");
        var after2 = await RiskOk<VdrCopyDto>(await Send(c, Vdr($"copies/{copyId}/chunks"), new VdrChunkCommand(2, chunk2)));
        var sealedCopy = await RiskOk<VdrCopyDto>(await Send(c, Vdr($"copies/{copyId}/seal"), new VdrSealCommand(after2.Version, 2)));
        Assert.Equal("SEALED", sealedCopy.State); Assert.NotNull(sealedCopy.ContentHash);
        // T14: a tug record joins only through an explicit job link; T04: the job summary has no time.
        Guid tugJob = Guid.NewGuid(); var tug = seed.Vessels.First(v => v.TenantId == seed.Tenants[0].Id && v.Kind == VesselKind.Tug);
        await using (var db = Db()) { db.TugJobs.Add(new() { TenantId = tug.TenantId, VesselId = tug.Id, Id = tugJob, JobNumber = "FICT-" + tugJob.ToString("N")[..8] }); await db.SaveChangesAsync(Ct); }
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.TugLog, tugJob, "2026-12-15T10:12:00Z", VdrPolicy.Exact, "FICTIONAL towline made fast", null, null, null)), HttpStatusCode.UnprocessableEntity, "tug_job_not_linked");
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/tug-links"), new VdrLinkCommand(Guid.NewGuid(), tugJob, VdrWhy)));
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.TugLog, tugJob, "2026-12-15T10:12:00Z", VdrPolicy.Exact, "FICTIONAL towline made fast", null, null, null)));
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.JobSummary, tugJob, "2026-12-15T10:15:00Z", VdrPolicy.Exact, "FICTIONAL max load", 32m, "tf", null)), HttpStatusCode.UnprocessableEntity, "summary_has_no_time");
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.JobSummary, tugJob, null, VdrPolicy.TimeUnknown, "FICTIONAL max load", 32m, "tf", null)));
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/entries"), new VdrEntryCommand(Guid.NewGuid(), VdrPolicy.MasterStatement, null, "2026-12-15T10:14:26Z", VdrPolicy.Approximate, "FICTIONAL line parted suddenly", null, null, null)));
        var line = await VdrGet<VdrTimelineDto>(c, $"timeline?caseId={caseId}&fromUtc=2026-12-15T10:12:00Z&toUtc=2026-12-15T10:16:00Z");
        Assert.Equal(["ENTRY", "SAMPLE", "SAMPLE", "SAMPLE", "ENTRY"], line.Items.Select(i => i.Kind));
        Assert.All(line.Items.Where(i => i.Channel is "SOG" or "ENGINE_ORDER" or "RUDDER_FEEDBACK"), i => Assert.Equal(new DateTimeOffset(2026, 12, 15, 10, 14, 18, TimeSpan.Zero), i.Utc));
        Assert.Equal(0m, line.Items.Single(i => i.Channel == "SOG").Value);
        var rudder = line.Items.Single(i => i.Channel == "RUDDER_FEEDBACK"); Assert.Equal((VdrPolicy.Missing, (decimal?)null), (rudder.Quality, rudder.Value));
        Assert.False(line.ExactOrdering); // approximate master statement and an unresolved HEADING time
        Assert.Contains(line.Unresolved, i => i.Channel == "HEADING" && i.Utc == null);
        var summary = Assert.Single(line.Summaries); Assert.Equal((32m, (DateTimeOffset?)null), (summary.Value, summary.Utc));
        Assert.Contains("HEADING", line.Gaps);
        // T16: another approved mapping is a new derived version; the first copy is unchanged.
        var second = await RiskOk<VdrCopyDto>(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r2", ["SOG"], "FICTIONAL-CONSENT")));
        Assert.NotEqual(copyId, second.Id);
        await VdrCode(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG"], "FICTIONAL-CONSENT")), HttpStatusCode.Conflict, "copy_exists");
        Assert.Equal(sealedCopy.ContentHash, (await VdrGet<VdrCaseDto>(c, $"cases/{caseId}")).Packages.Single(p => p.Id == package.Id).Copies.Single(k => k.Id == copyId).ContentHash);
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G11")] // G11, T05/T19 (restricted file), T23
    public async Task Review_is_verified_by_someone_else_restricted_cases_stay_hidden_and_the_dashboard_counts_only_visible_tasks()
    {
        await using var host = Host(); using var c = Client(host);
        var device = (await VdrDevice(c, host.Services)).Device!; var caseId = await VdrCase(); var hidden = await VdrCase(SafetyEventPolicy.Confidential);
        Guid researcher = Guid.NewGuid(), reviewer = Guid.NewGuid();
        await VdrAs(c, host.Services, researcher, VdrAll);
        var draftId = Guid.NewGuid();
        var draft = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/reviews"), new VdrReviewCommand(draftId, null, [], [], ["FICTIONAL no winch record"], "FICTIONAL observation", "FICTIONAL limitation")));
        var review = Assert.Single(draft.Reviews); Assert.Equal(VdrPolicy.ReviewDraft, review.State);
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/reviews"), new VdrReviewCommand(Guid.NewGuid(), null, [], [], [], "FICTIONAL second", null)), HttpStatusCode.Conflict, "review_open");
        review = (await RiskOk<VdrCaseDto>(await Send(c, Vdr($"reviews/{review.Id}/decision"), new VdrReviewDecisionCommand(review.Version, "SUBMIT", null)))).Reviews[0];
        await VdrCode(await Send(c, Vdr($"reviews/{review.Id}/decision"), new VdrReviewDecisionCommand(review.Version, "VERIFY", VdrWhy)), HttpStatusCode.Forbidden, "separation_of_duties");
        await VdrAs(c, host.Services, reviewer, VdrAll);
        var verified = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"reviews/{review.Id}/decision"), new VdrReviewDecisionCommand(review.Version, "VERIFY", VdrWhy)));
        Assert.Equal((VdrPolicy.ReviewVerified, (Guid?)reviewer), (verified.Reviews[0].State, verified.Reviews[0].ReviewerId));
        // RESTRICTED (confidential) case: the event read right without a team right sees nothing, the same 404 as a missing record.
        await VdrAs(c, host.Services, Guid.NewGuid(), [SafetyEventPolicy.ReadPermission, VdrPolicy.TimelineRead, VdrPolicy.DashboardRead]);
        using (var r = await c.GetAsync("/api/v1/" + Vdr($"cases/{hidden}"), Ct)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        using (var r = await c.GetAsync("/api/v1/" + Vdr($"cases/{Guid.NewGuid()}"), Ct)) Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.DoesNotContain((await c.GetFromJsonAsync<VdrCaseListDto>("/api/v1/vdr/cases", Ct))!.Items, i => i.CaseId == hidden);
        // T23: dashboard counts tasks of visible cases only; 2 verified + 1 not preserved -> 66.7 %.
        await VdrAs(c, host.Services, Guid.NewGuid(), VdrAll);
        await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{hidden}/tasks"), new VdrTaskOpenCommand(Guid.NewGuid(), device.Id, "FICTIONAL-SMS-RULE", VdrWhy, null, null)));
        var before = (await c.GetFromJsonAsync<VdrDashboardDto>("/api/v1/vdr/dashboard", Ct))!;
        await VdrAs(c, host.Services, Guid.NewGuid(), [SafetyEventPolicy.ReadPermission, VdrPolicy.DashboardRead]);
        var narrow = (await c.GetFromJsonAsync<VdrDashboardDto>("/api/v1/vdr/dashboard", Ct))!;
        Assert.Equal(before.AwaitingPreservation - 1, narrow.AwaitingPreservation);
        Assert.DoesNotContain(narrow.Waiting, t => t.CaseId == hidden);
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G17")] // G17 default closed, G20 idempotency (T20)
    public async Task Vdr_routes_are_closed_by_default_and_replay_one_receipt()
    {
        await using var host = Host(); using var c = Client(host);
        await VdrAs(c, host.Services, Guid.NewGuid(), [SafetyEventPolicy.ReadPermission]);
        using (var r = await c.GetAsync("/api/v1/" + Vdr("device"), Ct)) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        using (var r = await c.GetAsync("/api/v1/vdr/dashboard", Ct)) Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        await VdrCode(await Send(c, Vdr("device"), VdrDeviceCmd(null)), HttpStatusCode.Forbidden, "permission_denied");
        await VdrAs(c, host.Services, Guid.NewGuid(), VdrAll);
        var view = await VdrGet<VdrDeviceViewDto>(c, "device");
        var key = Guid.NewGuid().ToString();
        var once = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(view.Device?.Version), key));
        var replay = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(view.Device?.Version), key));
        Assert.Equal(once.Device!.Revision, replay.Device!.Revision);
        await VdrCode(await Send(c, Vdr("device"), VdrDeviceCmd(view.Device?.Version, VdrPolicy.SVdr), key), HttpStatusCode.Conflict, "idempotency_key_reused");
        await VdrCode(await Send(c, Vdr("device"), VdrDeviceCmd(view.Device?.Version)), HttpStatusCode.Conflict, "version_conflict");
    }

    [Fact]
    [Trait("Requirement", "PS-VDR-AN-01-G05")] // QA VDR-PHASE1: UNKNOWN never "not applicable"; a package is checked once after receipt; a differing source digest never joins silently
    public async Task Unknown_device_never_becomes_not_applicable_and_a_package_is_checked_once()
    {
        await using var host = Host(); using var c = Client(host);
        var describer = Guid.NewGuid(); await VdrAs(c, host.Services, describer, VdrAll);
        var before = await VdrGet<VdrDeviceViewDto>(c, "device");
        var unknown = await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(before.Device?.Version, VdrPolicy.Unknown)));
        Assert.Equal("DEVICE_UNKNOWN", unknown.TestDueState);
        Assert.Equal("DEVICE_UNKNOWN", (await c.GetFromJsonAsync<VdrFleetDto>("/api/v1/vdr/fleet", Ct))!.Items.Single(r => r.VesselId == SeedVessel.Id).TestDueState);
        // A task opened without a device cannot be declared "not applicable" while the profile says UNKNOWN.
        var caseId = await VdrCase();
        var opened = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/tasks"), new VdrTaskOpenCommand(Guid.NewGuid(), null, null, VdrWhy, null, null)));
        var task = Assert.Single(opened.Tasks);
        await VdrCode(await Send(c, Vdr($"tasks/{task.Id}/statements"), new VdrStatementCommand(Guid.NewGuid(), task.Revision, VdrPolicy.DeclareNotApplicable, null, null, null, VdrWhy, null)),
            HttpStatusCode.UnprocessableEntity, "device_present");
        // A second open task of the same case is refused whatever its source.
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/tasks"), new VdrTaskOpenCommand(Guid.NewGuid(), null, null, VdrWhy, null, null)), HttpStatusCode.Conflict, "task_open");
        // Package registered before its scan and classification: verifying, no copy until a person records both.
        var device = (await RiskOk<VdrDeviceViewDto>(await Send(c, Vdr("device"), VdrDeviceCmd(unknown.Device!.Version)))).Device!;
        var digest = Sha("FICTIONAL unchecked package " + Guid.NewGuid());
        var registered = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/packages"), new VdrPackageCommand(Guid.NewGuid(), device.Id, digest, null, 2048, VdrPolicy.UnknownContent, VdrPolicy.SyntheticCsv, "1",
            null, null, "NOT_SCANNED", "FICTIONAL onboard store /vdr/2", VdrWhy)));
        var package = Assert.Single(registered.Packages); Assert.Equal(VdrPolicy.Verifying, package.State);
        await VdrCode(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG"], "FICTIONAL-CONSENT")), HttpStatusCode.UnprocessableEntity, "package_not_ready");
        // The same bytes with a source digest that differs never join the case silently.
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/packages"), new VdrPackageCommand(Guid.NewGuid(), device.Id, digest, Sha("FICTIONAL other " + Guid.NewGuid()), 2048, VdrPolicy.NoAudio, VdrPolicy.SyntheticCsv, "1",
            null, null, "CLEAN", "FICTIONAL onboard store /vdr/2", VdrWhy)), HttpStatusCode.Conflict, "package_conflict");
        var checkedCase = await RiskOk<VdrCaseDto>(await Send(c, Vdr($"cases/{caseId}/package-checks"), new VdrPackageCheckCommand(package.Id, "CLEAN", VdrPolicy.NoAudio)));
        Assert.Equal((VdrPolicy.ReadyForReview, VdrPolicy.NoAudio, "CLEAN"), (checkedCase.Packages[0].State, checkedCase.Packages[0].ContentClass, checkedCase.Packages[0].ScanResult));
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/package-checks"), new VdrPackageCheckCommand(package.Id, "INFECTED", null)), HttpStatusCode.Conflict, "invalid_state");
        await VdrCode(await Send(c, Vdr($"cases/{caseId}/package-checks"), new VdrPackageCheckCommand(package.Id, null, VdrPolicy.Audio)), HttpStatusCode.Conflict, "invalid_state");
        await RiskOk<VdrCopyDto>(await Send(c, Vdr($"packages/{package.Id}/copies"), new VdrCopyCommand(Guid.NewGuid(), VdrPolicy.SyntheticCsv + "/r1", ["SOG"], "FICTIONAL-CONSENT")));
        // The case list covers every vessel in scope without a vessel query.
        Assert.Contains((await c.GetFromJsonAsync<VdrCaseListDto>("/api/v1/vdr/cases", Ct))!.Items, r => r.CaseId == caseId && r.VesselId == SeedVessel.Id);
    }
}
