using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDEN-20261225 (06-HR-FIN-03/04): a correction request is answered by a linked PERSON only; the person-label read refuses an account without a
// trusted membership instead of failing. FICTIONAL people (synthetic accounts and crew records) only. AUTHORED / NOT RUN locally.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task A_correction_request_is_not_answered_by_an_account_without_a_person()
    {
        await using var host = OfficerHost(); using var c = Client(host); var full = host.Services.GetRequiredService<FederationSettings>().Memberships[0];
        var today = DateOnly.FromDateTime(DateTime.UtcNow); Guid holder = Guid.NewGuid(), unlinked = Guid.NewGuid(), reviewer = Guid.NewGuid();
        var (holderPin, _) = await RecordCrew(host.Services, c, today.AddDays(-30), today.AddDays(90)); await RecordLink(holderPin, holder);
        var (reviewerPin, _) = await RecordCrew(host.Services, c, today.AddDays(-30), today.AddDays(90)); await RecordLink(reviewerPin, reviewer);
        await SelfActor(host.Services, c, full, holder);
        var request = await RiskOk<SelfCorrectionRequestDto>(await Send(c, "me/correction-requests", new CrewCorrectionRequestCreateCommand(Guid.NewGuid(), "EMAIL", "FICTIONAL new address")));
        // An HR account that is linked to nobody (it could be a second account of the holder) neither sees an answer nor gives one.
        await SelfActor(host.Services, c, full, unlinked, SelfHr); var asked = Assert.Single((await SelfQueue(c)).Requests, r => r.Id == request.Id); Assert.False(asked.CanDecide);
        await AssertCode(await Send(c, $"crew-self-service/correction-requests/{request.Id}/decision", new CrewCorrectionRequestDecideCommand(asked.Version, "DONE", SelfWhy)), (HttpStatusCode)422, "reviewer_person_required");
        // A linked HR person answers.
        await SelfActor(host.Services, c, full, reviewer, SelfHr);
        var done = await RiskOk<SelfServiceReviewRequestDto>(await Send(c, $"crew-self-service/correction-requests/{request.Id}/decision", new CrewCorrectionRequestDecideCommand(asked.Version, "DONE", SelfWhy)));
        Assert.Equal(CrewSelfServicePolicy.Done, done.State);
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDEN-20261225")]
    public async Task Person_labels_never_fail_for_an_account_without_a_membership()
    {
        await using var host = OfficerHost(); using var c = Client(host); var full = host.Services.GetRequiredService<FederationSettings>().Memberships[0];
        await SelfActor(host.Services, c, full, Guid.NewGuid());
        using var response = await c.GetAsync("/api/v1/people/accounts?id=" + Guid.NewGuid().ToString("D"), Ct);
        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        if (response.StatusCode == HttpStatusCode.OK)
            Assert.All((await response.Content.ReadFromJsonAsync<AccountPersonLabelListDto>(Ct))!.Items, x => Assert.Equal(AccountPersonLabels.Restricted, x.NameState));
        else Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
