using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDENING 25.12.2026 (05-safety-authz, G3-F1): a risk decision is a vessel EDIT action. An approver whose grant only
// reads the vessel is refused at the command and is offered no review; a non-human participant never acknowledges.
// Real host, antiforgery and owned PostgreSQL; synthetic memberships and FICTIONAL content only. AUTHORED; execution DEFERRED to CI.
public sealed partial class DirectoryWorkspaceTests
{
    // Narrows the current membership to a read-only grant of the seed vessel and returns the undo.
    private Action ReadOnlyGrant(IServiceProvider services)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { TenantWideManage = false, TenantWideRead = true, VesselGrants = [new(SeedVessel.Id, false)] };
        return () => settings.Memberships[0] = settings.Memberships[0] with { TenantWideManage = m.TenantWideManage, TenantWideRead = m.TenantWideRead, VesselGrants = m.VesselGrants };
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-G3-F1")]
    public async Task Risk_review_by_a_read_only_vessel_grant_is_refused_and_a_non_human_never_acknowledges()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), approver = Guid.NewGuid();
        var method = await PublishedRiskMethod(c, host.Services, author, approver);
        var content = new RiskAssessmentContent("FICTIONAL hull inspection", "FICTIONAL port maintenance", "MAINTENANCE", "FICTIONAL scope", method.Id,
            [new(Guid.NewGuid(), "Staging", "FICTIONAL fall", ["Injury"], new("L2", "S2", "FICTIONAL rationale"), [new(Guid.NewGuid(), "FICTIONAL harness", "EXISTING", "Bosun", true, ["BAR-1"])], ["BAR-1"],
                new("L1", "S2", "FICTIONAL rationale"))], true, [new(Guid.NewGuid(), "FICTIONAL wind above limit")], [new(author, "PREPARER")]);
        RiskActor(host.Services, author, RiskPermissions); await Token(c);
        var draft = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath(), new RiskAssessmentCreateCommand(Guid.NewGuid(), "FICTIONAL-RA-" + Guid.NewGuid().ToString("N")[..6], content, [])));
        var submitted = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/submit"), new RiskAssessmentSubmitCommand(draft.Version, draft.Hash)));

        // The approver reads the vessel but holds no edit grant: no review offered, the command is refused, nothing is stored.
        RiskActor(host.Services, approver, RiskPermissions); var restore = ReadOnlyGrant(host.Services); await Token(c);
        var seen = await RiskOk<RiskAssessmentDto>(await c.GetAsync("/api/v1/" + RiskPath($"/{draft.Id}"), Ct));
        Assert.False(seen.CanReview);
        await AssertCode(await Send(c, RiskPath($"/{draft.Id}/review"), new RiskAssessmentReviewCommand(submitted.Version, submitted.Hash, "APPROVE", "FICTIONAL read-only approval attempt")),
            HttpStatusCode.Forbidden, "permission_denied");
        await using (var db = Db()) Assert.False(await db.RiskAssessmentDecisions.AnyAsync(d => d.AssessmentId == draft.Id, Ct));

        // Positive control: the same person with an edit grant approves.
        restore(); await Token(c);
        var approved = await RiskOk<RiskAssessmentDto>(await Send(c, RiskPath($"/{draft.Id}/review"), new RiskAssessmentReviewCommand(submitted.Version, submitted.Hash, "APPROVE", "FICTIONAL human review record")));
        Assert.Equal("APPROVED", approved.State);

        // An AI or service membership with the acknowledgement permission never attests for a participant.
        foreach (var kind in new[] { "AI", "Service" })
        {
            RiskActorOfKind(host.Services, author, kind, RiskPermissions); await Token(c);
            await AssertCode(await Send(c, RiskPath($"/{draft.Id}/acknowledgements"), new RiskAssessmentAcknowledgeCommand(approved.Revision, approved.Hash, "ACK")),
                HttpStatusCode.Forbidden, "permission_denied");
        }
        await using (var db = Db()) Assert.False(await db.RiskAssessmentAcknowledgements.AnyAsync(a => a.AssessmentId == draft.Id, Ct));
    }
}
