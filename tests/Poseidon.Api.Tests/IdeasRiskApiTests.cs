using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// PO UAT 05.12.2026 U-01: menu and access rules without a database.
public sealed class IdeasRiskAccessTests
{
    private static readonly Guid Vessel = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static TrustedActor Actor(params string[] extra) => new(Guid.NewGuid(), Guid.Parse("10000000-0000-0000-0000-000000000001"), ["directory.read", .. extra], true, false, []) { RoleContext = "role" };
    private static string[] Keys(TrustedActor a) => [.. WorkspaceEndpoints.Destinations(a).Select(d => d.Key)];

    [Fact]
    public void The_new_screens_open_only_with_the_right_of_their_read()
    {
        string[] ideas = ["idea-inbox", "idea-new", "idea-evaluation", "idea-benefit", "idea-history"], risk = ["risk-register", "risk-periodic-review", "risk-control-matrix"];
        Assert.Empty(Keys(Actor()).Intersect([.. ideas, .. risk, "action-plan"]));
        foreach (var right in new[] { IdeaPolicy.SubmitPermission, IdeaPolicy.DecidePermission, IdeaPolicy.BenefitPermission }) Assert.Superset(ideas.ToHashSet(), Keys(Actor(right)).ToHashSet());
        Assert.Superset(risk.ToHashSet(), Keys(Actor("hse.risk.read")).ToHashSet());
        Assert.Contains("action-plan", Keys(Actor(SafetyEventPolicy.ReadPermission)));
        Assert.DoesNotContain("action-plan", Keys(Actor("hse.safety_event.report")));
    }

    [Fact]
    public void Deciding_on_an_idea_is_an_authority_that_no_role_bundle_carries()
    {
        Assert.True(MembershipRoleBundles.IsDecisionAuthority(IdeaPolicy.DecidePermission));
        Assert.DoesNotContain(MembershipRoleBundles.All, b => b.Permissions.Contains(IdeaPolicy.DecidePermission));
        Assert.Contains(IdeaPolicy.SubmitPermission, MembershipRoleBundles.Find("crew-oow")!.Permissions);
        Assert.Contains(IdeaPolicy.DecidePermission, ActorResolver.KnownPermissions);
    }
}

// Real host, antiforgery and owned PostgreSQL; synthetic people and FICTIONAL content only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string IdeaWhy = "FICTIONAL recorded reason";
    private static readonly string[] IdeaRights = [IdeaPolicy.SubmitPermission, IdeaPolicy.DecidePermission, IdeaPolicy.BenefitPermission];
    private async Task IdeaActor(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => !IdeaRights.Contains(p)), .. permissions] };
        await Token(c);
    }
    private async Task<IdeasDto> Ideas(HttpClient c) => (await c.GetFromJsonAsync<IdeasDto>("/api/v1/ideas", Ct))!;

    [Fact]
    [Trait("Requirement", "PO-UAT-U01-IDEAS")]
    public async Task An_idea_is_sent_scored_by_another_person_measured_and_offered_for_recognition()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; Guid writer = Guid.NewGuid(), evaluator = Guid.NewGuid(), measurer = Guid.NewGuid();
        await OpenRule(c, services, CompanyRulePolicy.IdeaMethod);
        await IdeaActor(services, c, writer, IdeaPolicy.SubmitPermission);
        var company = (await Ideas(c)).Companies[0].Id; var id = Guid.NewGuid();
        var draft = await RiskOk<IdeaDto>(await Send(c, $"ideas/{id}", new IdeaSaveCommand(0, company, null, new(null, null, "FICTIONAL problem", null, null, false), null), update: true));
        Assert.Equal(["title", "area", "proposal"], draft.Missing); Assert.False(draft.CanSubmit);
        await AssertCode(await Send(c, $"ideas/{id}/submit", new IdeaSubmitCommand(draft.Version)), HttpStatusCode.UnprocessableEntity, "idea_incomplete");
        draft = await RiskOk<IdeaDto>(await Send(c, $"ideas/{id}", new IdeaSaveCommand(draft.Version, company, null, new("FICTIONAL title", "SAFETY", "FICTIONAL problem", "FICTIONAL proposal", null, true), new("HOURS", 40, null, null, null)), update: true));
        var sent = await RiskOk<IdeaDto>(await Send(c, $"ideas/{id}/submit", new IdeaSubmitCommand(draft.Version)));
        Assert.Equal((IdeaPolicy.Submitted, writer), (sent.State, sent.SubmitterId!.Value));
        // The writer is not the evaluator, even with the right.
        await IdeaActor(services, c, writer, IdeaPolicy.SubmitPermission, IdeaPolicy.DecidePermission);
        await AssertCode(await Send(c, $"ideas/{id}/evaluate", new IdeaEvaluateCommand(sent.Version, IdeaPolicy.Accept, IdeaWhy, [new("SAFETY", 4), new("EFFORT", 3), new("REACH", 2)])), HttpStatusCode.Forbidden, "separation_of_duties");
        await IdeaActor(services, c, evaluator, IdeaPolicy.DecidePermission);
        var seen = (await Ideas(c)).Items.Single(i => i.Id == id); Assert.Null(seen.SubmitterId); Assert.True(seen.CanEvaluate);
        await AssertCode(await Send(c, $"ideas/{id}/evaluate", new IdeaEvaluateCommand(seen.Version, IdeaPolicy.Accept, IdeaWhy, [new("SAFETY", 4)])), HttpStatusCode.UnprocessableEntity, "idea_incomplete");
        var accepted = await RiskOk<IdeaDto>(await Send(c, $"ideas/{id}/evaluate", new IdeaEvaluateCommand(seen.Version, IdeaPolicy.Accept, IdeaWhy, [new("SAFETY", 4), new("EFFORT", 3), new("REACH", 2)])));
        Assert.Equal((IdeaPolicy.Accepted, true), (accepted.State, accepted.Recognisable)); Assert.Single(accepted.Evaluations);
        await IdeaActor(services, c, measurer, IdeaPolicy.BenefitPermission);
        var measured = await RiskOk<IdeaDto>(await Send(c, $"ideas/{id}/benefit", new IdeaBenefitCommand(accepted.Version, new("HOURS", 40, 32, DateOnly.FromDateTime(DateTime.UtcNow), null))));
        Assert.Equal(32m, measured.Benefit.Realised);
        // Another person never sees the name of an anonymous submitter in the history either.
        Assert.DoesNotContain(measured.History, e => e.ActorId == writer);
    }

    [Fact]
    [Trait("Requirement", "PO-UAT-U01-RISK-REVIEW")]
    public async Task Without_an_approved_interval_no_review_date_exists_and_nothing_is_confirmed()
    {
        await using var host = Host(); using var c = Client(host);
        // The list has the risk read predicate and the event list the safety event read; the default host actor holds neither.
        HseActor(host.Services, Guid.NewGuid(), "hse.risk.read", SafetyEventPolicy.ReadPermission); await Token(c);
        var page = (await c.GetFromJsonAsync<RiskReviewListDto>("/api/v1/hse/risk-reviews", Ct))!;
        Assert.Null(page.Rule);
        Assert.All(page.Items, r => Assert.Null(r.DueOn));
        Assert.All(page.Items.Where(r => r.State == "APPROVED"), r => Assert.Equal(RiskReviewPolicy.IntervalUnset, r.ReviewState));
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/hse/risk-reviews?vessel=x", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/v1/safety-events?vesselId={SeedVessel.Id}&group=EVERYTHING", Ct)).StatusCode);
    }
}
