using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-HR-LEAVE / 52.01 Rev6 HR09 (paragraph:345-401, 980-982, 1454-1545) on the actual host and owned PostgreSQL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] HrLeave = ["hr.leave.read", "hr.leave.write", "hr.leave.approve", "hr.leave.cancel.approve", "hr.leave.type.write", "hr.leave.type.approve",
        "hr.leave.balance.write", "hr.leave.balance.approve", "hr.leave.calendar.read", "hr.absence.read", "hr.absence.capture", "hr.absence.verify"];
    // One fixed whole minute per test run, so that a repeated body stays identical.
    private static readonly DateTimeOffset HrLeaveClock = HrWholeMinute();
    private static DateTimeOffset HrWholeMinute() { var now = HrNow(); return now.AddSeconds(-now.Second).AddMinutes(-1); }
    private static DateTimeOffset HrDay(int days) => HrLeaveClock.AddDays(days);
    private static string[] HrActions(JsonElement row) => row.GetProperty("allowedActions").EnumerateArray().Select(x => x.GetString()!).ToArray();
    private static uint HrVersion(JsonElement row) => row.GetProperty("version").GetUInt32();
    private async Task<string> HrRefused(HttpClient client, string path, object body, HttpStatusCode status) => HrCode(await HrJson(await HrSend(client, "hr/" + path, body), status));
    private async Task<JsonElement> HrStep(HttpClient client, string path, JsonElement row, string action, string? reasonCode = null) =>
        await HrJson(await HrSend(client, "hr/" + path, new { expectedVersion = HrVersion(row), action, reasonCode }));
    private Task<string> HrStepRefused(HttpClient client, string path, JsonElement row, string action, HttpStatusCode status, string? reasonCode = null) =>
        HrRefused(client, path, new { expectedVersion = HrVersion(row), action, reasonCode }, status);

    // A verified fictional person with an employment that has been active for 200 days.
    private async Task<(Guid Company, Guid Employment, Guid Person)> HrActiveEmployment(HttpClient author, HttpClient approver)
    {
        var company = await HrActiveCompany(author);
        await HrJson(await HrSend(author, $"hr/legal-entities/{company}/roles",
            new { role = "Employer", vesselId = (Guid?)null, effectiveFrom = HrDay(-365), effectiveTo = (DateTimeOffset?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var person = await HrJson(await HrSend(author, "hr/people", new { personType = "Shore", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        var id = person.GetProperty("id").GetGuid();
        await HrJson(await HrSend(approver, $"hr/people/{id}/verify", new { expectedVersion = HrVersion(person), reason = "Independent synthetic verification" }));
        var employment = await HrJson(await HrSend(author, "hr/employments", new { personId = id, legalEntityId = company,
            employeeNo = "HR-L-" + Guid.NewGuid().ToString("N")[..8], employmentType = "Employee", startAt = HrDay(-200), endAt = (DateTimeOffset?)null }));
        var employmentId = employment.GetProperty("id").GetGuid();
        await HrJson(await HrSend(approver, $"hr/employments/{employmentId}/status", new { expectedVersion = HrVersion(employment), targetState = "Active", reason = "Independent activation" }));
        return (company, employmentId, id);
    }
    private async Task<Guid> HrActiveLeaveType(HttpClient author, HttpClient approver, Guid company, string balanceMode)
    {
        var type = await HrJson(await HrSend(author, "hr/leave-types", new { legalEntityId = company, code = "SYN-" + Guid.NewGuid().ToString("N")[..6], name = "FICTIONAL leave", balanceMode }));
        var id = type.GetProperty("id").GetGuid();
        var activate = new { expectedVersion = HrVersion(type), targetState = "Active", reason = "Synthetic approval" };
        Assert.Equal("separation_of_duties", await HrRefused(author, $"leave-types/{id}/status", activate, HttpStatusCode.Forbidden));
        Assert.Equal("Active", (await HrJson(await HrSend(approver, $"hr/leave-types/{id}/status", activate))).GetProperty("state").GetString());
        return id;
    }
    private static object HrLeaveDraft(Guid employmentId, Guid leaveTypeId, int from, int to) => new {
        employmentId, leaveTypeId, fromAt = HrDay(from), toAt = HrDay(to), zoneId = "Europe/Istanbul", declaredMinutes = (int?)null, personInformed = true };
    private static object HrLeaveEdit(JsonElement row, int from, int to, int? declaredMinutes = null) => new {
        expectedVersion = HrVersion(row), fromAt = HrDay(from), toAt = HrDay(to), zoneId = "UTC", declaredMinutes, personInformed = false };

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_leave_request_is_submitted_decided_and_cancelled_by_two_people_without_touching_crew_duty()
    {
        await using var authorHost = HrHost(extra: HrLeave); await using var approverHost = HrHost(approver: true, extra: HrLeave);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, person) = await HrActiveEmployment(author, approver);
        var type = await HrActiveLeaveType(author, approver, company, "None");
        await using var db = Db();

        var key = Guid.NewGuid().ToString();
        var row = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 10, 15), key));
        using (var replay = await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 10, 15), key))
            Assert.Equal("true", Assert.Single(replay.Headers.GetValues("Idempotency-Replayed")));
        var id = row.GetProperty("id").GetGuid(); var path = $"leave-requests/{id}";
        Assert.Equal("Draft", row.GetProperty("state").GetString());
        Assert.Equal(["Edit", "Submit", "Withdraw"], HrActions(row));
        row = await HrJson(await HrSend(author, "hr/" + path, HrLeaveEdit(row, 11, 15), put: true));
        row = await HrStep(author, path + "/status", row, "Submit");
        Assert.Equal("Submitted", row.GetProperty("state").GetString());
        Assert.Equal(["Withdraw"], HrActions(row)); // the preparer is not offered the decision
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", row, "Approve", HttpStatusCode.Forbidden));
        Assert.Equal("validation_failed", await HrStepRefused(approver, path + "/decision", row, "Reject", HttpStatusCode.BadRequest)); // a closed reason is required
        Assert.Equal("validation_failed", await HrStepRefused(approver, path + "/decision", row, "Reject", HttpStatusCode.BadRequest, "Flu"));

        // A second plan over the same days cannot be submitted.
        var second = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 12, 13)));
        var secondPath = $"leave-requests/{second.GetProperty("id").GetGuid()}/status";
        Assert.Equal("hr_leave_overlap", await HrStepRefused(author, secondPath, second, "Submit", HttpStatusCode.Conflict));

        row = await HrStep(approver, path + "/decision", row, "Approve");
        Assert.Equal("Approved", row.GetProperty("state").GetString());
        Assert.Equal("Upcoming", row.GetProperty("phase").GetString());
        Assert.Equal("invalid_transition", await HrStepRefused(author, path + "/status", row, "Withdraw", HttpStatusCode.Conflict, "PersonWithdrew"));
        row = await HrStep(author, path + "/status", row, "RequestCancel", "DatesChanged");
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/cancellation", row, "ApproveCancel", HttpStatusCode.Forbidden));
        row = await HrStep(approver, path + "/cancellation", row, "RefuseCancel", "OperationalConflict");
        Assert.Equal("Approved", row.GetProperty("state").GetString());
        row = await HrStep(author, path + "/status", row, "RequestCancel", "DatesChanged");
        row = await HrStep(approver, path + "/cancellation", row, "ApproveCancel");
        Assert.Equal("Cancelled", row.GetProperty("state").GetString());
        Assert.Empty(HrActions(row));
        // The freed days can be used again.
        Assert.Equal("Submitted", (await HrStep(author, secondPath, second, "Submit")).GetProperty("state").GetString());

        var detail = await HrGet(author, "hr/" + path);
        Assert.Equal(6, detail.GetProperty("stateChanges").GetArrayLength());
        // Approval and cancellation create no duty, assignment or absence.
        Assert.False(await db.CrewAssignments.AnyAsync(x => x.PersonId == person, Ct));
        Assert.False(await db.HrAssignments.AnyAsync(x => x.PersonId == person, Ct));
        Assert.False(await db.HrAbsences.AnyAsync(x => x.PersonId == person, Ct));
        // The write audit says that a leave record changed, not which leave or when.
        var audits = await db.AuditEvents.Where(x => x.EntityType == "HrLeaveRequest").ToArrayAsync(Ct);
        Assert.NotEmpty(audits);
        Assert.DoesNotContain(audits, x => (x.ChangeSummary ?? "").Contains(type.ToString(), StringComparison.OrdinalIgnoreCase) || (x.ChangeSummary ?? "").Contains(HrDay(11).ToString("yyyy-MM-dd"), StringComparison.Ordinal));
    }

    // F2: A creates, B edits, A saves and submits. B wrote the same plan and cannot decide it; a third person can.
    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_leave_and_department_are_decided_by_nobody_who_ever_edited_the_draft()
    {
        string[] extra = [.. HrLeave, .. HrOrganization];
        await using var firstHost = HrHost(extra: extra); await using var secondHost = HrHost(approver: true, extra: extra); await using var thirdHost = HrHost(editor: true, extra: extra);
        using var a = Client(firstHost); using var b = Client(secondHost); using var c = Client(thirdHost); await Token(a); await Token(b); await Token(c);
        var (company, employment, _) = await HrActiveEmployment(a, b); var type = await HrActiveLeaveType(a, b, company, "None");
        var row = await HrJson(await HrSend(a, "hr/leave-requests", HrLeaveDraft(employment, type, 40, 45))); var path = $"leave-requests/{row.GetProperty("id").GetGuid()}";
        row = await HrJson(await HrSend(b, "hr/" + path, HrLeaveEdit(row, 41, 46), put: true)); row = await HrJson(await HrSend(a, "hr/" + path, HrLeaveEdit(row, 41, 46), put: true));
        row = await HrStep(a, path + "/status", row, "Submit");
        foreach (var author in new[] { a, b }) {
            Assert.Equal(["Withdraw"], HrActions(await HrGet(author, "hr/" + path)));
            Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", row, "Approve", HttpStatusCode.Forbidden));
        }
        Assert.Contains("Approve", HrActions(await HrGet(c, "hr/" + path)));
        Assert.Equal("Approved", (await HrStep(c, path + "/decision", row, "Approve")).GetProperty("state").GetString());

        var from = new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var unit = await HrJson(await HrSend(a, "hr/departments", new { legalEntityId = company, code = "FICTIONAL-UNIT", name = "FICTIONAL unit", parentId = (Guid?)null, effectiveFrom = from }));
        var department = $"departments/{unit.GetProperty("id").GetGuid()}";
        foreach (var author in new[] { b, a })
            unit = await HrJson(await HrSend(author, "hr/" + department, new { expectedVersion = HrVersion(unit), name = "FICTIONAL unit renamed", parentId = (Guid?)null, effectiveFrom = from }, put: true));
        var activate = new { expectedVersion = HrVersion(unit), targetState = "Active", reason = "Synthetic approval" };
        foreach (var author in new[] { a, b }) Assert.Equal("separation_of_duties", await HrRefused(author, department + "/status", activate, HttpStatusCode.Forbidden));
        Assert.Equal("Active", (await HrJson(await HrSend(c, $"hr/{department}/status", activate))).GetProperty("state").GetString());
    }

    // F3: the permission of a decision in the hands of an AI or a service opens and offers nothing. Preparing a draft stays possible.
    [Theory]
    [InlineData("AI")]
    [InlineData("Service")]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_decisions_need_a_human_membership(string kind)
    {
        string[] extra = [.. HrLeave, .. HrOrganization];
        await using var authorHost = HrHost(extra: extra); await using var humanHost = HrHost(approver: true, extra: extra); await using var machineHost = HrHost(editor: true, extra: extra, kind: kind);
        using var author = Client(authorHost); using var human = Client(humanHost); using var machine = Client(machineHost); await Token(author); await Token(human); await Token(machine);
        var (company, employment, person) = await HrActiveEmployment(author, human); var type = await HrActiveLeaveType(author, human, company, "CompanyLedger");
        const string refused = "human_actor_required"; const HttpStatusCode denied = HttpStatusCode.Forbidden;

        var draftType = await HrJson(await HrSend(author, "hr/leave-types", new { legalEntityId = company, code = "SYN-F3", name = "FICTIONAL leave", balanceMode = "None" }));
        Assert.Equal(refused, await HrRefused(machine, $"leave-types/{draftType.GetProperty("id").GetGuid()}/status", new { expectedVersion = HrVersion(draftType), targetState = "Active", reason = "Synthetic approval" }, denied));
        var entry = await HrJson(await HrSend(author, "hr/leave-balance-entries", new { employmentId = employment, leaveTypeId = type, kind = "Opening", minutes = 6000, asOf = HrDay(-30), sourceKind = "Document", sourceRef = "REG-1" }));
        Assert.Equal(refused, await HrStepRefused(machine, $"leave-balance-entries/{entry.GetProperty("id").GetGuid()}/decision", entry, "Approve", denied));
        await HrStep(human, $"leave-balance-entries/{entry.GetProperty("id").GetGuid()}/decision", entry, "Approve");
        var leave = await HrJson(await HrSend(machine, "hr/leave-requests", HrLeaveDraft(employment, type, 10, 15))); var path = $"leave-requests/{leave.GetProperty("id").GetGuid()}";
        leave = await HrJson(await HrSend(author, "hr/" + path, HrLeaveEdit(leave, 10, 15, 2400), put: true)); leave = await HrStep(author, path + "/status", leave, "Submit");
        Assert.Equal(refused, await HrStepRefused(machine, path + "/decision", leave, "Approve", denied));
        Assert.DoesNotContain("Approve", HrActions(await HrGet(machine, "hr/" + path)));
        leave = await HrStep(human, path + "/decision", leave, "Approve"); leave = await HrStep(author, path + "/status", leave, "RequestCancel", "DatesChanged");
        Assert.Equal(refused, await HrStepRefused(machine, path + "/cancellation", leave, "ApproveCancel", denied));
        var absence = await HrJson(await HrSend(author, "hr/absences", new { employmentId = employment, leaveRequestId = (Guid?)null, actualFrom = HrDay(-3), actualTo = (DateTimeOffset?)null, zoneId = "UTC",
            reasonCategory = "NotProvided", sourceKind = "Document", sourceRef = "REG-2" }));
        Assert.Equal(refused, await HrStepRefused(machine, $"absences/{absence.GetProperty("id").GetGuid()}/decision", absence, "Verify", denied));
        Assert.Equal(refused, await HrRefused(machine, $"people/{person}/verify", new { expectedVersion = 1u, reason = "Synthetic verification" }, denied));

        var workspace = await HrGet(machine, "hr/workspace"); var leaveRights = workspace.GetProperty("leave");
        foreach (var right in new[] { "approve", "cancelApprove", "balanceApprove", "absenceVerify" }) Assert.False(leaveRights.GetProperty(right).GetBoolean());
        Assert.True(leaveRights.GetProperty("write").GetBoolean());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_leave_started_leave_is_not_cancelled_and_type_rules_hold()
    {
        await using var authorHost = HrHost(extra: HrLeave); await using var approverHost = HrHost(approver: true, extra: HrLeave);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        var type = await HrActiveLeaveType(author, approver, company, "None");
        var row = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, -2, 3)));
        var path = $"leave-requests/{row.GetProperty("id").GetGuid()}";
        row = await HrStep(author, path + "/status", row, "Submit");
        row = await HrStep(approver, path + "/decision", row, "Approve");
        Assert.Equal("Running", row.GetProperty("phase").GetString());
        Assert.Equal("hr_leave_started", await HrStepRefused(author, path + "/status", row, "RequestCancel", HttpStatusCode.Conflict, "DatesChanged"));
        var early = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, -300, -290)));
        Assert.Equal("hr_period_outside_employment", await HrStepRefused(author, $"leave-requests/{early.GetProperty("id").GetGuid()}/status", early, "Submit", HttpStatusCode.UnprocessableEntity));

        var active = Assert.Single((await HrGet(author, $"hr/leave-types?legalEntityId={company}")).GetProperty("items").EnumerateArray());
        Assert.Equal("hr_leave_type_code_duplicate", await HrRefused(author, "leave-types",
            new { legalEntityId = company, code = active.GetProperty("code").GetString()!.ToLowerInvariant(), name = "FICTIONAL other", balanceMode = "None" }, HttpStatusCode.Conflict));
        await HrJson(await HrSend(author, $"hr/leave-types/{type}/status", new { expectedVersion = HrVersion(active), targetState = "Retired", reason = "Synthetic retirement" }));
        Assert.Equal("hr_leave_type_inactive", await HrRefused(author, "leave-requests", HrLeaveDraft(employment, type, 30, 31), HttpStatusCode.Conflict));
        // Another company's type does not exist for this employment.
        var foreign = await HrActiveLeaveType(author, approver, await HrActiveCompany(author), "None");
        Assert.Equal("resource_not_found", await HrRefused(author, "leave-requests", HrLeaveDraft(employment, foreign, 30, 31), HttpStatusCode.NotFound));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_leave_balance_exists_only_from_approved_company_entries()
    {
        await using var authorHost = HrHost(extra: HrLeave); await using var approverHost = HrHost(approver: true, extra: HrLeave);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        var type = await HrActiveLeaveType(author, approver, company, "CompanyLedger");
        object Entry(string kind, int minutes, string reference = "REG-1") => new { employmentId = employment, leaveTypeId = type, kind, minutes, asOf = HrDay(-30), sourceKind = "Document", sourceRef = reference };
        static string Decide(JsonElement entry) => $"leave-balance-entries/{entry.GetProperty("id").GetGuid()}/decision";
        async Task<JsonElement> Balance() => Assert.Single((await HrGet(author, $"hr/leave-balances?employmentId={employment}")).GetProperty("items").EnumerateArray());
        async Task BalanceIs(params int[] expected)
        {
            var b = await Balance();
            Assert.Equal(expected, new[] { "creditedMinutes", "reservedMinutes", "usedMinutes", "availableMinutes" }.Select(x => b.GetProperty(x).GetInt32()).ToArray());
        }

        var row = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 10, 15)));
        var path = $"leave-requests/{row.GetProperty("id").GetGuid()}";
        Assert.Equal("hr_leave_minutes_required", await HrStepRefused(author, path + "/status", row, "Submit", HttpStatusCode.UnprocessableEntity));
        row = await HrJson(await HrSend(author, "hr/" + path, HrLeaveEdit(row, 10, 15, 2400), put: true));
        Assert.Equal("hr_leave_balance_not_configured", await HrStepRefused(author, path + "/status", row, "Submit", HttpStatusCode.Conflict));
        var balance = await Balance();
        Assert.False(balance.GetProperty("configured").GetBoolean());
        foreach (var name in new[] { "asOf", "creditedMinutes", "reservedMinutes", "usedMinutes", "availableMinutes" }) Assert.Equal(JsonValueKind.Null, balance.GetProperty(name).ValueKind);

        Assert.Equal("validation_failed", await HrRefused(author, "leave-balance-entries", Entry("Opening", 4000, "free text reason"), HttpStatusCode.BadRequest));
        var adjustment = await HrJson(await HrSend(author, "hr/leave-balance-entries", Entry("Adjustment", -1700)));
        Assert.Equal("hr_leave_balance_not_configured", await HrStepRefused(approver, Decide(adjustment), adjustment, "Approve", HttpStatusCode.Conflict));
        var opening = await HrJson(await HrSend(author, "hr/leave-balance-entries", Entry("Opening", 4000)));
        Assert.Equal("separation_of_duties", await HrStepRefused(author, Decide(opening), opening, "Approve", HttpStatusCode.Forbidden));
        Assert.False((await Balance()).GetProperty("configured").GetBoolean()); // a proposal is not a balance
        await HrStep(approver, Decide(opening), opening, "Approve");
        var again = await HrJson(await HrSend(author, "hr/leave-balance-entries", Entry("Opening", 1)));
        Assert.Equal("hr_leave_opening_exists", await HrStepRefused(approver, Decide(again), again, "Approve", HttpStatusCode.Conflict));
        await HrStep(approver, Decide(again), again, "Reject", "EnteredByMistake");

        row = await HrStep(author, path + "/status", row, "Submit");
        await BalanceIs(4000, 2400, 0, 1600);
        // A later correction can make the same request too large: approval checks it again.
        await HrStep(approver, Decide(adjustment), adjustment, "Approve");
        Assert.Equal("hr_leave_balance_insufficient", await HrStepRefused(approver, path + "/decision", row, "Approve", HttpStatusCode.UnprocessableEntity));
        var plus = await HrJson(await HrSend(author, "hr/leave-balance-entries", Entry("Adjustment", 1000)));
        await HrStep(approver, Decide(plus), plus, "Approve");
        row = await HrStep(approver, path + "/decision", row, "Approve");
        await BalanceIs(3300, 0, 2400, 900);
        row = await HrStep(author, path + "/status", row, "RequestCancel", "PersonWithdrew");
        await HrStep(approver, path + "/cancellation", row, "ApproveCancel");
        await BalanceIs(3300, 0, 0, 3300); // exactly the request's own minutes return
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_absence_is_a_separate_verified_fact_and_the_away_list_hides_type_and_reason()
    {
        await using var authorHost = HrHost(extra: HrLeave); await using var approverHost = HrHost(approver: true, extra: HrLeave);
        await using var calendarHost = HrHost(hr: false, extra: ["hr.leave.calendar.read"]);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var calendar = Client(calendarHost);
        await Token(author); await Token(approver); await Token(calendar);
        var (company, employment, person) = await HrActiveEmployment(author, approver);
        var type = await HrActiveLeaveType(author, approver, company, "None");
        var leave = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, -5, -1)));
        var leaveId = leave.GetProperty("id").GetGuid();
        object Fact(int from, int? to, Guid? leaveRequestId = null) => new { employmentId = employment, leaveRequestId, actualFrom = HrDay(from), actualTo = to is { } d ? HrDay(d) : (DateTimeOffset?)null,
            zoneId = "UTC", reasonCategory = leaveRequestId == null ? "NotProvided" : "ApprovedLeave", sourceKind = "UserDeclared", sourceRef = "REG-9" };
        Assert.Equal("hr_leave_not_approved", await HrRefused(author, "absences", Fact(-4, null, leaveId), HttpStatusCode.Conflict));
        leave = await HrStep(author, $"leave-requests/{leaveId}/status", leave, "Submit");
        await HrStep(approver, $"leave-requests/{leaveId}/decision", leave, "Approve");
        Assert.Empty((await HrGet(author, $"hr/absences?employmentId={employment}")).GetProperty("items").EnumerateArray()); // a past plan proves nothing

        var fact = await HrJson(await HrSend(author, "hr/absences", Fact(-4, null, leaveId)));
        var path = $"absences/{fact.GetProperty("id").GetGuid()}";
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", fact, "Verify", HttpStatusCode.Forbidden));
        fact = await HrStep(approver, path + "/decision", fact, "Verify");
        var overlapping = await HrJson(await HrSend(author, "hr/absences", Fact(-2, -1)));
        Assert.Equal("hr_absence_overlap", await HrStepRefused(approver, $"absences/{overlapping.GetProperty("id").GetGuid()}/decision", overlapping, "Verify", HttpStatusCode.Conflict));
        fact = await HrJson(await HrSend(author, $"hr/{path}/status", new { expectedVersion = HrVersion(fact), action = "RecordReturn", reasonCode = (string?)null, returnAt = HrDay(-3) }));
        Assert.Equal("ReturnRecorded", fact.GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, fact.GetProperty("actualTo").ValueKind); // one person's statement does not end the absence
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", fact, "VerifyReturn", HttpStatusCode.Forbidden));
        fact = await HrStep(approver, path + "/decision", fact, "VerifyReturn");
        Assert.Equal(HrDay(-3), fact.GetProperty("actualTo").GetDateTimeOffset());
        Assert.Equal("Approved", (await HrGet(author, $"hr/leave-requests/{leaveId}")).GetProperty("state").GetString());

        var window = $"from={HrDay(-10):yyyy-MM-dd}T00:00:00Z&to={HrDay(1):yyyy-MM-dd}T00:00:00Z&legalEntityId={company}";
        var away = await HrGet(calendar, "hr/away?" + window);
        Assert.Equal(["PlannedLeave", "ActualAbsence", "ActualAbsence"], away.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("kind").GetString()));
        Assert.All(away.GetProperty("items").EnumerateArray(), x => {
            Assert.Equal(person, x.GetProperty("personId").GetGuid());
            Assert.Equal(JsonValueKind.Null, x.GetProperty("recordId").ValueKind);
        });
        foreach (var hidden in new[] { "FICTIONAL leave", "NotProvided", "REG-9", type.ToString() }) Assert.DoesNotContain(hidden, away.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.All((await HrGet(author, "hr/away?" + window)).GetProperty("items").EnumerateArray(), x => Assert.Equal(JsonValueKind.String, x.GetProperty("recordId").ValueKind));
        foreach (var bad in new[] { "from=x&to=y", window + "&state=Approved", "from=2027-01-01T00:00:00Z&to=2027-12-31T00:00:00Z", "from=2027-01-02T00:00:00Z&to=2027-01-01T00:00:00Z" })
            Assert.Equal("invalid_query", HrCode(await HrGet(calendar, "hr/away?" + bad, HttpStatusCode.BadRequest)));
        // The calendar permission opens nothing else.
        foreach (var closed in new[] { "hr/leave-requests", "hr/leave-types", $"hr/leave-balances?employmentId={employment}", "hr/absences", "hr/people" })
            Assert.Equal("permission_denied", HrCode(await HrGet(calendar, closed, HttpStatusCode.Forbidden)));
        var capabilities = (await HrGet(calendar, "hr/workspace")).GetProperty("leave");
        Assert.True(capabilities.GetProperty("calendarRead").GetBoolean());
        Assert.False(capabilities.GetProperty("read").GetBoolean());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_leave_permissions_are_separate_from_employment_rights_and_from_each_other()
    {
        await using var plainHost = HrHost(); await using var writerHost = HrHost(extra: ["hr.leave.read", "hr.leave.write", "hr.absence.capture"]);
        using var plain = Client(plainHost); using var writer = Client(writerHost); await Token(plain); await Token(writer);
        foreach (var path in new[] { "hr/leave-requests", "hr/leave-types", "hr/absences", "hr/away?from=2027-01-01T00:00:00Z&to=2027-01-08T00:00:00Z" })
            Assert.Equal("permission_denied", HrCode(await HrGet(plain, path, HttpStatusCode.Forbidden)));
        Assert.Equal("permission_denied", await HrRefused(plain, "leave-requests", HrLeaveDraft(Guid.NewGuid(), Guid.NewGuid(), 1, 2), HttpStatusCode.Forbidden));
        var any = Guid.NewGuid(); var step = new { expectedVersion = 1u, action = "Approve", reasonCode = (string?)null };
        foreach (var path in new[] { $"leave-requests/{any}/decision", $"leave-requests/{any}/cancellation", $"leave-balance-entries/{any}/decision", $"absences/{any}/decision" })
            Assert.Equal("permission_denied", await HrRefused(writer, path, step, HttpStatusCode.Forbidden));
        Assert.Equal("permission_denied", HrCode(await HrGet(writer, "hr/absences", HttpStatusCode.Forbidden)));
        Assert.Equal("resource_not_found", await HrRefused(writer, $"leave-requests/{any}/status", new { expectedVersion = 1u, action = "Submit", reasonCode = (string?)null }, HttpStatusCode.NotFound));
        foreach (var bad in new[] { "state=Ready", "employmentId=x", "q=name" })
            Assert.Equal("invalid_query", HrCode(await HrGet(writer, "hr/leave-requests?" + bad, HttpStatusCode.BadRequest)));
    }
}
