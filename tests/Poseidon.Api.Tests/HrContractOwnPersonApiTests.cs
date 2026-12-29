using System.Net;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDEN-20261225 (06-HR-FIN-02): the own employment contract (it feeds the monthly pay account) is neither checked, activated nor ended by its own
// person, also not through another account that was ever linked to that person. Fictional companies and people only. AUTHORED / NOT RUN locally.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task Hr_contract_of_the_own_person_is_never_checked_or_activated_by_that_person()
    {
        await using var authorHost = HrHost(extra: HrContracts); await using var approverHost = HrHost(approver: true, extra: HrContracts); await using var thirdHost = HrHost(extra: HrContracts, second: true);
        using var author = Client(authorHost); using var approver = Client(approverHost); using var third = Client(thirdHost); await Token(author); await Token(approver); await Token(third);
        var (company, employment, person) = await HrActiveEmployment(author, approver); var type = await HrActiveContractType(author, approver, company);
        var row = await HrJson(await HrSend(author, "hr/contracts", HrContractBody(employment, type, -100, 100, "REG-1"))); var path = $"contracts/{row.GetProperty("id").GetGuid()}";
        row = await HrStep(author, path + "/status", row, "Submit");
        // The approver's account was once linked to the contract's person (an approved, ended link counts): it is the own contract.
        await using (var db = Db())
        {
            var now = DateTimeOffset.UtcNow;
            db.HrPersonAccounts.Add(new() { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = company, AccountId = HrApprover, State = "Ended",
                Authors = [HrPrecondition], CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-2), ApprovedBy = "synthetic-approver", ApprovedAt = now.AddDays(-2), EndedBy = "synthetic-approver", EndedAt = now.AddDays(-1) });
            await db.SaveChangesAsync(Ct);
        }
        Assert.Empty(HrActions(await HrGet(approver, "hr/" + path)));
        Assert.Equal("separation_of_duties", await HrStepRefused(approver, path + "/evidence", row, "VerifyEvidence", HttpStatusCode.Forbidden));
        row = await HrStep(third, path + "/evidence", row, "VerifyEvidence");
        Assert.Equal("separation_of_duties", await HrStepRefused(approver, path + "/decision", row, "Activate", HttpStatusCode.Forbidden));
        Assert.Equal("separation_of_duties", await HrStepRefused(approver, path + "/decision", row, "Reject", HttpStatusCode.Forbidden, "Other"));
        Assert.Equal("Active", (await HrStep(third, path + "/decision", row, "Activate")).GetProperty("state").GetString());
    }
}
