using System.Net;
using System.Net.Http.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UAT3 B-03 (UAT-PTW-07 / GAP-V6-PTW-01) and UAT4-SIMOPS-01/02: overlapping permits of one vessel (SIMOPS, 50.01 Rev3 paragraphs 175-177, 831-838,
// N21, N29, SIM-01). Real host, antiforgery and owned PostgreSQL; FICTIONAL content only. The product never decides that two jobs may run together:
// a SIMOPS review record is prepared, submitted with the overlap set frozen by the server, and decided by an independent coordinator with the
// hse.simops.review.<decision> right; any change of the set makes the approval REVIEW_REQUIRED, and a revision never copies it.
public sealed partial class DirectoryWorkspaceTests
{
    private const string SimopsWhy = "FICTIONAL SIMOPS review record";
    private static readonly string[] SimopsPrepare = [SimopsReviewPolicy.CreatePermission, SimopsReviewPolicy.UpdatePermission, SimopsReviewPolicy.SubmitPermission,
        SimopsReviewPolicy.RevisePermission, SimopsReviewPolicy.WithdrawPermission];
    private string SimopsPath(string suffix = "") => "hse/simops-reviews" + suffix + "?vesselId=" + SeedVessel.Id;

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public async Task An_overlapping_permit_needs_an_approved_simops_review_of_an_independent_coordinator()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid(); var approver = Guid.NewGuid(); var coordinator = Guid.NewGuid();
        var (risk, _) = await ApprovedRisk(c, host.Services, Guid.NewGuid(), Guid.NewGuid());
        await OpenRule(c, host.Services, CompanyRulePolicy.PtwWorkTypes);
        var pump = Guid.NewGuid();
        await using (var db = Db()) { db.Assets.Add(new() { TenantId = db.TenantId, Id = pump, VesselId = SeedVessel.Id, Level = "Equipment", Code = "FICTIONAL-PUMP-2", Name = "FICTIONAL pump 2" }); await db.SaveChangesAsync(Ct); }
        async Task As(Guid actor, params string[] permissions) { HseActor(host.Services, actor, [.. RiskPermissions, .. permissions]); await Token(c); }
        Task AsAuthor() => As(author, [.. PtwPermissions, .. SimopsPrepare, "equipment.read"]);
        Task<HttpResponseMessage> Step(PermitDto p, string action, string? reason = null) => Send(c, PtwPath($"/{p.Id}/steps"), new PermitStepCommand(p.Version, p.Hash, action, reason, null));
        async Task<PermitDto> Read(Guid id) => (await c.GetFromJsonAsync<PermitDto>($"/api/v1/hse/permits/{id}?vesselId={SeedVessel.Id}", Ct))!;
        var now = DateTimeOffset.UtcNow;
        PermitContent Job(string? location, DateTimeOffset from, DateTimeOffset to, Guid[]? equipment = null) => new("HOT_WORK", "FICTIONAL job", location, null, "FICTIONAL scope", from, to, risk.Id,
            [new(author, "PERFORMER"), new(author, "SUPERVISOR")], "NO", "NO", [new(Guid.NewGuid(), "FICTIONAL hazard", null, [new(Guid.NewGuid(), "FICTIONAL control", true, "YES")])], equipment);
        async Task<PermitDto> Submitted(PermitContent content)
        {
            await AsAuthor();
            var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-SIM-" + Guid.NewGuid().ToString("N")[..6], content)));
            return await RiskOk<PermitDto>(await Step(draft, "SUBMIT"));
        }

        // A: alone on the vessel, the SIMOPS row is OK and the permit is issued.
        var a = await Submitted(Job("FICTIONAL engine room", now.AddMinutes(-30), now.AddHours(6), [pump]));
        Assert.Equal("OK", a.Gate.Single(g => g.Key == "simops").State);
        Assert.Equal("FICTIONAL-PUMP-2", Assert.Single(a.Equipment).Code);
        await As(approver, PtwDecisionPermissions);
        Assert.Equal("ISSUED", (await RiskOk<PermitDto>(await Step(await Read(a.Id), "APPROVE", SimopsWhy))).State);

        // B: same place and the same equipment register reference, overlapping window. The exact reference is named first; the gate stays UNKNOWN.
        var b = await Submitted(Job(" fictional ENGINE room", now.AddHours(1), now.AddHours(3), [pump]));
        await As(approver, PtwDecisionPermissions);
        var seen = await Read(b.Id);
        Assert.Equal(["simops_review_required"], seen.Gate.Single(g => g.Key == "simops").Reasons);
        Assert.Equal(["SAME_EQUIPMENT_REF", "SAME_LOCATION"], Assert.Single(seen.Simops.Conflicts).Matches);
        // The permit approval right alone neither opens nor decides a SIMOPS review (UAT4: separate right).
        Assert.Null(seen.Simops.Review); Assert.False(seen.Simops.CanCreate);
        await AssertCode(await Send(c, SimopsPath(), new SimopsReviewCreateCommand(Guid.NewGuid(), b.Id, SimopsReviewContent.Empty)), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await Step(seen, "APPROVE", SimopsWhy), HttpStatusCode.UnprocessableEntity, "permit_prerequisites_open");

        // The preparer opens a draft; an incomplete draft cannot be submitted (POL-DEFAULT-01).
        await AsAuthor();
        var opened = await RiskOk<PermitDto>(await Send(c, SimopsPath(), new SimopsReviewCreateCommand(Guid.NewGuid(), b.Id, SimopsReviewContent.Empty)));
        var review = opened.Simops.Review!;
        Assert.Equal(("DRAFT", "NOT_APPROVED", false), (review.State, review.Use, review.MembershipFrozen));
        Assert.Equal(["simops_coordinator", "simops_communication", "simops_controls", "simops_measures"], review.Missing);
        await AssertCode(await Send(c, SimopsPath(), new SimopsReviewCreateCommand(Guid.NewGuid(), b.Id, SimopsReviewContent.Empty)), HttpStatusCode.Conflict, "simops_review_exists");
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/submit"), new SimopsReviewSubmitCommand(review.Version, review.ContentHash, SimopsWhy)),
            HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        var content = new SimopsReviewContent("FICTIONAL chief officer", "FICTIONAL UHF channel 3", "FICTIONAL stop both jobs on any alarm", [new(a.Id, "FICTIONAL barrier between sites")]);
        var filled = (await RiskOk<PermitDto>(await Send(c, SimopsPath($"/{review.Id}/draft"), new SimopsReviewUpdateCommand(review.Version, content), update: true))).Simops.Review!;
        Assert.Empty(filled.Missing); Assert.Contains("SUBMIT", filled.Actions);
        var submitted = (await RiskOk<PermitDto>(await Send(c, SimopsPath($"/{review.Id}/submit"), new SimopsReviewSubmitCommand(filled.Version, filled.ContentHash, SimopsWhy)))).Simops.Review!;
        Assert.Equal("IN_REVIEW", submitted.State); Assert.True(submitted.MembershipFrozen); Assert.Equal(a.Id, Assert.Single(submitted.Participants).PermitId);
        Assert.Equal(seen.Simops.Hash, submitted.MembershipHash);

        // Four eyes: the preparer, who also works under both permits, never decides.
        await As(author, [.. PtwPermissions, .. SimopsReviewPolicy.DecisionPermissions]);
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/review"), new SimopsReviewDecisionCommand(submitted.Version, "APPROVE", submitted.ContentHash, SimopsWhy)),
            HttpStatusCode.Forbidden, "separation_of_duties");
        // A coordinator with the approve right only cannot return it; an unknown decision is a bad request; a changed content hash is a conflict.
        await As(coordinator, PermitToWorkPolicy.ReadPermission, SimopsReviewPolicy.ApprovePermission);
        var shown = (await Read(b.Id)).Simops.Review!;
        Assert.Equal("OK", shown.Independence); Assert.Equal(["APPROVE"], shown.Actions);
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/review"), new SimopsReviewDecisionCommand(shown.Version, "RETURN", shown.ContentHash, SimopsWhy)), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/review"), new SimopsReviewDecisionCommand(shown.Version, "ACCEPT", shown.ContentHash, SimopsWhy)), HttpStatusCode.BadRequest, "invalid_request");
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/review"), new SimopsReviewDecisionCommand(shown.Version, "APPROVE", new string('0', 64), SimopsWhy)), HttpStatusCode.Conflict, "version_conflict");
        var approved = await RiskOk<PermitDto>(await Send(c, SimopsPath($"/{review.Id}/review"), new SimopsReviewDecisionCommand(shown.Version, "APPROVE", shown.ContentHash, SimopsWhy)));
        Assert.True(approved.Simops.Reviewed);
        Assert.Equal(("APPROVED", "CURRENT", true, "APPROVE"), (approved.Simops.Review!.State, approved.Simops.Review.Use, approved.Simops.Review.DecidedByYou, approved.Simops.Review.Decision));
        Assert.Equal(["simops_reviewed"], approved.Gate.Single(g => g.Key == "simops").Reasons);
        Assert.Equal(["CREATE", "EDIT", "SUBMIT", "APPROVE"], approved.Simops.Review.Events.OrderBy(e => e.Revision).Select(e => e.Action));
        Assert.All(approved.Simops.Review.Events.Where(e => e.Action is "SUBMIT" or "APPROVE"), e => Assert.Equal(SimopsWhy, e.Reason));

        await As(approver, PtwDecisionPermissions);
        Assert.Equal("ISSUED", (await RiskOk<PermitDto>(await Step(await Read(b.Id), "APPROVE", SimopsWhy))).State);

        // SIM-01: a new overlapping draft changes B's set; the approval stays in the record but no longer counts (REVIEW_REQUIRED).
        await AsAuthor();
        await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-SIM-C", Job("FICTIONAL bridge", now.AddHours(2), now.AddHours(4)))));
        var stale = await Read(b.Id);
        Assert.True(stale.Simops.Stale); Assert.False(stale.Simops.Reviewed);
        Assert.Equal(("APPROVED", "REVIEW_REQUIRED"), (stale.Simops.Review!.State, stale.Simops.Review.Use));
        Assert.Equal(["simops_review_stale"], stale.Gate.Single(g => g.Key == "simops").Reasons);

        // REVISE opens a new DRAFT without the old decision or membership; WITHDRAW ends it and a new review may be opened.
        var revised = (await RiskOk<PermitDto>(await Send(c, SimopsPath($"/{review.Id}/revise"), new SimopsReviewReasonCommand(stale.Simops.Review.Version, SimopsWhy)))).Simops;
        Assert.Equal(("DRAFT", (string?)null, false), (revised.Review!.State, revised.Review.Decision, revised.Review.MembershipFrozen));
        Assert.Contains(revised.Review.Events, e => e.Action == "APPROVE");
        var withdrawn = (await RiskOk<PermitDto>(await Send(c, SimopsPath($"/{review.Id}/withdraw"), new SimopsReviewReasonCommand(revised.Review.Version, SimopsWhy)))).Simops;
        Assert.Null(withdrawn.Review); Assert.Equal("WITHDRAWN", Assert.Single(withdrawn.History).State); Assert.True(withdrawn.CanCreate);
        await RiskOk<PermitDto>(await Send(c, SimopsPath(), new SimopsReviewCreateCommand(Guid.NewGuid(), b.Id, SimopsReviewContent.Empty)));
    }

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-01")]
    public async Task A_permit_without_place_or_window_has_an_unknown_simops_row_and_its_review_cannot_be_submitted()
    {
        await using var host = Host(); using var c = Client(host);
        var author = Guid.NewGuid();
        HseActor(host.Services, author, [.. RiskPermissions, .. PtwPermissions, .. SimopsPrepare]); await Token(c);
        var draft = await RiskOk<PermitDto>(await Send(c, PtwPath(), new PermitCreateCommand(Guid.NewGuid(), "FICTIONAL-SIM-EMPTY", PermitContent.Empty)));
        Assert.Equal(["simops_window_unknown"], draft.Gate.Single(g => g.Key == "simops").Reasons);
        var now = DateTimeOffset.UtcNow;
        var windowed = await RiskOk<PermitDto>(await Send(c, PtwPath($"/{draft.Id}/draft"),
            new PermitUpdateCommand(draft.Version, PermitContent.Empty with { PlannedFrom = now.AddHours(1), PlannedTo = now.AddHours(2) }), update: true));
        Assert.Equal(["simops_location_unknown"], windowed.Gate.Single(g => g.Key == "simops").Reasons);
        var content = new SimopsReviewContent("FICTIONAL coordinator", "FICTIONAL radio", "FICTIONAL controls", []);
        var review = (await RiskOk<PermitDto>(await Send(c, SimopsPath(), new SimopsReviewCreateCommand(Guid.NewGuid(), draft.Id, content)))).Simops.Review!;
        Assert.DoesNotContain("SUBMIT", review.Actions);
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/submit"), new SimopsReviewSubmitCommand(review.Version, review.ContentHash, SimopsWhy)),
            HttpStatusCode.UnprocessableEntity, "simops_scope_unknown");
        // A measure must name another permit of the same vessel.
        await AssertCode(await Send(c, SimopsPath($"/{review.Id}/draft"), new SimopsReviewUpdateCommand(review.Version, content with { Measures = [new(Guid.NewGuid(), "FICTIONAL measure")] }), update: true),
            HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
        // An equipment reference must be an asset of this vessel that the editor may read.
        await AssertCode(await Send(c, PtwPath($"/{draft.Id}/draft"), new PermitUpdateCommand(windowed.Version, PermitContent.Empty with { EquipmentIds = [Guid.NewGuid()] }), update: true),
            HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
    }
}
