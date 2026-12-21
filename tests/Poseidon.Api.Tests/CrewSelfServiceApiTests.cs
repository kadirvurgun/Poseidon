using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-06 crew self-service and NP-09 starter risk templates. FICTIONAL people (synthetic accounts and crew records) and bytes only.
public sealed partial class DirectoryWorkspaceTests
{
    private const string SelfWhy = "FICTIONAL compared with the original document";
    private static readonly string[] SelfReviewer = ["directory.read", "crew.read", "crew.credential.verify"], SelfHr = ["directory.read", "hr.person.read", "hr.person.write"];

    // The account acts as itself: no permission and no vessel unless given, tenant-wide only when it has permissions. The signed-in test
    // principal keeps its subject (the test handler always signs in as "synthetic"), so only the membership behind it changes.
    private async Task SelfActor(IServiceProvider services, HttpClient c, Membership full, Guid account, params string[] permissions)
    {
        services.GetRequiredService<FederationSettings>().Memberships[0] = full with { ActorId = account, ActorKind = "Human", Permissions = permissions,
            TenantWideRead = permissions.Length > 0, TenantWideManage = false, VesselGrants = [] };
        await Token(c);
    }
    private async Task<SelfProfileDto> SelfProfile(HttpClient c) => (await c.GetFromJsonAsync<SelfProfileDto>("/api/v1/me/profile", Ct))!;
    // Without an active link the answer holds no person: the explanation when the account is still a member, a JSON 403 when it is not.
    private async Task SelfNothing(HttpClient c)
    {
        using var response = await c.GetAsync("/api/v1/me/profile", Ct);
        if (response.StatusCode == HttpStatusCode.Forbidden) { Assert.Contains("permission_denied", await response.Content.ReadAsStringAsync(Ct)); return; }
        var none = (await response.Content.ReadFromJsonAsync<SelfProfileDto>(Ct))!;
        Assert.Equal((CrewSelfServicePolicy.NotLinked, (SelfPersonalDto?)null), (none.LinkState, none.Personal)); Assert.Empty(none.Credentials); Assert.Empty(none.Assignments);
    }
    private Task<HttpResponseMessage> SelfDraft(HttpClient c, DateOnly? expires, string type = "FICTIONAL STCW II/1 certificate") =>
        Send(c, "me/credential-drafts", new CrewCredentialDraftCreateCommand(Guid.NewGuid(), type, "FIC-0001", "FICTIONAL administration", expires?.AddYears(-5), expires, "image/png", Png.Length,
            Convert.ToHexString(SHA256.HashData(Png))));
    private async Task<HttpResponseMessage> SelfBytes(HttpClient c, Guid draft)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/me/credential-drafts/{draft}/bytes") { Content = new ByteArrayContent(Png) };
        request.Content.Headers.ContentType = new("image/png"); return await c.SendAsync(request, Ct);
    }
    private Task<HttpResponseMessage> SelfReview(HttpClient c, SelfServiceReviewDraftDto d, string decision = "VERIFY", string reason = SelfWhy) =>
        Send(c, $"crew-self-service/credential-drafts/{d.Id}/review", new CrewCredentialDraftReviewCommand(d.Version, decision, reason));
    private async Task<SelfServiceReviewPageDto> SelfQueue(HttpClient c) => (await c.GetFromJsonAsync<SelfServiceReviewPageDto>("/api/v1/crew-self-service/reviews", Ct))!;

    [Fact]
    [Trait("Requirement", "NP-06")]
    public async Task A_seafarer_sees_only_the_own_profile_and_a_draft_counts_only_after_another_person_verified_it()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        using var scanner = new ScanPeer("stream: OK\0", repeat: true);
        await using var host = HrWithFiles(OfficerHost(), root, scanner.Port); using var c = Client(host); var full = host.Services.GetRequiredService<FederationSettings>().Memberships[0];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Guid holder = Guid.NewGuid(), reviewer = Guid.NewGuid(), stranger = Guid.NewGuid();
        var (holderPin, _) = await RecordCrew(host.Services, c, today.AddDays(-30), today.AddDays(90)); await RecordLink(holderPin, holder);
        var (reviewerPin, _) = await RecordCrew(host.Services, c, today.AddDays(-30), today.AddDays(90)); await RecordLink(reviewerPin, reviewer);
        var person = await AppraisalPerson(holderPin);

        // An account without a person link and without any right is no member of the tenant (as for the workspace): a JSON 403 and nothing else.
        await SelfActor(host.Services, c, full, stranger); await SelfNothing(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/workspace", Ct)).StatusCode);
        await AssertCode(await SelfDraft(c, today.AddYears(2)), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync("/api/v1/me/profile?personId=" + person, Ct), HttpStatusCode.BadRequest, "invalid_query");

        // The linked seafarer needs no permission: the own assignments, and the profile in the menu.
        await SelfActor(host.Services, c, full, holder); var own = await SelfProfile(c);
        Assert.Equal(CrewSelfServicePolicy.Linked, own.LinkState); Assert.NotEmpty(own.Assignments); Assert.True(own.CanUploadFiles);
        var menu = (await c.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!; Assert.Contains(new NavigationDto("my-profile", "/app/my-profile"), menu.Destinations);
        foreach (var path in new[] { "crew-self-service/reviews", "vessels" }) Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + path, Ct)).StatusCode);

        var draft = await RiskOk<SelfCredentialDraftDto>(await SelfDraft(c, today.AddYears(2)));
        Assert.Equal((CrewSelfServicePolicy.Draft, CrewSelfServicePolicy.NotVerified, "Pending", true), (draft.State, draft.Expiry, draft.FileState, draft.CanUpload));
        await AssertCode(await Send(c, "me/credential-drafts", new CrewCredentialDraftCreateCommand(Guid.NewGuid(), "FICTIONAL", null, null, today, today.AddDays(-1), "image/png", Png.Length,
            Convert.ToHexString(SHA256.HashData(Png)))), HttpStatusCode.BadRequest, "invalid_request");
        draft = await RiskOk<SelfCredentialDraftDto>(await SelfBytes(c, draft.Id)); Assert.Equal("CleanTransport", draft.FileState);
        // A draft is never a certificate of the register.
        Assert.Empty((await SelfProfile(c)).Credentials);

        // The holder never reviews the own draft, also with the right to verify.
        await SelfActor(host.Services, c, full, holder, SelfReviewer); var mine = Assert.Single((await SelfQueue(c)).Drafts, d => d.Id == draft.Id); Assert.False(mine.CanReview); Assert.False(mine.CanOpenFile);
        await AssertCode(await SelfReview(c, mine), HttpStatusCode.Forbidden, "separation_of_duties");
        // An account that is no known person does not verify.
        await SelfActor(host.Services, c, full, Guid.NewGuid(), SelfReviewer); await AssertCode(await SelfReview(c, mine), (HttpStatusCode)422, "reviewer_person_required");
        // Without the right nothing is shown or decided.
        await SelfActor(host.Services, c, full, reviewer, "directory.read", "crew.read"); await AssertCode(await c.GetAsync("/api/v1/crew-self-service/reviews", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await SelfReview(c, mine), HttpStatusCode.Forbidden, "permission_denied");

        // Another person opens the scanned document and verifies it.
        await SelfActor(host.Services, c, full, reviewer, SelfReviewer); var queued = Assert.Single((await SelfQueue(c)).Drafts, d => d.Id == draft.Id); Assert.True(queued.CanReview); Assert.True(queued.CanOpenFile);
        await AssertCode(await SelfReview(c, queued, reason: "short"), HttpStatusCode.BadRequest, "invalid_reason");
        using (var access = await c.PostAsync($"/api/v1/crew-self-service/credential-drafts/{draft.Id}/file-access", null, Ct))
        {
            Assert.Equal(HttpStatusCode.OK, access.StatusCode); var token = (await access.Content.ReadFromJsonAsync<SelfServiceFileAccessDto>(Ct))!.Token;
            using var open = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/crew-self-service/credential-drafts/{draft.Id}/file"); open.Headers.Add("X-File-Capability", token);
            using var bytes = await c.SendAsync(open, Ct); Assert.Equal(HttpStatusCode.OK, bytes.StatusCode); Assert.Equal(Png, await bytes.Content.ReadAsByteArrayAsync(Ct));
        }
        var verified = await RiskOk<SelfServiceReviewDraftDto>(await SelfReview(c, queued)); Assert.Equal(CrewSelfServicePolicy.Verified, verified.State);
        await AssertCode(await SelfReview(c, verified, "REJECT"), HttpStatusCode.Conflict, "invalid_state");

        // A second draft without its document is not verified; the holder withdraws it, once.
        await SelfActor(host.Services, c, full, holder); var second = await RiskOk<SelfCredentialDraftDto>(await SelfDraft(c, null, "FICTIONAL second certificate"));
        await SelfActor(host.Services, c, full, reviewer, SelfReviewer); await AssertCode(await SelfReview(c, Assert.Single((await SelfQueue(c)).Drafts, d => d.Id == second.Id)), (HttpStatusCode)422, "credential_file_missing");
        await AssertCode(await Send(c, $"me/credential-drafts/{second.Id}/withdraw", new CrewCredentialDraftWithdrawCommand(second.Version)), HttpStatusCode.NotFound, "resource_not_found");
        await SelfActor(host.Services, c, full, holder);
        var withdrawn = await RiskOk<SelfCredentialDraftDto>(await Send(c, $"me/credential-drafts/{second.Id}/withdraw", new CrewCredentialDraftWithdrawCommand(second.Version)));
        Assert.Equal(CrewSelfServicePolicy.Withdrawn, withdrawn.State);
        await AssertCode(await Send(c, $"me/credential-drafts/{second.Id}/withdraw", new CrewCredentialDraftWithdrawCommand(withdrawn.Version)), HttpStatusCode.Conflict, "invalid_state");
        var after = await SelfProfile(c); var first = Assert.Single(after.Drafts, d => d.Id == draft.Id);
        Assert.Equal((CrewSelfServicePolicy.Verified, CrewSelfServicePolicy.Current, SelfWhy), (first.State, first.Expiry, first.ReviewReason)); Assert.False(first.CanWithdraw);

        // A correction is a request to HR; the person behind it never answers it.
        var request = await RiskOk<SelfCorrectionRequestDto>(await Send(c, "me/correction-requests", new CrewCorrectionRequestCreateCommand(Guid.NewGuid(), "EMAIL", "FICTIONAL new address")));
        Assert.Equal(CrewSelfServicePolicy.Open, request.State);
        await AssertCode(await Send(c, "me/correction-requests", new CrewCorrectionRequestCreateCommand(Guid.NewGuid(), "SALARY", "FICTIONAL")), HttpStatusCode.BadRequest, "invalid_request");
        await SelfActor(host.Services, c, full, holder, SelfHr); var asked = Assert.Single((await SelfQueue(c)).Requests, r => r.Id == request.Id); Assert.False(asked.CanDecide);
        await AssertCode(await Send(c, $"crew-self-service/correction-requests/{request.Id}/decision", new CrewCorrectionRequestDecideCommand(asked.Version, "DONE", SelfWhy)), HttpStatusCode.Forbidden, "separation_of_duties");
        await SelfActor(host.Services, c, full, reviewer, SelfHr);
        var done = await RiskOk<SelfServiceReviewRequestDto>(await Send(c, $"crew-self-service/correction-requests/{request.Id}/decision", new CrewCorrectionRequestDecideCommand(asked.Version, "DONE", SelfWhy)));
        Assert.Equal(CrewSelfServicePolicy.Done, done.State);

        // The verified draft and the answered request changed no personal data and no register entry.
        await using (var db = Db())
        {
            Assert.False(await db.Credentials.AnyAsync(x => x.PersonId == person && x.CertificateTypeReference == "FICTIONAL STCW II/1 certificate", Ct));
            var row = await db.CrewCredentialDrafts.AsNoTracking().SingleAsync(x => x.Id == draft.Id, Ct); Assert.Equal((reviewer, await AppraisalPerson(reviewerPin)), (row.ReviewedBy!.Value, row.ReviewerPersonId!.Value));
        }

        // After the link ended the account sees the explanation only, and the ended link still makes it the holder.
        await SelfActor(host.Services, c, full, holder); var third = await RiskOk<SelfCredentialDraftDto>(await SelfDraft(c, today.AddYears(1), "FICTIONAL third certificate"));
        await RiskOk<SelfCredentialDraftDto>(await SelfBytes(c, third.Id)); await EndLink(holder);
        await SelfNothing(c); await AssertCode(await SelfDraft(c, null), HttpStatusCode.Forbidden, "permission_denied");
        await SelfActor(host.Services, c, full, holder, SelfReviewer); await AssertCode(await SelfReview(c, Assert.Single((await SelfQueue(c)).Drafts, d => d.Id == third.Id)), HttpStatusCode.Forbidden, "separation_of_duties");
        Directory.Delete(root, true);
    }

    [Fact]
    [Trait("Requirement", "NP-09")]
    public async Task A_starter_matrix_or_template_is_copied_only_into_a_draft_that_a_second_person_publishes()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), publisher = Guid.NewGuid();
        RiskActor(host.Services, Guid.NewGuid()); await Token(c); await AssertCode(await c.GetAsync("/api/v1/hse/risk-starters", Ct), HttpStatusCode.Forbidden, "permission_denied");
        RiskActor(host.Services, author, "hse.risk_template.read"); await Token(c);
        var catalog = (await c.GetFromJsonAsync<RiskStarterListDto>("/api/v1/hse/risk-starters", Ct))!;
        Assert.Equal(6, catalog.Items.Length); Assert.False(catalog.CanCopyMethods); Assert.False(catalog.CanCopyTemplates);
        Assert.All(catalog.Items, s => Assert.Contains(RiskStarterCatalog.ProposalNote, s.SourceNotes));
        await AssertCode(await Send(c, "hse/risk-starters/copy", new RiskStarterCopyCommand(Guid.NewGuid(), "RM-STARTER-5X5", "FIC-5X5")), HttpStatusCode.Forbidden, "permission_denied");

        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var copy = await RiskOk<RiskStarterCopyDto>(await Send(c, "hse/risk-starters/copy", new RiskStarterCopyCommand(Guid.NewGuid(), "RM-STARTER-5X5", "FIC-5X5")));
        Assert.Equal((RiskStarterCatalog.Method, "FIC-5X5", "DRAFT", RiskStarterCatalog.Version), (copy.TargetKind, copy.TargetCode, copy.TargetStatus, copy.StarterVersion));
        await AssertCode(await Send(c, "hse/risk-starters/copy", new RiskStarterCopyCommand(Guid.NewGuid(), "RM-STARTER-4X4", "FIC-5X5")), HttpStatusCode.Conflict, "duplicate_code");
        await AssertCode(await Send(c, "hse/risk-starters/copy", new RiskStarterCopyCommand(Guid.NewGuid(), "RM-STARTER-9X9", "FIC-9X9")), HttpStatusCode.BadRequest, "invalid_request");
        var method = Assert.Single((await c.GetFromJsonAsync<RiskMethodListDto>("/api/v1/hse/risk-methods", Ct))!.Items, m => m.Id == copy.TargetId);
        Assert.Equal(("DRAFT", false, 25), (method.Status, method.CanPublish, method.Content.Cells.Length));
        await AssertCode(await Send(c, $"hse/risk-methods/{method.Id}/publish", new RiskMethodPublishCommand(method.Version, method.Hash, "FICTIONAL self publication attempt")), HttpStatusCode.Forbidden, "separation_of_duties");

        var template = await RiskOk<RiskStarterCopyDto>(await Send(c, "hse/risk-starters/copy", new RiskStarterCopyCommand(Guid.NewGuid(), "RT-STARTER-ENCLOSED", "FIC-ENCLOSED")));
        Assert.Equal((RiskStarterCatalog.Template, 1L, "DRAFT"), (template.TargetKind, template.TargetRevision!.Value, template.TargetStatus));
        var detail = (await c.GetFromJsonAsync<RiskTemplateDetailDto>($"/api/v1/hse/risk-templates/{template.TargetId}", Ct))!; var revision = Assert.Single(detail.Revisions);
        Assert.Equal(["approval_owner_missing"], revision.Blockers); Assert.Contains(RiskStarterCatalog.ProposalNote, revision.Content.SourceRefs);

        RiskActor(host.Services, publisher, RiskPermissions); await Token(c);
        var published = await RiskOk<RiskMethodDto>(await Send(c, $"hse/risk-methods/{method.Id}/publish", new RiskMethodPublishCommand(method.Version, method.Hash, "FICTIONAL HSEQ publication record")));
        Assert.Equal(("PUBLISHED", publisher), (published.Status, published.PublishedBy!.Value));
        Assert.Equal(2, (await c.GetFromJsonAsync<RiskStarterListDto>("/api/v1/hse/risk-starters", Ct))!.Copies.Length);
        await using var db = Db(); Assert.Equal(2, await db.RiskStarterCopies.CountAsync(x => x.ActorId == author, Ct));
    }
}
