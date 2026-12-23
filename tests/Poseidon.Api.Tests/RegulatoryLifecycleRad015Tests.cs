using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-015 (docs/requirements/po-rad-20261210.md, docs/analysis/rad-015-gap-20261213.md): the qualification
// lifecycle is one step at a time, every step by a second person with source evidence, and only IN_FORCE
// may ever produce a mandatory control. Real host + disposable PostgreSQL; FICTIONAL actors, sources and
// rules only. This records a software workflow, never a legal status of any IMO/MEPC instrument.
public sealed partial class DirectoryWorkspaceTests
{
    private async Task<(RuleDraftDto Rule, RegisterDto Source, QualificationDto Draft)> Rad015Draft(HttpClient c, IServiceProvider services, Func<QualificationContent, QualificationContent>? content = null)
    {
        var settings = services.GetRequiredService<FederationSettings>(); settings.Memberships[0] = settings.Memberships[0] with { Permissions = [..GraphPermissions, "rules.write", "applicability.evaluate"] };
        var (rule, source, _) = await AdmissionInputs(c);
        var author = Guid.NewGuid(); RegulatoryHuman(services, rule.Current.Id, source.Current.Id, source.Current.Revision, author); await Token(c);
        var complete = new QualificationContent(Convert.ToBase64String("FICTIONAL source bytes, no maritime authority"u8.ToArray()), "FICTIONAL publisher", "1", author, ReviewRole,
            "FICTIONAL software review", [new("vessel.flag", "Declared")], new(ReviewRole, "FICTIONAL frequency", "FICTIONAL evidence policy", "FICTIONAL independent review", 24, false, false, "synthetic/policy"),
            ImpactReview: "FICTIONAL impact review", PrimarySource: SyntheticPrimarySource);
        var draft = await Qualify(c, services, rule, "DRAFT", content == null ? complete : content(complete));
        // The draft author keeps the owner appointment while other people record the next steps.
        settings.Memberships = [settings.Memberships[0], settings.Memberships[0] with { Subject = "synthetic-rad015-owner" }];
        return (rule, source, draft);
    }

