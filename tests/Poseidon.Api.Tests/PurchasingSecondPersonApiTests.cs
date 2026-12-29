using System.Net;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDEN-20261225 (06-HR-FIN-01): a purchasing decision is taken by another PERSON, not only by another account. Two sign-in accounts linked to one
// synthetic person (approved HR links; the second one ended) are one person: the second account neither approves the first one's requisition nor the
// approval limits it wrote. Synthetic people and FICTIONAL content only. AUTHORED / NOT RUN locally (central gate runs it).
public sealed partial class DirectoryWorkspaceTests
{
    // Both accounts are linked to one new synthetic person through approved HR links; the first link is active, the second ended (ended links count).
    private async Task SecTwoAccountsOnePerson(Guid first, Guid second)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid();
        db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" });
        var job = new Employment { TenantId = tenant, Id = Guid.NewGuid(), PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SEC-" + Guid.NewGuid().ToString("N")[..8], EmploymentType = "Employee",
            StartAt = now.AddMonths(-3), CreatedBy = "synthetic-test", CreatedAt = now };
        db.Employments.Add(job); await db.SaveChangesAsync(Ct);
        foreach (var (account, active) in new[] { (first, true), (second, false) })
            db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = active ? "Active" : "Ended",
                Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now, EndedBy = active ? null : "synthetic-approver", EndedAt = active ? null : now });
        await db.SaveChangesAsync(Ct);
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task A_second_account_of_the_requester_does_not_approve_the_requisition()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; Guid asker = Guid.NewGuid(), twin = Guid.NewGuid(), head = Guid.NewGuid();
        await SecTwoAccountsOnePerson(asker, twin);
        await Buyer(services, c, asker, "purchase.read", "purchase.request"); var id = Guid.NewGuid(); var path = $"purchasing/requisitions/{id}";
        var draft = await RiskOk<RequisitionDto>(await Send(c, path + AtVessel, new RequisitionSaveCommand(0, new("FICTIONAL engine stores", null, [new(null, "FICTIONAL rope", "2", "m", UtcToday.AddDays(10), "ROUTINE", null, null)]), null), update: true));
        var sent = await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(draft.Version, "SUBMIT", null)));
        // The same human under the second account: refused, nothing changes.
        await Buyer(services, c, twin, "purchase.read", "purchase.request.approve");
        await AssertCode(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(sent.Version, "APPROVE", null)), HttpStatusCode.Forbidden, "separation_of_duties");
        await AssertCode(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(sent.Version, "REJECT", BuyWhy)), HttpStatusCode.Forbidden, "separation_of_duties");
        await using (var db = Db()) Assert.Equal(PurchasePolicy.Submitted, (await db.PurchaseRequisitions.AsNoTracking().SingleAsync(r => r.Id == id, Ct)).State);
        // Another person approves.
        await Buyer(services, c, head, "purchase.read", "purchase.request.approve");
        var approved = await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(sent.Version, "APPROVE", null)));
        Assert.Equal(("APPROVED", head), (approved.State, approved.ApprovedBy!.Value));
    }
}
