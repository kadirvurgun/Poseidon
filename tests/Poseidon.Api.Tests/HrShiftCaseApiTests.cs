using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-HR / 52.01 Rev6 (paragraph:484-494, 525-568, 607, 619) on the actual host and owned PostgreSQL. Every company value is fictional.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] HrFollowUp = [.. HrShift, .. HrRules, "hr.shift.self", "hr.person.account.write", "hr.person.account.approve"];
    private async Task<(Guid Employment, Guid Person)> HrColleague(HttpClient author, HttpClient approver, Guid company)
    {
        var person = await HrJson(await HrSend(author, "hr/people", new { personType = "Shore", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var id = person.GetProperty("id").GetGuid();
        await HrJson(await HrSend(approver, $"hr/people/{id}/verify", new { expectedVersion = HrVersion(person), reason = "Independent synthetic verification" }));
        var employment = await HrJson(await HrSend(author, "hr/employments", new { personId = id, legalEntityId = company, employeeNo = "HR-C-" + Guid.NewGuid().ToString("N")[..8], employmentType = "Employee", startAt = HrDay(-200), endAt = (DateTimeOffset?)null }));
        await HrJson(await HrSend(approver, $"hr/employments/{employment.GetProperty("id").GetGuid()}/status", new { expectedVersion = HrVersion(employment), targetState = "Active", reason = "Independent activation" }));
        return (employment.GetProperty("id").GetGuid(), id);
    }
    private static object HrWorkTimeRule(Guid company, object workTime, string code) => new { legalEntityId = company, kind = "WorkTime", code, revisionOfId = (Guid?)null, name = "FICTIONAL working time", effectiveFrom = HrDate(-30), workTime };
    private static string[] HrStrings(JsonElement row, string name) => row.GetProperty(name).EnumerateArray().Select(x => x.GetString()!).ToArray();

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_shift_pattern_and_working_time_follow_only_the_approved_company_setting()
    {
        await using var authorHost = HrHost(extra: HrFollowUp); await using var approverHost = HrHost(approver: true, extra: HrFollowUp);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver); var template = await HrActiveShiftTemplate(author, approver, company);
        var roster = await HrJson(await HrSend(author, "hr/shift-rosters", HrRosterNew(company, 0, 9)));
        object Pattern(bool skipHolidays, int from = 1, int to = 3) => new { expectedVersion = HrRosterVersion(roster), action = "GenerateShifts", templateId = template, from = HrShiftDay(from), to = HrShiftDay(to), weekdays = new[] { 1, 2, 3, 4, 5, 6, 7 }, everyWeeks = 1, skipHolidays };
        Assert.Equal("hr_work_time_rule_missing", await HrRefused(author, HrRosterPath(roster, "amendments"), Pattern(true), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_failed", await HrRefused(author, HrRosterPath(roster, "amendments"), Pattern(false, 1, 10), HttpStatusCode.BadRequest));
        Assert.Contains("DailyLimit", HrStrings(roster, "notConfigured"));

        // The setting is a draft until another person approves it, and a company has only one.
        object Content(int rest) => new { maxDailyMinutes = 480, maxWeeklyMinutes = (int?)null, minRestMinutes = rest, overtimeDailyMinutes = (int?)null, overtimeWeeklyMinutes = (int?)null, breakAfterMinutes = (int?)null, breakMinutes = (int?)null, holidays = new[] { HrShiftDay(2) } };
        var rule = await HrJson(await HrSend(author, "hr/rule-sets", HrWorkTimeRule(company, Content(1200), "WT-1")));
        var rulePath = $"rule-sets/{rule.GetProperty("id").GetGuid()}/decision";
        Assert.Equal("separation_of_duties", await HrStepRefused(author, rulePath, rule, "Approve", HttpStatusCode.Forbidden));
        Assert.Equal("hr_work_time_rule_missing", await HrRefused(author, HrRosterPath(roster, "amendments"), Pattern(true), HttpStatusCode.UnprocessableEntity));
        rule = await HrStep(approver, rulePath, rule, "Approve");
        var second = await HrJson(await HrSend(author, "hr/rule-sets", HrWorkTimeRule(company, Content(60), "WT-2")));
        Assert.Equal("hr_rule_kind_exists", await HrStepRefused(approver, $"rule-sets/{second.GetProperty("id").GetGuid()}/decision", second, "Approve", HttpStatusCode.Conflict));

        roster = await HrJson(await HrSend(author, "hr/" + HrRosterPath(roster, "amendments"), Pattern(true)));
        Assert.Equal([HrShiftDay(1), HrShiftDay(3)], roster.GetProperty("shifts").EnumerateArray().Select(x => x.GetProperty("workDate").GetString()!).ToArray());
        roster = await HrAddShifts(author, roster, template, 4);
        roster = await HrAssignShifts(author, roster, employment, HrShiftIds(roster));
        // Sixteen hours between two shifts are less than the twenty hours the company states.
        Assert.Equal("hr_work_time_violation", roster.GetProperty("blocker").GetString());
        var violation = Assert.Single(roster.GetProperty("violations").EnumerateArray());
        Assert.Equal(("Rest", 960, 1200, HrShiftDay(4)), (violation.GetProperty("kind").GetString(), violation.GetProperty("minutes").GetInt32(), violation.GetProperty("limit").GetInt32(), violation.GetProperty("day").GetString()));
        Assert.Equal("hr_work_time_violation", await HrRefused(author, HrRosterPath(roster, "status"), HrRosterAction(roster, "Submit"), HttpStatusCode.UnprocessableEntity));
        roster = await HrJson(await HrSend(author, "hr/" + HrRosterPath(roster, "amendments"), new { expectedVersion = HrRosterVersion(roster), action = "Unassign", assignmentIds = new[] { HrAssigned(roster, 2) } }));
        roster = await HrJson(await HrSend(author, "hr/" + HrRosterPath(roster, "amendments"), new { expectedVersion = HrRosterVersion(roster), action = "RemoveShifts", shiftIds = HrShiftIds(roster)[2..] }));
        roster = await HrRosterStep(author, roster, "status", "Submit"); roster = await HrRosterStep(approver, roster, "decision", "Publish");
        Assert.Equal(rule.GetProperty("id").GetGuid(), roster.GetProperty("workTimeRule").GetProperty("id").GetGuid()); // the version that was used stays visible
        Assert.DoesNotContain("DailyLimit", HrStrings(roster, "notConfigured")); Assert.Contains("WeeklyLimit", HrStrings(roster, "notConfigured"));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_linked_people_answer_their_own_shifts_and_swap_them_only_after_agreement_and_an_independent_decision()
    {
        await using var authorHost = HrHost(extra: HrFollowUp); await using var approverHost = HrHost(approver: true, extra: HrFollowUp); await using var thirdHost = HrHost(editor: true, extra: HrFollowUp);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var third = Client(thirdHost); await Token(author); await Token(approver); await Token(third);
        var (company, one, onePerson) = await HrActiveEmployment(author, approver); var (two, twoPerson) = await HrColleague(author, approver, company);
        Assert.False((await HrGet(third, "hr/my-shifts")).GetProperty("linked").GetBoolean());

        // The link is stated by one person and confirmed by another; the account itself never confirms.
        async Task<JsonElement> Link(HttpClient writes, HttpClient confirms, Guid employment, Guid account)
        {
            var row = await HrJson(await HrSend(writes, "hr/person-accounts", new { employmentId = employment, accountId = account }));
            var path = $"person-accounts/{row.GetProperty("id").GetGuid()}";
            Assert.Equal("separation_of_duties", await HrStepRefused(writes, path + "/decision", row, "Approve", HttpStatusCode.Forbidden));
            return await HrStep(confirms, path + "/decision", row, "Approve");
        }
        Assert.Equal("validation_failed", await HrRefused(author, "person-accounts", new { employmentId = one, accountId = Guid.NewGuid() }, HttpStatusCode.BadRequest));
        var proposed = await HrJson(await HrSend(author, "hr/person-accounts", new { employmentId = one, accountId = HrEditor }));
        var proposedPath = $"person-accounts/{proposed.GetProperty("id").GetGuid()}";
        Assert.Equal("separation_of_duties", await HrStepRefused(third, proposedPath + "/decision", proposed, "Approve", HttpStatusCode.Forbidden));
        await HrStep(author, proposedPath + "/status", proposed, "Cancel", "EnteredByMistake");
        // NP-01/02 safety QA6: the approver of a link needs an active link of its own and the proposer a person; HR set both up before (test-side precondition).
        await HrLinkPrecondition(HrApprover, active: true); await HrLinkPrecondition(actorId, active: false);
        var firstLink = await Link(author, approver, one, HrEditor); var secondLink = await Link(approver, third, two, actorId);
        await HrEndLinkPrecondition(HrApprover); // the approver answers no own shifts below
        Assert.Equal("hr_account_link_exists", await HrRefused(author, "person-accounts", new { employmentId = one, accountId = HrApprover }, HttpStatusCode.Conflict));
        Assert.Equal(2, (await HrGet(author, $"hr/person-accounts?employmentId={one}")).GetProperty("items").GetArrayLength());

        var template = await HrActiveShiftTemplate(author, approver, company);
        var roster = await HrJson(await HrSend(author, "hr/shift-rosters", HrRosterNew(company, 0, 9)));
        roster = await HrAddShifts(author, roster, template, 0, 2, 4);
        roster = await HrAssignShifts(author, roster, one, HrShiftIds(roster)[..2]); roster = await HrAssignShifts(author, roster, two, HrShiftIds(roster)[2..]);
        roster = await HrRosterStep(author, roster, "status", "Submit"); roster = await HrRosterStep(approver, roster, "decision", "Publish");

        var mine = await HrGet(third, "hr/my-shifts");
        Assert.Equal((true, 2, 1), (mine.GetProperty("linked").GetBoolean(), mine.GetProperty("shifts").GetArrayLength(), mine.GetProperty("swapOptions").GetArrayLength()));
        var (today, later, other) = (HrAssigned(roster, 0), HrAssigned(roster, 1), HrAssigned(roster, 2));
        var shift = mine.GetProperty("shifts")[1];
        var answered = await HrJson(await HrSend(third, $"hr/my-shifts/{later}/acknowledgement", new { expectedVersion = HrVersion(shift), choice = "Accepted" }));
        Assert.Equal("Accepted", answered.GetProperty("acknowledgement").GetString());
        // Nobody answers for somebody else, not even with every permission.
        Assert.Equal("resource_not_found", await HrRefused(author, $"my-shifts/{later}/acknowledgement", new { expectedVersion = HrVersion(answered), choice = "Declined" }, HttpStatusCode.NotFound));

        object Ask(Guid mineId, Guid? theirs, string kind = "Swap") => new { kind, assignmentId = mineId, counterAssignmentId = theirs, reasonCode = "Personal" };
        Assert.Equal("resource_not_found", await HrRefused(third, "my-shifts/cases", Ask(other, later), HttpStatusCode.NotFound));
        Assert.Equal("hr_account_not_linked", await HrRefused(approver, "my-shifts/cases", Ask(later, other), HttpStatusCode.Conflict));
        var request = await HrJson(await HrSend(third, "hr/my-shifts/cases", Ask(later, other)));
        var id = request.GetProperty("id").GetGuid();
        Assert.Equal("hr_shift_case_exists", await HrRefused(third, "my-shifts/cases", Ask(later, other), HttpStatusCode.Conflict));
        object Act(JsonElement row, string action) => new { expectedVersion = HrVersion(row), action };
        Assert.Equal("invalid_transition", await HrRefused(approver, $"shift-cases/{id}/decision", Act(request, "Apply"), HttpStatusCode.Conflict)); // the colleague has not agreed
        Assert.Equal("invalid_transition", await HrRefused(third, $"my-shifts/cases/{id}/response", Act(request, "Accept"), HttpStatusCode.Conflict));
        var seen = Assert.Single((await HrGet(author, "hr/my-shifts")).GetProperty("cases").EnumerateArray());
        Assert.Equal((JsonValueKind.Null, 2), (seen.GetProperty("reasonCode").ValueKind, seen.GetProperty("allowedActions").GetArrayLength()));
        request = await HrJson(await HrSend(author, $"hr/my-shifts/cases/{id}/response", Act(seen, "Accept")));
        foreach (var party in new[] { author, third }) Assert.Equal("separation_of_duties", await HrRefused(party, $"shift-cases/{id}/decision", Act(request, "Apply"), HttpStatusCode.Forbidden));
        request = await HrJson(await HrSend(approver, $"hr/shift-cases/{id}/decision", Act(request, "Apply")));
        Assert.Equal("Applied", request.GetProperty("state").GetString());
        await using (var db = Db())
        {
            var rows = await db.HrShiftAssignments.Where(x => x.RosterId == roster.GetProperty("id").GetGuid()).ToArrayAsync(Ct);
            Assert.Equal(2, rows.Count(x => x.State == "Swapped")); Assert.Equal(3, rows.Count(x => x.State == "Confirmed"));
            Assert.Equal((twoPerson, onePerson), (rows.Single(x => x.ShiftId == HrShiftIds(roster)[1] && x.State == "Confirmed").PersonId, rows.Single(x => x.ShiftId == HrShiftIds(roster)[2] && x.State == "Confirmed").PersonId));
        }
        Assert.Equal("Applied", Assert.Single((await HrGet(approver, $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}/cases")).GetProperty("items").EnumerateArray()).GetProperty("state").GetString());

        // A disputed record is not verified; changed times need a new statement, and nobody verifies the own hours.
        var fact = await HrJson(await HrSend(author, "hr/shift-attendance", new { assignmentId = today, actualFrom = HrLeaveClock.AddMinutes(-90), actualTo = HrLeaveClock, sourceKind = "Document", sourceRef = "LOG-1", breakMinutes = 15 }));
        var factPath = $"shift-attendance/{fact.GetProperty("id").GetGuid()}";
        Assert.Equal(75, fact.GetProperty("workedMinutes").GetInt32());
        fact = await HrJson(await HrSend(third, $"hr/my-shifts/attendance/{fact.GetProperty("id").GetGuid()}/statement", new { expectedVersion = HrVersion(fact), choice = "Disputed" }));
        Assert.Equal("hr_attendance_disputed", await HrStepRefused(approver, factPath + "/decision", fact, "Verify", HttpStatusCode.Conflict));
        fact = await HrJson(await HrSend(author, "hr/" + factPath, new { expectedVersion = HrVersion(fact), actualFrom = HrLeaveClock.AddMinutes(-60), actualTo = HrLeaveClock, sourceKind = "Document", sourceRef = "LOG-2", breakMinutes = 0 }, put: true));
        Assert.Equal(JsonValueKind.Null, fact.GetProperty("statement").ValueKind);
        Assert.Equal("separation_of_duties", await HrStepRefused(third, factPath + "/decision", fact, "Verify", HttpStatusCode.Forbidden));
        Assert.Equal("Verified", (await HrStep(approver, factPath + "/decision", fact, "Verify")).GetProperty("state").GetString());

        foreach (var link in new[] { firstLink, secondLink }) Assert.Equal("Ended", (await HrStep(approver, $"person-accounts/{link.GetProperty("id").GetGuid()}/status", link, "End", "Other")).GetProperty("state").GetString());
        Assert.False((await HrGet(third, "hr/my-shifts")).GetProperty("linked").GetBoolean());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_past_plan_takes_attendance_from_a_file_a_correction_and_an_absence_and_is_closed_by_another_person()
    {
        await using var authorHost = HrHost(extra: HrFollowUp); await using var approverHost = HrHost(approver: true, extra: HrFollowUp); await using var thirdHost = HrHost(editor: true, extra: HrFollowUp);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var third = Client(thirdHost); await Token(author); await Token(approver); await Token(third);
        var (company, employment, person) = await HrActiveEmployment(author, approver); var templateId = await HrActiveShiftTemplate(author, approver, company);
        // A plan cannot be published for past days, so the test stores one that was published before its days.
        var rosterId = Guid.NewGuid(); var tenant = seed.Tenants[0].Id; string employeeNo, code; var assignments = new List<Guid>();
        DateTimeOffset Start(int day) => new DateTimeOffset(HrShiftStart.AddDays(day), TimeSpan.FromHours(3)).ToUniversalTime();
        await using (var db = Db())
        {
            employeeNo = await db.Employments.Where(x => x.Id == employment).Select(x => x.EmployeeNo).SingleAsync(Ct); code = await db.HrShiftTemplates.Where(x => x.Id == templateId).Select(x => x.Code).SingleAsync(Ct);
            db.HrShiftRosters.Add(new() { TenantId = tenant, Id = rosterId, SeriesId = rosterId, LegalEntityId = company, PeriodFrom = DateOnly.FromDateTime(HrShiftStart.AddDays(-5)), PeriodTo = DateOnly.FromDateTime(HrShiftStart.AddDays(-3)),
                ZoneId = "Europe/Istanbul", State = "Published", Authors = ["synthetic-planner"], CreatedBy = "synthetic-planner", CreatedAt = HrDay(-9), SubmittedBy = "synthetic-planner", SubmittedAt = HrDay(-8), PublishedBy = "synthetic-publisher", PublishedAt = HrDay(-7) });
            foreach (var day in new[] { -5, -4, -3 })
            {
                var (shift, assignment) = (Guid.NewGuid(), Guid.NewGuid()); assignments.Add(assignment);
                db.HrShifts.Add(new() { TenantId = tenant, Id = shift, RosterId = rosterId, LegalEntityId = company, TemplateId = templateId, WorkDate = DateOnly.FromDateTime(HrShiftStart.AddDays(day)), StartAt = Start(day), EndAt = Start(day).AddHours(8), RequiredCount = 1 });
                db.HrShiftAssignments.Add(new() { TenantId = tenant, Id = assignment, OriginId = assignment, RosterId = rosterId, ShiftId = shift, EmploymentId = employment, PersonId = person, LegalEntityId = company, StartAt = Start(day), EndAt = Start(day).AddHours(8), State = "Confirmed" });
            }
            await db.SaveChangesAsync(Ct);
        }
        var path = $"hr/shift-rosters/{rosterId}"; var roster = await HrGet(author, path);
        Assert.Equal("hr_shift_attendance_missing", await HrRefused(author, HrRosterPath(roster, "status"), HrRosterAction(roster, "RequestClose"), HttpStatusCode.UnprocessableEntity));

        string Line(int day, string number) => $"{number};{HrShiftDay(day)};{code.ToLowerInvariant()};{HrShiftStart.AddDays(day):yyyy-MM-ddTHH:mm};{HrShiftStart.AddDays(day).AddHours(8):yyyy-MM-ddTHH:mm};30\n";
        const string header = "employeeNo;workDate;shiftCode;start;end;breakMinutes\n";
        var refused = await HrJson(await HrSend(author, path + "/attendance-import", new { sourceRef = "FILE-1", csv = header + Line(-5, employeeNo) + Line(-4, "NOBODY") }), HttpStatusCode.BadRequest);
        Assert.Equal(("hr_attendance_import_invalid", "3:assignment_unknown"), (HrCode(refused), refused.GetProperty("errors").GetProperty("lines")[0].GetString()));
        await using (var db = Db()) Assert.False(await db.HrShiftAttendances.AnyAsync(x => x.PersonId == person, Ct)); // nothing of a wrong file is stored
        await HrJson(await HrSend(author, path + "/attendance-import", new { sourceRef = "FILE-1", csv = header + Line(-5, employeeNo) + Line(-4, employeeNo) }));
        var sheet = await HrGet(author, path + "/attendance");
        Assert.Equal((JsonValueKind.Null, 3), (sheet.GetProperty("totals")[0].GetProperty("workedMinutes").ValueKind, sheet.GetProperty("totals")[0].GetProperty("withoutVerified").GetInt32()));
        foreach (var row in sheet.GetProperty("rows").EnumerateArray().Take(2))
            await HrStep(approver, $"shift-attendance/{row.GetProperty("attendance").GetProperty("id").GetGuid()}/decision", row.GetProperty("attendance"), "Verify");

        // The verified record stays in force until its correction is verified by somebody else.
        var first = (await HrGet(author, path + "/attendance")).GetProperty("rows")[0].GetProperty("attendance");
        Assert.Contains("Correct", HrActions(first));
        object Correct(Guid? correctsId) => new { assignmentId = assignments[0], actualFrom = Start(-5), actualTo = Start(-5).AddHours(9), sourceKind = "Document", sourceRef = "LOG-9", breakMinutes = 30, correctsId };
        Assert.Equal("hr_attendance_exists", await HrRefused(author, "shift-attendance", Correct(null), HttpStatusCode.Conflict));
        var correction = await HrJson(await HrSend(author, "hr/shift-attendance", Correct(first.GetProperty("id").GetGuid())));
        Assert.Equal("separation_of_duties", await HrStepRefused(author, $"shift-attendance/{correction.GetProperty("id").GetGuid()}/decision", correction, "Verify", HttpStatusCode.Forbidden));
        await HrStep(approver, $"shift-attendance/{correction.GetProperty("id").GetGuid()}/decision", correction, "Verify");
        // Two of three shifts are known, so the sum of all three is not.
        Assert.Equal((JsonValueKind.Null, 1), ((await HrGet(author, path + "/attendance")).GetProperty("totals")[0].GetProperty("workedMinutes").ValueKind, (await HrGet(author, path + "/attendance")).GetProperty("totals")[0].GetProperty("withoutVerified").GetInt32()));
        await using (var db = Db()) Assert.Equal("Superseded", await db.HrShiftAttendances.Where(x => x.Id == first.GetProperty("id").GetGuid()).Select(x => x.State).SingleAsync(Ct));

        // A no-show is a report of one person and a confirmation of another one.
        var absence = await HrJson(await HrSend(author, "hr/shift-cases", new { kind = "NoShow", assignmentId = assignments[2], counterAssignmentId = (Guid?)null, reasonCode = "NotStated" }));
        object Decide(string action) => new { expectedVersion = HrVersion(absence), action };
        Assert.Equal("hr_shift_case_open", await HrRefused(author, HrRosterPath(roster, "status"), HrRosterAction(roster, "RequestClose"), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("separation_of_duties", await HrRefused(author, $"shift-cases/{absence.GetProperty("id").GetGuid()}/decision", Decide("Confirm"), HttpStatusCode.Forbidden));
        absence = await HrJson(await HrSend(approver, $"hr/shift-cases/{absence.GetProperty("id").GetGuid()}/decision", Decide("Confirm")));
        // A confirmed absence is a known zero.
        var known = (await HrGet(author, path + "/attendance")).GetProperty("totals")[0];
        Assert.Equal((960, 0, JsonValueKind.Null), (known.GetProperty("workedMinutes").GetInt32(), known.GetProperty("withoutVerified").GetInt32(), known.GetProperty("overtimeMinutes").ValueKind));

        // The same shift never has a confirmed absence and verified attendance. The wrong one is taken back by somebody who did not report it.
        var late = await HrJson(await HrSend(author, "hr/shift-attendance", new { assignmentId = assignments[2], actualFrom = Start(-3), actualTo = Start(-3).AddHours(8), sourceKind = "Document", sourceRef = "LOG-10", breakMinutes = 30 }));
        var latePath = $"shift-attendance/{late.GetProperty("id").GetGuid()}/decision";
        Assert.Equal("hr_shift_absence_confirmed", await HrStepRefused(approver, latePath, late, "Verify", HttpStatusCode.Conflict));
        Assert.Equal("separation_of_duties", await HrRefused(author, $"shift-cases/{absence.GetProperty("id").GetGuid()}/decision", Decide("Return"), HttpStatusCode.Forbidden));
        absence = await HrJson(await HrSend(approver, $"hr/shift-cases/{absence.GetProperty("id").GetGuid()}/decision", Decide("Return"))); Assert.Equal("Returned", absence.GetProperty("state").GetString());
        await HrStep(approver, latePath, late, "Verify");

        // Another person asks, so only the recorded hours exclude the author from closing.
        roster = await HrRosterStep(approver, roster, "status", "RequestClose");
        Assert.DoesNotContain("Close", HrActions(await HrGet(author, path + "/attendance")));
        Assert.Equal("separation_of_duties", await HrRefused(author, HrRosterPath(roster, "decision"), HrRosterAction(roster, "Close"), HttpStatusCode.Forbidden));
        roster = await HrRosterStep(third, roster, "decision", "Close");
        Assert.Equal("Closed", roster.GetProperty("roster").GetProperty("closingState").GetString());
        Assert.Equal("hr_shift_period_closed", await HrRefused(author, "shift-attendance", new { assignmentId = assignments[2], actualFrom = Start(-3), actualTo = Start(-3).AddHours(8), sourceKind = "Document", sourceRef = "LOG-9" }, HttpStatusCode.Conflict));
        Assert.Equal("hr_shift_period_closed", await HrRefused(author, HrRosterPath(roster, "revisions"), new { expectedVersion = HrRosterVersion(roster) }, HttpStatusCode.Conflict));
        sheet = await HrGet(author, path + "/attendance"); var total = sheet.GetProperty("totals")[0];
        // Nine hours and twice eight hours without half an hour break each. Without a company threshold there is no overtime number.
        Assert.Equal((1410, 0, JsonValueKind.Null), (total.GetProperty("workedMinutes").GetInt32(), total.GetProperty("withoutVerified").GetInt32(), total.GetProperty("overtimeMinutes").ValueKind));
        // Who asked for the closing decides nothing about it, and the reopening is such a decision.
        Assert.Equal("separation_of_duties", await HrRefused(approver, HrRosterPath(roster, "decision"), HrRosterAction(roster, "Reopen", "Other"), HttpStatusCode.Forbidden));
        roster = await HrRosterStep(third, roster, "decision", "Reopen", "Other");
        Assert.Equal("Open", roster.GetProperty("roster").GetProperty("closingState").GetString());
    }
}
