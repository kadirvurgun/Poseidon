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

// Company rules and the steps they open: 50.01 §14-15, 60.01 paragraph 239-302, 63.04 §9-14. Real host and owned PostgreSQL; synthetic people and
// FICTIONAL content only. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string OpenWhy = "FICTIONAL recorded reason";
    private static string[] RulePermissions => [CompanyRulePolicy.ReadPermission, CompanyRulePolicy.DraftPermission, CompanyRulePolicy.ApprovePermission];
    private static string[] MocStepPermissions => [.. RiskPermissions, .. MocPermissions, MocPolicy.ImplementPermission, MocPolicy.VerifyPermission];

    // Entered by one person and approved by another one; the membership of the caller is put back afterwards.
    private async Task<CompanyRuleDto> OpenRule(HttpClient c, IServiceProvider services, string kind, CompanyRuleContent? content = null)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var before = settings.Memberships[0];
        async Task As(Guid actor) { settings.Memberships[0] = before with { ActorId = actor, ActorKind = "Human", Permissions = [.. before.Permissions.Except(RulePermissions), .. RulePermissions] }; await Token(c); }
        await As(Guid.NewGuid()); var draft = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", new CompanyRuleCommand(Guid.NewGuid(), kind, null, content ?? CompanyRuleFixtures.Example(kind))));
        await As(Guid.NewGuid()); var approved = await RiskOk<CompanyRuleDto>(await Send(c, $"company-rules/{draft.Id}/decision", new CompanyRuleDecisionCommand(draft.Version, draft.Hash, "APPROVE", OpenWhy)));
        settings.Memberships[0] = before; await Token(c); return approved;
    }

    [Fact]
    [Trait("Requirement", "OPEN-GOVERNANCE")]
    public async Task A_company_rule_is_approved_by_another_person_and_a_new_version_replaces_it()
    {
        await using var host = Host(); using var c = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var plain = settings.Memberships[0]; Guid author = Guid.NewGuid(), approver = Guid.NewGuid();
        async Task As(Guid actor, params string[] permissions) { settings.Memberships[0] = plain with { ActorId = actor, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(RulePermissions), .. permissions] }; await Token(c); }
        Task<HttpResponseMessage> Decide(CompanyRuleDto r, string decision = "APPROVE") => Send(c, $"company-rules/{r.Id}/decision", new CompanyRuleDecisionCommand(r.Version, r.Hash, decision, OpenWhy));
        await As(author); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/company-rules", Ct)).StatusCode);
        await As(author, RulePermissions); var kind = CompanyRulePolicy.VoyageClosure; var example = CompanyRuleFixtures.Example(kind);
        var draft = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", new CompanyRuleCommand(Guid.NewGuid(), kind, null, example with { RequireDeparture = null }))); Assert.Equal(["require_departure"], draft.Missing);
        await AssertCode(await Send(c, "company-rules", new CompanyRuleCommand(Guid.NewGuid(), kind, null, example)), HttpStatusCode.Conflict, "version_conflict");
        await As(approver, RulePermissions); await AssertCode(await Decide(draft), HttpStatusCode.UnprocessableEntity, "rule_incomplete");
        await As(author, RulePermissions); draft = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", new CompanyRuleCommand(draft.Id, kind, draft.Version, example))); Assert.False(draft.CanApprove);
        await AssertCode(await Decide(draft), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(approver, RulePermissions); var first = await RiskOk<CompanyRuleDto>(await Decide(draft)); Assert.Equal(("APPROVED", 1L, (Guid?)approver), (first.State, first.Revision, first.ApprovedBy));
        await AssertCode(await Send(c, "company-rules", new CompanyRuleCommand(first.Id, kind, first.Version, example)), HttpStatusCode.Conflict, "invalid_state");
        var second = await OpenRule(c, host.Services, kind, example with { Title = "FICTIONAL second version" }); Assert.Equal(2, second.Revision);
        var list = (await c.GetFromJsonAsync<CompanyRuleListDto>("/api/v1/company-rules", Ct))!; Assert.Equal(("SUPERSEDED", "APPROVED"), (list.Items.Single(r => r.Id == first.Id).State, list.Items.Single(r => r.Id == second.Id).State));
        Assert.Equal("WITHDRAWN", (await RiskOk<CompanyRuleDto>(await Decide(list.Items.Single(r => r.Id == second.Id), "WITHDRAW"))).State);
        await using var db = Db(); var id = first.Id;
        // Raw SQL on purpose: the trigger refuses a rewrite without the application.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE config."CompanyRules" SET "ContentJson"='changed' WHERE "Id"={id}""", Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
    }

    // UXF-04: "Sil" in the rules grid discards a draft; the row stays WITHDRAWN with its writers, and an approved revision is never discarded.
    [Fact]
    [Trait("Requirement", "UXF-04")]
    public async Task A_rule_draft_is_discarded_as_withdrawn_and_an_approved_rule_is_not()
    {
        await using var host = Host(); using var c = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var plain = settings.Memberships[0]; Guid author = Guid.NewGuid();
        async Task As(Guid actor, params string[] permissions) { settings.Memberships[0] = plain with { ActorId = actor, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(RulePermissions), .. permissions] }; await Token(c); }
        Task<HttpResponseMessage> Discard(CompanyRuleDto r) => Send(c, $"company-rules/{r.Id}/discard", new CompanyRuleDiscardCommand(r.Version, r.Hash));
        var kind = CompanyRulePolicy.VoyageClosure;
        await As(author, CompanyRulePolicy.ReadPermission, CompanyRulePolicy.DraftPermission);
        var draft = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", new CompanyRuleCommand(Guid.NewGuid(), kind, null, CompanyRuleFixtures.Example(kind))));
        await As(author, CompanyRulePolicy.ReadPermission); await AssertCode(await Discard(draft), HttpStatusCode.Forbidden, "permission_denied");
        await As(author, CompanyRulePolicy.ReadPermission, CompanyRulePolicy.DraftPermission);
        await AssertCode(await Send(c, $"company-rules/{draft.Id}/discard", new CompanyRuleDiscardCommand(draft.Version, new string('0', 64))), HttpStatusCode.Conflict, "version_conflict");
        var discarded = await RiskOk<CompanyRuleDto>(await Discard(draft));
        Assert.Equal(("WITHDRAWN", CompanyRulePolicy.DiscardedReason, false), (discarded.State, discarded.EndReason, discarded.CanEdit));
        // A new draft of the same kind can be entered at once; its revision follows the discarded one.
        var next = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", new CompanyRuleCommand(Guid.NewGuid(), kind, null, CompanyRuleFixtures.Example(kind)))); Assert.Equal(2, next.Revision);
        var approved = await OpenRule(c, host.Services, CompanyRulePolicy.Arrival);
        await As(author, RulePermissions); await AssertCode(await Discard(approved), HttpStatusCode.Conflict, "invalid_state");
    }

    [Fact]
    [Trait("Requirement", "OPEN-GOVERNANCE")]
    public async Task A_change_is_assessed_approved_applied_verified_and_closed_with_the_company_method()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), worker = Guid.NewGuid(), checker = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid()); var rule = await OpenRule(c, host.Services, CompanyRulePolicy.MocImpact);
        async Task As(Guid actor) { HseActor(host.Services, actor, MocStepPermissions); await Token(c); }
        RuleAnswer[] answers(string first) => [.. rule.Content.Items.Select((i, n) => new RuleAnswer(i.Key, n == 0 ? first : "NOT_AFFECTED", n == 0 && first == "AFFECTED" ? "FICTIONAL effect" : null))];
        Task<HttpResponseMessage> Impact(MocDto m, string first) => Send(c, MocPath($"/{m.Id}/impact"), new MocImpactCommand(m.Version, m.Hash, rule.Id, answers(first)));
        Task<HttpResponseMessage> Step(MocDto m, string action, MocStepDetail? detail = null) => Send(c, MocPath($"/{m.Id}/steps"), new MocStepCommand(m.Version, m.Hash, action, detail ?? MocStepDetail.Empty, OpenWhy));
        await As(author); var m = await RiskOk<MocDto>(await Send(c, MocPath(), new MocCreateCommand(Guid.NewGuid(), MocNumber(), MocPlan(risk.Id) with { WindowFrom = now.AddHours(-1), WindowTo = now.AddDays(1) })));
        Assert.Equal((true, false, "UNKNOWN"), (m.CanAssessImpact, m.CanSubmit, m.ImpactState)); Assert.Equal(rule.Id, m.Method!.Id);
        // Unknown never counts as an answer.
        m = await RiskOk<MocDto>(await Impact(m, "UNKNOWN")); Assert.Equal(("INCOMPLETE", "UNKNOWN", false), (m.Impact!.State, m.ImpactState, m.CanSubmit));
        m = await RiskOk<MocDto>(await Impact(m, "AFFECTED")); Assert.Equal(("COMPLETE", "COMPLETE", true, 1L), (m.Impact!.State, m.ImpactState, m.CanSubmit, m.Impact.Rule.Revision));
        // An edit needs a new assessment.
        m = await RiskOk<MocDto>(await Send(c, MocPath($"/{m.Id}/draft"), new MocUpdateCommand(m.Version, m.Content with { Title = "FICTIONAL changed title" }), update: true)); Assert.Null(m.Impact); m = await RiskOk<MocDto>(await Impact(m, "AFFECTED"));
        m = await RiskOk<MocDto>(await Send(c, MocPath($"/{m.Id}/submit"), new MocSubmitCommand(m.Version, m.Hash, OpenWhy)));
        foreach (var type in MocPolicy.ReviewTypes) { await As(Guid.NewGuid()); m = await RiskOk<MocDto>(await Send(c, MocPath($"/{m.Id}/reviews"), new MocReviewCommand(m.Version, m.Hash, type, "APPROVE", OpenWhy))); }
        await As(Guid.NewGuid()); m = await RiskOk<MocDto>(await Send(c, MocPath($"/{m.Id}/approve"), new MocApproveCommand(m.Version, m.Hash, OpenWhy))); Assert.Equal("APPROVED", m.State);

        await As(worker); await AssertCode(await Step(m, "APPLY"), HttpStatusCode.UnprocessableEntity, "moc_incomplete");
        m = await RiskOk<MocDto>(await Step(m, "APPLY", MocStepDetail.Empty with { PlanRef = "FICTIONAL-WO-1" })); Assert.Equal(("IMPLEMENTING", "APPLIED_NOT_VERIFIED"), (m.State, m.CurrentUse));
        // Work that nobody recorded is never verified; the change goes back and the work is recorded.
        m = await RiskOk<MocDto>(await Step(m, "SUBMIT_VERIFICATION", MocStepDetail.Empty with { Targets = ["FICTIONAL-TARGET-1"], Deviations = "FICTIONAL not recorded", Criteria = [new("C1", "YES", null)] }));
        await As(checker); await AssertCode(await Step(m, "VERIFY_PASS"), HttpStatusCode.UnprocessableEntity, "moc_incomplete"); m = await RiskOk<MocDto>(await Step(m, "VERIFY_FAIL")); await As(worker);
        m = await RiskOk<MocDto>(await Step(m, "FACT", MocStepDetail.Empty with { ObservedAt = now.AddMinutes(-1), Targets = ["FICTIONAL-TARGET-1"], EvidenceRefs = ["FICTIONAL-PHOTO-1"] }));
        m = await RiskOk<MocDto>(await Step(m, "SUBMIT_VERIFICATION", MocStepDetail.Empty with { Criteria = [new("C1", "YES", null)] })); Assert.DoesNotContain("VERIFY_PASS", m.StepActions);
        await AssertCode(await Step(m, "VERIFY_PASS"), HttpStatusCode.Forbidden, "separation_of_duties");
        var row = (await c.GetFromJsonAsync<SafetyWorkView>(HsePath("safety-work"), Ct))!.Items.Single(i => i.Owner == "CHANGE" && i.Id == m.Id); Assert.Equal(("VERIFY_CHANGE", false), (row.NextAction, row.Mine));
        await As(checker); Assert.Contains("VERIFY_PASS", (await c.GetFromJsonAsync<MocDto>("/api/v1/" + MocPath($"/{m.Id}"), Ct))!.StepActions);
        m = await RiskOk<MocDto>(await Step(m, "VERIFY_PASS")); m = await RiskOk<MocDto>(await Step(m, "CLOSE", MocStepDetail.Empty with { Communication = "FICTIONAL talk held" })); Assert.Equal(("CLOSED", "VERIFIED", 7), (m.State, m.CurrentUse, m.Steps.Length));

        // Going back is a decision of its own with its own assessment.
        await As(worker); m = await RiskOk<MocDto>(await Step(m, "ROLLBACK_REQUEST")); Assert.Equal("REVIEW_REQUIRED", m.CurrentUse);
        await As(checker); await AssertCode(await Step(m, "ROLLBACK_APPROVE"), HttpStatusCode.UnprocessableEntity, "moc_incomplete"); await As(worker); m = await RiskOk<MocDto>(await Impact(m, "AFFECTED")); Assert.Equal("ROLLBACK", m.RollbackImpact!.Purpose);
        await As(checker); m = await RiskOk<MocDto>(await Step(m, "ROLLBACK_APPROVE")); Assert.Equal("ROLLBACK_AUTHORIZED", m.State);
        await using var db = Db(); Assert.Equal(m.Revision, await db.MocRevisions.CountAsync(r => r.MocId == m.Id, Ct)); var id = m.Id;
        var audit = await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct); Assert.DoesNotContain(audit, e => e.ChangeSummary?.Contains("FICTIONAL", StringComparison.Ordinal) == true);
        // Raw SQL on purpose: the trigger refuses a verification by the person who did the work.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO hse."MocSteps" ("TenantId","VesselId","MocId","Revision","Action","DetailJson","ActorId","RecordedAt")
            SELECT "TenantId","VesselId","MocId",1,'VERIFY_PASS',"DetailJson",{worker},"RecordedAt" FROM hse."MocSteps" WHERE "MocId"={id} AND "Action"='APPLY'
            """, Ct));
    }

    [Fact]
    [Trait("Requirement", "OPEN-GOVERNANCE")]
    public async Task An_arrival_is_released_by_another_master_and_the_voyage_is_closed_by_a_person_who_wrote_none_of_it()
    {
        await using var host = Host(); using var c = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var now = DateTimeOffset.UtcNow; var ship = Guid.NewGuid();
        // A ship without any record: its sources are open points, never a failure and never an approval.
        await using (var add = Db()) { add.Vessels.Add(new() { TenantId = SeedVessel.TenantId, Id = ship, CompanyId = SeedVessel.CompanyId, Code = "SYN-OPEN-" + ship.ToString("N")[..6], Name = "FICTIONAL ship", Kind = VesselKind.Ship }); await add.SaveChangesAsync(Ct); }
        var closure = await OpenRule(c, host.Services, CompanyRulePolicy.VoyageClosure); string[] everything = [.. VoyageAll, VoyagePolicy.ClosePermission, "equipment.read", "maintenance.read", "workorder.read", "defect.read", "spare.read",
            "certificate.read", .. ControlStatusPermissions, "crew.read", "crew.eligibility.read", SafetyEventPolicy.ReadPermission]; var plain = settings.Memberships[0];
        Guid writer = Guid.NewGuid(), master = Guid.NewGuid(), closer = Guid.NewGuid();
        async Task<Guid> As(Guid actor)
        {
            var grant = new ShipOperationsAuthority(Guid.NewGuid(), ship, ArrivalAssessmentPolicy.Scope, Guid.Parse(plain.RoleReferences![0]), "Master", "FICTIONAL owned-test appointment", now.AddDays(-1), now.AddDays(1));
            settings.Memberships[0] = plain with { ActorId = actor, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(everything), .. everything], ShipOperationsAuthorities = [grant] }; await Token(c); return grant.Id;
        }
        await As(writer); var root = VesselPath(ship); var start = now.AddHours(-5); var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-OPEN", "FICTIONAL port A", "FICTIONAL port B", start, now.AddDays(1), null));
        var item = $"{root}/voyages/{voyage.Id}"; var saved = await Accepted(c, root + "/voyages", voyage); saved = await Accepted(c, item + "/state", new VoyageStateCommand(saved.Version, "PLAN", null));
        saved = await Accepted(c, item + "/actuals", new VoyageActualCommand(saved.Version, "DEPARTURE", now.AddHours(-4), null));
        await Accepted(c, item + "/arrival-assessments", new ArrivalAssessmentCommand(saved.Version, null, null)); var checklist = await OpenRule(c, host.Services, CompanyRulePolicy.Arrival, CompanyRuleFixtures.Example(CompanyRulePolicy.Arrival) with { AcceptableAreas = CompanyRulePolicy.ArrivalComponents });
        Assert.Contains("rule_changed", await Refused(c, item + "/arrival-assessments", new ArrivalAssessmentCommand(saved.Version, null, null), HttpStatusCode.Conflict));
        RuleAnswer[] answers = [.. checklist.Content.Items.Select(i => new RuleAnswer(i.Key, i.Key == "WEATHER" ? "UNKNOWN" : "YES", null))];
        var first = await Accepted(c, item + "/arrival-assessments", new ArrivalAssessmentCommand(saved.Version, checklist.Id, answers)); var decisions = $"{root}/arrival-assessments/{first.Id}/decisions";
        async Task<ArrivalVoyageRow> Row() => Assert.Single((await Read<ArrivalReadinessView>(c, root + "/arrival-assessments")).Voyages);
        var row = await Row(); Assert.Equal(("REVIEW_REQUIRED", "CURRENT", checklist.Id), (row.Assessments[0].State, row.Assessments[0].Mode, row.Assessments[0].Rule!.Id)); Assert.Equal("separation_of_duties", row.ReleaseRefusal);
        ArrivalDecisionCommand release(Guid authority, params string[] components) => new(0, "RELEASE", OpenWhy, authority, [.. components.Select(x => new ArrivalCondition(x, "FICTIONAL safeguard of the Master"))]);
        Assert.Contains("separation_of_duties", await Refused(c, decisions, release(await As(writer), row.ReleaseConditions), HttpStatusCode.Forbidden));
        var appointment = await As(master); row = await Row(); Assert.Null(row.ReleaseRefusal); Assert.Contains("weather", row.ReleaseConditions);
        Assert.Contains("arrival_conditions_open", await Refused(c, decisions, release(appointment), HttpStatusCode.UnprocessableEntity));
        await Accepted(c, decisions, release(appointment, row.ReleaseConditions)); row = await Row(); Assert.Equal(("RELEASE", true, row.ReleaseConditions.Length), (row.Decisions[0].Decision, row.Decisions[0].Current, row.Decisions[0].Conditions.Length));

        // A source that opened after the assessment needs a new one, also when its component was accepted before.
        await using (var add = Db()) { add.Defects.Add(new() { TenantId = SeedVessel.TenantId, VesselId = ship, Id = Guid.NewGuid(), SourceVersion = DefectPolicy.SourceVersion, Hash = new string('0', 64), SavedAt = now }); await add.SaveChangesAsync(Ct); }
        Assert.Contains("assessment_stale", await Refused(c, decisions, release(appointment, row.ReleaseConditions) with { ExpectedSequence = 1 }, HttpStatusCode.Conflict));

        RuleAnswer[] done = [.. closure.Content.Items.Select(i => new RuleAnswer(i.Key, "YES", null))]; VoyageCloseCommand close() => new(saved.Version, closure.Id, done, OpenWhy);
        await As(closer); Assert.Contains("voyage_not_arrived", await Refused(c, item + "/closure", close(), HttpStatusCode.UnprocessableEntity));
        await As(writer); saved = await Accepted(c, item + "/actuals", new VoyageActualCommand(saved.Version, "ARRIVAL", now.AddMinutes(-2), null)); Assert.Contains("separation_of_duties", await Refused(c, item + "/closure", close(), HttpStatusCode.Forbidden)); Assert.False((await Read<VoyageView>(c, item)).CanClose);
        await As(closer); Assert.True((await Read<VoyageView>(c, item)).CanClose); saved = await Accepted(c, item + "/closure", close());
        var view = await Read<VoyageView>(c, item); Assert.Equal(("CLOSED", "ARRIVED", closure.Id), (view.Voyage.State, view.Voyage.Phase, Assert.Single(view.Closures).Rule.Id));
        // A time changed after the closing contradicts it and is shown as such.
        await As(writer); await Accepted(c, item + "/actuals", new VoyageActualCommand(saved.Version, "ARRIVAL", now.AddMinutes(-1), "FICTIONAL wrong clock")); Assert.Equal("CONFLICT", (await Read<VoyageView>(c, item)).Voyage.Phase);
        await using var db = Db(); Assert.Empty(await db.DepartureDecisions.Where(d => d.VesselId == ship).ToArrayAsync(Ct)); await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""DELETE FROM ship."VoyageClosures" WHERE "VesselId"={ship}""", Ct));
    }

    [Fact]
    [Trait("Requirement", "OPEN-GOVERNANCE")]
    public async Task A_management_review_is_approved_followed_up_closed_and_reopened_under_the_three_company_rules()
    {
        await using var host = Host(); using var c = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var now = DateTimeOffset.UtcNow; var today = DateOnly.FromDateTime(now.UtcDateTime);
        Guid writer = Guid.NewGuid(), approver = Guid.NewGuid(), owner = Guid.NewGuid(), evaluator = Guid.NewGuid(), guest = Guid.NewGuid(), session = Guid.NewGuid(); Guid[] people = [writer, approver, owner, evaluator, guest];
        foreach (var kind in new[] { CompanyRulePolicy.Review, CompanyRulePolicy.Mandate, CompanyRulePolicy.Independence }) await OpenRule(c, host.Services, kind);
        var plain = settings.Memberships[0]; string[] rights = [.. ReviewPermissions, ManagementReviewPolicy.ApprovePermission];
        // Every person of the review is a member, each exactly once; the first membership is the one that signs in.
        async Task As(Guid actor, params string[] permissions)
        {
            HostedMember(actor, permissions); await Token(c);
            void HostedMember(Guid a, string[] p) => settings.Memberships = [plain with { ActorId = a, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(rights), .. p] },
                .. people.Where(x => x != a).Select(x => plain with { Subject = "synthetic-governance-" + x.ToString("N"), ActorId = x, ActorKind = "Human" })];
        }
        Task As1(Guid actor) => As(actor, rights); Task<HttpResponseMessage> Step(ManagementReviewDto r, string target, string action, string? outcome = null, string? key = null, string? commitment = null, string? hash = null) =>
            Send(c, $"{ReviewRoute}/{r.Id}/steps", new ManagementReviewStepCommand(r.Version, target, key, commitment, action, outcome, hash, action == "COMPLETE" ? "FICTIONAL evidence" : null, OpenWhy));
        async Task<ManagementReviewDto> Ok(Task<HttpResponseMessage> response) => await RiskOk<ManagementReviewDto>(await response);

        await As1(writer); var r = await Ok(Send(c, ReviewRoute, NewReview())); Assert.Equal(("READY", 3), (r.ApprovalState, r.Rules.Length));
        r = await Ok(SaveReview(c, r, new(now.AddHours(-4), now.AddHours(-1), guest, [guest, owner], [new("SAFETY", "FICTIONAL safety item", guest, "FICTIONAL output", []), new("AUDITS", "FICTIONAL audit item", guest, "FICTIONAL output", [])])));
        Assert.Empty(r.Plan!.Missing); r = await Ok(Step(r, "PLAN", "SUBMIT", hash: r.Plan.Hash)); Assert.Equal(("SUBMITTED", false), (r.Plan!.Status, r.CanSavePlan));
        await AssertCode(await Step(r, "PLAN", "REVIEW", "APPROVED", hash: r.Plan.Hash), HttpStatusCode.Forbidden, "separation_of_duties");
        await As1(approver); r = await ReviewView(c, r.Id); Assert.Equal("REVIEW", Assert.Single(r.Plan!.Actions).Action); r = await Ok(Step(r, "PLAN", "REVIEW", "APPROVED", hash: r.Plan.Hash)); Assert.Equal("PLANNED", r.State);

        await As1(writer); r = await Ok(RecordReview(c, r, session, "SESSION_START", now.AddHours(-3), OpenWhy)); r = await Ok(RecordReview(c, r, session, "ATTENDANCE", now.AddHours(-2), null, "PRESENT_REPORTED", guest));
        await As1(evaluator); r = await Ok(RecordReview(c, r, session, "ATTENDANCE", now.AddHours(-2), null, "PRESENT_REPORTED", owner)); await As1(writer); r = await Ok(RecordReview(c, r, session, "SESSION_FINISH", now.AddHours(-1), OpenWhy, "COMPLETED_REPORTED"));
        var commitment = new ReviewCommitmentSpec("C-1", "RESOURCE_REVIEW", "FICTIONAL deliverable", owner, today, "FICTIONAL criterion", evaluator, today.AddDays(-10), today.AddDays(-1));
        r = await Ok(SaveReview(c, r, key: "D-1", decision: new("GOVERNANCE_DIRECTIVE", "SAFETY", "FICTIONAL decision", [commitment]))); r = await Ok(Step(r, "DECISION", "SUBMIT", key: "D-1", hash: r.Decisions[0].Hash));
        r = await Ok(SaveReview(c, r, minutes: new("GAPS_IDENTIFIED", "FICTIONAL summary", null, null))); Assert.Empty(r.Minutes!.Missing); r = await Ok(Step(r, "MINUTES", "SUBMIT", hash: r.Minutes.Hash)); Assert.Equal("RECORD_REVIEW", r.State);
        await As1(approver); r = await Ok(Step(r, "DECISION", "REVIEW", "APPROVED", "D-1", hash: r.Decisions[0].Hash));
        // Who recorded the attendance does not approve the minutes that rest on it.
        await As1(evaluator); await AssertCode(await Step(r, "MINUTES", "REVIEW", "APPROVED", hash: r.Minutes!.Hash), HttpStatusCode.Forbidden, "separation_of_duties"); await As1(approver); r = await Ok(Step(r, "MINUTES", "REVIEW", "APPROVED", hash: r.Minutes!.Hash)); Assert.Equal(("FOLLOW_UP", "APPROVED_RECORD"), (r.State, r.CurrentUse));
        await AssertCode(await Step(r, "REVIEW", "CLOSE"), HttpStatusCode.UnprocessableEntity, "management_review_incomplete");

        // The owner cannot make the own work disappear, also not with every right.
        await As1(owner); await AssertCode(await Step(r, "COMMITMENT", "CANCEL", key: "D-1", commitment: "C-1"), HttpStatusCode.Forbidden, "separation_of_duties");
        // The owner and the evaluator need no governance right beyond reading.
        await As(owner, ManagementReviewPolicy.ReadPermission); r = await ReviewView(c, r.Id); Assert.Equal(["ACCEPT", "DECLINE"], Assert.Single(r.Commitments).Actions.Select(a => a.Action)); r = await Ok(Step(r, "COMMITMENT", "ACCEPT", key: "D-1", commitment: "C-1"));
        r = await Ok(Step(r, "COMMITMENT", "COMPLETE", key: "D-1", commitment: "C-1")); await AssertCode(await Step(r, "COMMITMENT", "VERIFY", "VALID", "D-1", "C-1"), HttpStatusCode.Forbidden, "permission_denied");
        await As1(approver); r = await Ok(Step(r, "COMMITMENT", "VERIFY", "VALID", "D-1", "C-1")); await As(evaluator, ManagementReviewPolicy.ReadPermission); r = await Ok(Step(r, "COMMITMENT", "EVALUATE", "EFFECTIVE", "D-1", "C-1"));
        await As1(approver); r = await Ok(Step(r, "COMMITMENT", "CLOSE", key: "D-1", commitment: "C-1")); await As1(writer); await AssertCode(await Step(r, "REVIEW", "CLOSE"), HttpStatusCode.Forbidden, "separation_of_duties"); await As1(approver); r = await Ok(Step(r, "REVIEW", "CLOSE")); Assert.Equal("CLOSED", r.State);
        r = await Ok(Step(r, "REVIEW", "REOPEN", "NEW_EVIDENCE")); Assert.Equal(("IN_PROGRESS", 2, "UNASSESSED"), (r.State, r.CycleNo, r.CurrentUse));

        await using var db = Db(); var id = r.Id; Assert.Equal(r.Steps.Length, await db.ManagementReviewSteps.CountAsync(s => s.ReviewId == id, Ct)); Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
        // Raw SQL on purpose: the trigger refuses a review by the author of the text.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO governance."ManagementReviewSteps" ("TenantId","ReviewId","Revision","CycleNo","Target","ItemKey","ItemRevision","CommitmentKey","Action","Outcome","ContentHash","ActorId","RecordedAt")
            SELECT "TenantId","ReviewId",1,"CycleNo","Target","ItemKey","ItemRevision","CommitmentKey","Action","Outcome","ContentHash",{writer},"RecordedAt" FROM governance."ManagementReviewSteps" WHERE "ReviewId"={id} AND "Target"='PLAN' AND "Action"='REVIEW'
            """, Ct));
        // The same for the cancellation of own work, the closing by a person who sent a text and the minutes of a recorded attendance. The revision is free, so only the guard can refuse.
        foreach (var (target, action, step, person) in new[] { ("COMMITMENT", "CLOSE", "CANCEL", owner), ("REVIEW", "CLOSE", "CLOSE", writer), ("MINUTES", "REVIEW", "REVIEW", evaluator) })
            Assert.Equal("23514", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
                INSERT INTO governance."ManagementReviewSteps" ("TenantId","ReviewId","Revision","CycleNo","Target","ItemKey","ItemRevision","CommitmentKey","Action","Outcome","ContentHash","ActorId","RecordedAt")
                SELECT "TenantId","ReviewId",1,"CycleNo","Target","ItemKey","ItemRevision","CommitmentKey",{step},"Outcome","ContentHash",{person},"RecordedAt" FROM governance."ManagementReviewSteps" WHERE "ReviewId"={id} AND "Target"={target} AND "Action"={action}
                """, Ct))).SqlState);
    }
}
