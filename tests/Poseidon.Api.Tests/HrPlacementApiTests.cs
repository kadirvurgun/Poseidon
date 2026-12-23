using System.Net;
using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-HR / 52.01 Rev6 (paragraph:206-211, 313-318) on the actual host and owned PostgreSQL. Every company value is fictional.
public sealed partial class DirectoryWorkspaceTests
{
    private static string[] HrMoves => [.. HrContracts, .. HrOrganization, .. HrRules, "hr.person.account.write", "hr.person.account.approve"];
    private async Task<Guid> HrActiveUnit(HttpClient author, HttpClient approver, Guid company, string code)
    {
        var unit = await HrJson(await HrSend(author, "hr/departments", new { legalEntityId = company, code, name = "FICTIONAL " + code, parentId = (Guid?)null, effectiveFrom = HrDay(-100) }));
        await HrJson(await HrSend(approver, $"hr/departments/{unit.GetProperty("id").GetGuid()}/status", new { expectedVersion = HrVersion(unit), targetState = "Active", reason = "Independent approval" }));
        return unit.GetProperty("id").GetGuid();
    }
    private static object HrPlace(Guid employment, Guid department, int from, string role = "Member", Guid? manager = null) =>
        new { employmentId = employment, departmentId = department, positionTitle = "FICTIONAL planner", departmentRole = role, managerEmploymentId = manager, effectiveFrom = HrDate(from), sourceRef = (string?)null };
    private async Task<JsonElement> HrPlaced(HttpClient author, HttpClient approver, object body)
    {
        var row = await HrJson(await HrSend(author, "hr/placements", body)); var path = $"placements/{row.GetProperty("id").GetGuid()}";
        row = await HrStep(author, path + "/status", row, "Submit");
        return await HrStep(approver, path + "/decision", row, "Approve");
    }
    private static string[] HrKinds(JsonElement plan) => plan.GetProperty("impact").GetProperty("items").EnumerateArray().Select(x => x.GetProperty("kind").GetString()!).ToArray();

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_place_changes_keep_their_periods_and_an_end_lists_the_head_the_reports_and_the_account()
    {
        await using var authorHost = HrHost(extra: HrMoves); await using var approverHost = HrHost(approver: true, extra: HrMoves); await using var plainHost = HrHost(editor: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var plain = Client(plainHost); await Token(author); await Token(approver); await Token(plain);
        var (company, one, _) = await HrActiveEmployment(author, approver); var (two, _) = await HrColleague(author, approver, company);
        var unit = await HrActiveUnit(author, approver, company, "UNIT-A"); var next = await HrActiveUnit(author, approver, company, "UNIT-B");
        Assert.Equal("hr_department_not_active", await HrRefused(author, "placements", HrPlace(one, Guid.NewGuid(), -50), HttpStatusCode.Conflict));
        Assert.Equal("hr_period_outside_employment", await HrRefused(author, "placements", HrPlace(one, unit, -300), HttpStatusCode.UnprocessableEntity));

        var row = await HrJson(await HrSend(author, "hr/placements", HrPlace(one, unit, -50))); var path = $"placements/{row.GetProperty("id").GetGuid()}";
        Assert.Equal("hr_placement_open", await HrRefused(author, "placements", HrPlace(one, unit, -40), HttpStatusCode.Conflict));
        // An editor who did not create the draft stays an author after the return as well.
        row = await HrJson(await HrSend(plain, "hr/" + path, new { expectedVersion = HrVersion(row), departmentId = unit, positionTitle = "FICTIONAL head", departmentRole = "Head", managerEmploymentId = (Guid?)null, effectiveFrom = HrDate(-50), sourceRef = "REG-1" }, put: true));
        Assert.Equal(JsonValueKind.Null, row.GetProperty("departmentName").ValueKind); // the editor may not read departments
        row = await HrStep(author, path + "/status", row, "Submit");
        foreach (var writer in new[] { author, plain }) Assert.Equal("separation_of_duties", await HrStepRefused(writer, path + "/decision", row, "Approve", HttpStatusCode.Forbidden));
        row = await HrStep(approver, path + "/decision", row, "Return", "Other"); row = await HrStep(author, path + "/status", row, "Submit");
        Assert.Equal("separation_of_duties", await HrStepRefused(plain, path + "/decision", row, "Approve", HttpStatusCode.Forbidden));
        row = await HrStep(approver, path + "/decision", row, "Approve");
        Assert.Equal(("Approved", "Current", "FICTIONAL UNIT-A"), (row.GetProperty("state").GetString(), row.GetProperty("phase").GetString(), row.GetProperty("departmentName").GetString()));

        Assert.Equal("hr_department_head_exists", await HrRefused(author, "placements", HrPlace(two, unit, -30, "Head"), HttpStatusCode.Conflict));
        await HrPlaced(author, approver, HrPlace(two, next, -40));
        var moved = await HrPlaced(author, approver, HrPlace(two, unit, -30, manager: one));
        Assert.Equal(one, moved.GetProperty("managerEmploymentId").GetGuid());
        Assert.Equal("hr_placement_start_earlier", await HrRefused(author, "placements", HrPlace(two, unit, -35), HttpStatusCode.UnprocessableEntity));
        Assert.Equal("hr_placement_manager_circular", await HrRefused(author, "placements", HrPlace(one, unit, -10, "Head", two), HttpStatusCode.UnprocessableEntity));
        var places = (await HrGet(author, $"hr/placements?employmentId={two}&state=Approved")).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(["Current", "Past"], places.Select(x => x.GetProperty("phase").GetString()!).ToArray());
        Assert.Equal(HrDate(-31).ToString("yyyy-MM-dd"), places[1].GetProperty("effectiveTo").GetString());

        // The end of the employment names what others still expect from this person; settling it does not make the approval stale.
        await HrJson(await HrSend(author, "hr/person-accounts", new { employmentId = one, accountId = HrEditor }));
        var plan = await HrJson(await HrSend(author, "hr/exit-plans", new { employmentId = one, endAt = HrDay(0), reasonCode = "PersonDecision", handoverRef = (string?)null })); var exit = $"exit-plans/{plan.GetProperty("id").GetGuid()}";
        Assert.Equal(["AccountLink", "DepartmentHead", "ReportingPerson"], HrKinds(plan));
        plan = await HrStep(author, exit + "/status", plan, "Submit"); plan = await HrStep(approver, exit + "/decision", plan, "Approve");
        // The first day after the end in the company's own time zone.
        var after = HrContractPolicy.Day(HrDay(0).AddTicks(-1), "Europe/Istanbul").DayNumber - HrDate(0).DayNumber + 1;
        await HrPlaced(author, approver, HrPlace(two, unit, after, "Head"));
        plan = await HrGet(author, "hr/" + exit);
        Assert.Equal(["AccountLink"], HrKinds(plan)); Assert.False(plan.GetProperty("impact").GetProperty("changedSinceSubmission").GetBoolean());
        Assert.Equal("Applied", (await HrStep(author, exit + "/status", plan, "Apply")).GetProperty("state").GetString()); // no company checklist was entered
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_company_checklist_holds_back_the_end_until_every_required_step_is_done()
    {
        await using var authorHost = HrHost(extra: HrMoves); await using var approverHost = HrHost(approver: true, extra: HrMoves);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        object Rule(string code, string process, params object[] items) => new { legalEntityId = company, kind = "TransitionChecklist", code, revisionOfId = (Guid?)null, name = "FICTIONAL checklist", effectiveFrom = HrDate(-30), checklist = new { process, items } };
        object Item(string title, bool required, string category = "Handover") => new { title, category, required };
        Assert.Equal("validation_failed", await HrRefused(author, "rule-sets", Rule("CL-0", "Exit"), HttpStatusCode.BadRequest));
        Assert.Equal("validation_failed", await HrRefused(author, "rule-sets", Rule("CL-0", "Exit", Item("Same", true), Item("same", true)), HttpStatusCode.BadRequest));

        var plan = await HrJson(await HrSend(author, "hr/exit-plans", new { employmentId = employment, endAt = HrDay(0), reasonCode = "PersonDecision", handoverRef = (string?)null }));
        var id = plan.GetProperty("id").GetGuid(); var exit = $"exit-plans/{id}"; var view = $"hr/checklists?process=Exit&subjectId={id}";
        Assert.Equal(JsonValueKind.Null, (await HrGet(author, view)).GetProperty("rule").ValueKind);
        Assert.Equal("hr_checklist_not_configured", await HrRefused(author, "checklists", new { process = "Exit", subjectId = id }, HttpStatusCode.Conflict));
        var rule = await HrJson(await HrSend(author, "hr/rule-sets", Rule("CL-1", "Exit", Item("FICTIONAL handover", true), Item("FICTIONAL access review", true, "Access"), Item("FICTIONAL locker", false, "Equipment"))));
        Assert.Equal("hr_checklist_not_configured", await HrRefused(author, "checklists", new { process = "Exit", subjectId = id }, HttpStatusCode.Conflict)); // a draft asks for nothing
        rule = await HrStep(approver, $"rule-sets/{rule.GetProperty("id").GetGuid()}/decision", rule, "Approve");
        var second = await HrJson(await HrSend(author, "hr/rule-sets", Rule("CL-2", "Exit", Item("FICTIONAL other", true))));
        Assert.Equal("hr_rule_kind_exists", await HrStepRefused(approver, $"rule-sets/{second.GetProperty("id").GetGuid()}/decision", second, "Approve", HttpStatusCode.Conflict));

        plan = await HrStep(author, exit + "/status", plan, "Submit"); plan = await HrStep(approver, exit + "/decision", plan, "Approve");
        Assert.DoesNotContain("Apply", HrActions(await HrGet(author, "hr/" + exit)));
        Assert.Equal("hr_checklist_not_started", await HrStepRefused(author, exit + "/status", plan, "Apply", HttpStatusCode.UnprocessableEntity));
        Assert.Equal(["Start"], HrActions(await HrGet(author, view)));
        var list = await HrJson(await HrSend(author, "hr/checklists", new { process = "Exit", subjectId = id })); var steps = $"checklists/{list.GetProperty("id").GetGuid()}/steps";
        Assert.Equal((rule.GetProperty("id").GetGuid(), false), (list.GetProperty("rule").GetProperty("id").GetGuid(), list.GetProperty("settled").GetBoolean()));
        Assert.Equal("hr_checklist_exists", await HrRefused(author, "checklists", new { process = "Exit", subjectId = id }, HttpStatusCode.Conflict));
        Assert.Equal("hr_checklist_open", await HrStepRefused(author, exit + "/status", plan, "Apply", HttpStatusCode.UnprocessableEntity));

        object Step(int number, string action, string? reference = null) => new { expectedVersion = HrVersion(list), number, action, reference };
        Assert.Equal("hr_checklist_step_required", await HrRefused(author, steps, Step(1, "NotApplicable"), HttpStatusCode.Conflict));
        Assert.Equal("validation_failed", await HrRefused(author, steps, Step(4, "Complete"), HttpStatusCode.BadRequest));
        list = await HrJson(await HrSend(author, "hr/" + steps, Step(1, "Complete", "HND-1"))); list = await HrJson(await HrSend(author, "hr/" + steps, Step(3, "NotApplicable")));
        Assert.Equal("hr_checklist_open", await HrStepRefused(author, exit + "/status", plan, "Apply", HttpStatusCode.UnprocessableEntity));
        list = await HrJson(await HrSend(approver, "hr/" + steps, Step(2, "Complete")));
        Assert.True(list.GetProperty("settled").GetBoolean());
        Assert.Equal("Applied", (await HrStep(author, exit + "/status", plan, "Apply")).GetProperty("state").GetString());
        Assert.Equal("invalid_transition", await HrRefused(author, steps, Step(1, "Reopen"), HttpStatusCode.Conflict)); // the carried-out end keeps its list
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_contract_attention_follows_the_company_notice_days_and_ends_with_an_approved_renewal()
    {
        await using var authorHost = HrHost(extra: HrMoves); await using var approverHost = HrHost(approver: true, extra: HrMoves); await using var plainHost = HrHost(editor: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var plain = Client(plainHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver); var type = await HrActiveContractType(author, approver, company, 30);
        async Task<string[]> Due() => (await HrGet(author, $"hr/contract-attention?legalEntityId={company}")).GetProperty("items").EnumerateArray().Select(x => x.GetProperty("id").GetGuid() + " " + x.GetProperty("attention").GetString()).ToArray();
        Assert.Empty(await Due());
        var first = await HrApprovedContract(author, approver, HrContractBody(employment, type, -100, 10, "REG-1"));
        Assert.Equal([first.GetProperty("id").GetGuid() + " EndingSoon"], await Due());
        await HrApprovedContract(author, approver, HrContractBody(employment, type, 11, 200, "REG-2", first.GetProperty("id").GetGuid(), "Renewal", first.GetProperty("code").GetString()));
        Assert.Empty(await Due());
        Assert.Equal(HttpStatusCode.Forbidden, (await plain.GetAsync("/api/v1/hr/contract-attention", Ct)).StatusCode);
    }
}
