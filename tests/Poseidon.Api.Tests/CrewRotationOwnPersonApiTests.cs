using System.Net;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDEN-20261225 (06b): a crew rotation plan (sign-on / relief of one person) is never approved by that person: an account that was ever linked to
// the planned person (approved HR link, ended ones too) gets separation_of_duties, also when somebody else prepared the plan. Synthetic people only.
// AUTHORED / NOT RUN locally (central gate runs it).
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task A_rotation_plan_of_the_own_person_is_not_approved_by_that_person()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); Guid author = actorId, self = Guid.NewGuid(), other = Guid.NewGuid(), person = Guid.NewGuid(), current = Guid.NewGuid();
        async Task As(Guid who) { CrewPlanningActor(host.Services, who, [.. CrewPlanningAll, CrewRotationPolicy.ApplyPermission]); await Token(client); }
        await using (var arrange = Db())
        {
            var now = DateTimeOffset.UtcNow;
            arrange.Persons.Add(new() { TenantId = SeedVessel.TenantId, Id = person, Provenance = "SyntheticUnverified" }); await arrange.SaveChangesAsync(Ct);
            var duty = new CrewAssignment { TenantId = SeedVessel.TenantId, Id = current, VesselId = Tug.Id, PersonId = person, From = new(2026, 1, 1), To = new(2026, 6, 1), Provenance = "SyntheticUnverified" };
            arrange.CrewAssignments.Add(duty); arrange.CrewAssignmentRevisions.Add(duty.Snapshot(now)); await arrange.SaveChangesAsync(Ct);
            var job = new Employment { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SEC-" + Guid.NewGuid().ToString("N")[..8], EmploymentType = "Employee",
                StartAt = now.AddMonths(-3), CreatedBy = "synthetic-test", CreatedAt = now };
            arrange.Employments.Add(job); await arrange.SaveChangesAsync(Ct);
            // The reviewer "self" was once confirmed as the account of the planned person (approved, ended link).
            arrange.HrPersonAccounts.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = self, State = "Ended",
                Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-2), ApprovedBy = "synthetic-approver", ApprovedAt = now.AddDays(-2), EndedBy = "synthetic-approver", EndedAt = now.AddDays(-1) });
            await arrange.SaveChangesAsync(Ct);
        }
        await As(author); var path = CrewBase + "/rotation-plans";
        var plan = new RotationPlanCommand(Guid.NewGuid(), null, person, current, null, SeedVessel.Id, "TRANSFER", new(2027, 1, 10), new(2027, 1, 10), new(2027, 5, 10), null, null); var item = $"{path}/{plan.Id}";
        var saved = await Accepted(client, path, plan); saved = await Accepted(client, item + "/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        var rule = await OpenRule(client, host.Services, CompanyRulePolicy.CrewHandover); string[] both = [CompanyRulePolicy.Suitability, CompanyRulePolicy.Travel];
        var approval = new RotationApprovalCommand(saved.Version, rule.Id, StepAnswers(rule, "YES"), both, StepReason);

        await As(self);
        Assert.Equal("separation_of_duties", (await Read<RotationPlanDetail>(client, item)).Steps.Single(s => s.Action == "APPROVE").Refusal);
        Assert.Contains("separation_of_duties", await Refused(client, item + "/approval", approval, HttpStatusCode.Forbidden));
        Assert.Contains("separation_of_duties", await Refused(client, item + "/state", new CrewPlanningStateCommand(saved.Version, "RETURN", StepReason), HttpStatusCode.Forbidden));
        await using (var db = Db()) Assert.Equal(CrewRotationPolicy.Submitted, (await db.CrewRotationPlans.AsNoTracking().SingleAsync(p => p.Id == plan.Id, Ct)).State);
        // An independent reviewer is not refused for separation of duties.
        await As(other);
        Assert.NotEqual("separation_of_duties", (await Read<RotationPlanDetail>(client, item)).Steps.Single(s => s.Action == "APPROVE").Refusal);
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task Work_rest_hours_of_the_own_person_are_not_verified_by_that_person()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, CrewPlanningAll); await Token(client);
        var end = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var start = end.AddDays(-1); var path = CrewBase + "/work-rest/ledgers";
        var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, SeedVessel.Id, start, end, [new(start, start.AddHours(10), "WORK", "WATCH"), new(start.AddHours(10), end, "REST")], "FICTIONAL-SHEET");
        var saved = await Accepted(client, path, ledger); saved = await Accepted(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "SUBMIT", null));
        // The verifier "self" was once confirmed as the account of the seafarer whose hours these are (approved, ended link).
        var self = Guid.NewGuid();
        await using (var arrange = Db())
        {
            var now = DateTimeOffset.UtcNow; var person = (await arrange.CrewAssignments.AsNoTracking().SingleAsync(a => a.Id == SeedVessel.Id, Ct)).PersonId;
            var job = new Employment { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SEC-" + Guid.NewGuid().ToString("N")[..8], EmploymentType = "Employee",
                StartAt = now.AddMonths(-3), CreatedBy = "synthetic-test", CreatedAt = now };
            arrange.Employments.Add(job); await arrange.SaveChangesAsync(Ct);
            arrange.HrPersonAccounts.Add(new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = self, State = "Ended",
                Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-2), ApprovedBy = "synthetic-approver", ApprovedAt = now.AddDays(-2), EndedBy = "synthetic-approver", EndedAt = now.AddDays(-1) });
            await arrange.SaveChangesAsync(Ct);
        }
        CrewPlanningActor(host.Services, self, CrewPlanningAll); await Token(client);
        Assert.True((await Read<DutyLedgerView>(client, $"{path}/{ledger.Id}")).PreparedByYou);
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "VERIFY", null), HttpStatusCode.Forbidden));
        Assert.Contains("separation_of_duties", await Refused(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "RETURN", "FICTIONAL reason"), HttpStatusCode.Forbidden));
        // Somebody else verifies.
        CrewPlanningActor(host.Services, Guid.NewGuid(), CrewPlanningAll); await Token(client);
        await Accepted(client, $"{path}/{ledger.Id}/state", new CrewPlanningStateCommand(saved.Version, "VERIFY", null));
    }
}
