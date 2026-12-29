using System.Net;
using System.Text.Json;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDEN-20261225 (06b): the second-person check of a training completion and the decision of a qualification review are taken by another PERSON:
// never by an account that was ever linked to the person concerned (approved link, ended ones too). Synthetic people and FICTIONAL content only.
// AUTHORED / NOT RUN locally (central gate runs it).
public sealed partial class DirectoryWorkspaceTests
{
    // A synthetic person with an employment, and the given account linked to it through an approved, ended HR link.
    private async Task<Guid> SecPersonOnceLinkedTo(Guid account)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid();
        db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" });
        var job = new Employment { TenantId = tenant, Id = Guid.NewGuid(), PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SEC-" + Guid.NewGuid().ToString("N")[..8], EmploymentType = "Employee",
            StartAt = now.AddMonths(-3), CreatedBy = "synthetic-test", CreatedAt = now };
        db.Employments.Add(job); await db.SaveChangesAsync(Ct);
        db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = job.Id, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = "Ended",
            Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-2), ApprovedBy = "synthetic-approver", ApprovedAt = now.AddDays(-2), EndedBy = "synthetic-approver", EndedAt = now.AddDays(-1) });
        await db.SaveChangesAsync(Ct);
        return person;
    }
    private static string[] SecActions(JsonElement row) => [.. row.GetProperty("allowedActions").EnumerateArray().Select(x => x.GetString()!)];

    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task Own_training_completion_and_own_qualification_review_are_never_decided_by_the_own_person()
    {
        await using var authorHost = HrHost(extra: HrTalent); await using var approverHost = HrHost(approver: true, extra: HrTalent); await using var thirdHost = HrHost(second: true, extra: HrTalent);
        using var author = await HrTalentClient(authorHost); using var approver = await HrTalentClient(approverHost); using var third = await HrTalentClient(thirdHost);
        var personId = await SecPersonOnceLinkedTo(HrApprover); var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Training: a colleague records the completion; the approver (once linked to the person) neither sees nor uses Verify.
        var item = await HrJson(await HrSend(author, "hr/training-plan", new { personId, vesselId = (Guid?)null, requirementId = (Guid?)null, requirementCode = "FIC-BST",
            title = "FICTIONAL basic safety refresher", dueDate = today.AddDays(10), plannedDate = (DateOnly?)null, provider = (string?)null }));
        var id = item.GetProperty("id").GetGuid();
        var completed = await HrJson(await HrSend(author, $"hr/training-plan/{id}/completion", new { expectedVersion = HrVersion(item), action = "Complete", completedOn = today, reason = (string?)null }));
        var verify = new { expectedVersion = HrVersion(completed), action = "Verify", completedOn = (DateOnly?)null, reason = (string?)null };
        var seen = (await HrGet(approver, $"hr/training-plan?personId={personId}")).GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == id);
        Assert.DoesNotContain("Verify", SecActions(seen));
        Assert.Equal("separation_of_duties", await HrRefused(approver, $"training-plan/{id}/verification", verify, HttpStatusCode.Forbidden));
        var verified = await HrJson(await HrSend(third, $"hr/training-plan/{id}/verification", verify));
        Assert.Equal("Verified", verified.GetProperty("verificationState").GetString());

        // Qualification review about the same person: the approver does not decide it; another person does.
        var review = await HrJson(await HrSend(author, "hr/qualification-reviews", new { personId, vesselId = (Guid?)null, positionDefinitionId = (Guid?)null, subject = "FICTIONAL second officer suitability" }));
        var reviewId = review.GetProperty("id").GetGuid();
        object Decision(JsonElement row) => new { expectedVersion = HrVersion(row), decision = "Accepted", reason = "FICTIONAL reviewer note", evidenceRefs = new[] { "FIC-DOC-1" } };
        var listed = (await HrGet(approver, $"hr/qualification-reviews?personId={personId}")).GetProperty("items").EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == reviewId);
        Assert.Empty(SecActions(listed));
        Assert.Equal("separation_of_duties", await HrRefused(approver, $"qualification-reviews/{reviewId}/decision", Decision(review), HttpStatusCode.Forbidden));
        Assert.Equal("Accepted", (await HrJson(await HrSend(third, $"hr/qualification-reviews/{reviewId}/decision", Decision(review)))).GetProperty("state").GetString());
    }
}
