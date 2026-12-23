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
    // A person with exactly these payroll rights (file rights only when named: a receipt needs payroll rights, not file rights); earlier payroll,
    // finance, HR and file rights are dropped.
    private async Task Payroller(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human",
            Permissions = [.. m.Permissions.Where(p => !p.StartsWith("payroll.", StringComparison.Ordinal) && !p.StartsWith("finance.", StringComparison.Ordinal) && !p.StartsWith("hr.", StringComparison.Ordinal)
                && p != "file.read" && p != "file.write"), .. permissions],
            RoleReferences = [MembershipRoleBundles.Find("master")!.RoleId.ToString("D")] };
        await Token(c);
    }
    private WebApplicationFactory<Program> PayrollHost(string root, int port) => FileHost(root, port).WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, cfg) => cfg.AddInMemoryCollection(new Dictionary<string, string?> {
        ["CrewAssignmentPolicy:Version"] = "synthetic-presence-v1", ["CrewAssignmentPolicy:TimeZone"] = "UTC", ["CrewAssignmentPolicy:EffectiveStatuses:0"] = PayOnboard,
        ["CrewAssignmentPolicy:PlannedStatuses:0"] = "SyntheticPlanned", ["CrewAssignmentPolicy:Provenances:0"] = "UserDeclaredUnverified" })));
    private static (int Year, int Month, DateOnly First) LastMonth { get { var d = UtcToday.AddMonths(-1); return (d.Year, d.Month, new(d.Year, d.Month, 1)); } }
    private static WageScaleContent Scale(string currency = "USD", string? basis = PayrollPolicy.CalendarDays, string basic = "1500.00") =>
        new("FICTIONAL vessel wage scale", currency, basis, null, [new(PayRank, "BASIC", basic)]);
    // QA NP-14: a private receipt of one claim, staged and uploaded through the claim's own receipt route.
    private string ReceiptsOf(Guid claim, Guid? vessel = null) => $"vessels/{vessel ?? SeedVessel.Id}/payroll-expenses/{claim}/receipts";
    private async Task<FileDto> Receipt(HttpClient c, Guid claim, Guid? vessel = null)
    {
        using var staged = await Send(c, ReceiptsOf(claim, vessel), new { name = "receipt.png", mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Png)) });
        Assert.Equal(HttpStatusCode.OK, staged.StatusCode); var row = (await staged.Content.ReadFromJsonAsync<FileDto>(Ct))!;
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/{ReceiptsOf(claim, vessel)}/{row.Id}/bytes") { Content = new ByteArrayContent(Png) };
        request.Content.Headers.ContentType = new("image/png"); using var put = await c.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.OK, put.StatusCode); return (await put.Content.ReadFromJsonAsync<FileDto>(Ct))!;
    }
    // The seafarer's sign-in account, linked to the seafarer through an approved HR link.
    private async Task LinkSeafarer(Guid person, Guid account)
    {
        await using var db = Db(); var job = await db.Employments.AsNoTracking().FirstAsync(e => e.PersonId == person, Ct);
        db.HrPersonAccounts.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = "Active",
            Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = DateTimeOffset.UtcNow, ApprovedBy = "synthetic-approver", ApprovedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct);
    }
    private Task<HttpResponseMessage> PayStep(HttpClient c, string kind, Guid id, uint version, string action, string? reason = null) =>
        Send(c, $"payroll/{kind}/{id}/steps{AtVessel}", new PayrollStepCommand(version, action, reason));

    // A fictional seafarer: a person, an Active approved contract from the month before last, a position with the scale rank and an onboard
    // assignment on the seed vessel from the first day of last month (or from onboardFrom). Returns the person.
    private async Task<Guid> Seafarer(bool contract = true, DateOnly? onboardFrom = null)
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
        var duty = new CrewAssignment { TenantId = tenant, Id = Guid.NewGuid(), VesselId = SeedVessel.Id, PersonId = person, PositionId = position.Id, From = onboardFrom ?? first, Status = PayOnboard, Provenance = "UserDeclaredUnverified" };
        db.CrewAssignments.Add(duty); db.CrewAssignmentRevisions.Add(duty.Snapshot(now)); await db.SaveChangesAsync(Ct);
        return person;
    }
    // The approved scale of the seed vessel, written by one person and approved by another (reused when an earlier test approved it).
    private async Task<WageScaleDto> ApprovedVesselScale(IServiceProvider services, HttpClient c, Guid? vessel = null)
    {
        Guid author = Guid.NewGuid(), approver = Guid.NewGuid(); await OnePerson(author); await OnePerson(approver); var on = vessel ?? SeedVessel.Id; var at = "?vesselId=" + on.ToString("D");
        await Payroller(services, c, author, PayrollPolicy.ReadPermission, PayrollPolicy.ScalePermission);
        var open = (await c.GetFromJsonAsync<WageScalesDto>($"/api/v1/payroll/scales{at}&pageSize=100", Ct))!.Items.FirstOrDefault(s => s.VesselId == on && s.State == PayrollPolicy.Approved);
        if (open != null) return open;
        var id = Guid.NewGuid(); var saved = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}{at}", new WageScaleSaveCommand(0, Scale()), update: true));
        var sent = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}/steps{at}", new PayrollStepCommand(saved.Version, "SUBMIT", null)));
        await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.ScaleApprovePermission);
        return await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}/steps{at}", new PayrollStepCommand(sent.Version, "APPROVE", null)));
    }

    [Fact]
    [Trait("Requirement", "NP-14")]
    public async Task A_wage_scale_is_approved_by_another_person_and_wage_data_needs_its_own_permission()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services;
        Guid author = Guid.NewGuid(), authorsOther = Guid.NewGuid(), approver = Guid.NewGuid(); await OnePerson(authorsOther, author); await OnePerson(approver);
        // Finance or HR reading rights alone never show wage data.
        await Payroller(services, c, author, "finance.read", "hr.person.read");
        // Allotments are a company list (no vessel): like every list, the query is validated before the permission, so it is asked without vesselId.
        foreach (var path in new[] { $"payroll/scales{AtVessel}", $"payroll/statements{AtVessel}", $"payroll/expenses{AtVessel}", "payroll/allotments" })
            await AssertCode(await c.GetAsync($"/api/v1/{path}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await Payroller(services, c, author, PayrollPolicy.ReadPermission, PayrollPolicy.ScalePermission, PayrollPolicy.ScaleApprovePermission);
        // Amounts respect the minor unit of the currency.
        await AssertCode(await Send(c, $"payroll/scales/{Guid.NewGuid()}{AtVessel}", new WageScaleSaveCommand(0, Scale("JPY", basic: "1000.5")), update: true), HttpStatusCode.UnprocessableEntity, FinancePolicy.PrecisionCode);
        // An incomplete draft is kept; it cannot be sent without a part-month basis.
        var id = Guid.NewGuid(); var draft = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}{AtVessel}", new WageScaleSaveCommand(0, Scale(basis: null)), update: true));
        Assert.Contains("pro_rata_basis", draft.Missing); await AssertCode(await PayStep(c, "scales", id, draft.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        draft = await RiskOk<WageScaleDto>(await Send(c, $"payroll/scales/{id}{AtVessel}", new WageScaleSaveCommand(draft.Version, Scale()), update: true));
        var sent = await RiskOk<WageScaleDto>(await PayStep(c, "scales", id, draft.Version, "SUBMIT")); Assert.Equal(PayrollPolicy.Submitted, sent.State);
        // The writer holds the approve right and is still refused; so is another account of the same person. The other account holds the active link
        // (the writer's link is the earlier, ended one): an account without an active link would be refused as unlinked before the person check.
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
            await LinkSeafarer(person, seafarer);
            // The seafarer chooses an allotment; the payroll office confirms it. Nobody confirms an allotment of his own pay.
            await Payroller(services, c, seafarer);
            var allotmentId = Guid.NewGuid();
            var requested = await RiskOk<AllotmentDto>(await Send(c, "me/allotments", new AllotmentRequestCommand(allotmentId, new("FICTIONAL Beneficiary", "SPOUSE", "FICTIONAL-REF-1", "300", "USD", first, null))));
            Assert.Equal(PayrollPolicy.Requested, requested.State);
            await Payroller(services, c, seafarer, PayrollPolicy.ReadPermission, PayrollPolicy.AllotmentPermission);
            await AssertCode(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "CONFIRM", null)), HttpStatusCode.Forbidden, "separation_of_duties");
            // QA NP-14: an account without an approved HR link (for instance a second, unlinked account of the seafarer) decides nothing.
            await Payroller(services, c, Guid.NewGuid(), PayrollPolicy.ReadPermission, PayrollPolicy.AllotmentPermission);
            Assert.Equal("person_link_required_to_decide", (await c.GetFromJsonAsync<AllotmentsDto>("/api/v1/payroll/allotments", Ct))!.Items.Single(x => x.Id == allotmentId).ConfirmRefusal);
            await AssertCode(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "CONFIRM", null)), HttpStatusCode.Conflict, "person_link_required_to_decide");
            await Payroller(services, c, office, PayrollPolicy.ReadPermission, PayrollPolicy.AllotmentPermission);
            await AssertCode(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "DECLINE", null)), HttpStatusCode.UnprocessableEntity, "reason_required");
            Assert.Equal(PayrollPolicy.Active, (await RiskOk<AllotmentDto>(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "CONFIRM", null)))).State);

            // A crew expense with a private receipt uploaded for it, approved by another person.
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.ExpensePermission, PayrollPolicy.ExpenseApprovePermission, PayrollPolicy.StatementPermission);
            var claimId = Guid.NewGuid(); var spent = first.AddDays(3);
            await AssertCode(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(0, new(person, spent, "TRAVEL", "FICTIONAL taxi", "22.5", "USD", [Guid.NewGuid()])), update: true),
                HttpStatusCode.UnprocessableEntity, "receipt_unavailable");
            var claim = await RiskOk<ExpenseClaimDto>(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(0, new(person, spent, "TRAVEL", "FICTIONAL taxi", "22.5", "USD", [])), update: true));
            await AssertCode(await PayStep(c, "expenses", claimId, claim.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "receipt_required");
            var staged = await Receipt(c, claimId);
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
            // QA NP-14: the current month is not paid in advance; while aboard its days are not known until it ends.
            if (UtcToday.Day < DateTime.DaysInMonth(UtcToday.Year, UtcToday.Month))
            {
                var current = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{Guid.NewGuid()}{AtVessel}", new PayrollStatementSaveCommand(0, new(person, UtcToday.Year, UtcToday.Month, null, [], [])), update: true));
                Assert.Contains(PayrollPolicy.PeriodNotEnded, current.Unknown); Assert.Null(current.DaysOnBoard); Assert.Null(current.Gross);
                await AssertCode(await PayStep(c, "statements", current.Id, current.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "statement_unknown");
            }
            // QA NP-14: the seafarer takes no step on his own account, whatever payroll right he holds.
            await Payroller(services, c, seafarer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementPermission, PayrollPolicy.StatementApprovePermission);
            await AssertCode(await PayStep(c, "statements", id, saved.Version, "SUBMIT"), HttpStatusCode.Forbidden, "separation_of_duties");
            await AssertCode(await PayStep(c, "statements", id, saved.Version, "WITHDRAW", BuyWhy), HttpStatusCode.Forbidden, "separation_of_duties");
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementPermission, PayrollPolicy.StatementApprovePermission);
            var sent = await RiskOk<PayrollStatementDto>(await PayStep(c, "statements", id, saved.Version, "SUBMIT"));
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
            // Nobody approves, returns or rejects his or her own pay.
            await Payroller(services, c, seafarer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementApprovePermission);
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "RETURN", BuyWhy), HttpStatusCode.Forbidden, "separation_of_duties");
            await AssertCode(await PayStep(c, "statements", id, sent.Version, "REJECT", BuyWhy), HttpStatusCode.Forbidden, "separation_of_duties");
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

            // QA NP-14: withdrawing the approved account releases the claim it settled (audited), and a later account of the month settles it.
            await Payroller(services, c, approver, PayrollPolicy.ReadPermission, PayrollPolicy.StatementApprovePermission, PayrollPolicy.ExpenseApprovePermission);
            Assert.Equal(PayrollPolicy.Withdrawn, (await RiskOk<PayrollStatementDto>(await PayStep(c, "statements", id, approved.Version, "WITHDRAW", BuyWhy))).State);
            var released = (await c.GetFromJsonAsync<ExpenseClaimDto>($"/api/v1/payroll/expenses/{claimId}{AtVessel}", Ct))!;
            Assert.Equal((PayrollPolicy.Approved, (Guid?)null), (released.State, released.SettledStatementId)); Assert.Contains(released.History, e => e.Action == "RELEASE");
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementPermission);
            var again = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{Guid.NewGuid()}{AtVessel}", new PayrollStatementSaveCommand(0, new(person, year, month, null, [], [claimId])), update: true));
            Assert.Contains(again.Lines, l => l.Kind == PayrollPolicy.Expense && l.ExpenseClaimId == claimId);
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
        // QA NP-14: days the product cannot count are unknown, never 0.
        Assert.Contains(PayrollPolicy.NoPolicy, saved.Unknown); Assert.Null(saved.DaysOnBoard);
        Assert.Equal("statement_unknown", saved.Steps.Single(s => s.Action == "SUBMIT").Refusal);
        await AssertCode(await PayStep(c, "statements", id, saved.Version, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "statement_unknown");
        // A month that has not started is kept as a draft with its reason, never as zero days.
        var future = UtcToday.AddMonths(2);
        var early = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{Guid.NewGuid()}{AtVessel}", new PayrollStatementSaveCommand(0, new(person, future.Year, future.Month, null, [], [])), update: true));
        Assert.Contains(PayrollPolicy.PeriodOpen, early.Unknown); Assert.Null(early.Net);
        // A stale expected version is refused.
        await AssertCode(await Send(c, $"payroll/statements/{id}{AtVessel}", new PayrollStatementSaveCommand(saved.Version + 1, new(person, year, month, null, [], [])), update: true), HttpStatusCode.Conflict, "version_conflict");
    }

    [Fact]
    [Trait("Requirement", "NP-14")]
    public async Task An_expense_receipt_is_a_private_file_of_its_claim_that_only_payroll_rights_open()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-payroll-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var peer = new ScanPeer("stream: OK\0", repeat: true); await using var host = PayrollHost(root, peer.Port); using var c = Client(host); var services = host.Services;
            var person = await Seafarer(); var (_, _, first) = LastMonth; Guid preparer = Guid.NewGuid(), clerk = Guid.NewGuid(); await OnePerson(preparer); await OnePerson(clerk);
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.ExpensePermission);
            ExpenseClaimContent Claim(params Guid[] receipts) => new(person, first.AddDays(2), "MEDICAL", "FICTIONAL clinic visit", "40", "USD", receipts);
            Guid claimId = Guid.NewGuid(), otherId = Guid.NewGuid();
            var claim = await RiskOk<ExpenseClaimDto>(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(0, Claim()), update: true));
            var other = await RiskOk<ExpenseClaimDto>(await Send(c, $"payroll/expenses/{otherId}{AtVessel}", new ExpenseClaimSaveCommand(0, Claim()), update: true));
            // A receipt is staged under its claim with a fixed transport name; any other name is refused.
            await AssertCode(await Send(c, ReceiptsOf(claimId), new { name = "clinic-invoice.png", mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Png)) }),
                HttpStatusCode.BadRequest, "invalid_file_metadata");
            var receipt = await Receipt(c, claimId); var foreign = await Receipt(c, otherId);
            Assert.Single((await c.GetFromJsonAsync<FileListDto>($"/api/v1/{ReceiptsOf(claimId)}", Ct))!.Items, f => f.Id == receipt.Id);
            // Only a receipt uploaded for this claim is attached: another claim's receipt and an ordinary vessel file are unavailable.
            await AssertCode(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(claim.Version, Claim(foreign.Id)), update: true), HttpStatusCode.UnprocessableEntity, "receipt_unavailable");
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.ExpensePermission, "file.read", "file.write");
            var vesselFile = await StagePng(c); using (var put = await PutPng(c, vesselFile.Id)) Assert.Equal(HttpStatusCode.OK, put.StatusCode);
            await AssertCode(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(claim.Version, Claim(vesselFile.Id)), update: true), HttpStatusCode.UnprocessableEntity, "receipt_unavailable");
            // The ordinary vessel file routes never show a receipt, even to a holder of payroll rights.
            Assert.DoesNotContain((await c.GetFromJsonAsync<FileListDto>($"/api/v1/vessels/{SeedVessel.Id}/files", Ct))!.Items, f => f.Id == receipt.Id);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/vessels/{SeedVessel.Id}/files/{receipt.Id}", Ct)).StatusCode);
            claim = await RiskOk<ExpenseClaimDto>(await Send(c, $"payroll/expenses/{claimId}{AtVessel}", new ExpenseClaimSaveCommand(claim.Version, Claim(receipt.Id)), update: true));
            Assert.Equal([receipt.Id], claim.ReceiptFileIds);
            // A payroll reader opens the receipt with a one-time capability.
            using (var access = await c.PostAsync($"/api/v1/{ReceiptsOf(claimId)}/{receipt.Id}/access", null, Ct))
            {
                Assert.Equal(HttpStatusCode.OK, access.StatusCode); var token = (await access.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("token").GetString()!;
                using var download = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/{ReceiptsOf(claimId)}/{receipt.Id}/bytes"); download.Headers.Add("X-File-Capability", token);
                using var bytes = await c.SendAsync(download, Ct); Assert.Equal(HttpStatusCode.OK, bytes.StatusCode); Assert.Equal(Png, await bytes.Content.ReadAsByteArrayAsync(Ct));
            }
            // An account with file rights but no payroll right opens nothing: not the receipt route, not the vessel file route.
            await Payroller(services, c, clerk, "file.read", "file.write");
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync($"/api/v1/{ReceiptsOf(claimId)}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync($"/api/v1/{ReceiptsOf(claimId)}/{receipt.Id}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.PostAsync($"/api/v1/{ReceiptsOf(claimId)}/{receipt.Id}/access", null, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/vessels/{SeedVessel.Id}/files/{receipt.Id}", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await c.PostAsync($"/api/v1/vessels/{SeedVessel.Id}/files/{receipt.Id}/access", null, Ct)).StatusCode);
            // A reader of payroll data without the expense write right cannot stage a receipt; a submitted claim takes no new receipt.
            await Payroller(services, c, clerk, PayrollPolicy.ReadPermission);
            await AssertCode(await Send(c, ReceiptsOf(claimId), new { name = "receipt.png", mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Png)) }), HttpStatusCode.Forbidden, "permission_denied");
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.ExpensePermission);
            claim = await RiskOk<ExpenseClaimDto>(await PayStep(c, "expenses", claimId, claim.Version, "SUBMIT"));
            await AssertCode(await Send(c, ReceiptsOf(claimId), new { name = "receipt.png", mime = "image/png", length = Png.Length, checksum = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Png)) }), HttpStatusCode.Conflict, "invalid_state");
            await using var db = Db();
            var stage = await db.FileStages.AsNoTracking().SingleAsync(f => f.Id == receipt.Id, Ct);
            Assert.Equal((claimId, person, PayrollPolicy.ReceiptKind), (stage.ExpenseClaimId, stage.PersonId, stage.PersonalKind));
            Assert.Equal(other.Id, (await db.FileStages.AsNoTracking().SingleAsync(f => f.Id == foreign.Id, Ct)).ExpenseClaimId);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    [Trait("Requirement", "NP-14")]
    public async Task An_allotment_is_deducted_once_a_month_when_the_seafarer_served_on_two_vessels()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-payroll-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var peer = new ScanPeer("stream: OK\0", repeat: true); await using var host = PayrollHost(root, peer.Port); using var c = Client(host); var services = host.Services;
            var otherVessel = seed.Vessels.First(v => v.TenantId == SeedVessel.TenantId && v.Id != SeedVessel.Id).Id; var atOther = "?vesselId=" + otherVessel.ToString("D");
            await ApprovedVesselScale(services, c); await ApprovedVesselScale(services, c, otherVessel); var (year, month, first) = LastMonth;
            // A person serves on one vessel at a time (crew."Assignments" EX_Assignment_PersonPeriod): first the other vessel (days 1-10), then the seed vessel from day 11.
            var person = await Seafarer(onboardFrom: first.AddDays(10)); Guid seafarer = Guid.NewGuid(), office = Guid.NewGuid(), preparer = Guid.NewGuid(); await OnePerson(office); await OnePerson(preparer);
            await LinkSeafarer(person, seafarer);
            await using (var db = Db())
            {
                // The same seafarer also served on another vessel last month, before joining the seed vessel.
                var position = new CrewPosition { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), VesselId = otherVessel, Code = "PAY-" + Guid.NewGuid().ToString("N")[..8], Rank = PayRank, Provenance = "SyntheticUnverified" };
                db.CrewPositions.Add(position); await db.SaveChangesAsync(Ct);
                var duty = new CrewAssignment { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), VesselId = otherVessel, PersonId = person, PositionId = position.Id, From = first, To = first.AddDays(9), Status = PayOnboard, Provenance = "UserDeclaredUnverified" };
                db.CrewAssignments.Add(duty); db.CrewAssignmentRevisions.Add(duty.Snapshot(DateTimeOffset.UtcNow)); await db.SaveChangesAsync(Ct);
            }
            await Payroller(services, c, seafarer);
            var allotmentId = Guid.NewGuid();
            var requested = await RiskOk<AllotmentDto>(await Send(c, "me/allotments", new AllotmentRequestCommand(allotmentId, new("FICTIONAL Beneficiary", "PARENT", "FICTIONAL-REF-2", "200", "USD", first, null))));
            await Payroller(services, c, office, PayrollPolicy.ReadPermission, PayrollPolicy.AllotmentPermission);
            await RiskOk<AllotmentDto>(await Send(c, $"payroll/allotments/{allotmentId}/decision", new AllotmentDecisionCommand(requested.Version, "CONFIRM", null)));
            await Payroller(services, c, preparer, PayrollPolicy.ReadPermission, PayrollPolicy.StatementPermission);
            // The first account of the month carries the allotment; the account on the other vessel leaves it out.
            var a = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{Guid.NewGuid()}{AtVessel}", new PayrollStatementSaveCommand(0, new(person, year, month, null, [], [])), update: true));
            Assert.Contains(a.Lines, l => l.AllotmentId == allotmentId); Assert.Equal("200", a.Deductions);
            var bId = Guid.NewGuid();
            var b = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{bId}{atOther}", new PayrollStatementSaveCommand(0, new(person, year, month, null, [], [])), update: true));
            Assert.DoesNotContain(b.Lines, l => l.AllotmentId != null); Assert.Equal("0", b.Deductions);
            // The first account is withdrawn: the other one's basis changed, and saved again it takes the allotment over.
            Assert.Equal(PayrollPolicy.Withdrawn, (await RiskOk<PayrollStatementDto>(await PayStep(c, "statements", a.Id, a.Version, "WITHDRAW", BuyWhy))).State);
            await AssertCode(await Send(c, $"payroll/statements/{bId}/steps{atOther}", new PayrollStepCommand(b.Version, "SUBMIT", null)), HttpStatusCode.Conflict, "statement_stale");
            b = await RiskOk<PayrollStatementDto>(await Send(c, $"payroll/statements/{bId}{atOther}", new PayrollStatementSaveCommand(b.Version, new(person, year, month, null, [], [])), update: true));
            Assert.Contains(b.Lines, l => l.AllotmentId == allotmentId); Assert.Equal("200", b.Deductions);
        }
        finally { Directory.Delete(root, true); }
    }
}