    [Fact]
    [Trait("Requirement", "RAD-015")]
    public async Task Every_step_needs_transition_evidence_and_a_second_person_and_the_evidence_is_hashed()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        var (rule, source, draft) = await Rad015Draft(c, host.Services);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        Guid reviewer = Guid.NewGuid(), second = Guid.NewGuid();
        RegulatoryHuman(host.Services, rule.Current.Id, source.Current.Id, source.Current.Revision, reviewer); await Token(c);
        var grant = settings.Memberships[0].RegulatoryAuthorities.Single(g => g.VesselId == null);
        foreach (var missing in new TransitionEvidence?[] { null, new(null, "FICTIONAL note"), new("synthetic/locator", null) }) {
            using var refused = await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(draft.Version, rule.Current.Revision, grant.Id, "IN_REVIEW", null, missing));
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode); Assert.Contains("transition_evidence_required", await refused.Content.ReadAsStringAsync(Ct));
        }
        using (var malformed = await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(draft.Version, rule.Current.Revision, grant.Id, "IN_REVIEW", null, new(" padded", "FICTIONAL note")))) {
            Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        }
        // Skipping a step is refused even with evidence.
        using (var skipped = await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(draft.Version, rule.Current.Revision, grant.Id, "IN_PRINCIPLE", null, SyntheticTransitionEvidence))) {
            Assert.Equal(HttpStatusCode.Conflict, skipped.StatusCode); Assert.Contains("invalid_qualification_transition", await skipped.Content.ReadAsStringAsync(Ct));
        }
        var review = await Qualify(c, host.Services, rule, "IN_REVIEW", prior: draft);
        Assert.Equal(SyntheticTransitionEvidence, review.Evidence); Assert.Equal(new[] { "IN_PRINCIPLE" }, review.NextStates);
        // The reviewer cannot also record the next step.
        grant = settings.Memberships[0].RegulatoryAuthorities.Single(g => g.VesselId == null);
        using (var again = await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(review.Version, rule.Current.Revision, grant.Id, "IN_PRINCIPLE", null, SyntheticTransitionEvidence))) {
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode); Assert.Contains("second_person_required", await again.Content.ReadAsStringAsync(Ct));
        }
        RegulatoryHuman(host.Services, rule.Current.Id, source.Current.Id, source.Current.Revision, second); await Token(c);
        var principle = await Qualify(c, host.Services, rule, "IN_PRINCIPLE", prior: review);
        Assert.Equal(("IN_PRINCIPLE", second), (principle.State, principle.ActorId));
        await using var db = Db();
        var stored = await db.RegulatoryQualificationEvents.AsNoTracking().Where(e => e.RuleId == rule.Current.Id).OrderBy(e => e.Revision).ToArrayAsync(Ct);
        Assert.Equal(new[] { "DRAFT", "IN_REVIEW", "IN_PRINCIPLE" }, stored.Select(e => e.State).ToArray());
        Assert.Null(stored[0].EvidenceJson);
        Assert.All(stored.Skip(1), e => Assert.Equal(SyntheticTransitionEvidence, JsonSerializer.Deserialize<TransitionEvidence>(e.EvidenceJson!, new JsonSerializerOptions(JsonSerializerDefaults.Web))));
        Assert.Equal(new[] { review.Hash, principle.Hash }, stored.Skip(1).Select(e => e.Hash).ToArray()); Assert.Equal(review.Hash, principle.PriorHash);
    }

    [Fact]
    [Trait("Requirement", "RAD-015")]
    public async Task In_principle_is_tracked_but_never_admits_an_evaluation_or_a_mandatory_control()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        var (rule, source, draft) = await Rad015Draft(c, host.Services);
        var principle = await Advance(c, host.Services, rule, source, draft, "IN_PRINCIPLE", Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal("IN_PRINCIPLE", principle.State);
        using (var evaluated = await Send(c, "applicability/evaluate", new EvaluateCommand(SeedVessel.Id, [rule.Current.Id]))) {
            Assert.Equal(HttpStatusCode.Conflict, evaluated.StatusCode); Assert.Contains("source_admission_pending", await evaluated.Content.ReadAsStringAsync(Ct));
        }
        var pin = new RequirementPin(rule.Current.RequirementId!.Value, rule.Current.RequirementRevision!.Value, rule.Current.SourceId!.Value, rule.Current.SourceRevision!.Value, rule.Current.Id, rule.Current.Revision);
        var m = host.Services.GetRequiredService<FederationSettings>().Memberships[0];
        var control = await GraphSave(c, "controls", GraphCommand(content: new(Title: "FICTIONAL control", OwnerId: m.ActorId, OwnerRole: ReviewRole, Frequency: "FICTIONAL frequency",
            EvidencePolicy: "FICTIONAL evidence policy", VerificationPolicy: "FICTIONAL independent review", Critical: true)) with { Requirements = [pin] });
        Assert.Contains("SOURCE_REVIEW_REQUIRED", control.Blockers);
    }

    [Fact]
    [Trait("Requirement", "RAD-015")]
    public async Task A_rule_known_only_from_secondary_reporting_stops_at_in_principle()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        var settings = host.Services.GetRequiredService<FederationSettings>();
        // No exact source bytes and only a secondary, unverified source: allowed to be tracked as far as IN_PRINCIPLE.
        var (rule, source, draft) = await Rad015Draft(c, host.Services, x => x with { SourceBytesBase64 = null,
            PrimarySource = new("FICTIONAL issuer", "FICTIONAL instrument", "synthetic/press-report", "SECONDARY_UNVERIFIED") });
        Assert.Contains("EXACT_SOURCE_BYTES_MISSING", draft.Blockers);
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        var principle = await Advance(c, host.Services, rule, source, draft, "IN_PRINCIPLE", first, second);
        Assert.Equal("IN_PRINCIPLE", principle.State); Assert.Equal(["EXACT_SOURCE_BYTES_MISSING"], principle.Blockers);
        RegulatoryHuman(host.Services, rule.Current.Id, source.Current.Id, source.Current.Revision, first); await Token(c);
        var grant = settings.Memberships[0].RegulatoryAuthorities.Single(g => g.VesselId == null);
        using var adopt = await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(principle.Version, rule.Current.Revision, grant.Id, "ADOPTED", null, SyntheticTransitionEvidence));
        Assert.Equal(HttpStatusCode.Conflict, adopt.StatusCode); Assert.Contains("incomplete_qualification", await adopt.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "RAD-015")]
    public async Task Adoption_without_a_primary_source_is_refused_at_transition_time()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        // A complete record without a primary source (as every pre-RAD-015 record reads) may reach IN_PRINCIPLE only.
        var (rule, source, draft) = await Rad015Draft(c, host.Services, x => x with { PrimarySource = null });
        var settings = host.Services.GetRequiredService<FederationSettings>();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        var principle = await Advance(c, host.Services, rule, source, draft, "IN_PRINCIPLE", first, second);
        RegulatoryHuman(host.Services, rule.Current.Id, source.Current.Id, source.Current.Revision, first); await Token(c);
        var grant = settings.Memberships[0].RegulatoryAuthorities.Single(g => g.VesselId == null);
        using var adopt = await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(principle.Version, rule.Current.Revision, grant.Id, "ADOPTED", null, SyntheticTransitionEvidence));
        Assert.Equal(HttpStatusCode.Conflict, adopt.StatusCode); Assert.Contains("primary_source_required", await adopt.Content.ReadAsStringAsync(Ct));
    }
}
