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

// 13.05 management-review and management-governance; 63.04 §4-14. Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL
// content only. AUTHORED; execution DEFERRED to the bundle gate.
public sealed partial class DirectoryWorkspaceTests
{
    private const string ReviewWhy = "FICTIONAL recorded reason", ReviewRoute = "governance/reviews";
    private static readonly string[] ReviewPermissions = [ManagementReviewPolicy.ReadPermission, ManagementReviewPolicy.AttendancePermission, ManagementReviewPolicy.WritePermission];
    // Exactly the module rights that the call names; the directory rights of the fixture stay.
    // The name is its own: ReviewActor(services, actor, string kind) of the regulatory tests would win for a single permission.
    private static void GovernanceActor(IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        string[] modules = ["governance.", "hse.", "document.", "assurance."];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => !modules.Any(x => p.StartsWith(x, StringComparison.Ordinal))), .. permissions] };
    }
    private ManagementReviewCreateCommand NewReview() => new(Guid.NewGuid(), SeedVessel.CompanyId, "FICTIONAL-MR-" + Guid.NewGuid().ToString("N")[..6], "PERIODIC", "FICTIONAL yearly review", new(2026, 1, 1), new(2026, 12, 31), null);
    private async Task<ManagementReviewDto> ReviewView(HttpClient c, Guid id) => (await c.GetFromJsonAsync<ManagementReviewDto>($"/api/v1/{ReviewRoute}/{id}", Ct))!;
    private Task<HttpResponseMessage> SaveReview(HttpClient c, ManagementReviewDto r, ReviewPlanContent? plan = null, ReviewMinutesContent? minutes = null, string? key = null, ReviewDecisionContent? decision = null) =>
        Send(c, $"{ReviewRoute}/{r.Id}/draft", new ManagementReviewDraftCommand(r.Version, plan, minutes, key, decision), update: true);
    private Task<HttpResponseMessage> RecordReview(HttpClient c, ManagementReviewDto r, Guid session, string kind, DateTimeOffset? at, string? text, string? disposition = null, Guid? person = null, string? name = null, Guid? replaces = null, string? correction = null) =>
        Send(c, $"{ReviewRoute}/{r.Id}/facts", new ManagementReviewFactCommand(r.Version, Guid.NewGuid(), session, kind, at, disposition, null, person, name, text, replaces, correction));
    private static ReviewPlanContent ReviewPlan(Guid person, params ReviewInputRef[] inputs) => new(null, null, person, [person], [new("A-1", "FICTIONAL agenda item", person, "FICTIONAL expected output", inputs)]);

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task A_review_is_planned_held_and_minuted_and_its_decisions_stay_proposals()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); var other = Guid.NewGuid(); var now = DateTimeOffset.UtcNow; var key = Guid.NewGuid().ToString();
        GovernanceActor(host.Services, author, ReviewPermissions); SafetyMember(host.Services, other); await Token(c);

        // Create: repeatable with the same key, one number per company.
        var create = NewReview(); var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, create, key));
        Assert.Equal(("DRAFT", 1L, "POLICY_UNAVAILABLE", "UNASSESSED"), (draft.State, draft.Revision, draft.ApprovalState, draft.CurrentUse));
        Assert.Equal(1L, (await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, create, key))).Revision);
        await AssertCode(await Send(c, ReviewRoute, create with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "duplicate_code");
        await AssertCode(await Send(c, ReviewRoute, NewReview() with { Kind = "EXTRAORDINARY" }), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Send(c, ReviewRoute, NewReview() with { CompanyId = seed.Companies.First(x => x.TenantId != seed.Tenants[0].Id).Id }), HttpStatusCode.UnprocessableEntity, "company_unavailable");

        // Plan: an older version and an unknown person are refused.
        var planned = await RiskOk<ManagementReviewDto>(await SaveReview(c, draft, ReviewPlan(author)));
        Assert.Equal(["meeting_window", ManagementReviewPolicy.PolicyMissing], planned.Plan!.Missing);
        await AssertCode(await SaveReview(c, draft, ReviewPlan(author)), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await SaveReview(c, planned, ReviewPlan(Guid.NewGuid())), HttpStatusCode.UnprocessableEntity, "person_unavailable");
        await AssertCode(await SaveReview(c, planned, minutes: new(null, null, null, null)), HttpStatusCode.Conflict, "invalid_state");

        // Meeting, attendance and a correction that keeps the original.
        var session = Guid.NewGuid();
        var started = await RiskOk<ManagementReviewDto>(await RecordReview(c, planned, session, "SESSION_START", now.AddHours(-3), ReviewWhy)); Assert.Equal(("IN_PROGRESS", (Guid?)session), (started.State, started.OpenSessionId));
        await AssertCode(await SaveReview(c, started, minutes: new(null, null, null, null)), HttpStatusCode.UnprocessableEntity, "management_review_incomplete");
        await AssertCode(await RecordReview(c, started, session, "ATTENDANCE", now.AddHours(-5), null, "PRESENT_REPORTED", other), HttpStatusCode.Conflict, "fact_clock_invalid");
        var present = await RiskOk<ManagementReviewDto>(await RecordReview(c, started, session, "ATTENDANCE", now.AddHours(-2), null, "PRESENT_REPORTED", other));
        var wrong = present.Facts.Single(f => f.Kind == "ATTENDANCE");
        var corrected = await RiskOk<ManagementReviewDto>(await RecordReview(c, present, session, "ATTENDANCE", now.AddHours(-2), null, "PRESENT_REPORTED", name: "FICTIONAL guest", replaces: wrong.Id, correction: ReviewWhy));
        Assert.Equal([false, true], corrected.Facts.Where(f => f.Kind == "ATTENDANCE").Select(f => f.Current));
        var ended = await RiskOk<ManagementReviewDto>(await RecordReview(c, corrected, session, "SESSION_FINISH", now.AddHours(-1), ReviewWhy, "COMPLETED_REPORTED")); Assert.Null(ended.OpenSessionId);

        // A decision with a commitment, then the minutes. A correction of a text is a new revision.
        var commitment = new ReviewCommitmentSpec("C-1", "RESOURCE_REVIEW", "FICTIONAL deliverable", author, new(2027, 3, 31), "FICTIONAL criterion", other, new(2027, 4, 1), new(2027, 6, 30));
        var decided = await RiskOk<ManagementReviewDto>(await SaveReview(c, ended, key: "D-1", decision: new("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL decision", [commitment])));
        var revised = await RiskOk<ManagementReviewDto>(await SaveReview(c, decided, key: "D-1", decision: new("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL corrected decision", [commitment])));
        var decision = Assert.Single(revised.Decisions); Assert.Equal((2L, "FICTIONAL corrected decision"), (decision.Revision, decision.Content.Statement)); Assert.Equal([ManagementReviewPolicy.PolicyMissing], decision.Missing);
        var minuted = await RiskOk<ManagementReviewDto>(await SaveReview(c, revised, minutes: new("GAPS_IDENTIFIED", "FICTIONAL summary", null, null)));
        Assert.Equal(["plan_incomplete", ManagementReviewPolicy.PolicyMissing], minuted.Minutes!.Missing);
        Assert.Equal(("IN_PROGRESS", "POLICY_UNAVAILABLE", false), (minuted.State, minuted.ApprovalState, minuted.CanCancel));

        var row = (await c.GetFromJsonAsync<ManagementReviewPageDto>("/api/v1/" + ReviewRoute, Ct))!.Items.Single(i => i.Id == draft.Id);
        Assert.Equal((1, 1, 1, (DateOnly?)new DateOnly(2027, 3, 31)), (row.Meetings, row.Decisions, row.Commitments, row.EarliestDue));
        await using var db = Db();
        Assert.Equal(2, await db.ManagementReviewItems.CountAsync(i => i.ReviewId == draft.Id && i.Kind == "DECISION", Ct)); Assert.Equal(minuted.Revision, await db.ManagementReviewEvents.CountAsync(e => e.ReviewId == draft.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task A_cancelled_review_keeps_its_reason_and_can_be_planned_again()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); GovernanceActor(host.Services, author, ReviewPermissions); await Token(c);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview()));
        await AssertCode(await Send(c, $"{ReviewRoute}/{draft.Id}/cancel", new ManagementReviewReasonCommand(draft.Version, "short")), HttpStatusCode.BadRequest, "invalid_request");
        var cancelled = await RiskOk<ManagementReviewDto>(await Send(c, $"{ReviewRoute}/{draft.Id}/cancel", new ManagementReviewReasonCommand(draft.Version, ReviewWhy)));
        Assert.Equal(("CANCELLED", "CANCEL", ReviewWhy), (cancelled.State, cancelled.History[0].ReasonCode, cancelled.History[0].Reason));
        Assert.Equal("CANCELLED", (await RiskOk<ManagementReviewDto>(await SaveReview(c, cancelled, ReviewPlan(author)))).State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task Attendance_is_read_and_recorded_only_with_its_own_permission()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); GovernanceActor(host.Services, author, ReviewPermissions); await Token(c);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview())); var session = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var started = await RiskOk<ManagementReviewDto>(await RecordReview(c, draft, session, "SESSION_START", now.AddHours(-2), ReviewWhy));
        var present = await RiskOk<ManagementReviewDto>(await RecordReview(c, started, session, "ATTENDANCE", now.AddHours(-1), null, "PRESENT_REPORTED", name: "FICTIONAL present person"));

        GovernanceActor(host.Services, author, ManagementReviewPolicy.ReadPermission, ManagementReviewPolicy.WritePermission); await Token(c);
        var body = await c.GetStringAsync($"/api/v1/{ReviewRoute}/{draft.Id}", Ct); Assert.DoesNotContain("FICTIONAL present person", body); Assert.DoesNotContain("\"ATTENDANCE\"", body); Assert.Contains("ACCESS_REQUIRED", body);
        await AssertCode(await RecordReview(c, present, session, "ATTENDANCE", now.AddHours(-1), null, "PRESENT_REPORTED", name: "FICTIONAL guest"), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task A_review_reader_neither_creates_nor_gets_the_choices_of_the_editor()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); GovernanceActor(host.Services, author, ReviewPermissions); await Token(c);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview()));
        GovernanceActor(host.Services, author, ManagementReviewPolicy.ReadPermission); await Token(c);
        Assert.False((await ReviewView(c, draft.Id)).CanSavePlan);
        await AssertCode(await Send(c, ReviewRoute, NewReview()), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync("/api/v1/governance/review-options", Ct), HttpStatusCode.Forbidden, "permission_denied");
        // The write permission in the hands of an AI or a service gives neither the record nor its choices.
        GovernanceActor(host.Services, author, ReviewPermissions); var members = host.Services.GetRequiredService<FederationSettings>().Memberships; var human = members[0];
        foreach (var kind in new[] { "AI", "Service" })
        {
            members[0] = human with { ActorKind = kind }; await Token(c);
            await AssertCode(await Send(c, ReviewRoute, NewReview()), HttpStatusCode.Forbidden, "permission_denied");
            await AssertCode(await c.GetAsync("/api/v1/governance/review-options", Ct), HttpStatusCode.Forbidden, "permission_denied");
        }
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task The_review_list_refuses_an_unknown_filter()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); GovernanceActor(host.Services, author, ReviewPermissions); await Token(c);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview()));
        Assert.Contains((await c.GetFromJsonAsync<ManagementReviewPageDto>("/api/v1/" + ReviewRoute, Ct))!.Items, r => r.Id == draft.Id);
        await AssertCode(await c.GetAsync($"/api/v1/{ReviewRoute}?companyId={SeedVessel.CompanyId}", Ct), HttpStatusCode.BadRequest, "invalid_query");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task Reviews_never_reach_a_vessel_only_account()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); GovernanceActor(host.Services, author, ReviewPermissions); await Token(c);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview()));
        var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { TenantWideRead = false, TenantWideManage = false, VesselGrants = [new(SeedVessel.Id, true)] }; await Token(c);
        await AssertCode(await c.GetAsync("/api/v1/" + ReviewRoute, Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await c.GetAsync($"/api/v1/{ReviewRoute}/{draft.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task A_linked_record_outside_the_readers_access_is_neither_named_nor_counted_nor_lost()
    {
        await using var host = Host(); using var c = Client(host); var author = Guid.NewGuid(); string[] withChange = [.. ReviewPermissions, .. MocPermissions, "hse.risk.read"];
        GovernanceActor(host.Services, author, withChange); await Token(c);
        var change = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(null)))); var link = new ReviewInputRef("CHANGE", change.Id);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview()));
        Assert.Contains((await c.GetFromJsonAsync<ManagementReviewOptionsDto>("/api/v1/governance/review-options", Ct))!.Inputs, i => i.Id == change.Id);
        await AssertCode(await SaveReview(c, draft, ReviewPlan(author, new ReviewInputRef("CHANGE", Guid.NewGuid()))), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        var planned = await RiskOk<ManagementReviewDto>(await SaveReview(c, draft, ReviewPlan(author, link)));
        var input = Assert.Single(planned.Inputs); Assert.Equal((change.MocNo, $"/app/management-of-change/{SeedVessel.Id}?id={change.Id}"), (input.Label, input.Href)); Assert.True(planned.Plan!.InputsComplete);

        // Without the change permission the link is gone from the answer, but a save keeps it and cannot drop its agenda item unseen.
        GovernanceActor(host.Services, author, ReviewPermissions); await Token(c);
        var body = await c.GetStringAsync($"/api/v1/{ReviewRoute}/{draft.Id}", Ct); Assert.DoesNotContain(change.Id.ToString(), body); Assert.DoesNotContain(change.MocNo, body);
        var partial = await ReviewView(c, draft.Id); Assert.Empty(partial.Inputs); Assert.False(partial.Plan!.InputsComplete);
        await AssertCode(await SaveReview(c, partial, ReviewPlan(author, link)), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        await AssertCode(await SaveReview(c, partial, ReviewPlan(author) with { Agenda = [] }), HttpStatusCode.UnprocessableEntity, "scope_incomplete");
        await RiskOk<ManagementReviewDto>(await SaveReview(c, partial, ReviewPlan(author)));
        GovernanceActor(host.Services, author, withChange); await Token(c); Assert.Equal(change.Id, Assert.Single((await ReviewView(c, draft.Id)).Inputs).Id);
    }

    // Both screens read only these answers, so equal answers mean equal screens.
    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task Confidential_safety_reports_change_no_review_answer_and_cannot_be_linked()
    {
        await using var host = Host(); using var c = Client(host); var lead = Guid.NewGuid(); string[] everything = [.. ReviewPermissions, .. SafetyPermissions, SafetyEventPolicy.IdentityPermission, "hse.risk.read", MocPolicy.ReadPermission];
        GovernanceActor(host.Services, lead, everything); await Token(c);
        var draft = await RiskOk<ManagementReviewDto>(await Send(c, ReviewRoute, NewReview()));
        // The people list follows the accounts the test configures, not the report.
        static string Stable(string body) { using var json = JsonDocument.Parse(body); return string.Join('\n', json.RootElement.EnumerateObject().Where(p => p.Name != "people").Select(p => p.Name + "=" + p.Value.GetRawText())); }
        async Task<string[]> Snapshot()
        {
            GovernanceActor(host.Services, lead, everything); await Token(c); var bodies = new List<string>();
            foreach (var path in new[] { ReviewRoute, "governance/review-options", $"{ReviewRoute}/{draft.Id}" }) bodies.Add(Stable(await c.GetStringAsync("/api/v1/" + path, Ct)));
            return [.. bodies];
        }
        var before = await Snapshot();
        var reported = await TrackedSafetyEvent(c, host.Services, SafetyEventPolicy.Confidential, Guid.NewGuid(), lead, Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(before, await Snapshot());
        await AssertCode(await SaveReview(c, draft, ReviewPlan(lead, new ReviewInputRef("SAFETY_EVENT", reported.Id))), HttpStatusCode.BadRequest, "invalid_request");
        foreach (var kind in ManagementReviewPolicy.InputKinds)
            await AssertCode(await SaveReview(c, draft, ReviewPlan(lead, new ReviewInputRef(kind, reported.Id))), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-MGMT-REVIEW")]
    public async Task Management_review_fixture_is_opt_in_idempotent_fictional_and_holds_no_meeting()
    {
        await using (var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString(), seed), Guid.Empty, ActorContext.SeedImport(), true))
        await using (var tx = await db.Database.BeginTransactionAsync(Ct)) {
            await ManagementReviewFixtures.AddMissingAsync(db, seed.Companies, Ct); await ManagementReviewFixtures.AddMissingAsync(db, seed.Companies, Ct); await tx.CommitAsync(Ct);
        }
        await using var check = Db(); var ids = seed.Companies.Where(x => x.TenantId == seed.Tenants[0].Id).Select(x => ManagementReviewFixtures.ReviewId(x.Id)).ToArray();
        var rows = await check.ManagementReviews.Where(r => ids.Contains(r.Id)).ToArrayAsync(Ct); Assert.Equal(ids.Length, rows.Length);
        Assert.All(rows, r => { Assert.Equal(("DRAFT", "SyntheticUnverified", 1L), (r.State, r.Provenance, r.Revision)); Assert.StartsWith("FICTIONAL", r.Title); });
        Assert.False(await check.ManagementReviewFacts.AnyAsync(Ct)); Assert.False(await check.ManagementReviewItems.AnyAsync(Ct));
        await using var host = Host(); using var c = Client(host); GovernanceActor(host.Services, Guid.NewGuid(), ReviewPermissions); await Token(c);
        var id = ManagementReviewFixtures.ReviewId(SeedVessel.CompanyId); var synthetic = await ReviewView(c, id);
        var cancelled = await RiskOk<ManagementReviewDto>(await Send(c, $"{ReviewRoute}/{id}/cancel", new ManagementReviewReasonCommand(synthetic.Version, ReviewWhy))); Assert.Equal(("CANCELLED", "SyntheticUnverified"), (cancelled.State, cancelled.Provenance));
    }
}
