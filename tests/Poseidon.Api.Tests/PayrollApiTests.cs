using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-14 wage scales, monthly accounts (MLC 2006 Std A2.2), crew expenses and allotments over the real host and an owned PostgreSQL.
// Synthetic people and FICTIONAL content only; no tax or social security figure anywhere. AUTHORED / NOT RUN locally (Docker stopped).
public sealed partial class DirectoryWorkspaceTests
{
    private const string PayRank = "KURGUSAL-AB", PayOnboard = "SyntheticOnboard";
    // A person with exactly these payroll rights (and the file rights a receipt upload needs); earlier payroll, finance and HR rights are dropped.
    private async Task Payroller(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human",
            Permissions = [.. m.Permissions.Where(p => !p.StartsWith("payroll.", StringComparison.Ordinal) && !p.StartsWith("finance.", StringComparison.Ordinal) && !p.StartsWith("hr.", StringComparison.Ordinal)
                && p != "file.read" && p != "file.write"), "file.read", "file.write", .. permissions],
            RoleReferences = [MembershipRoleBundles.Find("master")!.RoleId.ToString("D")] };
        await Token(c);
    }
    private WebApplicationFactory<Program> PayrollHost(string root, int port) => FileHost(root, port).WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?> {
        ["CrewAssignmentPolicy:Version"] = "synthetic-presence-v1", ["CrewAssignmentPolicy:TimeZone"] = "UTC", ["CrewAssignmentPolicy:EffectiveStatuses:0"] = PayOnboard,
        ["CrewAssignmentPolicy:PlannedStatuses:0"] = "SyntheticPlanned", ["CrewAssignmentPolicy:Provenances:0"] = "UserDeclaredUnverified" })));
    private static (int Year, int Month, DateOnly First) LastMonth { get { var d = UtcToday.AddMonths(-1); return (d.Year, d.Month, new(d.Year, d.Month, 1)); } }
    private static WageScaleContent Scale(string currency = "USD", string? basis = PayrollPolicy.CalendarDays, string basic = "1500.00") =>
        new("FICTIONAL vessel wage scale", currency, basis, null, [new(PayRank, "BASIC", basic)]);
    private Task<HttpResponseMessage> PayStep(HttpClient c, string kind, Guid id, uint version, string action, string? reason = null) =>
        Send(c, $"payroll/{kind}/{id}/steps{AtVessel}", new PayrollStepCommand(version, action, reason));

    // A fictional seafarer: a person, an Active approved contract from the month before last, a position with the scale rank and an onboard
    // assignment on the seed vessel from the first day of last month. Returns the person.
    private async Task<Guid> Seafarer(bool contract = true)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow; var (_, _, first) = LastMonth;
        var person = Guid.NewGuid(); db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" }); await db.SaveChangesAsync(Ct);
        if (contract)
        {
            var job = new Employment { TenantId = tenant, Id = Guid.NewGuid(), PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "PAY-" + Guid.NewGuid().ToString("N")[..8], EmploymentType = "Employee",
                StartAt = now.AddMonths(-3), CreatedBy = "synthetic-test", CreatedAt = now };
            var type = new HrContractType { TenantId = tenant, Id = Guid.NewGuid(), LegalEntityId = SeedVessel.CompanyId, Code = "PAY-" + Guid.NewGuid().ToString("N")[..6], Name = "FICTIONAL contract type", CreatedBy = "synthetic-test", CreatedAt = now };
            db.Employments.Add(job); db.HrContractTypes.Add(type); await db.SaveChangesAsync(Ct);
            db.HrContracts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, ContractTypeId = type.Id, Kind = "Initial",
                Code = "PAY-" + Guid.NewGuid().ToString("N")[..8], Rank = "Primary", ValidFrom = first.AddMonths(-1), ZoneId = "UTC", SourceKind = "Document", SourceRef = "FICTIONAL-SEA-1", EvidenceState = "Verified",
                EvidenceDecidedBy = "synthetic-verifier", EvidenceDecidedAt = now, State = "Active", Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, SubmittedBy = "synthetic-test", SubmittedAt = now,
                ActivatedBy = "synthetic-approver", ActivatedAt = now });
        }
        var position = new CrewPosition { TenantId = tenant, Id = Guid.NewGuid(), VesselId = SeedVessel.Id, Code = "PAY-" + Guid.NewGuid().ToString("N")[..8], Rank = PayRank, Provenance = "SyntheticUnverified" };
        db.CrewPositions.Add(position); await db.SaveChangesAsync(Ct);
        var duty = new CrewAssignment { TenantId = tenant, Id = Guid.NewGuid(), VesselId = SeedVessel.Id, PersonId = person, PositionId = position.Id, From = first, Status = PayOnboard, Provenance = "UserDeclaredUnverified" };
        db.CrewAssignments.Add(duty); db.CrewAssignmentRevisions.Add(duty.Snapshot(now)); await db.SaveChangesAsync(Ct);
        return person;
    }
    // The approved scale of the seed vessel, written by one person and approved by another (reused when an earlier test approved it).
    private async Task<WageScaleDto> ApprovedVesselScale(IServiceProvider services, HttpClient c)
    {
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid(); await OnePerson(author); await OnePerson(approver);
        await Payroller(services, c, author, PayrollPolicy.ReadPermission, PayrollPolicy.ScalePermission);
        var open = (await c.GetFromJsonAsync<WageScalesDto>($"/api/v1/payroll/scales{AtVessel}&pageSize=100", Ct))!.Items.FirstOrDefault(s => s.VesselId == SeedVessel.Id && s.State == PayrollPolicy.Approved);
        if (open != null) return open;
        var id = Guid.NewGuid(); var saved = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}{AtVessel}", new WageScaleSaveCommand(0, Scale()), update: true));
        var sent = await RiskOk<WageScaleDto>(await PayStep(c, "scales", id, saved.Version, "SUBMIT"));
        await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.ScaleApprovePermission);
        return await RiskOk<WageScaleDto>(await PayStep(c, "scales", id, sent.Version, "APPROVE"));
    }

    [Fact]
    [Trait("Requirement", "NP-14")]
    public async Task A_wage_scale_is_approved_by_another_person_and_wage_data_needs_its_own_permission()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services;
        Guid author = Guid.NewGuid(), authorsOther = Guid.NewGuid(), approver = Guid.NewGuid(); await OnePerson(author, authorsOther); await OnePerson(approver);
        // Finance or HR reading rights alone never show wage data.
        await Payroller(services, c, author, "finance.read", "hr.person.read");
        foreach (var path in new[] { "payroll/scales", "payroll/statements", "payroll/expenses", "payroll/allotments" })
            await AssertCode(await c.GetAsync($"/api/v1/{path}{AtVessel}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await Payroller(services, c, author, PayrollPolicy.ReadPermission, PayrollPolicy.ScalePermission, PayrollPolicy.ScaleApprovePermission);
        // Amounts respect the minor unit of the currency.
        await AssertCode(await Send(c, $"payroll/scales/{Guid.NewGuid()}{AtVessel}", new WageScaleSaveCommand(0, Scale("JPY", basic: "1000.5")), update: true), HttpStatusCode.UnprocessableEntity, FinancePolicy.PrecisionCode);
        // An incomplete draft is kept; it cannot be sent without a part-month basis.
        var id = Guid.NewGuid(); var draft = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}{AtVessel}", new WageScaleSaveCommand(0, Scale(basis: null)), update: true));
        Assert.Contains("pro_rata_basis", draft.Missing); await AssertCode(await PayStep(c, "scales", id, draft.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        draft = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}{AtVessel}", new WageScaleSaveCommand(draft.Version, Scale()), update: true));
        var sent = await RiskOk<WageScaleDto>(await PayStep(c, "scales", id, draft.Version, "SUBMIT")); Assert.Equal(PayrollPolicy.Submitted, sent.State);
        // The writer holds the approve right and is still refused; so is another account of the same person.
        await AssertCode(await PayStep(c, "scales", id, sent.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await Payroller(services, c, authorsOther, PayrollPolicy.ReadPermission, PayrollPolicy.ScaleApprovePermission);
        await AssertCode(await PayStep(c, "scales", id, sent.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        // A decider without an approved HR link is refused.
        await Payroller(services, c, Guid.NewGuid(), PayrollPolicy.ReadPermission, PayrollPolicy.ScaleApprovePermission);
        await AssertCode(await PayStep(c, "scales", id, sent.Version, "APPROVE"), HttpStatusCode.Conflict, "person_link_required_to_decide");
        await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.ScaleApprovePermission);
        var approved = await RiskOk<WageScaleDto>(await PayStep(c, "scales", id, sent.Version, "APPROVE"));
        Assert.Equal((PayrollPolicy.Approved, approver), (approved.State, approved.ApprovedBy)); Assert.Equal("1500", approved.Lines.Single().MonthlyAmount);
        // A second open version for the same vessel is a conflict; a new version is made from the approved one.
        await Payroller(services, c, author, PayrollPolicy.ReadPermission, PayrollPolicy.ScalePermission);
        await AssertCode(await Send(c, $"payroll/scales/{Guid.NewGuid()}{AtVessel}", new WageScaleSaveCommand(0, Scale()), update: true), HttpStatusCode.Conflict, "scale_version_open");
        var next = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{Guid.NewGuid()}{AtVessel}", new WageScaleSaveCommand(0, Scale(basic: "1600"), id), update: true));
        Assert.Equal((2, approved.SeriesId, PayrollPolicy.Draft), (next.VersionNo, next.SeriesId, next.State));
        // The writer of a version must be a linked person before anybody decides on it.
        var unlinked = Guid.NewGuid(); await Payroller(services, c, unlinked, PayrollPolicy.ReadPermission, PayrollPolicy.ScalePermission);
        var other = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{next.Id}{AtVessel}", new WageScaleSaveCommand(next.Version, Scale(basic: "1650")), update: true));
        other = await RiskOk<WageScaleDto>(await PayStep(c, "scales", next.Id, other.Version, "SUBMIT"));
        await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.ScaleApprovePermission);
        await AssertCode(await PayStep(c, "scales", next.Id, other.Version, "APPROVE"), HttpStatusCode.Conflict, "writer_person_link_required");
        var withdrawn = await RiskOk<WageScaleDto>(await PayStep(c, "scales", next.Id, other.Version, "REJECT", BuyWhy)); Assert.Equal(PayrollPolicy.Rejected, withdrawn.State);
    }

    [Fact]
    [Trait("Requirement", "NP-14")]
    public async Task A_monthly_account_is_computed_from_scale_contract_and_days_approved_by_another_person_and_shown_to_the_seafarer()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-payroll-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var peer = new ScanPeer("stream: OK\0", repeat: true); await using var host = PayrollHost(root, peer.Port); using var c = Client(host); var services = host.Services;
            var scale = await ApprovedVesselScale(services, c); var (year, month, first) = LastMonth;
            var person = await Seafarer(); Guid seafarer = Guid.NewGuid(), preparer = Guid.NewGuid(), approver = Guid.NewGuid(), office = Guid.NewGuid();
            await OnePerson(preparer); await OnePerson(approver); await OnePerson(office);
            await using (var db = Db())
            {
                // The seafarer's sign-in account, linked to the seafarer through an approved HR link.
                var job = await db.Employments.AsNoTracking().FirstAsync(e => e.PersonId == person, Ct);
                db.HrPersonAccounts.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = seafarer, State = "Active",
                    Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = DateTimeOffset.UtcNow, ApprovedBy = "synthetic-approver", ApprovedAt = DateTimeOffset.UtcNow });
                await db.SaveChangesAsync(Ct);
            }
            // The seafarer chooses an allotment; the payroll office confirms it. Nobody confirms an allotment of his own pay.
            await Payroller(services, c, seafarer);
            var allotmentId = Guid.NewGuid();
            var requested = await RiskOk<AllotmentDto>(await Send(c, "me/allotments", new AllotmentRequestCommand(allotmentId, new("FICTIONAL Beneficiary", "SPOUSE", "FICTIONAL-REF-1", "300", "USD", first, null))));
            Assert.Equal(PayrollPolicy.Requested, requested.State);
            await Payroller(services, c, seafarer, PayrollPolicy.ReadPermission, PayrollPolicy.AllotmentPermission);
            await AssertCode(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "CONFIRM", null)), HttpStatusCode.Forbidden, "separation_of_duties");
            await Payroller(services, c, office, PayrollPolicy.ReadPermission, PayrollPolicy.AllotmentPermission);
            await AssertCode(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "DECLINE", null)), HttpStatusCode.UnprocessableEntity, "reason_required");
            Assert.Equal(PayrollPolicy.Active, (await RiskOk<AllotmentDto>(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "CONFIRM", null)))).State);

            // A crew expense with a receipt from the secure upload, approved by another person.
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.ExpensePermission, PayrollPolicy.ExpenseApprovePermission, PayrollPolicy.StatementPermission);
            var staged = await StagePng(c); using (var put = await PutPng(c, staged.Id)) Assert.Equal(HttpStatusCode.OK, put.StatusCode);
            var claimId = Guid.NewGuid(); var spent = first.AddDays(3);
            await AssertCode(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(0, new(person, spent, "TRAVEL", "FICTIONAL taxi", "22.5", "USD", [Guid.NewGuid()])), update: true),
                HttpStatusCode.UnprocessableEntity, "receipt_unavailable");
            var claim = await RiskOk<ExpenseClaimDto>(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(0, new(person, spent, "TRAVEL", "FICTIONAL taxi", "22.5", "USD", [])), update: true));
            await AssertCode(await PayStep(c, "expenses", claimId, claim.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "receipt_required");
            claim = await RiskOk<ExpenseClaimDto>(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(claim.Version, new(person, spent, "TRAVEL", "FICTIONAL taxi", "22.5", "USD", [staged.Id])), update: true));
            claim = await RiskOk<ExpenseClaimDto>(await PayStep(c, "expenses", claimId, claim.Version, "SUBMIT"));
            await AssertCode(await PayStep(c, "expenses", claimId, claim.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
            await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.ExpenseApprovePermission);
            claim = await RiskOk<ExpenseClaimDto>(await PayStep(c, "expenses", claimId, claim.Version, "APPROVE")); Assert.Equal(PayrollPolicy.Approved, claim.State);

            // The monthly account: wages due from the scale and the days on board, the entered advance as entered, the allotment and the claim.
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementPermission, PayrollPolicy.StatementApprovePermission);
            var id = Guid.NewGuid();
            PayrollStatementContent Content(params Guid[] claims) => new(person, year, month, null, [new("ADVANCE", "FICTIONAL cash advance", "100", "USD")], claims);
            var saved = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{id}{AtVessel}", new PayrollStatementSaveCommand(0, Content(claimId)), update: true));
            Assert.Empty(saved.Unknown); Assert.Equal((scale.Id, "USD"), (saved.ScaleId, saved.Currency));
            Assert.Equal(DateTime.DaysInMonth(year, month), saved.DaysOnBoard);
            Assert.Equal(("1500", "400", "22.5", "1122.5"), (saved.Gross, saved.Deductions, saved.Reimbursed, saved.Net));
            Assert.Contains(saved.Lines, l => l.Kind == PayrollPolicy.Allotment && l.AllotmentId == allotmentId && l.Amount == "300");
            Assert.Contains(saved.Lines, l => l.Kind == PayrollPolicy.Expense && l.ExpenseClaimId == claimId);
            // One account per seafarer, vessel and month.
            await AssertCode(await Send(c, $"payroll/statements/{Guid.NewGuid()}{AtVessel}", new PayrollStatementSaveCommand(0, Content()), update: true), HttpStatusCode.Conflict, "statement_exists");
            var sent = await RiskOk<PayrollStatementDto>(await PayStep(c, "statements", id, saved.Version, "SUBMIT"));
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
            // Nobody approves his or her own pay.
            await Payroller(services, c, seafarer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementApprovePermission);
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
            await Payroller(services, c, Guid.NewGuid(), PayrollPolicy.ReadPermission, PayrollPolicy.StatementApprovePermission);
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "APPROVE"), HttpStatusCode.Conflict, "person_link_required_to_decide");
            await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.StatementApprovePermission);
            var approved = await RiskOk<PayrollStatementDto>(await PayStep(c, "statements", id, sent.Version, "APPROVE"));
            Assert.Equal((PayrollPolicy.Approved, approver), (approved.State, approved.ApprovedBy));
            Assert.Equal(PayrollPolicy.Settled, (await c.GetFromJsonAsync<ExpenseClaimDto>($"/api/v1/payroll/expenses/{claimId}{AtVessel}", Ct))!.State);

            // The seafarer sees the approved account in the own profile, without any payroll permission, and can end the allotment.
            await Payroller(services, c, seafarer);
            var mine = (await c.GetFromJsonAsync<SelfPayrollDto>("/api/v1/me/payroll", Ct))!;
            var account = Assert.Single(mine.Statements); Assert.Equal((id, "1122.5"), (account.Id, account.Net)); Assert.Empty(account.Steps);
            var own = Assert.Single(mine.Allotments); Assert.True(own.CanEnd);
            await AssertCode(await c.GetAsync($"/api/v1/payroll/statements/{id}{AtVessel}", Ct), HttpStatusCode.Forbidden, "permission_denied");
            Assert.Equal(PayrollPolicy.Ended, (await RiskOk<AllotmentDto>(await Send(c, $"me/allotments/{allotmentId}/end", new AllotmentEndCommand(own.Version)))).State);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    [Trait("Requirement", "NP-14")]
    public async Task An_amount_that_cannot_be_worked_out_stays_unknown_with_its_reason_and_blocks_submission()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var (year, month, _) = LastMonth;
        // No contract, and the assignment statuses are not configured in this host: both reasons are listed, nothing is zero.
        var person = await Seafarer(contract: false); var preparer = Guid.NewGuid(); await OnePerson(preparer);
        await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementPermission);
        var id = Guid.NewGuid();
        var saved = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{id}{AtVessel}", new PayrollStatementSaveCommand(0, new(person, year, month, null, [], [])), update: true));
        Assert.Contains(PayrollPolicy.NoContract, saved.Unknown); Assert.Null(saved.Gross); Assert.Null(saved.Net);
        Assert.Equal("statement_unknown", saved.Steps.Single(s => s.Action == "SUBMIT").Refusal);
        await AssertCode(await PayStep(c, "statements", id, saved.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "statement_unknown");
        // A month that has not started is kept as a draft with its reason, never as zero days.
        var future = UtcToday.AddMonths(2);
        var early = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{Guid.NewGuid()}{AtVessel}", new PayrollStatementSaveCommand(0, new(person, future.Year, future.Month, null, [], [])), update: true));
        Assert.Contains(PayrollPolicy.PeriodOpen, early.Unknown); Assert.Null(early.Net);
        // A stale expected version is refused.
        await AssertCode(await Send(c, $"payroll/statements/{id}{AtVessel}", new PayrollStatementSaveCommand(saved.Version + 1, new(person, year, month, null, [], [])), update: true), HttpStatusCode.Conflict, "version_conflict");
    }
}
