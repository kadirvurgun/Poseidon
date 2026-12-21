using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// REWARD-INCENTIVE-20261207 (57.01 Rev3). Menu and access rules without a database.
public sealed class RewardAccessTests
{
    private static TrustedActor Actor(bool wide, params string[] extra) => new(Guid.NewGuid(), Guid.Parse("10000000-0000-0000-0000-000000000001"), ["directory.read", .. extra], wide, false,
        wide ? [] : [new VesselGrant(Guid.Parse("30000000-0000-0000-0000-000000000001"), false)]) { RoleContext = "role" };
    private static string[] Keys(TrustedActor a) => [.. WorkspaceEndpoints.Destinations(a).Select(d => d.Key)];

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void The_reward_page_needs_a_reward_or_recognition_right_and_staff_rights_are_tenant_wide()
    {
        Assert.DoesNotContain("reward-and-incentive", Keys(Actor(true)));
        Assert.Contains("reward-and-incentive", Keys(Actor(false, RewardPolicy.Nominate)));
        foreach (var right in RewardPolicy.AddedPermissions)
        {
            Assert.True(RewardEndpoints.CanRead(Actor(true, right)));
            // A vessel-scoped account never holds a reward staff duty.
            Assert.False(RewardEndpoints.CanRead(Actor(false, right)));
        }
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public void Every_new_reward_right_is_known_and_the_deciding_ones_are_decision_authorities()
    {
        Assert.Empty(RewardPolicy.AddedPermissions.Except(ActorResolver.KnownPermissions));
        foreach (var right in new[] { RewardPolicy.EvidenceVerify, RewardPolicy.AwardApprove, RewardPolicy.AppealDecide }) Assert.True(MembershipRoleBundles.IsDecisionAuthority(right));
        // Fulfillment records proof; it never decides, approves or moves money.
        Assert.False(MembershipRoleBundles.IsDecisionAuthority(RewardPolicy.FulfillmentRecord));
    }
}

// Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] RewardRights = [.. RecognitionRights, .. RewardPolicy.AddedPermissions];
    private static readonly RewardRubricContent RewardRubricText = new("FICTIONAL rubric",
    [
        new("SAFETY_CONTRIBUTION", "Safety contribution", "FICTIONAL control improvement", 0, 5, 0.4m, "RECORD"),
        new("TEAM_LEARNING", "Team learning", "FICTIONAL lesson shared", 0, 5, 0.4m, "DOCUMENT"),
        new("INITIATIVE", "Initiative", "FICTIONAL beyond routine", 0, 5, 0.2m, "OBSERVATION"),
    ]);
    private static RewardScore[] RewardScores(decimal a, decimal b, decimal c) => [new("SAFETY_CONTRIBUTION", a, "FIC-REC-1"), new("TEAM_LEARNING", b, "FIC-DOC-1"), new("INITIATIVE", c, "FIC-OBS-1")];

