using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-REMAINING-B. Menu and access rules without a database.
public sealed class FollowUpAccessTests
{
    private static readonly Guid Vessel = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static TrustedActor Actor(bool wide, params string[] extra) => new(Guid.NewGuid(), Guid.Parse("10000000-0000-0000-0000-000000000001"), ["directory.read", .. extra], wide, false, wide ? [] : [new VesselGrant(Vessel, false)]) { RoleContext = "role" };
    private static string[] Keys(TrustedActor a) => [.. WorkspaceEndpoints.Destinations(a).Select(d => d.Key)];

    [Fact]
    public void Each_new_menu_item_needs_the_right_of_its_read()
    {
        string[] own = ["recommendation-inbox", "recognition-review", "future-regulation-sandbox", "poseidon-copilot", "safety-digital-twin", "regulatory-ai-governance", "customer-value"];
        Assert.Empty(Keys(Actor(true)).Intersect(own));
        Assert.Contains("recommendation-inbox", Keys(Actor(true, RecommendationPolicy.ReadPermission)));
        Assert.Equal($"/app/recommendation-inbox/{Vessel}", WorkspaceLensPolicy.Available(Actor(true, RecommendationPolicy.ReadPermission), Vessel, VesselKind.Ship).Single(i => i.Key == "recommendation-inbox").Href);
        // Reading rules is not enough for the trial: it runs the simulation, which has its own right.
        Assert.DoesNotContain("future-regulation-sandbox", Keys(Actor(true, "regulatory.draft.read", "applicability.read")));
        Assert.Contains("future-regulation-sandbox", Keys(Actor(true, "regulatory.draft.read", "applicability.read", "applicability.evaluate")));
        // A screen with its own panel opens with the right of that panel alone.
        foreach (var (key, right) in new[] { ("poseidon-copilot", CopilotPolicy.ReadPermission), ("customer-value", CustomerValuePolicy.ReadPermission), ("safety-culture-pulse", LearningCardPolicy.ReadPermission) }) Assert.Contains(key, Keys(Actor(true, right)));
        // An address of the source that has no own page never becomes a menu item.
        Assert.Empty(Keys(Actor(true, ActorResolver.KnownPermissions)).Intersect(["commercial-packages", "seven-minute-demo"]));
    }

    [Fact]
    public void A_vessel_account_may_nominate_but_never_review_or_publish()
    {
        Assert.True(RecognitionEndpoints.CanRead(Actor(false, RecognitionPolicy.NominatePermission)));
        foreach (var right in new[] { RecognitionPolicy.ReviewPermission, RecognitionPolicy.ManagePermission, RecognitionPolicy.PublishPermission })
        { Assert.False(RecognitionEndpoints.CanRead(Actor(false, right))); Assert.True(RecognitionEndpoints.CanRead(Actor(true, right))); }
        Assert.False(RecognitionEndpoints.CanReview(Actor(true, RecognitionPolicy.ManagePermission, RecognitionPolicy.PublishPermission, RecognitionPolicy.NominatePermission)));
    }
}

// Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string FollowWhy = "FICTIONAL recorded reason", RecognitionRoute = "recognition";
    private static readonly string[] FollowRights = [RecommendationPolicy.ReadPermission, RecommendationPolicy.WritePermission, "service.report.read", "equipment.read"];
    private static readonly string[] RecognitionRights = [RecognitionPolicy.NominatePermission, RecognitionPolicy.ReviewPermission, RecognitionPolicy.ManagePermission, RecognitionPolicy.PublishPermission];
    // The caller becomes this person with exactly these follow-up rights; the directory rights of the fixture stay.
    private async Task FollowActor(IServiceProvider services, HttpClient c, Guid actor, string[] permissions, string kind = "Human")
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = kind, Permissions = [.. m.Permissions.Where(p => !FollowRights.Contains(p) && !RecognitionRights.Contains(p) && !TechnicalRecordPermissions.Contains(p)), .. permissions] };
        await Token(c);
    }
    // Other accounts that can be chosen while somebody else is signed in.
    private static void FollowMember(IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships = [.. settings.Memberships, m with { Subject = "synthetic-follow-" + actor.ToString("N"), ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Union(permissions)] }];
    }
    private static void Leave(IServiceProvider services, Guid actor)
    { var settings = services.GetRequiredService<FederationSettings>(); settings.Memberships = [.. settings.Memberships.Where((m, i) => i == 0 || m.ActorId != actor)]; }
    private string FollowPath(string suffix = "") => "recommendation-reviews" + suffix + "?vesselId=" + SeedVessel.Id;
    private Task<HttpResponseMessage> FollowStep(HttpClient c, RecommendationDto r, string step, string? reason = FollowWhy, string? disposition = null, DateOnly? resume = null) =>
        Send(c, FollowPath($"/{r.Row.Id}/step"), new RecommendationStepCommand(r.Version, step, reason, disposition, resume));
    private async Task<RecommendationInboxDto> FollowInbox(HttpClient c) => (await c.GetFromJsonAsync<RecommendationInboxDto>("/api/v1/recommendation-inbox?vesselId=" + SeedVessel.Id, Ct))!;

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task A_written_recommendation_is_followed_up_by_its_owner_and_never_closed_by_its_writer()
    {
        await using var host = Host(); using var c = Client(host); Guid writer = Guid.NewGuid(), owner = Guid.NewGuid(); var today = DateOnly.FromDateTime(DateTime.UtcNow); var key = Guid.NewGuid().ToString();
        FollowMember(host.Services, owner, FollowRights); await FollowActor(host.Services, c, writer, FollowRights);
        var create = new RecommendationCreateCommand(Guid.NewGuid(), "PERSON", null, null, "FICTIONAL mooring lights", "FICTIONAL text: check the mooring deck lights.", "SAFETY", "NORMAL");
        var open = await RiskOk<RecommendationDto>(await Send(c, FollowPath(), create, key)); Assert.Equal(("OPEN", 1L, create.Text), (open.Row.State, open.Revision, open.Text)); Assert.Equal(["CANCEL"], open.Steps);
        Assert.Equal(1L, (await RiskOk<RecommendationDto>(await Send(c, FollowPath(), create, key))).Revision);
        await AssertCode(await Send(c, FollowPath(), create with { Id = Guid.NewGuid(), Origin = "AI" }), HttpStatusCode.BadRequest, "invalid_request");
        RecommendationPlanCommand plan(RecommendationDto r, Guid? who, DateOnly? due) => new(r.Version, who, "HIGH", due, FollowWhy); Task<HttpResponseMessage> Plan(RecommendationDto r, Guid? who, DateOnly? due) => Send(c, FollowPath($"/{r.Row.Id}/plan"), plan(r, who, due));
        Assert.Contains(open.Owners, p => p.Id == owner); Assert.DoesNotContain(open.Owners, p => p.Id == writer);
        await AssertCode(await Plan(open, writer, null), HttpStatusCode.UnprocessableEntity, "separation_of_duties"); await AssertCode(await Plan(open, Guid.NewGuid(), null), HttpStatusCode.UnprocessableEntity, "person_unavailable");
        await AssertCode(await Plan(open, owner, today.AddDays(-1)), HttpStatusCode.UnprocessableEntity, "invalid_due_date");
        var planned = await RiskOk<RecommendationDto>(await Plan(open, owner, today)); Assert.Equal((owner, (DateOnly?)today, false), (planned.Row.OwnerId!.Value, planned.Row.DueDate, planned.Row.Overdue));
        await AssertCode(await Plan(open, owner, today), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await FollowStep(c, planned, "BEGIN", null), HttpStatusCode.Forbidden, "separation_of_duties");
        // Somebody with the same rights who is not the owner.
        await FollowActor(host.Services, c, Guid.NewGuid(), FollowRights); await AssertCode(await FollowStep(c, planned, "BEGIN", null), HttpStatusCode.Forbidden, "recommendation_owner_only");

        Leave(host.Services, owner); await FollowActor(host.Services, c, owner, FollowRights); var begun = await RiskOk<RecommendationDto>(await FollowStep(c, planned, "BEGIN", null)); Assert.Contains("CLOSE", begun.Steps);
        await AssertCode(await FollowStep(c, begun, "DEFER", FollowWhy, null, today), HttpStatusCode.UnprocessableEntity, "invalid_due_date");
        var deferred = await RiskOk<RecommendationDto>(await FollowStep(c, begun, "DEFER", FollowWhy, null, today.AddDays(5))); Assert.Equal(("DEFERRED", (DateOnly?)today.AddDays(5)), (deferred.Row.State, deferred.Row.ResumeOn));
        var resumed = await RiskOk<RecommendationDto>(await FollowStep(c, deferred, "RESUME", null)); Assert.Null(resumed.Row.ResumeOn);
        await AssertCode(await FollowStep(c, resumed, "CLOSE"), HttpStatusCode.BadRequest, "invalid_request");
        var closed = await RiskOk<RecommendationDto>(await FollowStep(c, resumed, "CLOSE", FollowWhy, "ACKNOWLEDGED")); Assert.Equal(("CLOSED", "ACKNOWLEDGED"), (closed.Row.State, closed.Row.Disposition)); Assert.Equal(["REOPEN"], closed.Steps);
        var reopened = await RiskOk<RecommendationDto>(await FollowStep(c, closed, "REOPEN")); Assert.Equal(("OPEN", "NONE"), (reopened.Row.State, reopened.Row.Disposition));
        var cancelled = await RiskOk<RecommendationDto>(await FollowStep(c, reopened, "CANCEL")); Assert.Equal(["REOPEN"], cancelled.Steps); Assert.False(cancelled.CanPlan);
        Assert.Equal("OPEN", (await RiskOk<RecommendationDto>(await FollowStep(c, cancelled, "REOPEN"))).Row.State); cancelled = await RiskOk<RecommendationDto>(await FollowStep(c, (await c.GetFromJsonAsync<RecommendationDto>("/api/v1/" + FollowPath($"/{create.Id}"), Ct))!, "CANCEL"));
        await using var db = Db(); Assert.Equal(cancelled.Revision, await db.RecommendationEvents.CountAsync(e => e.ReviewId == create.Id, Ct));
        Assert.DoesNotContain(await db.AuditEvents.Select(a => a.ChangeSummary).ToArrayAsync(Ct), m => m?.Contains("mooring") == true);
        // The database holds the same rule when the command is bypassed.
        var row = await db.RecommendationReviews.SingleAsync(r => r.Id == create.Id, Ct); row.Revision++; row.State = "OPEN"; row.OwnerId = writer; await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task A_report_recommendation_stays_in_its_report_and_is_withheld_when_the_report_changes()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), submitter = Guid.NewGuid(), verifier = Guid.NewGuid(), owner = Guid.NewGuid(); var id = Guid.NewGuid(); string Report(string suffix = "") => $"service-reports/{id}{suffix}?vesselId={SeedVessel.Id}";
        async Task As(Guid actor) { TechActor(host.Services, actor, TechnicalRecordPermissions); await Token(c); }
        await As(author); var equipment = NewEquipment(); using (var created = await Send(c, EquipmentUrl, equipment)) Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var report = await TechOk<ServiceReportDto>(await Send(c, $"service-reports?vesselId={SeedVessel.Id}", new ServiceReportCreateCommand(id, "FICTIONAL-SR-" + Guid.NewGuid().ToString("N")[..6], FictionalService(), new(equipment.Id, null, [], []))));
        await FollowActor(host.Services, c, Guid.NewGuid(), FollowRights); Assert.DoesNotContain((await FollowInbox(c)).Reports, r => r.Id == id);
        RecommendationCreateCommand follow(long revision) => new(Guid.NewGuid(), "SERVICE_REPORT", id, revision, null, null, "TECHNICAL", "NORMAL");
        await AssertCode(await Send(c, FollowPath(), follow(report.Revision)), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        await As(submitter); report = await TechOk<ServiceReportDto>(await Send(c, Report("/submit"), new ServiceReportSubmitCommand(report.Version, report.Hash)));
        await As(verifier); report = await TechOk<ServiceReportDto>(await Send(c, Report("/verify"), new ServiceReportVerifyCommand(report.Version, report.Hash, "VERIFY", FollowWhy)));

        FollowMember(host.Services, owner, FollowRights); foreach (var person in new[] { author, submitter }) FollowMember(host.Services, person, FollowRights);
        await FollowActor(host.Services, c, Guid.NewGuid(), FollowRights); Assert.Equal("FICTIONAL recommendation", Assert.Single((await FollowInbox(c)).Reports, r => r.Id == id).Text);
        var open = await RiskOk<RecommendationDto>(await Send(c, FollowPath(), follow(report.Revision))); Assert.Equal(("FICTIONAL recommendation", "CURRENT", (string?)null), (open.Text, open.Row.Source!.State, open.Row.Title));
        await AssertCode(await Send(c, FollowPath(), follow(report.Revision)), HttpStatusCode.Conflict, "recommendation_exists"); Assert.DoesNotContain((await FollowInbox(c)).Reports, r => r.Id == id);
        // Whoever wrote or sent the report does not follow up its recommendation.
        Assert.Contains(open.Owners, p => p.Id == owner); Assert.DoesNotContain(open.Owners, p => p.Id == author || p.Id == submitter);
        foreach (var person in new[] { author, submitter }) await AssertCode(await Send(c, FollowPath($"/{open.Row.Id}/plan"), new RecommendationPlanCommand(open.Version, person, "NORMAL", null, FollowWhy)), HttpStatusCode.UnprocessableEntity, "separation_of_duties");
        await using (var db = Db()) Assert.Null((await db.RecommendationReviews.SingleAsync(r => r.Id == open.Row.Id, Ct)).Text);

        // Without the right to read service reports the row does not exist: no list entry, no detail, no command.
        await FollowActor(host.Services, c, Guid.NewGuid(), [RecommendationPolicy.ReadPermission, RecommendationPolicy.WritePermission]); var blind = await FollowInbox(c);
        Assert.False(blind.ReportsReadable); Assert.Empty(blind.Reports); Assert.DoesNotContain(blind.Items, r => r.Id == open.Row.Id); Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/" + FollowPath($"/{open.Row.Id}"), Ct)).StatusCode);
        await AssertCode(await FollowStep(c, open, "CANCEL"), HttpStatusCode.NotFound, "resource_not_found");

        await As(verifier); await TechOk<ServiceReportDto>(await Send(c, Report("/amend"), new ServiceReportAmendCommand(report.Version, FollowWhy)));
        await FollowActor(host.Services, c, Guid.NewGuid(), FollowRights); var stale = (await c.GetFromJsonAsync<RecommendationDto>("/api/v1/" + FollowPath($"/{open.Row.Id}"), Ct))!;
        Assert.Equal(("STALE", (string?)null, false), (stale.Row.Source!.State, stale.Text, stale.CanPlan)); Assert.Equal(["CANCEL"], stale.Steps);
        await AssertCode(await Send(c, FollowPath($"/{open.Row.Id}/plan"), new RecommendationPlanCommand(stale.Version, owner, "NORMAL", null, FollowWhy)), HttpStatusCode.Conflict, "source_changed");
        Assert.Equal("CANCELLED", (await RiskOk<RecommendationDto>(await FollowStep(c, stale, "CANCEL"))).Row.State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task Recommendation_rights_are_separate_and_an_automation_is_refused()
    {
        await using var host = Host(); using var c = Client(host); var create = new RecommendationCreateCommand(Guid.NewGuid(), "PERSON", null, null, "FICTIONAL", "FICTIONAL recommendation text", "CREW", "LOW"); var path = "/api/v1/recommendation-inbox?vesselId=";
        await AssertCode(await c.GetAsync(path + SeedVessel.Id, Ct), HttpStatusCode.Forbidden, "permission_denied");
        await FollowActor(host.Services, c, Guid.NewGuid(), [RecommendationPolicy.ReadPermission]); var read = await FollowInbox(c); Assert.False(read.CanWrite); Assert.Equal("NOT_CONFIGURED", read.AiOrigin);
        await AssertCode(await Send(c, FollowPath(), create), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync(path + Guid.NewGuid(), Ct), HttpStatusCode.NotFound, "resource_not_found"); await AssertCode(await c.GetAsync("/api/v1/recommendation-inbox?vesselId=not-a-guid", Ct), HttpStatusCode.BadRequest, "invalid_query");
        await FollowActor(host.Services, c, Guid.NewGuid(), FollowRights, "Agent"); Assert.False((await FollowInbox(c)).CanWrite); await AssertCode(await Send(c, FollowPath(), create), HttpStatusCode.Forbidden, "permission_denied");
    }

    private static RecognitionProgramContent ProgramText(string name = "FICTIONAL recognition") => new(name, new(2026, 1, 1), new(2099, 12, 31), ["FICTIONAL criterion one", "FICTIONAL criterion two"]);
    private static RecognitionNominationContent NominationText() => new("MENTORING", "MENTOR", "FICTIONAL title", "FICTIONAL description of the contribution", new(2026, 6, 1), "FICTIONAL-DOC-7");
    private async Task<RecognitionDto> RecognitionView(HttpClient c) => (await c.GetFromJsonAsync<RecognitionDto>("/api/v1/" + RecognitionRoute, Ct))!;
    private async Task<RecognitionProgramDto> PublishedProgram(IServiceProvider services, HttpClient c)
    {
        Guid writer = Guid.NewGuid(), submitter = Guid.NewGuid(); var id = Guid.NewGuid(); var route = $"{RecognitionRoute}/programs/{id}"; var save = new RecognitionProgramSaveCommand(0, SeedVessel.CompanyId, "FICTIONAL-" + id.ToString("N")[..8].ToUpperInvariant(), ProgramText() with { Criteria = [] });
        await FollowActor(services, c, writer, RecognitionRights); var draft = await RiskOk<RecognitionProgramDto>(await Send(c, route, save, update: true)); Assert.Equal(["criteria"], draft.Missing);
        await AssertCode(await Send(c, $"{RecognitionRoute}/programs/{Guid.NewGuid()}", save, update: true), HttpStatusCode.Conflict, "duplicate_code");
        await AssertCode(await Send(c, route + "/submit", new RecognitionSubmitCommand(draft.Version)), HttpStatusCode.UnprocessableEntity, "recognition_incomplete");
        draft = await RiskOk<RecognitionProgramDto>(await Send(c, route, save with { ExpectedVersion = draft.Version, Content = ProgramText() }, update: true)); Assert.Equal(2, draft.Content.Criteria.Length);
        await FollowActor(services, c, submitter, RecognitionRights); var sent = await RiskOk<RecognitionProgramDto>(await Send(c, route + "/submit", new RecognitionSubmitCommand(draft.Version))); Assert.False(sent.CanDecide);
        RecognitionDecisionCommand decide(RecognitionProgramDto p, string decision) => new(p.Version, decision, FollowWhy, null, false);
        foreach (var person in new[] { writer, submitter }) { await FollowActor(services, c, person, RecognitionRights); await AssertCode(await Send(c, route + "/decision", decide(sent, "APPROVE")), HttpStatusCode.Forbidden, "separation_of_duties"); }
        // Returned and sent again by a third person: the first writer and the first submitter still do not publish.
        await FollowActor(services, c, Guid.NewGuid(), RecognitionRights); var returned = await RiskOk<RecognitionProgramDto>(await Send(c, route + "/decision", decide(sent, "RETURN"))); Assert.Equal("RETURNED", returned.State);
        await FollowActor(services, c, Guid.NewGuid(), RecognitionRights); sent = await RiskOk<RecognitionProgramDto>(await Send(c, route + "/submit", new RecognitionSubmitCommand(returned.Version)));
        foreach (var person in new[] { writer, submitter }) { await FollowActor(services, c, person, RecognitionRights); await AssertCode(await Send(c, route + "/decision", decide(sent, "APPROVE")), HttpStatusCode.Forbidden, "separation_of_duties"); }
        await FollowActor(services, c, Guid.NewGuid(), RecognitionRights); var published = await RiskOk<RecognitionProgramDto>(await Send(c, route + "/decision", decide(sent, "APPROVE"))); Assert.Equal("PUBLISHED", published.State);
        await AssertCode(await Send(c, route, save with { ExpectedVersion = published.Version }, update: true), HttpStatusCode.Conflict, "invalid_state");
        return published;
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task A_nomination_is_decided_by_an_independent_person_and_hidden_from_everybody_else()
    {
        await using var host = Host(); using var c = Client(host); var program = await PublishedProgram(host.Services, c); Guid nominator = Guid.NewGuid(), nominee = Guid.NewGuid(), reviewer = Guid.NewGuid(); var id = Guid.NewGuid(); var route = $"{RecognitionRoute}/nominations/{id}";
        FollowMember(host.Services, nominee, RecognitionRights); await FollowActor(host.Services, c, nominator, [RecognitionPolicy.NominatePermission]);
        var save = new RecognitionNominationSaveCommand(0, program.Id, nominee, NominationText() with { EvidenceReference = null });
        await AssertCode(await Send(c, route, save with { NomineeId = nominator }, update: true), HttpStatusCode.Forbidden, "separation_of_duties"); await AssertCode(await Send(c, route, save with { NomineeId = Guid.NewGuid() }, update: true), HttpStatusCode.UnprocessableEntity, "person_unavailable");
        await AssertCode(await Send(c, route, save with { ProgramId = Guid.NewGuid() }, update: true), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        var draft = await RiskOk<RecognitionNominationDto>(await Send(c, route, save, update: true)); Assert.Equal(("NOT_AVAILABLE", "NOT_AVAILABLE"), (draft.AiImpact, draft.SuggestedPoints)); Assert.Equal(["evidence_reference"], draft.Missing);
        await AssertCode(await Send(c, route + "/submit", new RecognitionSubmitCommand(draft.Version)), HttpStatusCode.UnprocessableEntity, "recognition_incomplete");
        draft = await RiskOk<RecognitionNominationDto>(await Send(c, route, save with { ExpectedVersion = draft.Version, Content = NominationText() }, update: true));
        var sent = await RiskOk<RecognitionNominationDto>(await Send(c, route + "/submit", new RecognitionSubmitCommand(draft.Version)));
        RecognitionDecisionCommand decide(string decision, string[]? answers, bool noConflict = true) => new(sent.Version, decision, FollowWhy, answers, noConflict); string[] met = ["MET", "MET"];

        // Another nominator, a program manager and the nominee with every right: no row, no count, no change of the answer.
        foreach (var rights in new[] { [RecognitionPolicy.NominatePermission], new[] { RecognitionPolicy.ManagePermission, RecognitionPolicy.PublishPermission } })
        { await FollowActor(host.Services, c, Guid.NewGuid(), rights); var other = await RecognitionView(c); Assert.Empty(other.Nominations); Assert.DoesNotContain(id.ToString(), JsonSerializer.Serialize(other), StringComparison.OrdinalIgnoreCase); }
        Leave(host.Services, nominee); await FollowActor(host.Services, c, nominee, RecognitionRights); Assert.Empty((await RecognitionView(c)).Nominations); await AssertCode(await Send(c, route + "/decision", decide("APPROVE", met)), HttpStatusCode.NotFound, "resource_not_found");
        await FollowActor(host.Services, c, nominator, RecognitionRights); await AssertCode(await Send(c, route + "/decision", decide("APPROVE", met)), HttpStatusCode.Forbidden, "separation_of_duties");

        await FollowActor(host.Services, c, reviewer, [RecognitionPolicy.ReviewPermission]); Assert.True(Assert.Single((await RecognitionView(c)).Nominations).CanDecide);
        await AssertCode(await Send(c, route + "/decision", decide("APPROVE", met, false)), HttpStatusCode.UnprocessableEntity, "recognition_conflict_declared"); await AssertCode(await Send(c, route + "/decision", decide("APPROVE", ["MET"])), HttpStatusCode.UnprocessableEntity, "recognition_incomplete");
        var approved = await RiskOk<RecognitionNominationDto>(await Send(c, route + "/decision", decide("APPROVE", ["MET", "NOT_MET"]))); Assert.Equal("APPROVED", approved.State); Assert.Equal(["MET", "NOT_MET"], approved.Assessment);
        // The nominee now sees the approval and not how the draft went back and forth.
        await FollowActor(host.Services, c, nominee, [RecognitionPolicy.NominatePermission]); Assert.Equal("APPROVE", Assert.Single(Assert.Single((await RecognitionView(c)).Nominations).History).ReasonCode);
        await using var db = Db(); var row = await db.RecognitionRecords.AsNoTracking().SingleAsync(r => r.Id == id, Ct);
        Assert.DoesNotContain(await db.AuditEvents.Where(a => a.ResourceId == id).Select(a => a.ChangeSummary).ToArrayAsync(Ct), m => m?.Contains(nominee.ToString(), StringComparison.OrdinalIgnoreCase) == true || m?.Contains("FICTIONAL") == true);
        // The database holds the same rule when the command is bypassed.
        db.RecognitionDecisions.Add(new() { TenantId = row.TenantId, RecordId = id, Revision = 1, Decision = "APPROVE", Reason = FollowWhy, AuthorsJson = row.AuthorsJson, NomineeId = nominee, ActorId = nominee, DecidedAt = DateTimeOffset.UtcNow });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task A_nomination_can_be_withdrawn_and_a_closed_program_takes_no_new_one()
    {
        await using var host = Host(); using var c = Client(host); var program = await PublishedProgram(host.Services, c); Guid nominator = Guid.NewGuid(), nominee = Guid.NewGuid(); FollowMember(host.Services, nominee); await FollowActor(host.Services, c, nominator, RecognitionRights);
        var id = Guid.NewGuid(); var route = $"{RecognitionRoute}/nominations/{id}"; var draft = await RiskOk<RecognitionNominationDto>(await Send(c, route, new RecognitionNominationSaveCommand(0, program.Id, nominee, NominationText()), update: true));
        await FollowActor(host.Services, c, Guid.NewGuid(), RecognitionRights); await AssertCode(await Send(c, route + "/withdraw", new RecognitionReasonCommand(draft.Version, FollowWhy)), HttpStatusCode.Forbidden, "permission_denied");
        await FollowActor(host.Services, c, nominator, RecognitionRights); Assert.Equal("WITHDRAWN", (await RiskOk<RecognitionNominationDto>(await Send(c, route + "/withdraw", new RecognitionReasonCommand(draft.Version, FollowWhy)))).State);
        var waiting = $"{RecognitionRoute}/nominations/{Guid.NewGuid()}"; var second = await RiskOk<RecognitionNominationDto>(await Send(c, waiting, new RecognitionNominationSaveCommand(0, program.Id, nominee, NominationText()), update: true));
        Assert.Equal("CLOSED", (await RiskOk<RecognitionProgramDto>(await Send(c, $"{RecognitionRoute}/programs/{program.Id}/close", new RecognitionReasonCommand(program.Version, FollowWhy)))).State);
        await AssertCode(await Send(c, waiting + "/submit", new RecognitionSubmitCommand(second.Version)), HttpStatusCode.UnprocessableEntity, "recognition_incomplete");
        await AssertCode(await Send(c, $"{RecognitionRoute}/nominations/{Guid.NewGuid()}", new RecognitionNominationSaveCommand(0, program.Id, nominee, NominationText()), update: true), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        await FollowActor(host.Services, c, Guid.NewGuid(), RecognitionRights, "Agent"); await AssertCode(await Send(c, $"{RecognitionRoute}/programs/{Guid.NewGuid()}", new RecognitionProgramSaveCommand(0, SeedVessel.CompanyId, "FICTIONAL-X", ProgramText()), update: true), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task Only_a_simulation_may_name_a_later_date_and_it_stores_no_evaluation()
    {
        await using var host = ApplicabilityHost(); using var client = Client(host); await Token(client); var tenant = seed.Tenants[0].Id;
        var rule = JsonSerializer.SerializeToNode(SixPredicateRule())!; rule["lifecycle"]!["effectiveFrom"] = DateTime.UtcNow.AddYears(1).ToString("yyyy-MM-dd"); rule["when"] = JsonSerializer.SerializeToNode(new { field = "context.mode", @operator = "EQ", value = "SHIP" });
        var created = await RiskOk<RuleDraftDto>(await Send(client, "rules", new RuleAuthorCommand(0, ApplicabilityEngine.Contract, JsonSerializer.SerializeToElement(rule), RegulatoryRegisterFixtures.SourceId(tenant), 1, RegulatoryRegisterFixtures.RequirementId(tenant), 1, "INITIAL_AUTHORING")));
        string at(int years) => DateTimeOffset.UtcNow.AddYears(years).AddDays(1).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        await using var before = Db(); var stored = await before.ApplicabilityEvaluations.CountAsync(Ct);
        Assert.Equal("NOT_CURRENT", Assert.Single((await RiskOk<EvaluationDto>(await Send(client, "applicability/simulate", new EvaluateCommand(SeedVessel.Id, [created.Current.Id])))).Results).Prediction.Result);
        var later = Assert.Single((await RiskOk<EvaluationDto>(await Send(client, "applicability/simulate", new EvaluateCommand(SeedVessel.Id, [created.Current.Id], at(1))))).Results).Prediction; Assert.NotEqual("NOT_CURRENT", later.Result); Assert.False(later.Authoritative);
        await AssertCode(await Send(client, "applicability/simulate", new EvaluateCommand(SeedVessel.Id, [created.Current.Id], at(10))), HttpStatusCode.BadRequest, "invalid_as_of");
        await AssertCode(await Send(client, "applicability/evaluate", new EvaluateCommand(SeedVessel.Id, [created.Current.Id], at(1))), HttpStatusCode.BadRequest, "current_evaluation_requires_server_time");
        Assert.Equal(stored, await before.ApplicabilityEvaluations.CountAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task The_recorded_state_of_a_ship_and_the_boundary_screens_hold_no_invented_value()
    {
        await using var host = Host(); using var c = Client(host); ReportingActor(host.Services, SafetyEventPolicy.ReadPermission); await Token(c);
        var twin = await Command(c, "safety-digital-twin", SeedVessel.Id); Assert.Empty(twin.Indicators); Assert.Empty(twin.Queue); Assert.Contains("safety_events_open", twin.Sections.Select(s => s.Key));
        Assert.All(new[] { "coordination_case", "shore_support", "dpa_receipts", "vessel_position" }, key => Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (PlatformSection(twin, key).State, PlatformSection(twin, key).Total)));
        await AssertCode(await c.GetAsync(CommandPath + "commercial-packages", Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-B")]
    public async Task Follow_up_fixture_is_opt_in_idempotent_and_holds_no_person_or_decision()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) {
            await FollowUpFixtures.AddMissingAsync(db, seed.Companies, seed.Vessels, Ct); await FollowUpFixtures.AddMissingAsync(db, seed.Companies, seed.Vessels, Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db(); var tenant = seed.Tenants[0].Id; var programs = await check.RecognitionRecords.AsNoTracking().ToArrayAsync(Ct); var reviews = await check.RecommendationReviews.AsNoTracking().ToArrayAsync(Ct);
        Assert.Equal((seed.Companies.Count(x => x.TenantId == tenant), seed.Vessels.Count(x => x.TenantId == tenant)), (programs.Length, reviews.Length)); Assert.False(await check.RecognitionDecisions.AnyAsync(Ct));
        Assert.All(programs, p => { Assert.Equal(("PROGRAM", "DRAFT", (Guid?)null), (p.Kind, p.State, p.NomineeId)); Assert.StartsWith("FICTIONAL", p.Code); }); Assert.All(reviews, r => { Assert.Equal(("PERSON", "OPEN", (Guid?)null), (r.Origin, r.State, r.OwnerId)); Assert.StartsWith("FICTIONAL", r.Title); });
    }
}
