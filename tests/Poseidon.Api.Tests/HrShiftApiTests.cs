using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-HR-SHIFT / 52.01 Rev6 (paragraph:459-529, 547-582, 599-782) on the actual host and owned PostgreSQL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] HrShift = ["hr.shift.template.read", "hr.shift.template.write", "hr.shift.template.approve", "hr.shift.roster.read", "hr.shift.roster.write", "hr.shift.roster.approve",
        "hr.shift.attendance.read", "hr.shift.attendance.capture", "hr.shift.attendance.verify", "hr.leave.read", "hr.leave.write", "hr.leave.approve", "hr.leave.type.write", "hr.leave.type.approve",
        "hr.organization.read", "hr.organization.write"];
    private static readonly Guid HrThird = Guid.Parse("5201a0b0-5201-4201-8201-520100000003");
    // A third membership of the same tenant with the same grants: either an independent human or a service principal.
    private WebApplicationFactory<Program> HrThirdHost(string actorKind, string[] permissions) => HrHost(extra: permissions).WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, c) => {
        const string prefix = "Authentication:Oidc:Memberships:2:";
        var config = new Dictionary<string, string?> { [prefix + "Issuer"] = "https://directory-test.example", [prefix + "Subject"] = "hr-third", [prefix + "ActorId"] = HrThird.ToString(),
            [prefix + "TenantId"] = seed.Tenants[0].Id.ToString(), [prefix + "ActorKind"] = actorKind, [prefix + "RoleReferences:0"] = "91c26eb5-cf16-4553-981d-1c275358c535",
            [prefix + "TenantWideRead"] = "true", [prefix + "TenantWideManage"] = "true" };
        foreach (var (permission, n) in HrPermissions.Concat(permissions).Select((x, n) => (x, n))) config[prefix + $"Permissions:{n}"] = permission;
        c.AddInMemoryCollection(config);
    }).ConfigureTestServices(s => s.Configure<CatalogAuthenticationOptions>("CatalogSynthetic", o => o.Subject = "hr-third")));

    // Company days are days in Europe/Istanbul (no clock change). The first shift starts about two hours from now.
    private static readonly DateTime HrShiftStart = HrLeaveClock.ToOffset(TimeSpan.FromHours(3)).DateTime.AddHours(2);
    private static string HrShiftDay(int days) => HrShiftStart.AddDays(days).ToString("yyyy-MM-dd");
    private static object HrShiftContent(uint? expectedVersion, string name, int requiredCount = 1) => new Dictionary<string, object?> {
        [expectedVersion == null ? "legalEntityId" : "expectedVersion"] = expectedVersion, ["name"] = name, ["workCategory"] = "Other", ["startTime"] = HrShiftStart.ToString("HH:mm"),
        ["endTime"] = HrShiftStart.AddHours(8).ToString("HH:mm"), ["endDayOffset"] = (HrShiftStart.AddHours(8).Date - HrShiftStart.Date).Days, ["requiredCount"] = requiredCount };
    private static object HrShiftNew(Guid? company, string? code, Guid? revisionOfId = null) {
        var content = (Dictionary<string, object?>)HrShiftContent(null, "FICTIONAL shift"); content["legalEntityId"] = company; content["code"] = code; content["revisionOfId"] = revisionOfId; return content; }
    private async Task<Guid> HrActiveShiftTemplate(HttpClient author, HttpClient approver, Guid company)
    {
        var row = await HrJson(await HrSend(author, "hr/shift-templates", HrShiftNew(company, "SH-" + Guid.NewGuid().ToString("N")[..6])));
        var id = row.GetProperty("id").GetGuid();
        Assert.Equal("Active", (await HrStep(approver, $"shift-templates/{id}/decision", row, "Approve")).GetProperty("state").GetString());
        return id;
    }
    private static uint HrRosterVersion(JsonElement roster) => roster.GetProperty("roster").GetProperty("version").GetUInt32();
    private static string HrRosterState(JsonElement roster) => roster.GetProperty("roster").GetProperty("state").GetString()!;
    private static string HrRosterPath(JsonElement roster, string child) => $"shift-rosters/{roster.GetProperty("id").GetGuid()}/{child}";
    private static object HrRosterAction(JsonElement roster, string action, string? reasonCode = null) => new { expectedVersion = HrRosterVersion(roster), action, reasonCode };
    private async Task<JsonElement> HrRosterStep(HttpClient client, JsonElement roster, string child, string action, string? reasonCode = null) =>
        await HrJson(await HrSend(client, "hr/" + HrRosterPath(roster, child), HrRosterAction(roster, action, reasonCode)));
    private async Task<JsonElement> HrAddShifts(HttpClient client, JsonElement roster, Guid templateId, params int[] days) => await HrJson(await HrSend(client, "hr/" + HrRosterPath(roster, "amendments"),
        new { expectedVersion = HrRosterVersion(roster), action = "AddShifts", templateId, workDates = days.Select(HrShiftDay).ToArray() }));
    private async Task<JsonElement> HrAssignShifts(HttpClient client, JsonElement roster, Guid employmentId, params Guid[] shiftIds) => await HrJson(await HrSend(client, "hr/" + HrRosterPath(roster, "amendments"),
        new { expectedVersion = HrRosterVersion(roster), action = "Assign", employmentId, shiftIds }));
    private static Guid[] HrShiftIds(JsonElement roster) => roster.GetProperty("shifts").EnumerateArray().Select(x => x.GetProperty("id").GetGuid()).ToArray();
    private static Guid HrAssigned(JsonElement roster, int shift) => roster.GetProperty("shifts")[shift].GetProperty("people")[0].GetProperty("assignmentId").GetGuid();
    private static object HrRosterNew(Guid legalEntityId, int from, int to, Guid? departmentId = null) => new { legalEntityId, departmentId, periodFrom = HrShiftDay(from), periodTo = HrShiftDay(to) };
    private async Task<JsonElement> HrPublishedRoster(HttpClient author, HttpClient approver, Guid company, Guid employment, params int[] days)
    {
        var template = await HrActiveShiftTemplate(author, approver, company);
        var roster = await HrJson(await HrSend(author, "hr/shift-rosters", HrRosterNew(company, 0, 9)));
        roster = await HrAddShifts(author, roster, template, days);
        roster = await HrAssignShifts(author, roster, employment, HrShiftIds(roster));
        roster = await HrRosterStep(author, roster, "status", "Submit");
        return await HrRosterStep(approver, roster, "decision", "Publish");
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_shift_template_is_approved_by_a_third_person_after_two_authors_and_changes_only_by_a_new_version()
    {
        await using var authorHost = HrHost(extra: HrShift); await using var editorHost = HrHost(approver: true, extra: HrShift); await using var thirdHost = HrThirdHost("Human", HrShift);
        using var a = Client(authorHost); using var b = Client(editorHost); using var third = Client(thirdHost); await Token(a); await Token(b); await Token(third);
        var company = await HrActiveCompany(a); var code = "SH-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var row = await HrJson(await HrSend(a, "hr/shift-templates", HrShiftNew(company, code)));
        var id = row.GetProperty("id").GetGuid(); var path = $"shift-templates/{id}";
        Assert.Equal("hr_shift_template_code_duplicate", await HrRefused(a, "shift-templates", HrShiftNew(company, code), HttpStatusCode.Conflict));
        Assert.Equal("validation_failed", await HrRefused(a, "shift-templates", HrShiftNew(company, code, id), HttpStatusCode.BadRequest));
        Assert.Equal(["Edit", "Cancel"], HrActions(row));

        // A creates, B changes, A changes again: B is not the last editor and is still an author.
        row = await HrJson(await HrSend(b, "hr/" + path, HrShiftContent(HrVersion(row), "FICTIONAL changed by B"), put: true));
        row = await HrJson(await HrSend(a, "hr/" + path, HrShiftContent(HrVersion(row), "FICTIONAL changed by A"), put: true));
        foreach (var writer in new[] { a, b })
        {
            Assert.Equal("separation_of_duties", await HrStepRefused(writer, path + "/decision", row, "Approve", HttpStatusCode.Forbidden));
            var listed = (await HrGet(writer, $"hr/shift-templates?legalEntityId={company}")).GetProperty("items")[0];
            Assert.DoesNotContain("Approve", HrActions(listed));
        }
        row = await HrStep(third, path + "/decision", row, "Approve");
        Assert.Equal("Active", row.GetProperty("state").GetString());
        using (var edit = await HrSend(a, "hr/" + path, HrShiftContent(HrVersion(row), "FICTIONAL late change"), put: true))
            Assert.Equal("invalid_transition", HrCode(await HrJson(edit, HttpStatusCode.Conflict)));

        // The next version keeps its earlier authors, replaces the old one on approval and can be retired.
        var next = await HrJson(await HrSend(a, "hr/shift-templates", HrShiftNew(null, null, id)));
        Assert.Equal((2, code), (next.GetProperty("revisionNo").GetInt32(), next.GetProperty("code").GetString()));
        Assert.Equal("hr_shift_revision_open", await HrRefused(a, "shift-templates", HrShiftNew(null, null, id), HttpStatusCode.Conflict));
        var nextPath = $"shift-templates/{next.GetProperty("id").GetGuid()}";
        Assert.Equal("separation_of_duties", await HrStepRefused(b, nextPath + "/decision", next, "Approve", HttpStatusCode.Forbidden));
        next = await HrStep(third, nextPath + "/decision", next, "Approve");
        var items = (await HrGet(a, $"hr/shift-templates?legalEntityId={company}")).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(["Active", "Superseded"], items.Select(x => x.GetProperty("state").GetString()!).ToArray());
        Assert.Equal("Retired", (await HrStep(third, nextPath + "/decision", next, "Retire", "Other")).GetProperty("state").GetString());

        var mistake = await HrJson(await HrSend(a, "hr/shift-templates", HrShiftNew(company, code + "X")));
        mistake = await HrStep(a, $"shift-templates/{mistake.GetProperty("id").GetGuid()}/status", mistake, "Cancel", "EnteredByMistake");
        Assert.Equal("Cancelled", mistake.GetProperty("state").GetString());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_shift_decisions_refuse_a_service_membership_that_holds_every_permission()
    {
        await using var authorHost = HrHost(extra: HrShift); await using var approverHost = HrHost(approver: true, extra: HrShift); await using var serviceHost = HrThirdHost("Service", HrShift);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var service = Client(serviceHost); await Token(author); await Token(approver); await Token(service);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        var draft = await HrJson(await HrSend(author, "hr/shift-templates", HrShiftNew(company, "SH-" + Guid.NewGuid().ToString("N")[..6])));
        Assert.Equal("human_actor_required", await HrStepRefused(service, $"shift-templates/{draft.GetProperty("id").GetGuid()}/decision", draft, "Approve", HttpStatusCode.Forbidden));
        var capabilities = (await HrGet(service, "hr/workspace")).GetProperty("shifts");
        foreach (var flag in new[] { "templateApprove", "rosterApprove", "attendanceVerify" }) Assert.False(capabilities.GetProperty(flag).GetBoolean());

        var template = await HrActiveShiftTemplate(author, approver, company);
        var roster = await HrJson(await HrSend(author, "hr/shift-rosters", HrRosterNew(company, 0, 2)));
        roster = await HrAddShifts(author, roster, template, 0); roster = await HrAssignShifts(author, roster, employment, HrShiftIds(roster));
        roster = await HrRosterStep(author, roster, "status", "Submit");
        Assert.Equal("human_actor_required", await HrRefused(service, HrRosterPath(roster, "decision"), HrRosterAction(roster, "Publish"), HttpStatusCode.Forbidden));
        Assert.Empty(HrActions(await HrGet(service, $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}")).Intersect(["Publish", "Return"]));
        roster = await HrRosterStep(approver, roster, "decision", "Publish");
        var fact = await HrJson(await HrSend(author, "hr/shift-attendance", new { assignmentId = HrAssigned(roster, 0), actualFrom = HrLeaveClock.AddMinutes(-30), actualTo = HrLeaveClock, sourceKind = "Document", sourceRef = "LOG-1" }));
        Assert.Equal("human_actor_required", await HrStepRefused(service, $"shift-attendance/{fact.GetProperty("id").GetGuid()}/decision", fact, "Verify", HttpStatusCode.Forbidden));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_shift_roster_is_planned_published_by_another_person_and_changed_by_a_new_version()
    {
        await using var authorHost = HrHost(extra: HrShift); await using var editorHost = HrHost(approver: true, extra: HrShift); await using var thirdHost = HrThirdHost("Human", HrShift);
        using var a = Client(authorHost); using var b = Client(editorHost); using var third = Client(thirdHost); await Token(a); await Token(b); await Token(third);
        var (company, employment, person) = await HrActiveEmployment(a, b);
        var template = await HrActiveShiftTemplate(a, b, company);

        var department = await HrJson(await HrSend(a, "hr/departments", new { legalEntityId = company, parentId = (Guid?)null, code = "OPS", name = "FICTIONAL unit" }));
        Assert.Equal("hr_shift_department_inactive", await HrRefused(a, "shift-rosters", HrRosterNew(company, 0, 9, department.GetProperty("id").GetGuid()), HttpStatusCode.Conflict));
        Assert.Equal("validation_failed", await HrRefused(a, "shift-rosters", HrRosterNew(company, 0, 62), HttpStatusCode.BadRequest));
        var roster = await HrJson(await HrSend(a, "hr/shift-rosters", HrRosterNew(company, 0, 9)));
        Assert.Equal("Europe/Istanbul", roster.GetProperty("roster").GetProperty("zoneId").GetString());
        Assert.Equal("hr_shift_roster_overlap", await HrRefused(a, "shift-rosters", HrRosterNew(company, 9, 12), HttpStatusCode.Conflict));
        Assert.Equal("hr_shift_roster_empty", await HrRefused(a, HrRosterPath(roster, "status"), HrRosterAction(roster, "Submit"), HttpStatusCode.UnprocessableEntity));
        // A missing rule is reported as missing and never as a pass.
        Assert.Equal(["DailyLimit", "WeeklyLimit", "Rest", "BreakRules", "Overtime", "HolidayCalendar", "PersonReservation"], roster.GetProperty("notConfigured").EnumerateArray().Select(x => x.GetString()!).ToArray());

        Assert.Equal("validation_failed", await HrRefused(a, HrRosterPath(roster, "amendments"),
            new { expectedVersion = HrRosterVersion(roster), action = "AddShifts", templateId = template, workDates = new[] { HrShiftDay(10) } }, HttpStatusCode.BadRequest));
        roster = await HrAddShifts(a, roster, template, 0, 1, 2);
        Assert.Equal("hr_shift_duplicate", await HrRefused(a, HrRosterPath(roster, "amendments"),
            new { expectedVersion = HrRosterVersion(roster), action = "AddShifts", templateId = template, workDates = new[] { HrShiftDay(1) } }, HttpStatusCode.Conflict));
        Assert.Equal("hr_shift_unfilled", roster.GetProperty("blocker").GetString());
        Assert.Equal("hr_shift_unfilled", await HrRefused(a, HrRosterPath(roster, "status"), HrRosterAction(roster, "Submit"), HttpStatusCode.UnprocessableEntity));
        // The second person plans one shift, the first person makes the last change and submits: the second person remains an author.
        roster = await HrAssignShifts(b, roster, employment, HrShiftIds(roster)[..1]);
        roster = await HrAssignShifts(a, roster, employment, HrShiftIds(roster)[1..]);
        Assert.Equal("hr_shift_not_published", await HrRefused(a, "shift-attendance", new { assignmentId = HrAssigned(roster, 0), actualFrom = HrLeaveClock.AddMinutes(-30), actualTo = HrLeaveClock, sourceKind = "Document", sourceRef = "LOG-1" }, HttpStatusCode.Conflict));
        roster = await HrRosterStep(a, roster, "status", "Submit");
        Assert.Equal("separation_of_duties", await HrRefused(b, HrRosterPath(roster, "decision"), HrRosterAction(roster, "Publish"), HttpStatusCode.Forbidden));
        Assert.Equal(["Withdraw"], HrActions(await HrGet(b, $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}")));
        roster = await HrRosterStep(third, roster, "decision", "Return", "OperationalConflict");
        Assert.Equal("Draft", HrRosterState(roster));
        roster = await HrRosterStep(a, roster, "status", "Submit");
        roster = await HrRosterStep(a, roster, "status", "Withdraw", "DatesChanged");
        roster = await HrRosterStep(a, roster, "status", "Submit");
        roster = await HrRosterStep(third, roster, "decision", "Publish");
        Assert.Equal("Published", HrRosterState(roster));
        Assert.Equal("invalid_transition", await HrRefused(a, HrRosterPath(roster, "amendments"),
            new { expectedVersion = HrRosterVersion(roster), action = "RemoveShifts", shiftIds = HrShiftIds(roster)[..1] }, HttpStatusCode.Conflict));

        // Change by a new version: until it is published the first one stays in force.
        var revision = await HrJson(await HrSend(a, "hr/" + HrRosterPath(roster, "revisions"), new { expectedVersion = HrRosterVersion(roster) }));
        Assert.Equal((2, "Draft", 3), (revision.GetProperty("roster").GetProperty("revisionNo").GetInt32(), HrRosterState(revision), HrShiftIds(revision).Length));
        Assert.Equal("hr_shift_revision_open", await HrRefused(a, HrRosterPath(roster, "revisions"), new { expectedVersion = HrRosterVersion(roster) }, HttpStatusCode.Conflict));
        revision = await HrJson(await HrSend(a, "hr/" + HrRosterPath(revision, "amendments"), new { expectedVersion = HrRosterVersion(revision), action = "Unassign", assignmentIds = new[] { HrAssigned(revision, 1) } }));
        revision = await HrJson(await HrSend(a, "hr/" + HrRosterPath(revision, "amendments"), new { expectedVersion = HrRosterVersion(revision), action = "RemoveShifts", shiftIds = HrShiftIds(revision)[1..2] }));
        revision = await HrRosterStep(a, revision, "status", "Submit");
        Assert.Equal("separation_of_duties", await HrRefused(b, HrRosterPath(revision, "decision"), HrRosterAction(revision, "Publish"), HttpStatusCode.Forbidden)); // an author of version 1
        Assert.Equal("Published", HrRosterState(await HrGet(a, $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}")));
        revision = await HrRosterStep(third, revision, "decision", "Publish");
        var old = await HrGet(a, $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}");
        Assert.Equal(("Superseded", 3), (HrRosterState(old), HrShiftIds(old).Length));
        Assert.Equal(["Published", "Superseded"], revision.GetProperty("versions").EnumerateArray().Select(x => x.GetProperty("state").GetString()!).ToArray());
        var listed = (await HrGet(a, $"hr/shift-rosters?legalEntityId={company}")).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(revision.GetProperty("id").GetGuid(), Assert.Single(listed).GetProperty("id").GetGuid());

        await using var db = Db();
        Assert.Equal(2, await db.HrShiftAssignments.CountAsync(x => x.PersonId == person && x.State == "Confirmed", Ct));
        // The plan is not a crew record: no duty ledger, crew assignment or HR vessel plan appeared.
        Assert.False(await db.CrewDutyLedgers.AnyAsync(x => x.PersonId == person, Ct)); Assert.False(await db.CrewAssignments.AnyAsync(x => x.PersonId == person, Ct));
        Assert.False(await db.HrAssignments.AnyAsync(x => x.PersonId == person, Ct));

        var cancelled = await HrJson(await HrSend(a, "hr/shift-rosters", HrRosterNew(company, 20, 22)));
        Assert.Equal("Cancelled", HrRosterState(await HrRosterStep(a, cancelled, "status", "Cancel", "EnteredByMistake")));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_approved_leave_blocks_the_shift_and_is_shown_without_its_type_only_to_readers_of_leave()
    {
        await using var authorHost = HrHost(extra: HrShift); await using var approverHost = HrHost(approver: true, extra: HrShift);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        var type = await HrActiveLeaveType(author, approver, company, "None");
        var template = await HrActiveShiftTemplate(author, approver, company);
        var roster = await HrJson(await HrSend(author, "hr/shift-rosters", HrRosterNew(company, 0, 9)));
        roster = await HrAddShifts(author, roster, template, 5); roster = await HrAssignShifts(author, roster, employment, HrShiftIds(roster));
        Assert.Equal(JsonValueKind.Null, roster.GetProperty("blocker").ValueKind);
        roster = await HrRosterStep(author, roster, "status", "Submit");

        // The leave is approved after the submission: the publication reads it again and refuses.
        var leave = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 4, 7)));
        var leavePath = $"leave-requests/{leave.GetProperty("id").GetGuid()}";
        leave = await HrStep(author, leavePath + "/status", leave, "Submit"); await HrStep(approver, leavePath + "/decision", leave, "Approve");
        Assert.Equal("hr_shift_person_unavailable", await HrRefused(approver, HrRosterPath(roster, "decision"), HrRosterAction(roster, "Publish"), HttpStatusCode.Conflict));
        var path = $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}";
        var seen = await HrGet(author, path);
        Assert.Equal("PlannedLeave", Assert.Single(seen.GetProperty("shifts")[0].GetProperty("people")[0].GetProperty("conflicts").EnumerateArray()).GetString());
        Assert.DoesNotContain("FICTIONAL leave", seen.GetRawText()); Assert.DoesNotContain(type.ToString(), seen.GetRawText());
        Assert.Equal(["Absence"], seen.GetProperty("hiddenConflicts").EnumerateArray().Select(x => x.GetString()!).ToArray());

        await using var plannerHost = HrHost(hr: false, extra: ["hr.shift.roster.read"]); using var planner = Client(plannerHost); await Token(planner);
        var masked = await HrGet(planner, path);
        Assert.Empty(masked.GetProperty("shifts")[0].GetProperty("people")[0].GetProperty("conflicts").EnumerateArray());
        Assert.Equal(["VesselPlan", "PlannedLeave", "Absence"], masked.GetProperty("hiddenConflicts").EnumerateArray().Select(x => x.GetString()!).ToArray());
        Assert.Empty(HrActions(masked));
        foreach (var closed in new[] { "hr/shift-templates", path + "/attendance", "hr/leave-requests" }) Assert.Equal("permission_denied", HrCode(await HrGet(planner, closed, HttpStatusCode.Forbidden)));
        Assert.Equal("permission_denied", await HrRefused(planner, HrRosterPath(roster, "status"), HrRosterAction(roster, "Withdraw", "Other"), HttpStatusCode.Forbidden));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_shift_attendance_is_entered_for_a_published_shift_and_verified_by_a_person_who_never_changed_it()
    {
        await using var authorHost = HrHost(extra: HrShift); await using var editorHost = HrHost(approver: true, extra: HrShift); await using var thirdHost = HrThirdHost("Human", HrShift);
        using var a = Client(authorHost); using var b = Client(editorHost); using var third = Client(thirdHost); await Token(a); await Token(b); await Token(third);
        var (company, employment, person) = await HrActiveEmployment(a, b);
        var roster = await HrPublishedRoster(a, b, company, employment, 0, 4);
        object Entry(Guid assignmentId, DateTimeOffset from, DateTimeOffset? to) => new { assignmentId, actualFrom = from, actualTo = to, sourceKind = "Document", sourceRef = "LOG-1" };
        object Change(JsonElement row, DateTimeOffset from, DateTimeOffset? to) => new { expectedVersion = HrVersion(row), actualFrom = from, actualTo = to, sourceKind = "Document", sourceRef = "LOG-2" };
        var (from, to) = (HrLeaveClock.AddMinutes(-30), HrLeaveClock);

        var sheetPath = $"hr/shift-rosters/{roster.GetProperty("id").GetGuid()}/attendance";
        var sheet = await HrGet(a, sheetPath);
        Assert.Equal(2, sheet.GetProperty("rows").GetArrayLength());
        Assert.All(sheet.GetProperty("rows").EnumerateArray(), x => Assert.Equal(JsonValueKind.Null, x.GetProperty("attendance").ValueKind)); // the plan fills nothing
        Assert.Equal("hr_attendance_outside_shift", await HrRefused(a, "shift-attendance", Entry(HrAssigned(roster, 1), from, to), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_failed", await HrRefused(a, "shift-attendance", Entry(HrAssigned(roster, 0), from, HrLeaveClock.AddHours(8)), HttpStatusCode.BadRequest));

        var row = await HrJson(await HrSend(a, "hr/shift-attendance", Entry(HrAssigned(roster, 0), from, null)));
        var path = $"shift-attendance/{row.GetProperty("id").GetGuid()}";
        Assert.Equal("hr_attendance_exists", await HrRefused(a, "shift-attendance", Entry(HrAssigned(roster, 0), from, to), HttpStatusCode.Conflict));
        Assert.Equal("hr_attendance_open", await HrStepRefused(third, path + "/decision", row, "Verify", HttpStatusCode.UnprocessableEntity));
        // A records, B completes, A corrects: neither of them verifies.
        row = await HrJson(await HrSend(b, "hr/" + path, Change(row, from, to), put: true));
        row = await HrJson(await HrSend(a, "hr/" + path, Change(row, from.AddMinutes(1), to), put: true));
        foreach (var writer in new[] { a, b }) Assert.Equal("separation_of_duties", await HrStepRefused(writer, path + "/decision", row, "Verify", HttpStatusCode.Forbidden));
        row = await HrStep(third, path + "/decision", row, "Return", "EvidenceMissing");
        Assert.Equal("Returned", row.GetProperty("state").GetString());
        row = await HrJson(await HrSend(a, "hr/" + path, Change(row, from, to), put: true));
        row = await HrStep(third, path + "/decision", row, "Verify");
        Assert.Equal("Verified", row.GetProperty("state").GetString());
        using (var late = await HrSend(a, "hr/" + path, Change(row, from, to), put: true)) Assert.Equal("invalid_transition", HrCode(await HrJson(late, HttpStatusCode.Conflict)));

        // The record survives a new roster version, and the attended shift can no longer be taken out.
        var revision = await HrJson(await HrSend(a, "hr/" + HrRosterPath(roster, "revisions"), new { expectedVersion = HrRosterVersion(roster) }));
        var without = await HrJson(await HrSend(a, "hr/" + HrRosterPath(revision, "amendments"), new { expectedVersion = HrRosterVersion(revision), action = "RemoveShifts", shiftIds = HrShiftIds(revision)[..1] }));
        Assert.Equal("hr_shift_started", await HrRefused(a, HrRosterPath(without, "status"), HrRosterAction(without, "Submit"), HttpStatusCode.Conflict));
        await HrRosterStep(a, without, "status", "Cancel", "EnteredByMistake");
        revision = await HrJson(await HrSend(a, "hr/" + HrRosterPath(roster, "revisions"), new { expectedVersion = HrRosterVersion(roster) }));
        revision = await HrRosterStep(a, revision, "status", "Submit"); revision = await HrRosterStep(third, revision, "decision", "Publish");
        var kept = (await HrGet(a, $"hr/shift-rosters/{revision.GetProperty("id").GetGuid()}/attendance")).GetProperty("rows")[0];
        Assert.Equal(("Verified", false), (kept.GetProperty("attendance").GetProperty("state").GetString(), kept.GetProperty("canRecord").GetBoolean()));

        row = await HrStep(third, path + "/decision", row, "Annul", "EnteredByMistake");
        Assert.Equal("Annulled", row.GetProperty("state").GetString());
        kept = (await HrGet(a, $"hr/shift-rosters/{revision.GetProperty("id").GetGuid()}/attendance")).GetProperty("rows")[0];
        Assert.Equal((JsonValueKind.Null, 1, true), (kept.GetProperty("attendance").ValueKind, kept.GetProperty("annulledCount").GetInt32(), kept.GetProperty("canRecord").GetBoolean()));
        await using var db = Db();
        Assert.False(await db.CrewDutyLedgers.AnyAsync(x => x.PersonId == person, Ct)); // a shore attendance never becomes a crew work/rest record
    }

    [Fact]
    public async Task Hr_shifts_after_the_end_are_listed_in_the_exit_plan_and_verified_attendance_refuses_an_absence()
    {
        string[] rights = [.. HrShift, "hr.absence.read", "hr.absence.capture", "hr.absence.verify", "hr.contract.read", "hr.contract.write"];
        await using var authorHost = HrHost(extra: rights); await using var approverHost = HrHost(approver: true, extra: rights);
        using var a = Client(authorHost); using var b = Client(approverHost); await Token(a); await Token(b);
        var (company, employment, _) = await HrActiveEmployment(a, b);
        var roster = await HrPublishedRoster(a, b, company, employment, 0, 4); var rosterId = roster.GetProperty("id").GetGuid();
        var (from, to) = (HrLeaveClock.AddMinutes(-30), HrLeaveClock);
        var row = await HrJson(await HrSend(a, "hr/shift-attendance", new { assignmentId = HrAssigned(roster, 0), actualFrom = from, actualTo = to, sourceKind = "Document", sourceRef = "LOG-1" }));

        var plan = await HrJson(await HrSend(a, "hr/exit-plans", new { employmentId = employment, endAt = HrDay(1), reasonCode = "PersonDecision", handoverRef = (string?)null }));
        var exit = $"hr/exit-plans/{plan.GetProperty("id").GetGuid()}";
        string[] Kinds(JsonElement x) => x.GetProperty("impact").GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kind").GetString()!).ToArray();
        Assert.Equal(["ShiftAttendance", "ShiftRoster"], Kinds(plan));
        Assert.All(plan.GetProperty("impact").GetProperty("items").EnumerateArray(), x => Assert.Equal((rosterId, false), (x.GetProperty("recordId").GetGuid(), x.GetProperty("blocks").GetBoolean())));
        // Without shift permission both are counted, not shown.
        await using var plainHost = HrHost(approver: true, extra: ["hr.contract.read"]); using var plain = Client(plainHost);
        var hidden = await HrGet(plain, exit);
        Assert.Empty(Kinds(hidden)); Assert.Equal(2, hidden.GetProperty("impact").GetProperty("hidden").GetInt32());

        await HrStep(a, exit["hr/".Length..] + "/status", plan, "Submit");
        await HrStep(b, $"shift-attendance/{row.GetProperty("id").GetGuid()}/decision", row, "Verify");
        // Verifying the sheet is daily work: it leaves the list, and the submitted plan stays valid.
        var after = await HrGet(a, exit);
        Assert.Equal(["ShiftRoster"], Kinds(after)); Assert.False(after.GetProperty("impact").GetProperty("changedSinceSubmission").GetBoolean());
        // The same time cannot be verified as worked and as absent, in whichever order the two are decided.
        var absence = await HrJson(await HrSend(a, "hr/absences", new { employmentId = employment, leaveRequestId = (Guid?)null, actualFrom = from, actualTo = (DateTimeOffset?)to, zoneId = "UTC",
            reasonCategory = "NotProvided", sourceKind = "Document", sourceRef = "ABS-1" }));
        Assert.Equal("hr_absence_overlap", await HrStepRefused(b, $"absences/{absence.GetProperty("id").GetGuid()}/decision", absence, "Verify", HttpStatusCode.Conflict));
    }
}
