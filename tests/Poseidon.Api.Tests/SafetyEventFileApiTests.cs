using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// FIELDS-SAFETY (61.01 Rev3 evidence, action owner). FICTIONAL content and bytes only. AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<HttpResponseMessage> SafetyPutFile(HttpClient client, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/" + path) { Content = new ByteArrayContent(Png) };
        request.Content.Headers.ContentType = new("image/png"); return await client.SendAsync(request, Ct);
    }
    private static SafetyEventFileStageCommand SafetyStage(string purpose, Guid? action = null) => new(Guid.NewGuid(), purpose, action, "FICTIONAL picture", "image/png", Png.Length, Convert.ToHexString(SHA256.HashData(Png)));

    [Fact]
    [Trait("Requirement", "FIELDS-SAFETY")]
    public async Task Evidence_of_a_confidential_event_is_scanned_names_nobody_and_is_seen_only_with_the_event()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var clean = new ScanPeer("stream: OK\0", repeat: true);
        await using var host = HrWithFiles(Host(), root, clean.Port); using var c = Client(host);
        var reporter = Guid.NewGuid(); var lead = Guid.NewGuid(); var reviewer = Guid.NewGuid(); var owner = Guid.NewGuid();
        SafetyMember(host.Services, owner);
        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var now = DateTimeOffset.UtcNow;
        var draft = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Confidential, NearMiss(now.AddHours(-2)), "IN_APP_FOLLOW_UP")));

        // The reporter adds a picture to the own draft. An investigation file is not the reporter's.
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/files"), SafetyStage("INVESTIGATION")), HttpStatusCode.Conflict, "invalid_state");
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/files"), SafetyStage("REPORT") with { Mime = "text/html" }), HttpStatusCode.BadRequest, "invalid_file_metadata");
        var first = await RiskOk<SafetyEventFileDto>(await Send(c, SafetyPath($"/{draft.Id}/files"), SafetyStage("REPORT")));
        first = await RiskOk<SafetyEventFileDto>(await SafetyPutFile(c, SafetyPath($"/{draft.Id}/files/{first.Id}/bytes")));
        Assert.Equal(("CleanTransport", (Guid?)null, true), (first.State, first.UploadedBy, first.CanWithdraw));
        var second = await RiskOk<SafetyEventFileDto>(await Send(c, SafetyPath($"/{draft.Id}/files"), SafetyStage("REPORT")));
        second = await RiskOk<SafetyEventFileDto>(await SafetyPutFile(c, SafetyPath($"/{draft.Id}/files/{second.Id}/bytes")));
        Assert.Equal("Withdrawn", (await RiskOk<SafetyEventFileDto>(await Send(c, SafetyPath($"/{draft.Id}/files/{second.Id}/withdraw"), new SafetyEventFileWithdrawCommand(second.Version)))).State);
        // The people of the company are not shown to somebody who may only report.
        await AssertCode(await c.GetAsync("/api/v1/" + SafetyPath("/people"), Ct), HttpStatusCode.Forbidden, "permission_denied");
        var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/files/{first.Id}/withdraw"), new SafetyEventFileWithdrawCommand(first.Version)), HttpStatusCode.Conflict, "invalid_state"); // the sent report stays as it is

        // Another person who may only report sees neither the event nor its file.
        SafetyActor(host.Services, Guid.NewGuid(), SafetyEventPolicy.ReportPermission); await Token(c);
        await AssertCode(await c.GetAsync("/api/v1/" + SafetyPath($"/{draft.Id}/files"), Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.PostAsync("/api/v1/" + SafetyPath($"/{draft.Id}/files/{first.Id}/access"), null, Ct), HttpStatusCode.NotFound, "resource_not_found");

        // The investigator opens the file; nothing in it names the reporter.
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        var triaged = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "HIGH", "YES", "FICTIONAL potential for serious injury")));
        Assert.Equal("TRIAGED", triaged.State);
        var text = await c.GetStringAsync("/api/v1/" + SafetyPath($"/{draft.Id}/files"), Ct); Assert.DoesNotContain(reporter.ToString(), text);
        var listed = Assert.Single(JsonSerializer.Deserialize<SafetyEventFileListDto>(text, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Items); Assert.Equal(first.Id, listed.Id);
        var access = await RiskOk<SafetyEventFileAccessDto>(await c.PostAsync("/api/v1/" + SafetyPath($"/{draft.Id}/files/{first.Id}/access"), null, Ct));
        using (var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/" + SafetyPath($"/{draft.Id}/files/{first.Id}/bytes")))
        { request.Headers.Add("X-File-Capability", access.Token); using var bytes = await c.SendAsync(request, Ct); Assert.Equal(HttpStatusCode.OK, bytes.StatusCode); Assert.Equal(Png, await bytes.Content.ReadAsByteArrayAsync(Ct)); }

        // The investigator's remaining fields are stored; somebody who adds a file does not decide about the investigation.
        var factor = Guid.NewGuid(); var cause = Guid.NewGuid(); var barrier = Guid.NewGuid();
        var opened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(0, new(null, [], [], [], [], [])), update: true));
        var content = SafetyInvestigationContent(factor, cause, barrier) with { RequirementReference = "FICTIONAL SMS 8.2", FleetChange = "FICTIONAL inspect the same lines on every tug", Notes = "FICTIONAL note" };
        var saved = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(opened.Investigation!.Version, content), update: true));
        Assert.Equal("FICTIONAL SMS 8.2", saved.Investigation!.Content.RequirementReference);
        SafetyActor(host.Services, reviewer, SafetyPermissions); await Token(c);
        var added = await RiskOk<SafetyEventFileDto>(await Send(c, SafetyPath($"/{draft.Id}/files"), SafetyStage("INVESTIGATION")));
        added = await RiskOk<SafetyEventFileDto>(await SafetyPutFile(c, SafetyPath($"/{draft.Id}/files/{added.Id}/bytes"))); Assert.Equal(reviewer, added.UploadedBy);
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        var sent = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/submit"), new SafetyInvestigationSubmitCommand(saved.Investigation.Version, saved.Investigation.Hash)));
        var review = new SafetyInvestigationReviewCommand(sent.Investigation!.Version, sent.Investigation.Hash, "APPROVE", "FICTIONAL findings supported by the records");
        SafetyActor(host.Services, reviewer, SafetyPermissions); await Token(c);
        Assert.False((await SafetyView(c, draft.Id)).Can.ReviewInvestigation);
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review), HttpStatusCode.Forbidden, "separation_of_duties");
        SafetyActor(host.Services, Guid.NewGuid(), SafetyPermissions); await Token(c);
        Assert.Equal("ACTION_TRACKING", (await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review))).State);

        // People are offered by their roles; only an account that may work on actions can own one.
        var people = (await c.GetFromJsonAsync<SafetyPersonDto[]>("/api/v1/" + SafetyPath("/people"), Ct))!; Assert.True(Assert.Single(people, p => p.Id == owner).CanOwn);

        await using var db = Db();
        Assert.Null((await db.SafetyEventFiles.AsNoTracking().SingleAsync(f => f.Id == first.Id, Ct)).UploadedBy);
        Assert.False(await db.FileStages.AnyAsync(f => f.Id == first.Id, Ct)); // invisible on every vessel route
        Directory.Delete(root, true);
    }
}
