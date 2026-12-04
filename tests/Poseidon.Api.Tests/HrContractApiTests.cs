using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-HR-CONTRACT / 52.01 Rev6 HR06-HR08 on the actual host and owned PostgreSQL. Fictional companies and people only.
public sealed partial class DirectoryWorkspaceTests
{
    private static string[] HrContracts => ["hr.contract.read", "hr.contract.write", "hr.contract.verify", "hr.contract.activate", "hr.contract.type.write", "hr.contract.type.approve",
        "hr.transfer.read", "hr.transfer.write", "hr.transfer.approve", .. HrLeave];
    private static DateOnly HrDate(int days) => DateOnly.FromDateTime(HrDay(days).UtcDateTime);

    private async Task<Guid> HrActiveContractType(HttpClient author, HttpClient approver, Guid company, int? noticeDays = null)
    {
        var body = new { legalEntityId = company, code = "SYN-" + Guid.NewGuid().ToString("N")[..6], name = "FICTIONAL contract", noticeDays };
        var type = await HrJson(await HrSend(author, "hr/contract-types", body));
        Assert.Equal("hr_contract_type_code_duplicate", await HrRefused(author, "contract-types", body, HttpStatusCode.Conflict));
        var id = type.GetProperty("id").GetGuid(); var activate = new { expectedVersion = HrVersion(type), targetState = "Active", reason = "Synthetic approval" };
        Assert.Equal("separation_of_duties", await HrRefused(author, $"contract-types/{id}/status", activate, HttpStatusCode.Forbidden));
        Assert.Equal("Active", (await HrJson(await HrSend(approver, $"hr/contract-types/{id}/status", activate))).GetProperty("state").GetString());
        return id;
    }
    private static object HrContractBody(Guid employment, Guid type, int from, int? last, string? reference, Guid? previous = null, string kind = "Initial", string? code = null) => new {
        employmentId = employment, previousContractId = previous, kind, contractTypeId = type, code = code ?? "CT-" + Guid.NewGuid().ToString("N")[..8], rank = "Primary", validFrom = HrDate(from),
        lastDay = last is { } d ? HrDate(d) : (DateOnly?)null, sourceKind = reference == null ? null : "Document", sourceRef = reference };
    private static object HrContractEdit(JsonElement row, Guid type, int from, int? last, string? reference) => new { expectedVersion = HrVersion(row), contractTypeId = type,
        code = row.GetProperty("code").GetString(), rank = "Primary", validFrom = HrDate(from), lastDay = last is { } d ? HrDate(d) : (DateOnly?)null, sourceKind = reference == null ? null : "Document", sourceRef = reference };
    private async Task<JsonElement> HrApprovedContract(HttpClient author, HttpClient approver, object body)
    {
        var row = await HrJson(await HrSend(author, "hr/contracts", body)); var path = $"contracts/{row.GetProperty("id").GetGuid()}";
        row = await HrStep(author, path + "/status", row, "Submit");
        row = await HrStep(approver, path + "/evidence", row, "VerifyEvidence");
        return await HrStep(approver, path + "/decision", row, "Activate");
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_contract_is_prepared_checked_and_approved_by_people_who_never_wrote_it()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts); await using var secondHost = HrHost(extra: HrContracts, second: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var second = Client(secondHost); await Token(author); await Token(approver); await Token(second);
        var (company, employment, person) = await HrActiveEmployment(author, approver);
        var type = await HrActiveContractType(author, approver, company);

        var row = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, -100, 100, null)));
        var id = row.GetProperty("id").GetGuid(); var path = $"contracts/{id}";
        Assert.Equal("Europe/Istanbul", row.GetProperty("zoneId").GetString());
        Assert.Equal("NotProvided", row.GetProperty("evidenceState").GetString());
        foreach (var absent in new[] { "wage", "salary", "bankAccount", "nationalId", "authors", "createdBy" }) Assert.False(row.TryGetProperty(absent, out _));
        // A draft may be incomplete; it is not submitted without its document number.
        Assert.Equal("hr_contract_evidence_missing", await HrStepRefused(author, path + "/status", row, "Submit", HttpStatusCode.UnprocessableEntity));
        // Two people edit: the first is no longer the last editor and is excluded all the same.
        row = await HrJson(await HrSend(second, "hr/" + path, HrContractEdit(row, type, -100, 100, "REG-1"), put: true));
        row = await HrStep(second, path + "/status", row, "Submit");
        Assert.Equal("InReview", row.GetProperty("state").GetString());
        foreach (var writer in new[] { author, second })
        {
            Assert.Empty(HrActions(await HrGet(writer, "hr/" + path)));
            Assert.Equal("separation_of_duties", await HrStepRefused(writer, path + "/evidence", row, "VerifyEvidence", HttpStatusCode.Forbidden));
            Assert.Equal("separation_of_duties", await HrStepRefused(writer, path + "/decision", row, "Activate", HttpStatusCode.Forbidden));
            Assert.Equal("separation_of_duties", await HrStepRefused(writer, path + "/decision", row, "Reject", HttpStatusCode.Forbidden, "Other"));
        }
        Assert.Equal("hr_contract_evidence_not_verified", await HrStepRefused(approver, path + "/decision", row, "Activate", HttpStatusCode.UnprocessableEntity));
        Assert.Equal("validation_failed", await HrStepRefused(approver, path + "/evidence", row, "RejectEvidence", HttpStatusCode.BadRequest));
        row = await HrStep(approver, path + "/evidence", row, "VerifyEvidence");
        row = await HrStep(approver, path + "/decision", row, "Activate");
        Assert.Equal("Active", row.GetProperty("state").GetString()); Assert.Equal("Running", row.GetProperty("phase").GetString());
        Assert.Equal("NoticeNotConfigured", row.GetProperty("attention").GetString()); // no period is invented
        // Approved content is never edited.
        Assert.Equal("invalid_transition", HrCode(await HrJson(await HrSend(author, "hr/" + path, HrContractEdit(row, type, -90, 100, "REG-2"), put: true), HttpStatusCode.Conflict)));
        Assert.Equal(3, (await HrGet(author, "hr/" + path)).GetProperty("stateChanges").GetArrayLength());
        await using var db = Db();
        Assert.False(await db.HrAssignments.AnyAsync(x => x.PersonId == person, Ct)); Assert.False(await db.CrewAssignments.AnyAsync(x => x.PersonId == person, Ct));
        var audits = await db.AuditEvents.Where(x => x.EntityType == "HrContract").ToArrayAsync(Ct);
        Assert.NotEmpty(audits); Assert.DoesNotContain(audits, x => (x.ChangeSummary ?? "").Contains("REG-1", StringComparison.Ordinal));
        // Seeing employment does not show contracts.
        await using var plainHost = HrHost(approver: true); using var plain = Client(plainHost);
        Assert.Equal("permission_denied", HrCode(await HrGet(plain, "hr/" + path, HttpStatusCode.Forbidden)));
        Assert.False((await HrGet(plain, "hr/workspace")).GetProperty("contracts").GetProperty("read").GetBoolean());
    }

    // Submitting is taking part: whoever sends the text in does not decide on it, also when somebody else wrote every word.
    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_contract_and_exit_plan_are_never_decided_by_the_person_who_submitted_them()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts); await using var thirdHost = HrHost(extra: HrContracts, second: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var third = Client(thirdHost); await Token(author); await Token(approver); await Token(third);
        var (company, employment, _) = await HrActiveEmployment(author, approver); var type = await HrActiveContractType(author, approver, company);
        const string refused = "separation_of_duties"; const HttpStatusCode denied = HttpStatusCode.Forbidden;

        var row = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, -100, 100, "REG-1"))); var path = $"contracts/{row.GetProperty("id").GetGuid()}";
        row = await HrStep(author, path + "/status", row, "Submit");
        row = await HrStep(approver, path + "/evidence", row, "VerifyEvidence");
        row = await HrStep(approver, path + "/decision", row, "Return", "Other");
        // The person who checked the document now submits: the check is theirs no longer and is done again by somebody else.
        row = await HrStep(approver, path + "/status", row, "Submit");
        Assert.Equal("PendingVerification", row.GetProperty("evidenceState").GetString());
        Assert.Empty(HrActions(await HrGet(approver, "hr/" + path)));
        Assert.Equal(refused, await HrStepRefused(approver, path + "/evidence", row, "VerifyEvidence", denied));
        row = await HrStep(third, path + "/evidence", row, "VerifyEvidence");
        Assert.Equal(refused, await HrStepRefused(approver, path + "/decision", row, "Activate", denied));
        Assert.Equal("Active", (await HrStep(third, path + "/decision", row, "Activate")).GetProperty("state").GetString());

        var plan = await HrJson(await HrSend(author, "hr/exit-plans", new { employmentId = employment, endAt = HrDay(20), reasonCode = "PersonDecision", handoverRef = "HND-1" })); var exit = $"exit-plans/{plan.GetProperty("id").GetGuid()}";
        plan = await HrStep(approver, exit + "/status", plan, "Submit");
        Assert.DoesNotContain("Approve", HrActions(await HrGet(approver, "hr/" + exit)));
        Assert.Equal(refused, await HrStepRefused(approver, exit + "/decision", plan, "Approve", denied));
        Assert.Equal("Approved", (await HrStep(third, exit + "/decision", plan, "Approve")).GetProperty("state").GetString());
    }

    // The contract and exit decisions follow the same rule as leave: an AI or service account may prepare, but never checks, approves or carries out.
    [Theory]
    [InlineData("AI")]
    [InlineData("Service")]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_contract_and_exit_decisions_need_a_human_membership(string kind)
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var humanHost = HrHost(approver: true, extra: HrContracts); await using var machineHost = HrHost(editor: true, extra: HrContracts, kind: kind);
        using var author = Client(authorHost); using var human = Client(humanHost); using var machine = Client(machineHost); await Token(author); await Token(human); await Token(machine);
        var (company, employment, _) = await HrActiveEmployment(author, human); var type = await HrActiveContractType(author, human, company);
        const string refused = "human_actor_required"; const HttpStatusCode denied = HttpStatusCode.Forbidden;

        var row = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, -100, 100, "REG-1"))); var path = $"contracts/{row.GetProperty("id").GetGuid()}";
        row = await HrStep(author, path + "/status", row, "Submit");
        Assert.Equal(refused, await HrStepRefused(machine, path + "/evidence", row, "VerifyEvidence", denied));
        Assert.Empty(HrActions(await HrGet(machine, "hr/" + path)));
        row = await HrStep(human, path + "/evidence", row, "VerifyEvidence");
        Assert.Equal(refused, await HrStepRefused(machine, path + "/decision", row, "Activate", denied));

        var plan = await HrJson(await HrSend(author, "hr/exit-plans", new { employmentId = employment, endAt = HrDay(0), reasonCode = "PersonDecision", handoverRef = "HND-1" })); var exit = $"exit-plans/{plan.GetProperty("id").GetGuid()}";
        plan = await HrStep(author, exit + "/status", plan, "Submit");
        Assert.Equal(refused, await HrStepRefused(machine, exit + "/decision", plan, "Approve", denied));
        plan = await HrStep(human, exit + "/decision", plan, "Approve");
        Assert.Equal(refused, await HrStepRefused(machine, exit + "/status", plan, "Apply", denied));
        Assert.DoesNotContain("Apply", HrActions(await HrGet(machine, "hr/" + exit)));

        var rights = (await HrGet(machine, "hr/workspace")).GetProperty("contracts");
        foreach (var right in new[] { "verify", "activate", "transferApprove" }) Assert.False(rights.GetProperty(right).GetBoolean());
        Assert.True(rights.GetProperty("write").GetBoolean());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_contract_renewal_correction_and_end_keep_every_approved_version()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        var type = await HrActiveContractType(author, approver, company, 30);
        var first = await HrApprovedContract(author, approver, HrContractBody(employment, type, -100, 10, "REG-1"));
        var firstId = first.GetProperty("id").GetGuid(); var code = first.GetProperty("code").GetString();
        Assert.Equal("EndingSoon", first.GetProperty("attention").GetString());

        // A second main contract over the same days is refused at the approval.
        var parallel = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, 5, 20, "REG-2"))); var parallelPath = $"contracts/{parallel.GetProperty("id").GetGuid()}";
        Assert.Equal("hr_contract_code_duplicate", await HrRefused(author, "contracts", HrContractBody(employment, type, 30, 40, "REG-2", code: code), HttpStatusCode.Conflict));
        parallel = await HrStep(author, parallelPath + "/status", parallel, "Submit");
        parallel = await HrStep(approver, parallelPath + "/evidence", parallel, "VerifyEvidence");
        Assert.Equal("hr_contract_overlap", await HrStepRefused(approver, parallelPath + "/decision", parallel, "Activate", HttpStatusCode.Conflict));
        parallel = await HrStep(approver, parallelPath + "/decision", parallel, "Return", "DatesChanged");
        await HrStep(author, parallelPath + "/status", parallel, "Cancel", "EnteredByMistake");

        Assert.Equal("hr_contract_renewal_start", await HrRefused(author, "contracts", HrContractBody(employment, type, -100, 200, "REG-3", firstId, "Renewal"), HttpStatusCode.UnprocessableEntity));
        var renewal = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, 11, 100, "REG-3", firstId, "Renewal", code)));
        Assert.Equal("hr_contract_successor_open", await HrRefused(author, "contracts", HrContractBody(employment, type, 11, 100, "REG-4", firstId, "Correction"), HttpStatusCode.Conflict));
        var renewalPath = $"contracts/{renewal.GetProperty("id").GetGuid()}";
        renewal = await HrStep(author, renewalPath + "/status", renewal, "Submit");
        Assert.Equal("Active", (await HrGet(author, $"hr/contracts/{firstId}")).GetProperty("state").GetString()); // nothing is replaced before the approval
        renewal = await HrStep(approver, renewalPath + "/evidence", renewal, "VerifyEvidence");
        renewal = await HrStep(approver, renewalPath + "/decision", renewal, "Activate");
        Assert.Equal("Upcoming", renewal.GetProperty("phase").GetString());
        var replaced = await HrGet(author, $"hr/contracts/{firstId}");
        Assert.Equal("Superseded", replaced.GetProperty("state").GetString()); Assert.Equal("Running", replaced.GetProperty("phase").GetString());
        Assert.Equal(renewal.GetProperty("id").GetGuid(), replaced.GetProperty("replacedById").GetGuid());
        foreach (var kept in new[] { "validFrom", "lastDay", "sourceRef", "code", "contractTypeId" }) Assert.Equal(first.GetProperty(kept).GetString(), replaced.GetProperty(kept).GetString());

        // The correction is a third version; the writer of any earlier version cannot approve it.
        var correction = await HrJson(await HrSend(approver, "hr/contracts", HrContractBody(employment, type, 11, 90, "REG-5", renewal.GetProperty("id").GetGuid(), "Correction", code)));
        var correctionPath = $"contracts/{correction.GetProperty("id").GetGuid()}";
        correction = await HrStep(approver, correctionPath + "/status", correction, "Submit");
        Assert.Equal("separation_of_duties", await HrStepRefused(author, correctionPath + "/evidence", correction, "VerifyEvidence", HttpStatusCode.Forbidden));
        await using var secondHost = HrHost(extra: HrContracts, second: true); using var second = Client(secondHost); await Token(second);
        correction = await HrStep(second, correctionPath + "/evidence", correction, "VerifyEvidence");
        correction = await HrStep(second, correctionPath + "/decision", correction, "Activate");
        var corrected = await HrGet(author, "hr/" + renewalPath);
        Assert.Equal("Superseded", corrected.GetProperty("state").GetString()); Assert.Equal(JsonValueKind.Null, corrected.GetProperty("phase").ValueKind); // no day of it is left

        object End(JsonElement row, int last) => new { expectedVersion = HrVersion(row), lastDay = HrDate(last), sourceRef = "REG-6", reasonCode = "AgreedByParties" };
        Assert.Equal("hr_contract_end_outside_period", await HrRefused(author, correctionPath + "/end", End(correction, 91), HttpStatusCode.UnprocessableEntity));
        correction = await HrJson(await HrSend(author, $"hr/{correctionPath}/end", End(correction, 50)));
        Assert.Equal("EndRequested", correction.GetProperty("state").GetString());
        Assert.Equal("separation_of_duties", await HrStepRefused(author, correctionPath + "/decision", correction, "ApproveEnd", HttpStatusCode.Forbidden));
        correction = await HrStep(second, correctionPath + "/decision", correction, "RefuseEnd", "EvidenceMissing");
        Assert.Equal("Active", correction.GetProperty("state").GetString()); Assert.Equal(JsonValueKind.Null, correction.GetProperty("endLastDay").ValueKind);
        // The person who asked the first time cannot approve the repeated request of somebody else.
        correction = await HrJson(await HrSend(approver, $"hr/{correctionPath}/end", End(correction, 50)));
        Assert.Equal("separation_of_duties", await HrStepRefused(author, correctionPath + "/decision", correction, "ApproveEnd", HttpStatusCode.Forbidden));
        Assert.DoesNotContain("ApproveEnd", HrActions(await HrGet(author, "hr/" + correctionPath)));
        correction = await HrStep(second, correctionPath + "/decision", correction, "ApproveEnd");
        Assert.Equal("Terminated", correction.GetProperty("state").GetString());
        Assert.Equal(HrDate(50).ToString("yyyy-MM-dd"), correction.GetProperty("effectiveLastDay").GetString()); Assert.Equal(HrDate(90).ToString("yyyy-MM-dd"), correction.GetProperty("lastDay").GetString());
        // The contract ended, the employment did not.
        Assert.Equal("Active", (await HrGet(author, $"hr/employments/{employment}")).GetProperty("state").GetString());
        Assert.Equal(4, (await HrGet(author, $"hr/contracts?employmentId={employment}")).GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_exit_plan_ends_only_the_employment_and_leaves_open_leave_open()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts); await using var secondHost = HrHost(extra: HrContracts, second: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var second = Client(secondHost); await Token(author); await Token(approver); await Token(second);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        var leaveType = await HrActiveLeaveType(author, approver, company, "None");
        async Task<(Guid Id, JsonElement Row)> Leave(int from, int to)
        {
            var request = await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, leaveType, from, to))); var leaveId = request.GetProperty("id").GetGuid();
            return (leaveId, await HrStep(author, $"leave-requests/{leaveId}/status", request, "Submit"));
        }
        var (leave, _) = await Leave(3, 6);

        // The earlier one-person end is gone; nothing changes and the reason is said.
        var active = await HrGet(author, $"hr/employments/{employment}");
        Assert.Equal("hr_exit_plan_required", await HrRefused(author, $"employments/{employment}/status",
            new { expectedVersion = HrVersion(active), targetState = "Ended", reason = "Direct end", endAt = HrDay(0) }, HttpStatusCode.Conflict));

        object Body(int end) => new { employmentId = employment, endAt = HrDay(end), reasonCode = "PersonDecision", handoverRef = (string?)null };
        Assert.Equal("validation_failed", await HrRefused(author, "exit-plans", new { employmentId = employment, endAt = HrDay(0), reasonCode = "Misconduct", handoverRef = (string?)null }, HttpStatusCode.BadRequest));
        var plan = await HrJson(await HrSend(author, "hr/exit-plans", Body(5))); var path = $"exit-plans/{plan.GetProperty("id").GetGuid()}";
        Assert.Equal("hr_exit_plan_open", await HrRefused(author, "exit-plans", Body(5), HttpStatusCode.Conflict));
        var item = Assert.Single(plan.GetProperty("impact").GetProperty("items").EnumerateArray());
        Assert.Equal(("LeaveRequest", leave, false), (item.GetProperty("kind").GetString(), item.GetProperty("recordId").GetGuid(), item.GetProperty("blocks").GetBoolean()));
        plan = await HrJson(await HrSend(second, "hr/" + path, new { expectedVersion = HrVersion(plan), endAt = HrDay(0), reasonCode = "PersonDecision", handoverRef = "HND-1" }, put: true));
        plan = await HrStep(second, path + "/status", plan, "Submit");
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", plan, "Approve", HttpStatusCode.Forbidden)); // an earlier editor
        Assert.Equal("separation_of_duties", await HrStepRefused(second, path + "/decision", plan, "Approve", HttpStatusCode.Forbidden));

        // New leave after submission makes the list stale: the approver must not decide on something they did not see.
        var (later, laterRow) = await Leave(10, 12);
        Assert.Equal("hr_impact_changed", await HrStepRefused(approver, path + "/decision", plan, "Approve", HttpStatusCode.Conflict));
        Assert.True((await HrGet(approver, "hr/" + path)).GetProperty("impact").GetProperty("changedSinceSubmission").GetBoolean());
        plan = await HrStep(approver, path + "/decision", plan, "Return", "DatesChanged");
        plan = await HrStep(author, path + "/status", plan, "Submit");
        plan = await HrStep(approver, path + "/decision", plan, "Approve");
        Assert.Equal("Active", (await HrGet(author, $"hr/employments/{employment}")).GetProperty("state").GetString()); // approval alone ends nothing
        Assert.Equal("invalid_transition", await HrStepRefused(author, path + "/status", plan, "Withdraw", HttpStatusCode.Conflict, "DatesChanged"));
        Assert.Equal("hr_exit_end_reached", await HrStepRefused(approver, path + "/decision", plan, "Cancel", HttpStatusCode.Conflict, "DatesChanged"));
        plan = await HrStep(author, path + "/status", plan, "Apply");
        Assert.Equal("Applied", plan.GetProperty("state").GetString()); Assert.Empty(HrActions(plan));

        var ended = await HrGet(author, $"hr/employments/{employment}");
        Assert.Equal("Ended", ended.GetProperty("state").GetString()); Assert.Equal(HrDay(0), ended.GetProperty("endAt").GetDateTimeOffset());
        // The open leave is still open and still listed.
        foreach (var request in new[] { leave, later }) Assert.Equal("Submitted", (await HrGet(author, $"hr/leave-requests/{request}")).GetProperty("state").GetString());
        Assert.Equal(2, (await HrGet(author, "hr/" + path)).GetProperty("impact").GetProperty("items").GetArrayLength());
        Assert.NotEqual(0u, HrVersion(laterRow));
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_exit_plan_is_blocked_by_an_approved_assignment_and_hides_what_the_reader_may_not_see()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (company, employment, _) = await HrActiveEmployment(author, approver);
        await HrJson(await HrSend(author, "hr/leave-requests", HrLeaveDraft(employment, await HrActiveLeaveType(author, approver, company, "None"), 3, 6)));
        var duty = await HrJson(await HrSend(author, "hr/assignments", new { employmentId = employment, kind = "Shore", vesselId = (Guid?)null, positionId = (Guid?)null,
            plannedFrom = HrDay(-10), plannedTo = HrDay(30), plannedZoneId = "UTC" }));
        var dutyPath = $"hr/assignments/{duty.GetProperty("id").GetGuid()}/status";
        duty = await HrJson(await HrSend(approver, dutyPath, new { expectedVersion = HrVersion(duty), targetState = "Approved", reason = "Synthetic approval" }));
        var plan = await HrJson(await HrSend(author, "hr/exit-plans", new { employmentId = employment, endAt = HrDay(20), reasonCode = "PeriodCompleted", handoverRef = (string?)null }));
        var path = $"exit-plans/{plan.GetProperty("id").GetGuid()}";
        Assert.True(plan.GetProperty("impact").GetProperty("blocked").GetBoolean());
        plan = await HrStep(author, path + "/status", plan, "Submit");
        Assert.Equal("hr_active_assignment_at_exit", await HrStepRefused(approver, path + "/decision", plan, "Approve", HttpStatusCode.Conflict));
        Assert.DoesNotContain("Approve", HrActions(await HrGet(approver, "hr/" + path)));
        // Without leave permission the leave is counted, not shown.
        await using var plainHost = HrHost(approver: true); using var plain = Client(plainHost);
        var impact = (await HrGet(plain, "hr/" + path)).GetProperty("impact");
        Assert.Equal(1, impact.GetProperty("hidden").GetInt32());
        Assert.Equal("Assignment", Assert.Single(impact.GetProperty("items").EnumerateArray()).GetProperty("kind").GetString());
        // A person cancels the duty; the plan then has to be looked at again.
        await HrJson(await HrSend(author, dutyPath, new { expectedVersion = HrVersion(duty), targetState = "Cancelled", reason = "Synthetic cancellation" }));
        Assert.Equal("hr_impact_changed", await HrStepRefused(approver, path + "/decision", plan, "Approve", HttpStatusCode.Conflict));
        plan = await HrStep(approver, path + "/decision", plan, "Return", "Other");
        plan = await HrStep(author, path + "/status", plan, "Submit");
        plan = await HrStep(approver, path + "/decision", plan, "Approve");
        Assert.Equal("hr_effective_in_future", await HrStepRefused(author, path + "/status", plan, "Apply", HttpStatusCode.Conflict));
        Assert.Equal("Cancelled", (await HrStep(approver, path + "/decision", plan, "Cancel", "AgreedByParties")).GetProperty("state").GetString());
        // The next plan inherits the authors of the approved one that was withdrawn.
        plan = await HrJson(await HrSend(approver, "hr/exit-plans", new { employmentId = employment, endAt = HrDay(21), reasonCode = "PeriodCompleted", handoverRef = (string?)null }));
        path = $"exit-plans/{plan.GetProperty("id").GetGuid()}"; plan = await HrStep(approver, path + "/status", plan, "Submit");
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", plan, "Approve", HttpStatusCode.Forbidden));
        Assert.Equal("Cancelled", (await HrStep(approver, path + "/status", plan, "Withdraw", "EnteredByMistake")).GetProperty("state").GetString());
    }

    [Fact]
    [Trait("Requirement", "PLAN-1511-5201")]
    public async Task Hr_transfer_needs_two_other_people_and_switches_both_employments_at_one_instant()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts); await using var secondHost = HrHost(extra: HrContracts, second: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var second = Client(secondHost); await Token(author); await Token(approver); await Token(second);
        var (company, source, person) = await HrActiveEmployment(author, approver);
        var target = await HrActiveCompany(author);
        await HrJson(await HrSend(author, $"hr/legal-entities/{target}/roles",
            new { role = "Employer", vesselId = (Guid?)null, effectiveFrom = HrDay(-365), effectiveTo = (DateTimeOffset?)null, sourceKind = "UserDeclared", sourceRef = (string?)null }));
        async Task<JsonElement> Employment(Guid entity) => await HrJson(await HrSend(author, "hr/employments", new { personId = person, legalEntityId = entity,
            employeeNo = "HR-T-" + Guid.NewGuid().ToString("N")[..8], employmentType = "Employee", startAt = HrDay(-1), endAt = (DateTimeOffset?)null }));
        var draft = await Employment(target); var targetId = draft.GetProperty("id").GetGuid();
        object Body(Guid to, string? checklist = null) => new { sourceEmploymentId = source, targetEmploymentId = to, reasonCode = "AgreedByParties", checklistRef = checklist };
        var sameCompany = (await Employment(company)).GetProperty("id").GetGuid();
        Assert.Equal("hr_transfer_same_company", await HrRefused(author, "transfers", Body(sameCompany), HttpStatusCode.UnprocessableEntity));

        var row = await HrJson(await HrSend(author, "hr/transfers", Body(targetId))); var path = $"transfers/{row.GetProperty("id").GetGuid()}";
        Assert.Equal(HrDay(-1), row.GetProperty("boundaryAt").GetDateTimeOffset());
        Assert.Equal("hr_transfer_checklist_missing", await HrStepRefused(author, path + "/status", row, "Submit", HttpStatusCode.UnprocessableEntity));
        row = await HrJson(await HrSend(author, "hr/" + path, new { expectedVersion = HrVersion(row), reasonCode = "AgreedByParties", checklistRef = "CHK-1" }, put: true));
        row = await HrStep(author, path + "/status", row, "Submit");
        // The draft employment cannot be approved or cancelled beside the open transfer, and no exit plan runs in parallel.
        Assert.Equal("hr_transfer_reserved", await HrRefused(approver, $"employments/{targetId}/status", new { expectedVersion = HrVersion(draft), targetState = "Active", reason = "Beside the transfer" }, HttpStatusCode.Conflict));
        Assert.Equal("hr_transfer_reserved", await HrRefused(author, "exit-plans", new { employmentId = source, endAt = HrDay(0), reasonCode = "Other", handoverRef = (string?)null }, HttpStatusCode.Conflict));
        Assert.Equal("separation_of_duties", await HrStepRefused(author, path + "/decision", row, "ApproveSource", HttpStatusCode.Forbidden));
        row = await HrStep(approver, path + "/decision", row, "ApproveSource");
        Assert.Equal("PartlyApproved", row.GetProperty("state").GetString());
        Assert.Equal("separation_of_duties", await HrStepRefused(approver, path + "/decision", row, "ApproveTarget", HttpStatusCode.Forbidden)); // one person, one side
        row = await HrStep(second, path + "/decision", row, "ApproveTarget");
        Assert.Equal("Approved", row.GetProperty("state").GetString());
        Assert.Equal("Active", (await HrGet(author, $"hr/employments/{source}")).GetProperty("state").GetString());
        row = await HrStep(author, path + "/status", row, "Apply");
        Assert.Equal("Applied", row.GetProperty("state").GetString());

        var (before, after) = (await HrGet(author, $"hr/employments/{source}"), await HrGet(author, $"hr/employments/{targetId}"));
        Assert.Equal("Ended", before.GetProperty("state").GetString()); Assert.Equal("Active", after.GetProperty("state").GetString());
        Assert.Equal(before.GetProperty("endAt").GetDateTimeOffset(), after.GetProperty("startAt").GetDateTimeOffset());
        await using var db = Db();
        Assert.False(await db.HrAssignments.AnyAsync(x => x.PersonId == person, Ct)); Assert.False(await db.HrLeaveBalanceEntries.AnyAsync(x => x.PersonId == person, Ct));
        Assert.Single((await HrGet(author, $"hr/transfers?employmentId={targetId}&state=Applied")).GetProperty("items").EnumerateArray());
        // Both companies find the transfer in their own list.
        foreach (var entity in new[] { company, target }) Assert.Single((await HrGet(author, $"hr/transfers?legalEntityId={entity}")).GetProperty("items").EnumerateArray());
    }
}
