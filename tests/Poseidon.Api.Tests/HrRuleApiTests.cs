using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Poseidon.Api.Tests;

// OPEN-HR: company-defined settings and the values calculated with them, on the actual host and owned PostgreSQL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] HrRules = ["hr.rule.read", "hr.rule.write", "hr.rule.approve"];
    private static object HrLeaveRule(Guid leaveTypeId, int minutes, string grant = "PeriodStart") => new { leaveTypeId, countryCode = (string?)null, contractTypeId = (Guid?)null, employmentType = (string?)null,
        basis = "EmploymentYear", grant, prorate = false, carryOver = "None", carryOverMinutes = (int?)null, tiers = new[] { new { fromYears = 0, minutes }, new { fromYears = 5, minutes = minutes + 600 } } };
    private static object HrNewLeaveRule(Guid company, object leave, int from, string? code = null) => new { legalEntityId = company, kind = "LeaveEntitlement", code = code ?? "SYN-R" + Guid.NewGuid().ToString("N")[..6],
        revisionOfId = (Guid?)null, name = "FICTIONAL leave rule", effectiveFrom = HrDate(from), leave };

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_leave_credit_is_calculated_only_from_an_independently_approved_company_setting()
    {
        string[] extra = [.. HrLeave, .. HrRules];
        await using var authorHost = HrHost(extra: extra); await using var approverHost = HrHost(approver: true, extra: extra); await using var editorHost = HrHost(editor: true, extra: extra);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var editor = Client(editorHost); await Token(author); await Token(approver); await Token(editor);
        var (company, employment, _) = await HrActiveEmployment(author, approver); var type = await HrActiveLeaveType(author, approver, company, "CompanyLedger");
        async Task<JsonElement> Balance() => Assert.Single((await HrGet(author, $"hr/leave-balances?employmentId={employment}")).GetProperty("items").EnumerateArray());
        object Calculate(int through) => new { employmentId = employment, leaveTypeId = type, through = HrDate(through) };
        static string Decide(JsonElement entry) => $"leave-balance-entries/{entry.GetProperty("id").GetGuid()}/decision";

        // Without a setting there is no number and no calculation, only the name of what is missing.
        var entitlement = (await Balance()).GetProperty("entitlement");
        Assert.Equal("hr_leave_rule_missing", entitlement.GetProperty("missing").GetString());
        Assert.False(entitlement.GetProperty("canCalculate").GetBoolean());
        Assert.Equal("hr_leave_rule_missing", await HrRefused(author, "leave-accruals", Calculate(-2), HttpStatusCode.Conflict));

        var rule = await HrJson(await HrSend(author, "hr/rule-sets", HrNewLeaveRule(company, HrLeaveRule(type, 4800), -400)));
        var ruleId = rule.GetProperty("id").GetGuid(); var rulePath = $"rule-sets/{ruleId}";
        Assert.Equal("hr_rule_code_duplicate", await HrRefused(author, "rule-sets", HrNewLeaveRule(company, HrLeaveRule(type, 1), -400, rule.GetProperty("code").GetString()), HttpStatusCode.Conflict));
        Assert.Equal("validation_failed", await HrRefused(author, "rule-sets", HrNewLeaveRule(company, HrLeaveRule(type, -1), -400), HttpStatusCode.BadRequest));
        Assert.Equal("resource_not_found", await HrRefused(author, "rule-sets", HrNewLeaveRule(company, HrLeaveRule(Guid.NewGuid(), 1), -400), HttpStatusCode.NotFound));
        Assert.Equal("hr_leave_rule_missing", await HrRefused(author, "leave-accruals", Calculate(-2), HttpStatusCode.Conflict)); // a draft calculates nothing
        // Everybody who wrote the draft is refused, also after another person edited it.
        rule = await HrJson(await HrSend(editor, "hr/" + rulePath, new { expectedVersion = HrVersion(rule), name = "FICTIONAL leave rule 2", effectiveFrom = HrDate(-400), leave = HrLeaveRule(type, 4800) }, put: true));
        Assert.DoesNotContain("Approve", HrActions(rule));
        foreach (var client in new[] { author, editor }) Assert.Equal("separation_of_duties", await HrStepRefused(client, rulePath + "/decision", rule, "Approve", HttpStatusCode.Forbidden));
        rule = await HrStep(approver, rulePath + "/decision", rule, "Approve");
        Assert.Equal("Active", rule.GetProperty("state").GetString());
        Assert.Equal("invalid_transition", await HrRefused(author, "rule-sets/" + ruleId + "/status", new { expectedVersion = HrVersion(rule), action = "Cancel", reasonCode = "Other" }, HttpStatusCode.Conflict));

        Assert.Equal("validation_failed", await HrRefused(author, "leave-accruals", Calculate(5), HttpStatusCode.BadRequest)); // nothing is credited ahead of time
        var entry = await HrJson(await HrSend(author, "hr/leave-accruals", Calculate(-2)));
        var accrual = entry.GetProperty("accrual");
        Assert.Equal((4800, ruleId, 1, 4800, 0), (entry.GetProperty("minutes").GetInt32(), accrual.GetProperty("ruleSetId").GetGuid(), accrual.GetProperty("ruleRevisionNo").GetInt32(),
            accrual.GetProperty("creditedMinutes").GetInt32(), accrual.GetProperty("lapsedMinutes").GetInt32()));
        Assert.False((await Balance()).GetProperty("configured").GetBoolean()); // a proposal is not a balance
        Assert.Equal("hr_leave_accrual_open", await HrRefused(author, "leave-accruals", Calculate(-1), HttpStatusCode.Conflict));
        Assert.Equal("separation_of_duties", await HrStepRefused(author, Decide(entry), entry, "Approve", HttpStatusCode.Forbidden));
        await HrStep(approver, Decide(entry), entry, "Approve");
        var balance = await Balance();
        Assert.Equal(4800, balance.GetProperty("availableMinutes").GetInt32());
        Assert.Equal(accrual.GetProperty("periodTo").GetString(), balance.GetProperty("entitlement").GetProperty("accruedThrough").GetString());
        Assert.Equal("hr_leave_accrual_current", await HrRefused(author, "leave-accruals", Calculate(-1), HttpStatusCode.Conflict)); // the year was granted once
        var opening = await HrJson(await HrSend(author, "hr/leave-balance-entries", new { employmentId = employment, leaveTypeId = type, kind = "Opening", minutes = 100, asOf = HrDay(-30), sourceKind = "Document", sourceRef = "REG-1" }));
        Assert.Equal("hr_leave_opening_after_accrual", await HrStepRefused(approver, Decide(opening), opening, "Approve", HttpStatusCode.Conflict));

        // The calculated balance carries a request like any other balance.
        var row = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 10, 15)));
        row = await HrJson(await HrSend(author, $"hr/leave-requests/{row.GetProperty("id").GetGuid()}", HrLeaveEdit(row, 10, 15, 2400), put: true));
        Assert.Equal("Submitted", (await HrStep(author, $"leave-requests/{row.GetProperty("id").GetGuid()}/status", row, "Submit")).GetProperty("state").GetString());

        // A change is a new version that starts later; the approved credit keeps the version it was calculated with.
        object Revise(int from) => new { legalEntityId = (Guid?)null, kind = (string?)null, code = (string?)null, revisionOfId = ruleId, name = "FICTIONAL leave rule 3", effectiveFrom = HrDate(from), leave = HrLeaveRule(type, 9600, "Monthly") };
        Assert.Equal("hr_rule_start_not_later", await HrRefused(editor, "rule-sets", Revise(-400), HttpStatusCode.UnprocessableEntity));
        var next = await HrJson(await HrSend(editor, "hr/rule-sets", Revise(-1)));
        Assert.Equal("hr_rule_revision_open", await HrRefused(editor, "rule-sets", Revise(-1), HttpStatusCode.Conflict));
        Assert.Equal("separation_of_duties", await HrStepRefused(author, $"rule-sets/{next.GetProperty("id").GetGuid()}/decision", next, "Approve", HttpStatusCode.Forbidden)); // an author of the earlier version
        next = await HrStep(approver, $"rule-sets/{next.GetProperty("id").GetGuid()}/decision", next, "Approve");
        var versions = (await HrGet(author, $"hr/rule-sets?legalEntityId={company}")).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(["Active", "Superseded"], versions.Select(x => x.GetProperty("state").GetString()));
        Assert.Equal(1, (await Balance()).GetProperty("entries")[0].GetProperty("accrual").GetProperty("ruleRevisionNo").GetInt32());
        Assert.Equal("Retired", (await HrStep(approver, $"rule-sets/{next.GetProperty("id").GetGuid()}/decision", next, "Retire", "Other")).GetProperty("state").GetString());

        await using var db = Db();
        Assert.Equal(1, await db.HrLeaveBalanceEntries.CountAsync(x => x.EmploymentId == employment && x.Kind == "Accrual", Ct));
        Assert.DoesNotContain(await db.AuditEvents.Where(x => x.EntityType == "HrRuleSet").ToArrayAsync(Ct), x => (x.ChangeSummary ?? "").Contains("4800", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_settings_have_their_own_rights_and_a_machine_never_approves_one()
    {
        await using var plainHost = HrHost(); await using var readerHost = HrHost(hr: false, extra: ["hr.rule.read"]); await using var writerHost = HrHost(extra: [.. HrLeave, "hr.rule.read", "hr.rule.write"]);
        await using var machineHost = HrHost(approver: true, kind: "Service", extra: HrRules); await using var approverHost = HrHost(approver: true, extra: [.. HrLeave, .. HrRules]);
        using var plain = Client(plainHost); using var reader = Client(readerHost); using var writer = Client(writerHost); using var machine = Client(machineHost); using var approver = Client(approverHost);
        await Token(plain); await Token(reader); await Token(writer); await Token(machine); await Token(approver);
        var company = await HrActiveCompany(writer); var type = await HrActiveLeaveType(writer, approver, company, "CompanyLedger");
        Assert.Equal("permission_denied", HrCode(await HrGet(plain, "hr/rule-sets", HttpStatusCode.Forbidden)));
        Assert.Equal("permission_denied", await HrRefused(reader, "rule-sets", HrNewLeaveRule(company, HrLeaveRule(type, 60), -10), HttpStatusCode.Forbidden));
        var rule = await HrJson(await HrSend(writer, "hr/rule-sets", HrNewLeaveRule(company, HrLeaveRule(type, 60), -10))); var path = $"rule-sets/{rule.GetProperty("id").GetGuid()}";
        Assert.Equal("permission_denied", await HrStepRefused(writer, path + "/decision", rule, "Approve", HttpStatusCode.Forbidden));
        Assert.Equal("human_actor_required", await HrStepRefused(machine, path + "/decision", rule, "Approve", HttpStatusCode.Forbidden));
        var rights = (await HrGet(machine, "hr/workspace")).GetProperty("rules");
        Assert.True(rights.GetProperty("write").GetBoolean()); Assert.False(rights.GetProperty("approve").GetBoolean());
        Assert.Contains((await HrGet(reader, "hr/rule-sets")).GetProperty("items").EnumerateArray(), x => x.GetProperty("id").GetGuid() == rule.GetProperty("id").GetGuid() && HrActions(x).Length == 0);
        Assert.Equal("Cancelled", (await HrStep(writer, path + "/status", rule, "Cancel", "EnteredByMistake")).GetProperty("state").GetString());
    }
}
