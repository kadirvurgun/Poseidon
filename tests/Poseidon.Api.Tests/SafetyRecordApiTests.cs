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

// FIELDS-SAFETY (61.02 §6-13 and §25, 61.03 §9 and §37). FICTIONAL content and synthetic people only. AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] EmergencyAll = [SafetyRecordPolicy.ReadPermission, SafetyRecordPolicy.WritePermission, SafetyRecordPolicy.ApprovePermission, SafetyRecordPolicy.SupportPermission, SafetyRecordPolicy.AcknowledgePermission,
        "departure.readiness.read", SafetyRecordPolicy.DepartureWritePermission, SafetyRecordPolicy.DepartureVerifyPermission];
    private static string RecordPath(Guid vessel, string suffix = "") => $"safety-records{suffix}?vesselId={vessel}";
    private void RecordActor(IServiceProvider services, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(EmergencyAll), .. permissions] };
    }
    private async Task<SafetyRecordDto> RecordCreate(HttpClient c, Guid vessel, string kind, SafetyRecordContent content) => await RiskOk<SafetyRecordDto>(await Send(c, RecordPath(vessel), new SafetyRecordCreateCommand(Guid.NewGuid(), kind, content, null)));
    private Task<HttpResponseMessage> RecordTry(HttpClient c, SafetyRecordDto r, string action, string? reason = null, Guid? assignee = null) =>
        Send(c, RecordPath(r.VesselId, $"/{r.Id}/steps"), new SafetyRecordStepCommand(action, r.Version, r.Hash, reason, assignee));
    private async Task<SafetyRecordDto> RecordStep(HttpClient c, SafetyRecordDto r, string action, string? reason = null, Guid? assignee = null) => await RiskOk<SafetyRecordDto>(await RecordTry(c, r, action, reason, assignee));
    private async Task<SafetyRecordDto> RecordSave(HttpClient c, SafetyRecordDto r, SafetyRecordContent content) => await RiskOk<SafetyRecordDto>(await Send(c, RecordPath(r.VesselId, $"/{r.Id}"), new SafetyRecordSaveCommand(r.Version, content), update: true));
    private async Task<SafetyRecordPageDto> RecordPage(HttpClient c, Guid vessel, string area = "emergency") => (await c.GetFromJsonAsync<SafetyRecordPageDto>("/api/v1/" + RecordPath(vessel) + "&area=" + area, Ct))!;
    private const string RecordReason = "FICTIONAL checked against the plan on board";
    // A synthetic crew assignment on the seed vessel and a way to end it later; ending raises the revision of the assignment.
    private async Task<(string Pin, Func<DateOnly, Task> End)> RecordCrew(IServiceProvider services, HttpClient c, DateOnly from, DateOnly to)
    {
        var settings = services.GetRequiredService<FederationSettings>();
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions, "crew.read", "crew.write", "crew.assignment.declare", "crew.identity.write", "crew.identity.read"] }; await Token(c);
        var declaration = NewCrew() with { From = from, To = to, PositionId = SeedVessel.Id, PositionPolicyVersion = "synthetic-position-v1", DeclaredStatus = "FICTIONAL-onboard",
            AssignmentPolicyVersion = "FICTIONAL-oow-assignment-v1", SourceObservedAt = DateTimeOffset.UtcNow.AddSeconds(-1) };
        using (var saved = await Send(c, CrewUrl, declaration)) Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        long revision; await using (var db = Db()) revision = (await db.CrewAssignments.AsNoTracking().SingleAsync(a => a.Id == declaration.Id, Ct)).Revision;
        async Task End(DateOnly until)
        {
            await using var db = Db(); var now = await db.CrewAssignments.AsNoTracking().SingleAsync(a => a.Id == declaration.Id, Ct);
            using var changed = await Send(c, CrewUrl, declaration with { PersonId = now.PersonId, BaseVersion = now.Version, To = until }); Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        }
        return (new DailyReferencePin("crew-assignment", declaration.Id, revision).Token, End);
    }
    // An approved link between the person of an assignment and an account, as the HR screens make it.
    private async Task RecordLink(string pin, Guid account)
    {
        Assert.True(DailyReferencePin.TryParse(pin, out var p)); await using var db = Db(); var a = await db.CrewAssignments.AsNoTracking().SingleAsync(x => x.Id == p.Id, Ct);
        var company = await db.Vessels.AsNoTracking().Where(v => v.Id == a.VesselId).Select(v => v.CompanyId).SingleAsync(Ct); var employment = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        await PersonLinkFixture.Yield(db, [account], Ct);
        db.Employments.Add(new() { TenantId = a.TenantId, Id = employment, PersonId = a.PersonId, LegalEntityId = company, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee", StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = a.TenantId, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = a.PersonId, LegalEntityId = company, AccountId = account, State = "Active", Authors = ["synthetic-test"],
            CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-SAFETY")]
    public async Task Muster_lists_and_drills_are_approved_by_somebody_else_and_only_a_company_interval_gives_a_due_date()
    {
        await using var host = OfficerHost(); using var c = Client(host); var today = DateOnly.FromDateTime(DateTime.UtcNow); var now = DateTimeOffset.UtcNow;
        var author = Guid.NewGuid(); var reviewer = Guid.NewGuid(); var third = Guid.NewGuid(); var vessel = SeedVessel.Id;
        var (assignment, revision) = await DeclareOfficer(host.Services, c, today.AddDays(-5), today.AddDays(5)); var person = new DailyReferencePin("crew-assignment", assignment, revision).Token;
        RecordActor(host.Services, author, SafetyRecordPolicy.ReadPermission, SafetyRecordPolicy.WritePermission, SafetyRecordPolicy.ApprovePermission); await Token(c);

        // A draft may be empty; sending it names what is missing, and a person is a link to an assignment on this vessel.
        var list = await RecordCreate(c, vessel, SafetyRecordPolicy.Muster, new(Muster: new("FIRE", null, null, [], [], [], [], null, [], null)));
        await AssertCode(await RecordTry(c, list, "SUBMIT"), (HttpStatusCode)422, "safety_record_incomplete");
        var full = new MusterContent("FIRE", today, "FICTIONAL SMS 4", [new("A", "FICTIONAL aft deck", 20)], [new("D1", "FICTIONAL hose team", person, [], "A", true, null)], [new("DPA", "FICTIONAL channel 1")], [], "FICTIONAL channel 16", [], null);
        var strange = full with { Duties = [full.Duties[0] with { Person = new DailyReferencePin("crew-assignment", Guid.NewGuid(), 1).Token }] };
        using (var refused = await Send(c, RecordPath(vessel, $"/{list.Id}"), new SafetyRecordSaveCommand(list.Version, new(Muster: strange)), update: true))
        { Assert.Equal((HttpStatusCode)422, refused.StatusCode); Assert.Equal("crew_member", (await refused.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("missing")[0].GetString()); }
        Assert.Equal(person, Assert.Single((await Choices(c, RecordReferences.SafetyRecord, "crew_member")).Items, i => i.Id == assignment).Token);
        list = await RecordSave(c, list, new(Muster: full)); list = await RecordStep(c, list, "SUBMIT"); Assert.Equal("IN_REVIEW", list.State); Assert.DoesNotContain("APPROVE", list.Steps);
        await AssertCode(await RecordTry(c, list, "APPROVE", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");

        // A return does not make the author a reviewer, and the reviewer who then edits becomes an author.
        RecordActor(host.Services, reviewer, EmergencyAll); await Token(c); list = await RecordStep(c, list, "RETURN", RecordReason); list = await RecordSave(c, list, new(Muster: full with { Notes = "FICTIONAL second look" })); list = await RecordStep(c, list, "SUBMIT");
        await AssertCode(await RecordTry(c, list, "APPROVE", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");
        RecordActor(host.Services, third, EmergencyAll); await Token(c); Assert.Contains("APPROVE", (await RecordPage(c, vessel)).Items.Single(i => i.Id == list.Id).Steps);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var human = settings.Memberships[0]; settings.Memberships[0] = human with { ActorKind = "AI" }; await Token(c);
        await AssertCode(await RecordTry(c, list, "APPROVE", RecordReason), HttpStatusCode.Forbidden, "permission_denied"); settings.Memberships[0] = human; await Token(c);
        list = await RecordStep(c, list, "APPROVE", RecordReason); Assert.Equal(("APPROVED", 1), (list.State, list.VersionNo)); Assert.Equal(["APPROVE", "SUBMIT", "SAVE", "RETURN", "SUBMIT", "SAVE", "CREATE"], list.History!.Select(x => x.Action));

        // A second version replaces the first one; its earlier authors still do not decide.
        RecordActor(host.Services, third, EmergencyAll); await Token(c); var next = await RecordCreate(c, vessel, SafetyRecordPolicy.Muster, new(Muster: full)); next = await RecordStep(c, next, "SUBMIT");
        RecordActor(host.Services, author, EmergencyAll); await Token(c); await AssertCode(await RecordTry(c, next, "APPROVE", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");
        RecordActor(host.Services, Guid.NewGuid(), EmergencyAll); await Token(c); next = await RecordStep(c, next, "APPROVE", RecordReason); Assert.Equal(2, next.VersionNo);
        var fire = (await RecordPage(c, vessel)).Scenarios.Single(s => s.Scenario == "FIRE"); Assert.Equal((next.Id, "NO_INTERVAL", "UNKNOWN"), (fire.MusterId!.Value, fire.DueState, fire.Status));

        // The drill follows the approved list. The people who wrote it do not review it.
        RecordActor(host.Services, author, EmergencyAll); await Token(c); var pin = Assert.Single((await Choices(c, RecordReferences.SafetyRecord, "muster_list")).Items).Token; Assert.Contains(next.Id.ToString(), pin);
        var plan = new DrillContent("FIRE", now.AddDays(-1), now.AddDays(-1).AddHours(1), "FICTIONAL SMS 4", pin, null, person, "FICTIONAL find and fight", [new(person, "FICTIONAL hose", "UNKNOWN", "NOT_OBSERVED", null)], [], null, null, null, null, [], null, null, [], null);
        // A drill is held on the list of its own emergency; one recorded by mistake leaves the open list with a reason (QA M4, M5).
        var wrong = await RecordCreate(c, vessel, SafetyRecordPolicy.Drill, new(Drill: plan with { Scenario = "FLOODING" }));
        using (var refused = await RecordTry(c, wrong, "EXECUTE"))
        { Assert.Equal((HttpStatusCode)422, refused.StatusCode); var body = await refused.Content.ReadFromJsonAsync<JsonElement>(Ct); Assert.Equal(("scenario_mismatch", "muster_list"), (body.GetProperty("code").GetString(), body.GetProperty("missing")[0].GetString())); }
        wrong = await RecordStep(c, await RecordSave(c, wrong, new(Drill: plan)), "EXECUTE"); Assert.Contains("WITHDRAW", wrong.Steps);
        await AssertCode(await RecordTry(c, wrong, "WITHDRAW"), HttpStatusCode.BadRequest, "invalid_reason"); wrong = await RecordStep(c, wrong, "WITHDRAW", RecordReason); Assert.Equal("WITHDRAWN", wrong.State);
        var drill = await RecordStep(c, await RecordCreate(c, vessel, SafetyRecordPolicy.Drill, new(Drill: plan)), "EXECUTE"); Assert.Contains("attendance", drill.Missing);
        await AssertCode(await RecordTry(c, drill, "SUBMIT"), (HttpStatusCode)422, "safety_record_incomplete");
        drill = await RecordSave(c, drill, new(Drill: plan with { People = [plan.People[0] with { Attendance = "PRESENT", Performance = "SATISFACTORY" }], StartedAt = now.AddDays(-1).AddHours(-1), EndedAt = now.AddDays(-1), Outcome = "COMPLETED", Result = "MET",
            FindingsComplete = true, Findings = [new("FICTIONAL door left open", "CRITICAL", "FICTIONAL briefed the team", null)], Learning = "FICTIONAL close the door first" }));
        drill = await RecordStep(c, drill, "SUBMIT"); await AssertCode(await RecordTry(c, drill, "ACCEPT", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");
        // The leader does not review the drill, in the command, in the screen flags and in the database (61.02 §8, QA M2).
        await RecordLink(person, reviewer); RecordActor(host.Services, reviewer, EmergencyAll); await Token(c);
        var offered = (await RecordPage(c, vessel)).Items.Single(i => i.Id == drill.Id).Steps; Assert.DoesNotContain("ACCEPT", offered); Assert.DoesNotContain("RETURN", offered); await AssertCode(await RecordTry(c, drill, "ACCEPT", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");
        await using (var raw = Db())
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => raw.Database.ExecuteSqlAsync($"""INSERT INTO hse."SafetyRecordRevisions" ("TenantId","VesselId","RecordId","Revision","State","Action","ContentJson","Hash","ActorId","Reason","SavedAt") VALUES ({SeedVessel.TenantId},{vessel},{drill.Id},{drill.Revision + 1},'REVIEWED','ACCEPT','',{drill.Hash},{reviewer},'FICTIONAL my own drill',now())""", Ct));
        reviewer = Guid.NewGuid(); RecordActor(host.Services, reviewer, EmergencyAll); await Token(c); drill = await RecordStep(c, drill, "ACCEPT", RecordReason); Assert.Equal(("REVIEWED", (DateOnly?)today.AddDays(-1)), (drill.State, drill.DrilledOn));
        await OpenRule(c, host.Services, CompanyRulePolicy.Drills); RecordActor(host.Services, reviewer, EmergencyAll); await Token(c);
        fire = (await RecordPage(c, vessel)).Scenarios.Single(s => s.Scenario == "FIRE"); var days = CompanyRuleFixtures.Example(CompanyRulePolicy.Drills).Items.Single(i => i.Area == "FIRE").IntervalDays!.Value;
        // The critical finding of the drill has no closed safety event, so the scenario needs attention (QA M5).
        Assert.Equal((today.AddDays(-1), today.AddDays(-1 + days), "NOT_DUE", "ATTENTION"), (fire.LastDrill!.Value, fire.DrillDue!.Value, fire.DueState, fire.Status));
        Assert.Equal("OPEN", (await RecordPage(c, vessel)).Scenarios.Single(s => s.Scenario == "MEDICAL").Status); // no list and no drill is never ready

        // Readers without the module right see nothing; the audit holds no text; history cannot be changed.
        RecordActor(host.Services, author); await Token(c); await AssertCode(await c.GetAsync("/api/v1/" + RecordPath(vessel) + "&area=emergency", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await using var db = Db(); var id = list.Id; Assert.Equal("SUPERSEDED", (await db.SafetyRecords.AsNoTracking().SingleAsync(r => r.Id == id, Ct)).State);
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id || e.ResourceId == drill.Id).ToArrayAsync(Ct)));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE hse."SafetyRecordRevisions" SET "Reason"='changed text' WHERE "RecordId"={id}""", Ct));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("""TRUNCATE hse."SafetyRecordRevisions" """, Ct));
        // A record changes only with its revision: no raw update counts a drill (QA M2).
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE hse."SafetyRecords" SET "State" = 'REVIEWED', "DrilledOn" = current_date, "Revision" = "Revision" + 1 WHERE "Id"={wrong.Id}""", Ct));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE hse."SafetyRecords" SET "DrilledOn" = NULL WHERE "Id"={drill.Id}""", Ct));
        // The database refuses a deciding author on its own.
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""INSERT INTO hse."SafetyRecordRevisions" ("TenantId","VesselId","RecordId","Revision","State","Action","ContentJson","Hash","ActorId","Reason","SavedAt") VALUES ({SeedVessel.TenantId},{vessel},{id},99,'APPROVED','APPROVE','','',{author},'FICTIONAL own approval',now())""", Ct));
    }

    // QA H1: every change of an assignment raises its revision, also signing off. A decision checks that the person of the link is still on board
    // on the day of the record; a newer revision alone is no reason to refuse.
    [Fact]
    [Trait("Requirement", "FIELDS-SAFETY")]
    public async Task A_person_who_left_does_not_carry_a_muster_duty_a_drill_or_a_departure_at_the_decision()
    {
        await using var host = OfficerHost(); using var c = Client(host); var today = DateOnly.FromDateTime(DateTime.UtcNow); var now = DateTimeOffset.UtcNow; var vessel = SeedVessel.Id;
        var author = Guid.NewGuid(); var reviewer = Guid.NewGuid(); string[] all = [.. EmergencyAll, "hse.risk.read", "hse.risk.write"];
        var (bosun, endBosun) = await RecordCrew(host.Services, c, today.AddDays(-5), today.AddDays(5)); var (cook, endCook) = await RecordCrew(host.Services, c, today.AddDays(-5), today.AddDays(5));
        var (mate, endMate) = await RecordCrew(host.Services, c, today.AddDays(-5), today.AddDays(5));
        async Task<HttpResponseMessage> As(Guid actor, Func<Task<HttpResponseMessage>> send) { RecordActor(host.Services, actor, all); await Token(c); return await send(); }
        async Task Refused(HttpResponseMessage response) { using (response) { Assert.Equal((HttpStatusCode)422, response.StatusCode); var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
            Assert.Equal(("unresolved_reference", "crew_member"), (body.GetProperty("code").GetString(), body.GetProperty("missing")[0].GetString())); } }

        // A muster duty.
        RecordActor(host.Services, author, all); await Token(c);
        var list = await RecordStep(c, await RecordCreate(c, vessel, SafetyRecordPolicy.Muster, new(Muster: new("COLLISION", today, "FICTIONAL SMS 5", [new("A", "FICTIONAL bridge wing", 10)],
            [new("D1", "FICTIONAL lookout", bosun, [], "A", true, null)], [new("DPA", "FICTIONAL channel 2")], [], "FICTIONAL channel 16", [], null))), "SUBMIT");
        await endBosun(today); await Refused(await As(reviewer, () => RecordTry(c, list, "APPROVE", RecordReason)));
        Assert.Equal("DRAFT", (await RecordStep(c, list, "RETURN", RecordReason)).State); // the way out stays open

        // A drill participant and leader, on the day of the drill.
        RecordActor(host.Services, author, all); await Token(c);
        var drill = await RecordStep(c, await RecordCreate(c, vessel, SafetyRecordPolicy.Drill, new(Drill: new("COLLISION", now.AddDays(-1), now.AddDays(-1).AddHours(1), "FICTIONAL SMS 5", null, "FICTIONAL no approved list yet", cook,
            "FICTIONAL collision alarm", [new(cook, "FICTIONAL lookout", "PRESENT", "SATISFACTORY", null)], [], now.AddDays(-1), now.AddDays(-1).AddHours(1), "COMPLETED", "MET", [], true, null, [], null))), "EXECUTE");
        drill = await RecordStep(c, drill, "SUBMIT"); await endCook(today.AddDays(-1)); await Refused(await As(reviewer, () => RecordTry(c, drill, "ACCEPT", RecordReason)));
        Assert.Equal("EXECUTED", (await RecordStep(c, drill, "RETURN", RecordReason)).State);

        // The person in charge of a departure: a second person confirms, the author never does; after a change the person has left.
        RecordActor(host.Services, author, all); await Token(c);
        var risk = await RiskOk<RiskAssessmentDto>(await Send(c, $"hse/risk-assessments?vesselId={vessel}", new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-DEP-H1", new("FICTIONAL departure", null, null, null, null, [], null, [], []), [], null)));
        var context = await RecordStep(c, await RecordCreate(c, vessel, SafetyRecordPolicy.Departure, new(Departure: new(today, today.AddDays(2), "DEPARTURE", "FICTIONAL berth 4", null, mate, "FICTIONAL SMS 7",
            $"risk-assessment:{risk.Id:D}@{risk.Revision}", "FICTIONAL permit 12", null, null, [], null, null, null, [], null))), "SUBMIT");
        await AssertCode(await RecordTry(c, context, "APPROVE", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");
        RecordActor(host.Services, reviewer, all); await Token(c); Assert.Contains("APPROVE", (await RecordPage(c, vessel, "departure")).Items.Single(i => i.Id == context.Id).Steps);
        context = await RecordStep(c, context, "APPROVE", RecordReason); Assert.Equal("CONFIRMED", context.State);
        RecordActor(host.Services, author, all); await Token(c); context = await RecordStep(c, await RecordStep(c, context, "REVISE", RecordReason), "SUBMIT");
        await endMate(today); await Refused(await As(reviewer, () => RecordTry(c, context, "APPROVE", RecordReason)));
        context = await RecordStep(c, context, "RETURN", RecordReason);
        RecordActor(host.Services, author, all); await Token(c); Assert.Equal("WITHDRAWN", (await RecordStep(c, context, "WITHDRAW", RecordReason)).State);
        // The departure screen lists the information of its own window only (QA L7).
        var other = (await c.GetFromJsonAsync<SafetyRecordPageDto>("/api/v1/" + RecordPath(vessel) + $"&area=departure&from={today.AddDays(30):yyyy-MM-dd}&to={today.AddDays(31):yyyy-MM-dd}", Ct))!;
        Assert.DoesNotContain(other.Items, i => i.Id == context.Id);
        Assert.Contains((await c.GetFromJsonAsync<SafetyRecordPageDto>("/api/v1/" + RecordPath(vessel) + $"&area=departure&from={today:yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}", Ct))!.Items, i => i.Id == context.Id);
        // QA L5: an account with two memberships is one person in the lists.
        var twice = Guid.NewGuid(); var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships = [.. settings.Memberships, settings.Memberships[0] with { Subject = "synthetic-twice-1", ActorId = twice }, settings.Memberships[0] with { Subject = "synthetic-twice-2", ActorId = twice }];
        Assert.Single((await RecordPage(c, vessel)).People, p => p.Id == twice);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-SAFETY")]
    public async Task Shore_support_is_given_to_a_person_and_accepted_by_somebody_else()
    {
        await using var host = Host(); using var c = Client(host); var master = Guid.NewGuid(); var shore = Guid.NewGuid(); var vessel = SeedVessel.Id; var settings = host.Services.GetRequiredService<FederationSettings>();
        RecordActor(host.Services, master, EmergencyAll); await Token(c);
        var ask = new SupportContent("FICTIONAL pump specialist", "FICTIONAL advice on the bilge pump", DateTimeOffset.UtcNow.AddDays(1), "FICTIONAL one pump left", "FICTIONAL anchorage", null, [], null);
        await AssertCode(await Send(c, RecordPath(vessel), new SafetyRecordCreateCommand(Guid.NewGuid(), SafetyRecordPolicy.Support, new(Support: ask with { NeededBy = null }), null)), (HttpStatusCode)422, "safety_record_incomplete");
        var row = await RecordCreate(c, vessel, SafetyRecordPolicy.Support, new(Support: ask));
        await AssertCode(await RecordTry(c, row, "ASSIGN", null, Guid.NewGuid()), (HttpStatusCode)422, "assignee_unavailable");
        settings.Memberships = [settings.Memberships[0], settings.Memberships[0] with { Subject = "synthetic-shore", ActorId = shore }];
        Assert.True((await RecordPage(c, vessel)).People.Single(p => p.Id == shore).CanOwn); row = await RecordStep(c, row, "ASSIGN", null, shore); Assert.Equal((shore, "ASSIGNED"), (row.AssigneeId!.Value, row.State));
        await AssertCode(await RecordTry(c, row, "START"), HttpStatusCode.Forbidden, "permission_denied");
        settings.Memberships = [settings.Memberships[0]]; RecordActor(host.Services, shore, EmergencyAll); await Token(c); row = await RecordStep(c, row, "START"); row = await RecordStep(c, row, "REPORT", RecordReason);
        Assert.Empty(row.Steps); await AssertCode(await RecordTry(c, row, "ACCEPT", RecordReason), HttpStatusCode.Forbidden, "separation_of_duties");
        RecordActor(host.Services, master, EmergencyAll); await Token(c); row = await RecordStep(c, row, "RETURN", RecordReason); Assert.Equal("ASSIGNED", row.State);
        RecordActor(host.Services, shore, EmergencyAll); await Token(c); row = await RecordStep(c, await RecordStep(c, row, "START"), "REPORT", RecordReason);
        RecordActor(host.Services, master, EmergencyAll); await Token(c); Assert.Equal("COMPLETED", (await RecordStep(c, row, "ACCEPT", RecordReason)).State);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-SAFETY")]
    public async Task The_dpa_sees_the_latest_departure_decision_once_and_the_departure_links_never_change_the_assessment()
    {
        using var host = DepartureHost(true); using var c = Client(host); await Token(c); var ship = DepartureShip.Id; var from = DateOnly.FromDateTime(DateTime.UtcNow); var to = from.AddDays(2);
        var url = $"/api/v1/departure-readiness?vessel={ship}&from={Day(from)}&to={Day(to)}"; var view = (await c.GetFromJsonAsync<DepartureReadinessView>(url, Ct))!;
        using (var hold = await Send(c, $"departure-signoff?vessel={ship}", new DepartureSignoffCommand(from, to, view.AssessmentHash, view.Sequence, "HOLD", "FICTIONAL weather above the limit", DepartureMasterGrant))) Assert.Equal(HttpStatusCode.OK, hold.StatusCode);
        Grant(host.Services, EmergencyAll); await Token(c); var decision = (await RecordPage(c, ship)).Decision!; Assert.False(decision.CanAcknowledge);
        SafetyRecordCreateCommand Seen(Guid id) => new(Guid.NewGuid(), SafetyRecordPolicy.Acknowledgement, new(), id);
        await AssertCode(await Send(c, RecordPath(ship), Seen(decision.Id)), HttpStatusCode.Forbidden, "separation_of_duties");
        var dpa = Guid.NewGuid(); RecordActor(host.Services, dpa, EmergencyAll); await Token(c); await AssertCode(await Send(c, RecordPath(ship), Seen(Guid.NewGuid())), HttpStatusCode.Conflict, "decision_not_current");
        Assert.Equal("ACKNOWLEDGED", (await RiskOk<SafetyRecordDto>(await Send(c, RecordPath(ship), Seen(decision.Id)))).State); await AssertCode(await Send(c, RecordPath(ship), Seen(decision.Id)), HttpStatusCode.Conflict, "version_conflict");
        Assert.Equal(dpa, (await RecordPage(c, ship)).Decision!.AcknowledgedBy);

        // The safety context: an incomplete draft is kept, sending it needs its links, and the readiness result stays the same.
        Grant(host.Services, "hse.risk.read", "hse.risk.write"); await Token(c); var before = (await c.GetFromJsonAsync<DepartureReadinessView>(url, Ct))!;
        var risk = await RiskOk<RiskAssessmentDto>(await Send(c, $"hse/risk-assessments?vesselId={ship}", new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-DEP-1", new("FICTIONAL departure", null, null, null, null, [], null, [], []), [], null)));
        var context = new DepartureContextContent(from, to, "DEPARTURE", "FICTIONAL berth 4", null, null, "FICTIONAL SMS 7", $"risk-assessment:{risk.Id:D}@{risk.Revision}", "FICTIONAL permit 12", DateTimeOffset.UtcNow, null, [], "FICTIONAL topics", null, "FICTIONAL wind 5", [], null);
        var row = await RecordCreate(c, ship, SafetyRecordPolicy.Departure, new(Departure: context)); Assert.Equal(["person_in_charge"], row.Missing); await AssertCode(await RecordTry(c, row, "SUBMIT"), (HttpStatusCode)422, "safety_record_incomplete");
        Assert.Equal((before.State, before.AssessmentHash), ((await c.GetFromJsonAsync<DepartureReadinessView>(url, Ct))! is var after ? (after.State, after.AssessmentHash) : default));
        Assert.Equal("CURRENT", Assert.Single((await c.GetFromJsonAsync<RecordReferenceLabelsDto>($"/api/v1/record-references/labels?vesselId={ship}&kind=SafetyRecord&pins=risk_assessment~{context.RiskAssessment}", Ct))!.Items).State);
        // Without the right of the risk module the link has no name.
        var settings = host.Services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Except(["hse.risk.read"])] }; await Token(c);
        Assert.Null(Assert.Single((await c.GetFromJsonAsync<RecordReferenceLabelsDto>($"/api/v1/record-references/labels?vesselId={ship}&kind=SafetyRecord&pins=risk_assessment~{context.RiskAssessment}", Ct))!.Items).Label);
    }
}
