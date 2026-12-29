using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-01 and NP-02 through the real host and a real PostgreSQL database, by the same commands a person uses. FICTIONAL content and synthetic people only.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] SailingRights = ["departure.readiness.read", "departure.decide", "crew.safe_manning.read", "certificate.read"];
    private const string SailingReason = "FICTIONAL checked against the records on board";

    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task The_emergency_category_becomes_current_only_from_approved_lists_reviewed_drills_and_approved_intervals()
    {
        await using var host = OfficerHost(); using var c = Client(host); var ship = SeedVessel.Id; Assert.Equal(DepartureShip.Id, ship);
        var today = DateOnly.FromDateTime(DateTime.UtcNow); var now = DateTimeOffset.UtcNow; Guid author = Guid.NewGuid(), second = Guid.NewGuid();
        var (person, leaves) = await RecordCrew(host.Services, c, today.AddDays(-5), today.AddDays(40)); string[] all = [.. EmergencyAll, .. SailingRights, "equipment.read"];
        // The seeded assignment of the ship has no dates and would count as a person on board who never drilled: the crew office records that it ended.
        await using (var db = Db())
        {
            var seeded = await db.CrewAssignments.AsNoTracking().SingleAsync(a => a.VesselId == ship && a.Id == ship, Ct);
            using var ended = await Send(c, CrewUrl, NewCrew() with { Id = seeded.Id, PersonId = seeded.PersonId, BaseVersion = seeded.Version, From = today.AddDays(-40), To = today.AddDays(-10), PositionId = SeedVessel.Id, PositionPolicyVersion = "synthetic-position-v1",
                DeclaredStatus = "FICTIONAL-onboard", AssignmentPolicyVersion = "FICTIONAL-oow-assignment-v1", SourceObservedAt = DateTimeOffset.UtcNow.AddSeconds(-1) });
            Assert.True(ended.StatusCode == HttpStatusCode.OK, await ended.Content.ReadAsStringAsync(Ct));
        }
        string[] crew = [person];
        async Task As(Guid actor) { RecordActor(host.Services, actor, all); await Token(c); }
        async Task<DepartureReadinessView> View(int days = 3) => (await c.GetFromJsonAsync<DepartureReadinessView>($"/api/v1/departure-readiness?vessel={ship}&from={Day(today)}&to={Day(today.AddDays(days))}", Ct))!;
        static DepartureCategoryState Emergency(DepartureReadinessView v) => v.Categories.Single(x => x.Category == "emergency");

        // Nothing recorded: every emergency says what is missing, nothing is called ready.
        await As(author); var view = await View(); var state = Emergency(view); Assert.Equal(DepartureReadinessEngine.Unknown, state.Result); Assert.DoesNotContain("EMERGENCY_SOURCE_UNAVAILABLE", state.Reasons);
        foreach (var scenario in SafetyRecordPolicy.Scenarios) { Assert.Contains("MUSTER_LIST_NOT_APPROVED:" + scenario, state.Reasons); Assert.Contains("DRILL_INTERVAL_MISSING:" + scenario, state.Reasons); }
        Assert.Contains("CREW_DRILL_REQUIRED_WITHIN_24_HOURS_OF_SAILING", state.Reasons);

        // The company sets an interval for every emergency and another person approves it: what was never drilled is now a known failure.
        await OpenRule(c, host.Services, CompanyRulePolicy.Drills, CompanyRuleContent.Empty with { Title = "FICTIONAL intervals", Basis = "FICTIONAL basis", Items = [.. SafetyRecordPolicy.Scenarios.Select(s => new RuleItem(s.Replace('_', '-'), "FICTIONAL " + s, s, null, null, IntervalDays: 30))] });
        await As(author); Assert.Contains("DRILL_NEVER_HELD:FIRE", Emergency(await View()).Reasons);

        var lists = new Dictionary<string, Guid>();
        async Task<(Func<Task> Review, Guid Id)> Held(string scenario, DrillFinding[] findings)
        {
            await As(author); var pin = (await Choices(c, RecordReferences.SafetyRecord, "muster_list")).Items.Single(i => i.Id == lists[scenario]).Token; var gear = (await Choices(c, RecordReferences.SafetyRecord, "equipment")).Items[0].Token;
            var held = now.AddDays(-1); var drill = await RecordCreate(c, ship, SafetyRecordPolicy.Drill, new(Drill: new(scenario, held.AddHours(-2), held, "FICTIONAL SMS 4", pin, null, person, "FICTIONAL objective", [.. crew.Select(p => new DrillPerson(p, "FICTIONAL duty", "UNKNOWN", "NOT_OBSERVED", null))], [], null, null, null, null, [], null, null, [], null)));
            drill = await RecordStep(c, drill, "EXECUTE"); drill = await RecordSave(c, drill, new(Drill: drill.Content.Drill! with { People = [.. crew.Select(p => new DrillPerson(p, "FICTIONAL duty", "PRESENT", "SATISFACTORY", null))], Equipment = [new(gear, "PASS", null)], StartedAt = held.AddHours(-1), EndedAt = held, Outcome = "COMPLETED", Result = "MET",
                FindingsComplete = true, Findings = findings, Learning = "FICTIONAL lesson" })); drill = await RecordStep(c, drill, "SUBMIT");
            return (async () => { await As(second); drill = await RecordStep(c, drill, "ACCEPT", RecordReason); await As(author); }, drill.Id);
        }
        foreach (var scenario in SafetyRecordPolicy.Scenarios)
        {
            await As(author); var list = await RecordCreate(c, ship, SafetyRecordPolicy.Muster, new(Muster: new(scenario, today, "FICTIONAL SMS 4", [new("A", "FICTIONAL aft deck", 20)], [new("D1", "FICTIONAL team", person, [], "A", true, null)], [new("DPA", "FICTIONAL channel 1")], [], "FICTIONAL channel 16", [], null)));
            list = await RecordStep(c, list, "SUBMIT"); if (scenario == "FIRE") Assert.Contains("MUSTER_LIST_IN_REVIEW:FIRE", Emergency(await View()).Reasons);
            await As(second); list = await RecordStep(c, list, "APPROVE", RecordReason); lists[scenario] = list.Id;
            var (review, _) = await Held(scenario, []);
            // A drill that nobody reviewed does not count yet.
            if (scenario == "FIRE") Assert.Contains("DRILL_NEVER_HELD:FIRE", Emergency(await View()).Reasons);
            await review();
        }

        // Every list approved, every drill reviewed and current, the crew on board took part: the category passes and gives no open reason.
        view = await View(); Assert.DoesNotContain(view.Why, w => w.Category == "emergency"); Assert.Equal(DepartureReadinessEngine.Pass, Emergency(view).Result);

        // One open critical finding makes it a known failure, and the reason links to the drill that holds it.
        var (accept, id) = await Held("SECURITY", [new("FICTIONAL gate left open", "CRITICAL", "FICTIONAL closed it", null)]); await accept();
        view = await View(); Assert.Equal(DepartureReadinessEngine.Fail, Emergency(view).Result); var why = Assert.Single(view.Why, w => w.Category == "emergency");
        Assert.Equal(("DRILL_CRITICAL_FINDING_OPEN:SECURITY", EmergencyReadinessPolicy.DrillKind, (Guid?)id), (why.Reason, why.SourceKind, why.SourceId));
        // A voyage longer than the interval leaves room for a drill that falls due on the way.
        Assert.Contains("DRILL_DUE_DURING_VOYAGE:FIRE", Emergency(await View(30)).Reasons);
        // One that is planned before its last day answers for it, and only for its own emergency.
        var list2 = (await Choices(c, RecordReferences.SafetyRecord, "muster_list")).Items.Single(i => i.Id == lists["FIRE"]).Token; var later = now.AddDays(10);
        await RecordCreate(c, ship, SafetyRecordPolicy.Drill, new(Drill: new("FIRE", later, later.AddHours(1), "FICTIONAL SMS 4", list2, null, person, "FICTIONAL objective", [new(person, "FICTIONAL duty", "UNKNOWN", "NOT_OBSERVED", null)], [], null, null, null, null, [], null, null, [], null)));
        var ahead = Emergency(await View(30)).Reasons; Assert.DoesNotContain("DRILL_DUE_DURING_VOYAGE:FIRE", ahead); Assert.Contains("DRILL_DUE_DURING_VOYAGE:ABANDON_SHIP", ahead);

        // A departure day in the past is judged with the people who are on board today, not with those of that day.
        var past = (await c.GetFromJsonAsync<DepartureReadinessView>($"/api/v1/departure-readiness?vessel={ship}&from={Day(today.AddDays(-20))}&to={Day(today.AddDays(3))}", Ct))!;
        Assert.Equal(Emergency(await View()).Reasons, Emergency(past).Reasons);
        // The person with the critical duty leaves during the voyage, or today: the last day of an assignment is not a day on board, also when the approved list still names the person.
        string[] office = [.. all, "crew.read", "crew.write", "crew.assignment.declare", "crew.identity.write", "crew.identity.read"];
        async Task<string[]> Leaves(DateOnly until) { RecordActor(host.Services, author, office); await Token(c); await leaves(until); await As(author); return Emergency(await View()).Reasons; }
        Assert.Contains("MUSTER_PERSON_LEAVES_DURING_VOYAGE:FIRE", await Leaves(today.AddDays(2))); var gone = await Leaves(today); Assert.Contains("MUSTER_CRITICAL_PERSON_NOT_ON_BOARD:FIRE", gone); Assert.Contains("CREW_ON_BOARD_NOT_RECORDED", gone);

        // Without the module right the same facts are unreadable, never ready.
        RecordActor(host.Services, author, SailingRights); await Token(c); Assert.Equal(["EMERGENCY_ACCESS_REQUIRED"], Emergency(await View()).Reasons);
    }

    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task The_certificate_question_is_answered_by_the_approved_company_list()
    {
        await using var host = OfficerHost(); using var c = Client(host); var today = DateOnly.FromDateTime(DateTime.UtcNow);
        async Task<string[]> Reasons() { RecordActor(host.Services, actorId, SailingRights); await Token(c); return (await c.GetFromJsonAsync<DepartureReadinessView>($"/api/v1/departure-readiness?vessel={DepartureShip.Id}&from={Day(today)}&to={Day(today)}", Ct))!.Categories.Single(x => x.Category == "statutory").Reasons; }
        Assert.Contains(CertificateInventoryPolicy.Unestablished, await Reasons());
        await OpenRule(c, host.Services, CompanyRulePolicy.Certificates, CompanyRuleContent.Empty with { Title = "FICTIONAL list", Basis = "FICTIONAL basis", Items = [new("FIC-SAFETY", "FICTIONAL safety certificate", CompanyRulePolicy.Ships, null, null)] });
        var reasons = await Reasons(); Assert.DoesNotContain(CertificateInventoryPolicy.Unestablished, reasons); Assert.Contains(reasons, r => r.StartsWith("REQUIRED_CERTIFICATE_NOT_RECORDED:", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task Weather_covers_the_whole_window_only_with_fresh_records_within_limits_that_a_second_person_approved()
    {
        using var host = ReadinessHost(true); using var c = Client(host); await Token(c); var job = await SubmittedJob(c);
        var p = (await (await Send(c, $"tug-assignments?vessel={Tug.Id}", Proposal(job))).Content.ReadFromJsonAsync<TugAssignmentDto>(Ct))!; var path = $"tug-weather?vesselId={Tug.Id}";
        async Task<TugReadinessView> View() => (await c.GetFromJsonAsync<TugReadinessView>($"/api/v1/tug-readiness?vessel={Tug.Id}&assignment={p.Id}", Ct))!;
        async Task As(Guid actor) { var s = host.Services.GetRequiredService<FederationSettings>(); s.Memberships[0] = s.Memberships[0] with { ActorId = actor }; await Token(c); }
        async Task<(string Result, string[] Reasons)> Weather() { var w = (await View()).Categories.Single(x => x.Category == "weather"); return (w.Result, w.Reasons); }
        async Task Says(string result, string[] reasons) { var w = await Weather(); Assert.Equal(reasons, w.Reasons); Assert.Equal(result, w.Result); }
        var start = DateTimeOffset.UtcNow.AddMinutes(30); var half = DateTimeOffset.UtcNow.AddHours(3); Guid author = actorId, checker = Guid.NewGuid(); var end = DateTimeOffset.UtcNow.AddHours(6);
        TugWeatherInputs Forecast(DateTimeOffset from, DateTimeOffset to) => new(TugWeatherPolicy.Forecast, "FICTIONAL weather office", DateTimeOffset.UtcNow.AddMinutes(-10), from, to, "FICTIONAL bay", 10, 15, 0.5m, 5, 1, null);
        // Another person compares the record with its source.
        async Task<HttpResponseMessage> Review(TugWeatherDto r, string decision = "VERIFY") => await Send(c, $"tug-weather/{r.Id}/review?vesselId={Tug.Id}", new TugWeatherReviewCommand(r.Version, decision, "FICTIONAL compared with the bulletin"));
        async Task<TugWeatherDto> Checked(TugWeatherDto r, string decision = "VERIFY") { await As(checker); var done = await RiskOk<TugWeatherDto>(await Review(r, decision)); await As(author); return done; }
        async Task<TugWeatherDto> Written(TugWeatherInputs x) => await RiskOk<TugWeatherDto>(await Send(c, path, new TugWeatherCreateCommand(Guid.NewGuid(), job.Id, x)));

        await Says("UNKNOWN", ["WeatherLimitSettingMissing", "WeatherRecordMissing"]);
        var key = Guid.NewGuid().ToString(); var create = new TugWeatherCreateCommand(Guid.NewGuid(), job.Id, Forecast(start, half)); var first = await RiskOk<TugWeatherDto>(await Send(c, path, create, key));
        Assert.Equal((1L, "DRAFT", true, false, true), (first.Revision, first.State, first.CanWrite, first.CanReview, first.CurrentRequest)); Assert.Null(first.Fresh); Assert.Equal(first.Id, (await RiskOk<TugWeatherDto>(await Send(c, path, create, key))).Id);
        // Nobody but a second person verifies it, and until then it counts for nothing.
        await AssertCode(await Review(first), HttpStatusCode.Forbidden, "separation_of_duties"); Assert.Equal(["WeatherLimitSettingMissing", "WeatherRecordAwaitingVerification"], (await Weather()).Reasons);
        first = await Checked(first); Assert.Equal((2L, "VERIFIED", false), (first.Revision, first.State, first.CanReview)); Assert.Contains("WeatherWindowNotCovered", (await Weather()).Reasons); await AssertCode(await Review(first), HttpStatusCode.Conflict, "invalid_state");

        // A draft limit counts for nothing; another person approves it.
        await OpenRule(c, host.Services, CompanyRulePolicy.TugWeather); await Says("UNKNOWN", ["WeatherObservationMissing", "WeatherWindowNotCovered"]);
        var rest = await RiskOk<TugWeatherDto>(await Send(c, path, new TugWeatherCreateCommand(Guid.NewGuid(), job.Id, Forecast(half, end)))); Assert.True(rest.Fresh);
        rest = await Checked(rest); await Says("UNKNOWN", ["WeatherObservationMissing"]);
        // The forecast is complete; what is seen now decides the start. 60 knots is a known failure, and the correction has to be verified again.
        var now = DateTimeOffset.UtcNow; var seen = await Checked(await Written(Forecast(now.AddMinutes(-10), now) with { IssuedAt = now, Kind = TugWeatherPolicy.Observation, Source = "FICTIONAL tug", WindKnots = 60, GustKnots = 60 }));
        await Says("FAIL", ["WeatherAboveLimit:Gust", "WeatherAboveLimit:Wind"]);
        seen = await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather/{seen.Id}/corrections?vesselId={Tug.Id}", new TugWeatherCorrectCommand(seen.Version, seen.Inputs with { WindKnots = 12, GustKnots = 16 }, "FICTIONAL wrong unit written down")));
        Assert.Equal("DRAFT", seen.State); await Says("UNKNOWN", ["WeatherObservationMissing", "WeatherRecordAwaitingVerification"]);
        seen = await Checked(seen, "RETURN"); Assert.Equal("RETURNED", seen.State); await Says("UNKNOWN", ["WeatherObservationMissing", "WeatherRecordAwaitingVerification"]);
        seen = await Checked(await RiskOk<TugWeatherDto>(await Send(c, $"tug-weather/{seen.Id}/corrections?vesselId={Tug.Id}", new TugWeatherCorrectCommand(seen.Version, seen.Inputs, "FICTIONAL checked the unit again"))));
        await Says("PASS", ["WholeWindowWithinApprovedLimits"]); var hash = (await View()).AssessmentHash;
        // The other categories still stand on their own: a passing weather check gives no GO.
        var view = await View(); Assert.NotEqual(TugReadinessEngine.Ready, view.State);
        await As(checker); // the proposer never gives GO on the own proposal (SEC-HARDENING G4-I02); another appointed person is refused for the open categories
        Assert.Equal((HttpStatusCode)422, (await Send(c, $"tug-readiness/decisions?vessel={Tug.Id}", new TugReadinessDecisionCommand(p.Id, (await View()).AssessmentHash, "GO", "FICTIONAL reason", TugMasterGrant))).StatusCode);
        await As(author);

        // A correction is a new revision with a reason; the earlier one stays, and the assessment changes.
        async Task<HttpResponseMessage> Correct(TugWeatherInputs x, uint version, string reason = "FICTIONAL typing error in the wind") => await Send(c, $"tug-weather/{rest.Id}/corrections?vesselId={Tug.Id}", new TugWeatherCorrectCommand(version, x, reason));
        await AssertCode(await Correct(rest.Inputs, rest.Version, "no"), HttpStatusCode.BadRequest, "invalid_reason");
        var stale = rest.Version; rest = await Checked(await RiskOk<TugWeatherDto>(await Correct(rest.Inputs with { WindKnots = 40, GustKnots = 45 }, rest.Version))); Assert.Equal((4L, 4), (rest.Revision, rest.History!.Length)); Assert.Equal(10, rest.History[2].Inputs.WindKnots);
        await Says("FAIL", ["WeatherAboveLimit:Gust", "WeatherAboveLimit:Wind"]); Assert.NotEqual(hash, (await View()).AssessmentHash);
        await AssertCode(await Correct(rest.Inputs, stale), HttpStatusCode.Conflict, "version_conflict");
        rest = await Checked(await RiskOk<TugWeatherDto>(await Correct(rest.Inputs with { WindKnots = 10, GustKnots = 15, CurrentKnots = null }, rest.Version))); await Says("UNKNOWN", ["WeatherValueMissing:WaterCurrent"]);
        rest = await Checked(await RiskOk<TugWeatherDto>(await Correct(rest.Inputs with { CurrentKnots = 1, IssuedAt = DateTimeOffset.UtcNow.AddHours(-13) }, rest.Version))); Assert.False(rest.Fresh); await Says("UNKNOWN", ["WeatherRecordStale"]);

        // Second safety QA, B1 and M2. A gale that a second person verified for a sister request of the same tug counts here too, and one person does not take it away.
        var sister = await SubmittedJob(c); now = DateTimeOffset.UtcNow; var bad = await RiskOk<TugWeatherDto>(await Send(c, path, new TugWeatherCreateCommand(Guid.NewGuid(), sister.Id, Forecast(now.AddMinutes(-10), now) with { IssuedAt = now, Kind = TugWeatherPolicy.Observation, Source = "FICTIONAL other tug", WindKnots = 60, GustKnots = 60 })));
        async Task<HttpResponseMessage> Ask(TugWeatherDto r) => await Send(c, $"tug-weather/{r.Id}/withdraw?vesselId={Tug.Id}", new TugWeatherWithdrawCommand(r.Version, "FICTIONAL recorded for the wrong job"));
        async Task<HttpResponseMessage> Settle(TugWeatherDto r, string decision = "CONFIRM") => await Send(c, $"tug-weather/{r.Id}/withdraw/decision?vesselId={Tug.Id}", new TugWeatherWithdrawDecisionCommand(r.Version, decision, "FICTIONAL looked at the log book"));
        await Says("UNKNOWN", ["WeatherRecordAwaitingVerification", "WeatherRecordStale"]);
        // Not verified yet: its writer asks for the withdrawal, and it is still a question.
        bad = await RiskOk<TugWeatherDto>(await Ask(bad)); Assert.Equal(("DRAFT", false, author, false, true), (bad.State, bad.CanWrite, bad.Withdrawal!.ActorId, bad.Withdrawal.CanConfirm, bad.Withdrawal.CanRefuse)); await Says("UNKNOWN", ["WeatherRecordAwaitingVerification", "WeatherRecordStale"]);
        await AssertCode(await Ask(bad), HttpStatusCode.Conflict, "invalid_state"); await AssertCode(await Settle(bad), HttpStatusCode.Forbidden, "separation_of_duties"); await AssertCode(await Settle(bad, "YES"), HttpStatusCode.BadRequest, "invalid_request");
        // Whoever may write takes a request back; nobody reviews or corrects the record while it waits.
        await As(checker); Assert.Equal((true, true), ((await c.GetFromJsonAsync<TugWeatherDto>($"/api/v1/tug-weather/{bad.Id}?vesselId={Tug.Id}", Ct))!.Withdrawal is { } w ? (w.CanConfirm, w.CanRefuse) : default)); await AssertCode(await Review(bad), HttpStatusCode.Conflict, "invalid_state");
        bad = await RiskOk<TugWeatherDto>(await Settle(bad, "REFUSE")); Assert.Null(bad.Withdrawal); await AssertCode(await Settle(bad), HttpStatusCode.Conflict, "invalid_state"); await As(author);
        bad = await Checked(bad); await Says("FAIL", ["WeatherAboveLimit:Gust", "WeatherAboveLimit:Wind", "WeatherRecordStale"]);
        // Verified: it counts in full until somebody who neither asked for it nor wrote it confirms. The checker may; a checker who asked may not.
        await As(checker); bad = await RiskOk<TugWeatherDto>(await Ask(bad)); await Says("FAIL", ["WeatherAboveLimit:Gust", "WeatherAboveLimit:Wind", "WeatherRecordStale"]); await AssertCode(await Settle(bad), HttpStatusCode.Forbidden, "separation_of_duties");
        await As(author); await AssertCode(await Settle(bad), HttpStatusCode.Forbidden, "separation_of_duties");
        // The database says the same: no withdrawal without a request, by its requester or by a writer, and no head that says something else than its history.
        async Task Refused(string action, string state, Guid by, string says)
        {
            await using var d = Db(); var e = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => d.Database.ExecuteSqlAsync($"""
                INSERT INTO tug."WeatherRevisions" SELECT (r).* FROM (SELECT jsonb_populate_record(x, jsonb_build_object('Revision', x."Revision"+1, 'Action', {action}, 'State', {state}, 'ActorId', {by}, 'Reason', 'FICTIONAL reason')) AS r
                FROM tug."WeatherRevisions" x WHERE x."RecordId"={bad.Id} ORDER BY x."Revision" DESC LIMIT 1) s
                """, Ct)); Assert.Contains(says, e.MessageText);
        }
        foreach (var who in new[] { author, checker }) await Refused("WITHDRAW", "WITHDRAWN", who, "cannot confirm it"); await Refused("CORRECT", "DRAFT", author, "asked for first");
        await using (var d = Db()) Assert.Contains("what its newest revision says", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => d.Database.ExecuteSqlAsync($"""UPDATE tug."WeatherRecords" SET "State"='WITHDRAWN' WHERE "Id"={bad.Id}""", Ct))).MessageText);
        await As(Guid.NewGuid()); bad = await RiskOk<TugWeatherDto>(await Settle(bad)); Assert.Equal("WITHDRAWN", bad.State); Assert.Null(bad.Withdrawal); await Refused("REQUEST_WITHDRAWAL", "WITHDRAWN", author, "until it is withdrawn"); await As(author); await Says("UNKNOWN", ["WeatherRecordStale"]);

        // The grid shows the same check for the chosen request; a withdrawn record no longer counts and cannot change.
        var page = (await c.GetFromJsonAsync<TugWeatherPageDto>($"/api/v1/tug-weather?job={job.Id}", Ct))!; Assert.Equal((3, 720, 60, 120), (page.Total, page.MaximumAgeMinutes, page.ObservationAgeMinutes, page.StartWithinMinutes)); Assert.Equal("UNKNOWN", Assert.Single(page.Assessments).Result);
        await Refused("WITHDRAW", "WITHDRAWN", Guid.NewGuid(), "until it is withdrawn"); rest = await RiskOk<TugWeatherDto>(await Ask(rest)); Assert.Equal("VERIFIED", rest.State); await As(checker); rest = await RiskOk<TugWeatherDto>(await Settle(rest)); await As(author); Assert.Equal(("WITHDRAWN", false), (rest.State, rest.CanWrite));
        Assert.Equal(["WeatherWindowNotCovered"], (await Weather()).Reasons); await AssertCode(await Correct(rest.Inputs, rest.Version), HttpStatusCode.Conflict, "invalid_state");

        // Nobody measures the future, impossible values name their field, and a request of another tug is not found.
        using (var refused = await Send(c, path, new TugWeatherCreateCommand(Guid.NewGuid(), job.Id, Forecast(start, end) with { Kind = TugWeatherPolicy.Observation, GustKnots = 1 })))
        { Assert.Equal((HttpStatusCode)422, refused.StatusCode); var body = await refused.Content.ReadFromJsonAsync<JsonElement>(Ct); Assert.Equal("weather_record_invalid", body.GetProperty("code").GetString()); Assert.Equal(["valid_to", "gust"], body.GetProperty("missing").EnumerateArray().Select(e => e.GetString())); }
        await AssertCode(await Send(c, path, new TugWeatherCreateCommand(Guid.NewGuid(), Guid.NewGuid(), Forecast(start, end))), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await c.GetAsync("/api/v1/tug-weather?tenant=x", Ct), HttpStatusCode.BadRequest, "invalid_query");
        using (var reader = Host(tugRead: true)) { using var r = Client(reader); await Token(r); Assert.Equal(HttpStatusCode.OK, (await r.GetAsync("/api/v1/tug-weather", Ct)).StatusCode); await AssertCode(await Send(r, path, new TugWeatherCreateCommand(Guid.NewGuid(), job.Id, Forecast(start, end))), HttpStatusCode.Forbidden, "permission_denied"); }

        // The audit holds no text and no value, and the history cannot be changed in the database either.
        await using var db = Db(); var id = rest.Id; var audit = JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)); Assert.Contains("TugWeather", audit); Assert.DoesNotContain("FICTIONAL", audit);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE tug."WeatherRevisions" SET "WindKnots"=1 WHERE "RecordId"={id}""", Ct));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""DELETE FROM tug."WeatherRecords" WHERE "Id"={id}""", Ct));
        // Nor can the author verify it there.
        var open = await Written(Forecast(start, half)); var refusedReview = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO tug."WeatherRevisions" ("TenantId","RecordId","Revision","VesselId","State","Action","Reason","ActorId","SavedAt","JobRevision","OperationArea","Kind","Source","IssuedAt","ValidFrom","ValidTo","Location")
            SELECT "TenantId","RecordId",2,"VesselId",'VERIFIED','VERIFY','FICTIONAL reason',"ActorId","SavedAt","JobRevision","OperationArea","Kind","Source","IssuedAt","ValidFrom","ValidTo","Location" FROM tug."WeatherRevisions" WHERE "RecordId"={open.Id}
            """, Ct)); Assert.Contains("cannot verify", refusedReview.MessageText);
    }

    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task Every_offered_kind_of_tow_equipment_can_be_saved()
    {
        using var host = ReadinessHost(true); using var c = Client(host); await Token(c); var today = DateOnly.FromDateTime(DateTime.UtcNow);
        foreach (var kind in TowEquipmentPolicy.Recordable)
            Assert.Equal(HttpStatusCode.OK, (await Send(c, $"tug-tow-equipment?vessel={Tug.Id}", new TowEquipmentSaveCommand(Guid.NewGuid(), null, new(kind, "FICTIONAL " + kind, null, today, today.AddDays(90), "Serviceable", true, null, null, null)))).StatusCode);

        // More records than one assessment reads: it says so and is never ready on the part that was read.
        async Task<TowEquipmentView> View() => (await c.GetFromJsonAsync<TowEquipmentView>($"/api/v1/tug-equipment-readiness?vessel={Tug.Id}", Ct))!;
        Assert.DoesNotContain((await View()).Assessment.Checks, x => x.Reason == "EquipmentRecordLimitExceeded");
        await using (var db = Db())
        {
            for (var i = 0; i < 129; i++) { var item = new TowEquipmentItem { TenantId = Tug.TenantId, VesselId = Tug.Id, Id = Guid.NewGuid(), Kind = TowEquipmentPolicy.Fender, Label = "FICTIONAL " + i, Condition = TowEquipmentPolicy.ConditionUnknown, Provenance = "SyntheticUnverified", SavedAt = DateTimeOffset.UtcNow, ActorId = actorId }; db.TowEquipmentItems.Add(item); db.TowEquipmentRevisions.Add(item.Snapshot()); }
            await db.SaveChangesAsync(Ct);
        }
        var many = await View(); Assert.Contains(many.Assessment.Checks, x => x.Reason == "EquipmentRecordLimitExceeded" && x.Result == TugReadinessEngine.Unknown); Assert.NotEqual(TugReadinessEngine.Ready, many.Assessment.State);
    }
}