    // The caller becomes this person with exactly these reward and recognition rights.
    private async Task RewardActor(IServiceProvider services, HttpClient c, Guid actor, string[]? permissions = null)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => !RewardRights.Contains(p)), .. permissions ?? RewardRights] };
        await Token(c);
    }
    private async Task<RewardWorkspaceDto> RewardView(HttpClient c) => (await c.GetFromJsonAsync<RewardWorkspaceDto>("/api/v1/reward-incentive", Ct))!;
    // Two accounts confirmed for one person (52.02 person-account links).
    private async Task SamePerson(params Guid[] accounts)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow;
        // The person must belong to the same tenant: Employment and HrPersonAccount carry composite (TenantId, PersonId) keys.
        // One Proposed/Active link per person (unique index): the first account is Active, every further one is an earlier, Ended
        // but approved link of the same person. The reward conflict check counts every approved link of the person.
        // NP-02 QA4: a new synthetic person each time. The seeded persons run out once every second person needs a link, and a seeded
        // person of the crew would become the holder of what is verified.
        var person = Guid.NewGuid(); db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" });
        // An account that already has an active link (PersonLinkFixture links deciders) keeps it; the link to this person is then an approved, ended one.
        var active = (await db.HrPersonAccounts.AsNoTracking().Where(l => accounts.Contains(l.AccountId) && l.State == "Active").Select(l => l.AccountId).ToArrayAsync(Ct)).ToHashSet();
        foreach (var (account, i) in accounts.Select((a, i) => (a, i)))
        {
            var index = i == 0 && active.Contains(account) ? 1 : i;
            var employment = Guid.NewGuid();
            db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
                StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
            db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = index == 0 ? "Active" : "Ended",
                Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now,
                EndedBy = index == 0 ? null : "synthetic-approver", EndedAt = index == 0 ? null : now });
        }
        await db.SaveChangesAsync(Ct);
    }

    private async Task<Guid> PublishedDefinition(IServiceProvider services, HttpClient c, string path, RewardRubricContent? rubric, RewardCatalogContent? catalog)
    {
        var author = Guid.NewGuid(); await RewardActor(services, c, author);
        var made = await RiskOk<RewardResultDto>(await Send(c, path, new RewardDefinitionCreateCommand("FIC-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), rubric, catalog)));
        var sent = await RiskOk<RewardResultDto>(await Send(c, $"{path}/{made.Id}/commands/submit", new RewardDefinitionCommand(made.Version, null)));
        await RewardActor(services, c, Guid.NewGuid());
        var published = await RiskOk<RewardResultDto>(await Send(c, $"{path}/{made.Id}/commands/approve", new RewardDefinitionCommand(sent.Version, FollowWhy)));
        Assert.Equal("PUBLISHED", published.State);
        return made.Id;
    }

    // A published POINTS or CONTROLLED_AWARD program: criteria come from the pinned rubric, so the program text has none.
    private async Task<Guid> RewardProgram(IServiceProvider services, HttpClient c, Guid rubric, string mode, decimal maxPoints = 100, decimal? budget = null)
    {
        var id = Guid.NewGuid(); var route = $"{RecognitionRoute}/programs/{id}";
        await RewardActor(services, c, Guid.NewGuid());
        var draft = await RiskOk<RecognitionProgramDto>(await Send(c, route, new RecognitionProgramSaveCommand(0, SeedVessel.CompanyId, "FIC-" + id.ToString("N")[..8].ToUpperInvariant(), ProgramText() with { Criteria = [] }), update: true));
        var controlled = mode == RewardPolicy.ControlledAward;
        await RiskOk<RewardResultDto>(await Send(c, $"reward-programs/{id}/settings", new RewardSettingsCommand(0, mode, null, rubric, controlled ? Guid.NewGuid() : null, controlled ? budget ?? 100 : null,
            controlled ? "EUR" : null, maxPoints, null), update: true));
        await RewardActor(services, c, Guid.NewGuid()); var sent = await RiskOk<RecognitionProgramDto>(await Send(c, route + "/submit", new RecognitionSubmitCommand(draft.Version)));
        await RewardActor(services, c, Guid.NewGuid()); Assert.Equal("PUBLISHED", (await RiskOk<RecognitionProgramDto>(await Send(c, route + "/decision", new RecognitionDecisionCommand(sent.Version, "APPROVE", FollowWhy, null, false)))).State);
        return id;
    }

    // A nomination in review with an assigned reviewer and verified evidence. Returns the review id.
    private async Task<(Guid Review, Guid Nomination, Guid Nominee, Guid Reviewer)> ReadyReview(IServiceProvider services, HttpClient c, Guid program)
    {
        Guid nominator = Guid.NewGuid(), nominee = Guid.NewGuid(), reviewer = Guid.NewGuid(), id = Guid.NewGuid(); var route = $"{RecognitionRoute}/nominations/{id}";
        FollowMember(services, nominee, RecognitionPolicy.NominatePermission); FollowMember(services, reviewer, RewardRights);
        await RewardActor(services, c, nominator, [RecognitionPolicy.NominatePermission]);
        var draft = await RiskOk<RecognitionNominationDto>(await Send(c, route, new RecognitionNominationSaveCommand(0, program, nominee, NominationText() with { EvidenceReference = "FIC-" + id.ToString("N")[..8] }), update: true));
        var sent = await RiskOk<RecognitionNominationDto>(await Send(c, route + "/submit", new RecognitionSubmitCommand(draft.Version)));
        await RewardActor(services, c, Guid.NewGuid());
        // RW-25: a reward-mode nomination is never approved through the plain recognition decision.
        await AssertCode(await Send(c, route + "/decision", new RecognitionDecisionCommand(sent.Version, "APPROVE", FollowWhy, [], true)), HttpStatusCode.UnprocessableEntity, "reward_review_required");
        var review = await RiskOk<RewardResultDto>(await Send(c, "reward-reviews", new RewardReviewOpenCommand(id)));
        await AssertCode(await Send(c, "reward-reviews", new RewardReviewOpenCommand(id)), HttpStatusCode.Conflict, "rw_review_exists");
        // RW-03: neither the nominee nor the nominator is ever assigned.
        foreach (var person in new[] { nominee, nominator })
            await AssertCode(await Send(c, $"reward-reviews/{review.Id}/commands/assign", new RewardReviewCommand(review.Version, person, null, null, null, null)), HttpStatusCode.Forbidden, "rw_review_conflict");
        var assigned = await RiskOk<RewardResultDto>(await Send(c, $"reward-reviews/{review.Id}/commands/assign", new RewardReviewCommand(review.Version, reviewer, null, null, null, null)));
        var verified = await RiskOk<RewardResultDto>(await Send(c, $"reward-reviews/{review.Id}/commands/verifyEvidence", new RewardReviewCommand(assigned.Version, null, null, null, null, FollowWhy)));
        Assert.Equal("OPEN", verified.State);
        return (review.Id, id, nominee, reviewer);
    }

    private Task<HttpResponseMessage> RewardDecide(HttpClient c, Guid review, uint version, string decision, RewardScore[]? scores, string? key = null) =>
        Send(c, $"reward-reviews/{review}/commands/decide", new RewardReviewCommand(version, null, decision, scores, "NONE", FollowWhy), key);

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public async Task A_rubric_is_never_published_by_its_author_or_a_second_account_of_the_author()
    {
        await using var host = Host(); using var c = Client(host); Guid author = Guid.NewGuid(), second = Guid.NewGuid(), other = Guid.NewGuid();
        await SamePerson(author, second); FollowMember(host.Services, second, RewardRights);
        await RewardActor(host.Services, c, author);
        // A draft may hold an incomplete or forbidden criterion (POL-DEFAULT-01); submission refuses it (57.01 §2: no zero-accident criterion).
        var bad = await RiskOk<RewardResultDto>(await Send(c, "reward-rubrics", new RewardDefinitionCreateCommand("FIC-BAD-" + other.ToString("N")[..6].ToUpperInvariant(),
            RewardRubricText with { Criteria = [RewardRubricText.Criteria[0] with { Label = "Zero accident bonus", Weight = 1 }] }, null)));
        await AssertCode(await Send(c, $"reward-rubrics/{bad.Id}/commands/submit", new RewardDefinitionCommand(bad.Version, null)), HttpStatusCode.UnprocessableEntity, "validation_failed");
        // The author corrects the draft under its current version; a stale version or content of the other kind is refused, the corrected draft is submitted.
        var corrected = await RiskOk<RewardResultDto>(await Send(c, $"reward-rubrics/{bad.Id}/draft", new RewardDefinitionDraftCommand(bad.Version, RewardRubricText, null), update: true));
        Assert.Equal((RewardPolicy.Rubric, RewardPolicy.Draft), (corrected.Kind, corrected.State)); Assert.NotEqual(bad.Version, corrected.Version);
        await AssertCode(await Send(c, $"reward-rubrics/{bad.Id}/draft", new RewardDefinitionDraftCommand(bad.Version, RewardRubricText, null), update: true), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Send(c, $"reward-rubrics/{bad.Id}/draft", new RewardDefinitionDraftCommand(corrected.Version, null, new("FICTIONAL plaque", "NON_MONETARY", 10, "EUR", "UNLIMITED", null, null)), update: true),
            HttpStatusCode.BadRequest, "invalid_request");
        Assert.Equal(RewardPolicy.InReview, (await RiskOk<RewardResultDto>(await Send(c, $"reward-rubrics/{bad.Id}/commands/submit", new RewardDefinitionCommand(corrected.Version, null)))).State);
        var made = await RiskOk<RewardResultDto>(await Send(c, "reward-rubrics", new RewardDefinitionCreateCommand("FIC-RUBRIC-" + other.ToString("N")[..6].ToUpperInvariant(), RewardRubricText, null)));
        var sent = await RiskOk<RewardResultDto>(await Send(c, $"reward-rubrics/{made.Id}/commands/submit", new RewardDefinitionCommand(made.Version, null)));
        // RW-33: the author and a second account of the author receive 403; nothing changes.
        await AssertCode(await Send(c, $"reward-rubrics/{made.Id}/commands/approve", new RewardDefinitionCommand(sent.Version, FollowWhy)), HttpStatusCode.Forbidden, "rw_review_conflict");
        Leave(host.Services, second); await RewardActor(host.Services, c, second);
        await AssertCode(await Send(c, $"reward-rubrics/{made.Id}/commands/approve", new RewardDefinitionCommand(sent.Version, FollowWhy)), HttpStatusCode.Forbidden, "rw_review_conflict");
        await RewardActor(host.Services, c, other);
        var published = await RiskOk<RewardResultDto>(await Send(c, $"reward-rubrics/{made.Id}/commands/approve", new RewardDefinitionCommand(sent.Version, FollowWhy)));
        Assert.Equal("PUBLISHED", published.State);
        // RW-37: a retired rubric is no longer chosen for a program; the published content never changes.
        var retired = await RiskOk<RewardResultDto>(await Send(c, $"reward-rubrics/{made.Id}/commands/retire", new RewardDefinitionCommand(published.Version, FollowWhy)));
        Assert.Equal("RETIRED", retired.State);
        await using var db = Db(); var row = await db.RewardDefinitions.SingleAsync(d => d.Id == made.Id, Ct);
        Assert.Equal(other, row.PublishedBy); Assert.NotNull(row.RetiredAt);
        row.ContentJson = "{}"; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public async Task An_incomplete_catalog_draft_is_kept_and_is_submitted_only_after_its_stock_quantity_is_saved()
    {
        await using var host = Host(); using var c = Client(host); await RewardActor(host.Services, c, Guid.NewGuid());
        RewardCatalogContent Item(int? quantity) => new("FICTIONAL plaque", "NON_MONETARY", 10, "EUR", "FINITE", quantity, null);
        // POL-DEFAULT-01: a finite item without a quantity is saved as a draft; only submission is blocked.
        var draft = await RiskOk<RewardResultDto>(await Send(c, "reward-catalog-items", new RewardDefinitionCreateCommand("FIC-CAT-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), null, Item(null))));
        await AssertCode(await Send(c, $"reward-catalog-items/{draft.Id}/commands/submit", new RewardDefinitionCommand(draft.Version, null)), HttpStatusCode.UnprocessableEntity, "validation_failed");
        var saved = await RiskOk<RewardResultDto>(await Send(c, $"reward-catalog-items/{draft.Id}/draft", new RewardDefinitionDraftCommand(draft.Version, null, Item(2)), update: true));
        Assert.Equal((RewardPolicy.Catalog, RewardPolicy.Draft), (saved.Kind, saved.State)); Assert.NotEqual(draft.Version, saved.Version);
        await AssertCode(await Send(c, $"reward-catalog-items/{draft.Id}/draft", new RewardDefinitionDraftCommand(draft.Version, null, Item(3)), update: true), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Send(c, $"reward-catalog-items/{draft.Id}/draft", new RewardDefinitionDraftCommand(saved.Version, RewardRubricText, null), update: true), HttpStatusCode.BadRequest, "invalid_request");
        var sent = await RiskOk<RewardResultDto>(await Send(c, $"reward-catalog-items/{draft.Id}/commands/submit", new RewardDefinitionCommand(saved.Version, null)));
        Assert.Equal(RewardPolicy.InReview, sent.State);
        // A submitted revision is no longer a draft: its content does not change.
        await AssertCode(await Send(c, $"reward-catalog-items/{draft.Id}/draft", new RewardDefinitionDraftCommand(sent.Version, null, Item(5)), update: true), HttpStatusCode.Conflict, "invalid_state");
        await RewardActor(host.Services, c, Guid.NewGuid());
        Assert.Equal(RewardPolicy.Published, (await RiskOk<RewardResultDto>(await Send(c, $"reward-catalog-items/{draft.Id}/commands/approve", new RewardDefinitionCommand(sent.Version, FollowWhy)))).State);
        await using var db = Db();
        Assert.Equal(2, (await db.RewardStocks.AsNoTracking().SingleAsync(s => s.CatalogRevisionId == draft.Id, Ct)).Quantity);
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public async Task A_points_decision_credits_once_refuses_clipping_and_is_reversed_only_within_its_credit()
    {
        await using var host = Host(); using var c = Client(host);
        var rubric = await PublishedDefinition(host.Services, c, "reward-rubrics", RewardRubricText, null);
        var program = await RewardProgram(host.Services, c, rubric, RewardPolicy.Points, maxPoints: 50);
        var (review, nomination, nominee, reviewer) = await ReadyReview(host.Services, c, program);
        Leave(host.Services, reviewer); await RewardActor(host.Services, c, reviewer);
        var version = (await RewardView(c)).Nominations.Single(n => n.Id == nomination).Review!.Version;
        // RW-29: 100 points against a limit of 50 is refused, never clipped to 50.
        await AssertCode(await RewardDecide(c, review, version, "APPROVE", RewardScores(5, 5, 5)), HttpStatusCode.UnprocessableEntity, "rw_score_out_of_range");
        var key = Guid.NewGuid().ToString();
        var decided = await RiskOk<RewardResultDto>(await RewardDecide(c, review, version, "APPROVE", RewardScores(2, 2, 2), key));
        Assert.Equal("DECIDED", decided.State);
        // RW-01: the same command again returns the first receipt and writes no second credit.
        Assert.Equal(decided.Id, (await RiskOk<RewardResultDto>(await RewardDecide(c, review, version, "APPROVE", RewardScores(2, 2, 2), key))).Id);
        await using (var db = Db())
        {
            var credit = Assert.Single(await db.RewardLedgerEntries.AsNoTracking().Where(e => e.ReviewId == review).ToArrayAsync(Ct));
            Assert.Equal((RewardPolicy.Credit, 40m, nominee), (credit.EntryType, credit.SignedPoints, credit.RecipientId));
            Assert.Equal(RecognitionPolicy.Approved, (await db.RecognitionRecords.AsNoTracking().SingleAsync(r => r.Id == nomination, Ct)).State);
        }
        var entry = (await RewardView(c)).Ledger.Single(e => e.ReviewId == review);
        await RewardActor(host.Services, c, Guid.NewGuid());
        await AssertCode(await Send(c, $"points-ledger/{entry.Id}/commands/reverse", new RewardLedgerReverseCommand(40.01m, FollowWhy)), HttpStatusCode.Conflict, "rw_reversal_limit");
        await RiskOk<RewardResultDto>(await Send(c, $"points-ledger/{entry.Id}/commands/reverse", new RewardLedgerReverseCommand(10, FollowWhy)));
        Leave(host.Services, nominee); await RewardActor(host.Services, c, nominee, [RecognitionPolicy.NominatePermission]);
        var own = await RewardView(c); Assert.Equal(30m, own.OwnBalance);
        // The nominee sees the decided outcome but never the evidence reference or the reviewer.
        var mine = Assert.Single(own.Nominations, n => n.Id == nomination); Assert.Null(mine.EvidenceReference); Assert.Null(mine.Review!.ReviewerId);
        await using (var db = Db())
        {
            var reversal = await db.RewardLedgerEntries.SingleAsync(e => e.ReviewId == review && e.EntryType == RewardPolicy.Reversal, Ct);
            Assert.Equal(entry.Id, reversal.OriginalEntryId);
            reversal.SignedPoints = -1; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public async Task The_last_unit_is_reserved_once_and_a_return_keeps_the_committed_budget()
    {
        await using var host = Host(); using var c = Client(host);
        var rubric = await PublishedDefinition(host.Services, c, "reward-rubrics", RewardRubricText, null);
        var item = await PublishedDefinition(host.Services, c, "reward-catalog-items", null, new("FICTIONAL plaque", "NON_MONETARY", 10, "EUR", "FINITE", 1, null));
        var program = await RewardProgram(host.Services, c, rubric, RewardPolicy.ControlledAward, budget: 100);
        var awards = new List<RewardResultDto>();
        foreach (var _ in new[] { 1, 2 })
        {
            var (review, nomination, _, reviewer) = await ReadyReview(host.Services, c, program);
            Leave(host.Services, reviewer); await RewardActor(host.Services, c, reviewer);
            var version = (await RewardView(c)).Nominations.Single(n => n.Id == nomination).Review!.Version;
            await RiskOk<RewardResultDto>(await RewardDecide(c, review, version, "APPROVE", RewardScores(3, 3, 3)));
            await RewardActor(host.Services, c, Guid.NewGuid());
            awards.Add(await RiskOk<RewardResultDto>(await Send(c, "reward-awards", new RewardAwardCreateCommand(review, item, 1))));
        }
        Guid reserver = Guid.NewGuid(), owner = Guid.NewGuid(); await RewardActor(host.Services, c, reserver);
        // RW-28: two concurrent reservations of the last unit; exactly one holds it.
        var tries = await Task.WhenAll(awards.Select(a => Send(c, $"reward-awards/{a.Id}/commands/reserve", new RewardAwardCommand(a.Version, null, null, null))));
        Assert.Single(tries, r => r.StatusCode == HttpStatusCode.OK); Assert.Single(tries, r => r.StatusCode == HttpStatusCode.Conflict);
        await using (var db = Db())
        {
            var stock = await db.RewardStocks.AsNoTracking().SingleAsync(s => s.CatalogRevisionId == item, Ct); Assert.Equal((1, 0), (stock.Reserved, stock.Committed));
            Assert.Equal(10m, (await db.RewardBudgets.AsNoTracking().SingleAsync(b => b.ProgramId == program, Ct)).Reserved);
        }
        var held = (await RewardView(c)).Awards.Single(a => a.State == "RESERVED");
        // The person who reserved never approves; the budget owner does.
        await AssertCode(await Send(c, $"reward-awards/{held.Id}/commands/approve", new RewardAwardCommand(held.Version, FollowWhy, null, null)), HttpStatusCode.Forbidden, "rw_review_conflict");
        await RewardActor(host.Services, c, owner);
        var approved = await RiskOk<RewardResultDto>(await Send(c, $"reward-awards/{held.Id}/commands/approve", new RewardAwardCommand(held.Version, FollowWhy, null, null)));
        await AssertCode(await Send(c, $"reward-awards/{held.Id}/commands/dispatch", new RewardAwardCommand(approved.Version, null, null, null)), HttpStatusCode.UnprocessableEntity, "rw_fulfillment_adapter_not_registered");
        await RewardActor(host.Services, c, Guid.NewGuid());
        var delivered = await RiskOk<RewardResultDto>(await Send(c, $"reward-awards/{held.Id}/commands/confirm", new RewardAwardCommand(approved.Version, null, "FIC-HANDOVER-1", DateTimeOffset.UtcNow.AddMinutes(-5))));
        await RiskOk<RewardResultDto>(await Send(c, $"reward-awards/{held.Id}/commands/return", new RewardAwardCommand(delivered.Version, FollowWhy, "FIC-RETURN-1", null)));
        await using (var db = Db())
        {
            // RW-32: without an external refund confirmation the committed amount stays committed.
            var budget = await db.RewardBudgets.AsNoTracking().SingleAsync(b => b.ProgramId == program, Ct); Assert.Equal((0m, 10m), (budget.Reserved, budget.Committed));
            var award = await db.RewardAwards.SingleAsync(a => a.Id == held.Id, Ct); Assert.Equal(("RETURNED", 10m), (award.State, award.TotalValue));
            award.TotalValue = 5; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        }
    }

    [Fact]
    [Trait("Requirement", "REWARD-INCENTIVE-20261207")]
    public async Task An_appeal_is_never_decided_by_the_first_decider_or_a_second_account_of_them()
    {
        await using var host = Host(); using var c = Client(host);
        var rubric = await PublishedDefinition(host.Services, c, "reward-rubrics", RewardRubricText, null);
        var program = await RewardProgram(host.Services, c, rubric, RewardPolicy.Points);
        var (review, nomination, nominee, reviewer) = await ReadyReview(host.Services, c, program);
        Leave(host.Services, reviewer); await RewardActor(host.Services, c, reviewer);
        var version = (await RewardView(c)).Nominations.Single(n => n.Id == nomination).Review!.Version;
        await RiskOk<RewardResultDto>(await RewardDecide(c, review, version, "APPROVE", RewardScores(4, 4, 4)));
        Guid second = Guid.NewGuid(), independent = Guid.NewGuid(); await SamePerson(reviewer, second); FollowMember(host.Services, second, RewardRights); FollowMember(host.Services, independent, RewardRights);
        Leave(host.Services, nominee); await RewardActor(host.Services, c, nominee, [RecognitionPolicy.NominatePermission]);
        var appeal = await RiskOk<RewardResultDto>(await Send(c, "reward-appeals", new RewardAppealCreateCommand(review, "FICTIONAL appeal reason", null)));
        await AssertCode(await Send(c, "reward-appeals", new RewardAppealCreateCommand(review, "FICTIONAL appeal reason", null)), HttpStatusCode.Conflict, "rw_appeal_open");
        await RewardActor(host.Services, c, Guid.NewGuid());
        // RW-30: the first decider and a second account of the first decider are refused.
        foreach (var person in new[] { reviewer, second })
            await AssertCode(await Send(c, $"reward-appeals/{appeal.Id}/commands/assign", new RewardAppealCommand(appeal.Version, person, null, null)), HttpStatusCode.Forbidden, "rw_review_conflict");
        var assigned = await RiskOk<RewardResultDto>(await Send(c, $"reward-appeals/{appeal.Id}/commands/assign", new RewardAppealCommand(appeal.Version, independent, null, null)));
        Leave(host.Services, independent); await RewardActor(host.Services, c, independent);
        var resolved = await RiskOk<RewardResultDto>(await Send(c, $"reward-appeals/{appeal.Id}/commands/resolve", new RewardAppealCommand(assigned.Version, null, "OVERTURNED", FollowWhy)));
        Assert.Equal("OVERTURNED", resolved.State);
        await using var db = Db();
        // The first decision stays; what was left of its credit is reversed and linked to it. Nothing negative is written about the person.
        Assert.Equal(RewardPolicy.Decided, (await db.RewardReviews.AsNoTracking().SingleAsync(r => r.Id == review, Ct)).State);
        Assert.Equal(0m, await db.RewardLedgerEntries.AsNoTracking().Where(e => e.ReviewId == review).SumAsync(e => e.SignedPoints, Ct));
    }
}
