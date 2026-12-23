using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// Findings of the independent QA of wave 7 that need more than one existing journey. Real host and owned PostgreSQL; FICTIONAL content only.
// AUTHORED; execution DEFERRED to CI.
public sealed partial class DirectoryWorkspaceTests
{
    // Acts when the receipt of a command is written: the last statement before the commit.
    private sealed class AtReceipt(string table) : DbCommandInterceptor
    {
        public Action? Act { get; set; }
        private void Check(DbCommand command) { if (Act is { } act && command.CommandText.Contains("INSERT INTO ", StringComparison.Ordinal) && command.CommandText.Contains($".\"{table}\"", StringComparison.Ordinal)) { Act = null; act(); } }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default) { Check(command); return new(result); }
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) { Check(command); return new(result); }
    }

    [Fact]
    [Trait("Requirement", "OPEN-GOVERNANCE")]
    public async Task A_right_that_ends_while_a_command_runs_stops_the_commit()
    {
        // A command of the shared risk path.
        var risk = new AtReceipt("RiskCommandReceipts"); await using var host = Host(interceptor: risk); using var c = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var plain = settings.Memberships[0];
        settings.Memberships[0] = plain with { ActorId = Guid.NewGuid(), ActorKind = "Human", Permissions = [.. plain.Permissions.Except(RulePermissions), .. RulePermissions] }; await Token(c); var granted = settings.Memberships[0];
        var command = new CompanyRuleCommand(Guid.NewGuid(), CompanyRulePolicy.VoyageClosure, null, CompanyRuleFixtures.Example(CompanyRulePolicy.VoyageClosure));
        risk.Act = () => settings.Memberships[0] = granted with { Permissions = [.. granted.Permissions.Except([CompanyRulePolicy.DraftPermission])] };
        await AssertCode(await Send(c, "company-rules", command), HttpStatusCode.Forbidden, "permission_denied"); Assert.Null(risk.Act);
        await using (var db = Db()) Assert.False(await db.CompanyRules.AnyAsync(r => r.Id == command.Id, Ct));
        settings.Memberships[0] = granted; await Token(c); await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", command));

        // A command of the personnel module.
        var hr = new AtReceipt("CommandReceipts"); await using var hrHost = Host(interceptor: hr); using var person = Client(hrHost); var members = hrHost.Services.GetRequiredService<FederationSettings>(); var first = members.Memberships[0];
        members.Memberships[0] = first with { ActorKind = "Human", Permissions = [.. first.Permissions, .. HrPermissions] }; await Token(person); var full = members.Memberships[0];
        object body = new { personType = "Shore", displayName = (string?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }; await using var count = Db(); var before = await count.Persons.CountAsync(Ct);
        hr.Act = () => members.Memberships[0] = first; Assert.Equal("permission_denied", HrCode(await HrJson(await HrSend(person, "hr/people", body), HttpStatusCode.Forbidden)));
        Assert.Null(hr.Act); Assert.Equal(before, await count.Persons.CountAsync(Ct)); members.Memberships[0] = full; await Token(person); await HrJson(await HrSend(person, "hr/people", body)); Assert.Equal(before + 1, await count.Persons.CountAsync(Ct));
    }

    // A withdrawn or replaced text can be written again word for word, so its authors stay authors.
    [Fact]
    [Trait("Requirement", "OPEN-GOVERNANCE")]
    public async Task Whoever_wrote_an_earlier_version_never_approves_the_next_one()
    {
        await using var host = Host(); using var c = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>(); var plain = settings.Memberships[0]; Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
        async Task As(Guid actor) { settings.Memberships[0] = plain with { ActorId = actor, ActorKind = "Human", Permissions = [.. plain.Permissions.Except(RulePermissions), .. RulePermissions] }; await Token(c); }
        Task<HttpResponseMessage> Decide(CompanyRuleDto r, string decision) => Send(c, $"company-rules/{r.Id}/decision", new CompanyRuleDecisionCommand(r.Version, r.Hash, decision, OpenWhy));
        var kind = CompanyRulePolicy.Independence; CompanyRuleCommand create() => new(Guid.NewGuid(), kind, null, CompanyRuleFixtures.Example(kind));
        await As(first); var draft = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", create())); Assert.Equal("WITHDRAWN", (await RiskOk<CompanyRuleDto>(await Decide(draft, "WITHDRAW"))).State);
        await As(second); var copy = await RiskOk<CompanyRuleDto>(await Send(c, "company-rules", create()));
        foreach (var author in new[] { first, second }) { await As(author); await AssertCode(await Decide(copy, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties"); }
        await As(first); Assert.False((await c.GetFromJsonAsync<CompanyRuleListDto>("/api/v1/company-rules", Ct))!.Items.Single(r => r.Id == copy.Id).CanApprove);
        await As(third); Assert.Equal("APPROVED", (await RiskOk<CompanyRuleDto>(await Decide(copy, "APPROVE"))).State);
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_retired_setting_ends_with_all_versions_and_a_new_one_never_shares_a_day_with_it()
    {
        await using var authorHost = HrHost(extra: HrFollowUp); await using var approverHost = HrHost(approver: true, extra: HrFollowUp); await using var editorHost = HrHost(editor: true, extra: HrFollowUp);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var editor = Client(editorHost); await Token(author); await Token(approver); await Token(editor);
        var (company, _, _) = await HrActiveEmployment(author, approver);
        object content = new { maxDailyMinutes = 480, maxWeeklyMinutes = (int?)null, minRestMinutes = 660, overtimeDailyMinutes = (int?)null, overtimeWeeklyMinutes = (int?)null, breakAfterMinutes = (int?)null, breakMinutes = (int?)null, holidays = Array.Empty<string>() };
        static string Decision(JsonElement row) => $"rule-sets/{row.GetProperty("id").GetGuid()}/decision";
        var first = await HrJson(await HrSend(author, "hr/rule-sets", HrWorkTimeRule(company, content, "WT-A"))); first = await HrStep(approver, Decision(first), first, "Approve");
        // The next version starts in a month and is retired today. The first version does not come back.
        var next = await HrJson(await HrSend(author, "hr/rule-sets", new { legalEntityId = (Guid?)null, kind = (string?)null, code = (string?)null, revisionOfId = first.GetProperty("id").GetGuid(), name = "FICTIONAL next", effectiveFrom = HrDate(30), workTime = content }));
        next = await HrStep(approver, Decision(next), next, "Approve"); next = await HrStep(approver, Decision(next), next, "Retire", "Other"); Assert.Equal("Retired", next.GetProperty("state").GetString());
        var roster = await HrJson(await HrSend(author, "hr/shift-rosters", HrRosterNew(company, 3, 9))); Assert.Equal(JsonValueKind.Null, roster.GetProperty("workTimeRule").ValueKind); Assert.Contains("DailyLimit", HrStrings(roster, "notConfigured"));

        var other = await HrJson(await HrSend(editor, "hr/rule-sets", HrWorkTimeRule(company, content, "WT-B")));
        Assert.Equal("hr_rule_period_overlap", await HrStepRefused(approver, Decision(other), other, "Approve", HttpStatusCode.Conflict));
        other = await HrJson(await HrSend(editor, $"hr/rule-sets/{other.GetProperty("id").GetGuid()}", new { expectedVersion = HrVersion(other), name = "FICTIONAL later", effectiveFrom = HrDate(2), workTime = content }, put: true));
        // The author of the retired setting may not approve its successor.
        Assert.Equal("separation_of_duties", await HrStepRefused(author, Decision(other), other, "Approve", HttpStatusCode.Forbidden)); Assert.Equal("Active", (await HrStep(approver, Decision(other), other, "Approve")).GetProperty("state").GetString());
        roster = await HrGet(author, $"hr/shift-rosters/{roster.GetProperty("roster").GetProperty("id").GetGuid()}"); Assert.Equal(other.GetProperty("id").GetGuid(), roster.GetProperty("workTimeRule").GetProperty("id").GetGuid());
    }

    // The account was connected to the person once. Ending the link does not make the person a stranger.
    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_an_account_that_was_ever_linked_decides_nothing_about_its_own_person()
    {
        string[] extra = [.. HrFollowUp, .. HrLeave]; await using var authorHost = HrHost(extra: extra); await using var approverHost = HrHost(approver: true, extra: extra); await using var ownHost = HrHost(editor: true, extra: extra);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var own = Client(ownHost); await Token(author); await Token(approver); await Token(own);
        var (company, employment, _) = await HrActiveEmployment(author, approver); var type = await HrActiveLeaveType(author, approver, company, "CompanyLedger");
        var link = await HrJson(await HrSend(author, "hr/person-accounts", new { employmentId = employment, accountId = HrEditor })); var linkPath = $"person-accounts/{link.GetProperty("id").GetGuid()}";
        await HrLinkPrecondition(HrApprover, active: true); await HrLinkPrecondition(actorId, active: false); // NP-01/02 safety QA6: HR precondition of a link approval
        link = await HrStep(approver, linkPath + "/decision", link, "Approve"); await HrEndLinkPrecondition(HrApprover);
        Assert.Equal("separation_of_duties", await HrStepRefused(own, linkPath + "/status", link, "End", HttpStatusCode.Forbidden, "Other"));
        Assert.Empty(HrActions(Assert.Single((await HrGet(own, $"hr/person-accounts?employmentId={employment}")).GetProperty("items").EnumerateArray())));
        Assert.Equal("Ended", (await HrStep(approver, linkPath + "/status", link, "End", "Other")).GetProperty("state").GetString());

        var entry = await HrJson(await HrSend(author, "hr/leave-balance-entries", new { employmentId = employment, leaveTypeId = type, kind = "Opening", minutes = 6000, asOf = HrDay(-30), sourceKind = "Document", sourceRef = "REG-1" })); var entryPath = $"leave-balance-entries/{entry.GetProperty("id").GetGuid()}/decision";
        Assert.Equal("separation_of_duties", await HrStepRefused(own, entryPath, entry, "Approve", HttpStatusCode.Forbidden)); await HrStep(approver, entryPath, entry, "Approve");
        var leave = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, type, 10, 15))); var path = $"leave-requests/{leave.GetProperty("id").GetGuid()}";
        leave = await HrJson(await HrSend(author, "hr/" + path, HrLeaveEdit(leave, 10, 15, 2400), put: true)); leave = await HrStep(author, path + "/status", leave, "Submit");
        Assert.DoesNotContain("Approve", HrActions(await HrGet(own, "hr/" + path))); Assert.Equal("separation_of_duties", await HrStepRefused(own, path + "/decision", leave, "Approve", HttpStatusCode.Forbidden));
        leave = await HrStep(approver, path + "/decision", leave, "Approve"); leave = await HrStep(author, path + "/status", leave, "RequestCancel", "DatesChanged");
        Assert.DoesNotContain("ApproveCancel", HrActions(await HrGet(own, "hr/" + path))); Assert.Equal("separation_of_duties", await HrStepRefused(own, path + "/cancellation", leave, "ApproveCancel", HttpStatusCode.Forbidden));
        Assert.Equal("Cancelled", (await HrStep(approver, path + "/cancellation", leave, "ApproveCancel")).GetProperty("state").GetString());
    }
}
