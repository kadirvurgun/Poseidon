using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Rules of the wave 3 QA findings F1, F3 and F5 that need no host and no database. Synthetic actors only.
public sealed class DecisionActorPolicyTests
{
    private static readonly Guid Tenant = Guid.NewGuid(), Vessel = Guid.NewGuid();
    private static TrustedActor Actor(params string[] permissions) =>
        new(Guid.NewGuid(), Tenant, ["directory.read", "mode.ship", .. permissions], true, true, [new(Vessel, true)]) { RoleContext = Guid.NewGuid().ToString("D") };
    private static HttpContext Context(TrustedActor actor, params string[] kinds) => new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton(new FederationSettings {
        Memberships = [.. kinds.Select((kind, i) => new Membership("https://fictional.example", "fictional-" + i, actor.Id, Tenant, []) { ActorKind = kind })] }).BuildServiceProvider() };

    [Theory]
    [Trait("Requirement", "PLAN-1511-5201")]
    [InlineData(true, "Human")]
    [InlineData(false, "AI")]
    [InlineData(false, "Service")]
    [InlineData(false, "Unspecified")]
    [InlineData(false, "Human", "Human")]
    [InlineData(false, "Human", "AI")]
    [InlineData(false)]
    public void A_decision_or_signature_is_offered_only_to_exactly_one_human_membership(bool offered, params string[] kinds)
    {
        var actor = Actor([.. HrEndpoints.DecisionPermissions, "crew.read", "crew.rotation.read", "crew.rotation.review"]); var h = Context(actor, kinds);
        foreach (var permission in HrEndpoints.DecisionPermissions) Assert.Equal(offered, HrEndpoints.Decides(h, actor, permission));
        Assert.False(HrEndpoints.Decides(h, actor, "hr.leave.type.approve")); // the human membership never replaces the permission
        Assert.Equal(offered, CrewPlanningEndpoints.Decides(h, actor, "crew.rotation.read", "crew.rotation.review"));
        Assert.Equal(offered, WatchHandoverEndpoints.Signs(h, actor)); Assert.False(WatchHandoverEndpoints.Signs(h, null));
        Assert.Equal(["hr.person.verify", "hr.leave.approve", "hr.leave.cancel.approve", "hr.leave.balance.approve", "hr.absence.verify",
            "hr.contract.verify", "hr.contract.activate", "hr.employment.approve", "hr.transfer.approve"], HrEndpoints.DecisionPermissions);
        Assert.True(SecurityEventCodes.Allows("CrewRotationCommand", "human_actor_required"));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-VOYAGE")]
    public void An_arrival_component_is_readable_only_with_every_right_of_its_source()
    {
        (string Component, string[] Rights)[] sources = [("crew", ["crew.read", "crew.eligibility.read"]), ("technical", ["equipment.read", "maintenance.read", "workorder.read", "defect.read", "spare.read"]),
            ("statutory", ["certificate.read", "regulatory.draft.read", "control.read", "evidence.read", "file.read", "applicability.read"]), ("safety", [SafetyEventPolicy.ReadPermission])];
        Assert.Equal(ArrivalAssessmentPolicy.SourceComponents, sources.Select(s => s.Component).ToArray());
        Assert.Empty(ArrivalAssessmentEndpoints.Readable(Actor("operations.arrival.read", "operations.voyage.read")));
        foreach (var (component, rights) in sources)
        {
            Assert.Equal([component], ArrivalAssessmentEndpoints.Readable(Actor(rights)));
            foreach (var missing in rights) Assert.DoesNotContain(component, ArrivalAssessmentEndpoints.Readable(Actor([.. rights.Except([missing])])));
        }
    }

    private sealed class RecordingSource : ISafetyEventBlockerSource
    {
        public bool? Confidential { get; private set; }
        public Task<SafetyEventBlockerSnapshot> ForVessel(PoseidonDbContext db, TrustedActor actor, Guid vessel, DateTimeOffset now, CancellationToken ct, bool confidential = true)
        { Confidential = confidential; return Task.FromResult(new SafetyEventBlockerSnapshot(vessel, "NO_OPEN_HIGH_SEVERITY_EVENT", [], ["SeverityPolicyUnconfigured"], now)); }
    }

    [Theory]
    [Trait("Requirement", "SCREENS-VOYAGE")]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_safety_input_asks_its_source_for_exactly_the_reports_it_may_use(bool confidential)
    {
        var source = new RecordingSource(); var h = new DefaultHttpContext { RequestServices = new ServiceCollection().AddSingleton<ISafetyEventBlockerSource>(source).BuildServiceProvider() };
        await DepartureReadinessAssessor.Safety(h, null!, Actor(SafetyEventPolicy.ReadPermission), Vessel, DateTimeOffset.UnixEpoch, CancellationToken.None, confidential);
        Assert.Equal(confidential, source.Confidential);
    }

    // A wrote version 1 and B published it. The content of version 2 is what it contains, not only what changed since version 1.
    [Fact]
    [Trait("Requirement", "SCREENS-CREW")]
    public void A_competence_definition_is_published_only_by_somebody_who_wrote_nothing_of_it()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid(); var history = new List<CompetenceDefinitionRevision>();
        void Step(Guid actor, string action, Action<CompetenceDefinitionRevision>? change = null) {
            var last = history.LastOrDefault(); var r = new CompetenceDefinitionRevision { Revision = history.Count + 1, Action = action, ActorId = actor, Title = last?.Title ?? "", Family = last?.Family,
                Statement = last?.Statement, Critical = last?.Critical, Scale = last?.Scale, ValidityMonths = last?.ValidityMonths };
            change?.Invoke(r); history.Add(r);
        }
        bool[] Excluded() => [.. new[] { a, b, c, d }.Select(x => CompetencePoolEndpoints.Authored(history, x))];
        Assert.False(CompetencePoolEndpoints.Authored([], a));
        Step(a, "SAVE", r => { r.Title = "FICTIONAL"; r.Statement = "FICTIONAL statement"; r.Scale = "S1"; }); Step(d, "SUBMIT"); Assert.Equal([true, false, false, true], Excluded());
        Step(b, "PUBLISH"); Step(c, "REVISE"); Step(c, "SAVE", r => r.ValidityMonths = 12); Step(c, "SUBMIT");
        // D only submitted version 1 and wrote nothing, so a team of four keeps two possible publishers.
        Assert.Equal([true, false, true, false], Excluded());
        // C's only value is replaced in version 3: C wrote nothing of it. A's text stays, also after somebody rewrites it.
        Step(b, "PUBLISH"); Step(d, "REVISE"); Step(d, "SAVE", r => { r.ValidityMonths = 24; r.Title = "FICTIONAL new"; r.Statement = "FICTIONAL new statement"; r.Scale = "S2"; }); Step(d, "SUBMIT");
        Assert.Equal([true, false, false, true], Excluded());
        // The earlier value comes back through somebody else: both people who set it are its authors.
        Step(b, "PUBLISH"); Step(d, "REVISE"); Step(d, "SAVE", r => r.ValidityMonths = 12); Assert.Equal([true, false, true, true], Excluded());
        // A save that changes nothing counts only until the next publication.
        Step(b, "SAVE"); Assert.True(CompetencePoolEndpoints.Authored(history, b)); Step(Guid.NewGuid(), "PUBLISH"); Step(d, "REVISE"); Assert.False(CompetencePoolEndpoints.Authored(history, b));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-CREW")]
    public void Every_field_of_a_competence_definition_counts_as_written_content()
    {
        Action<CompetenceDefinitionRevision>[] fields = [r => r.Title = "X", r => r.Statement = "X", r => r.Family = "X", r => r.Critical = false, r => r.VesselTypeScope = "X", r => r.EvidenceType = "ORAL",
            r => r.SourceReference = "X", r => r.RegulatoryReference = "X", r => r.ValidityMonths = 1, r => r.Scale = "X"];
        Assert.Equal(typeof(CompetenceDefinitionContent).GetProperties().Length, fields.Length);
        foreach (var set in fields) {
            Guid writer = Guid.NewGuid(), other = Guid.NewGuid(); CompetenceDefinitionRevision Row(long revision, string action, Guid actor) { var r = new CompetenceDefinitionRevision { Revision = revision, Action = action, ActorId = actor }; if (revision > 1) set(r); return r; }
            CompetenceDefinitionRevision[] history = [Row(1, "SAVE", other), Row(2, "SAVE", writer), Row(3, "PUBLISH", Guid.NewGuid()), Row(4, "REVISE", other)];
            Assert.True(CompetencePoolEndpoints.Authored(history, writer));
        }
    }

    // F5 with three people: A writes, B submits, A edits after a return, C submits. B did not edit and still does not review.
    [Fact]
    [Trait("Requirement", "SCREENS-MOC")]
    public void An_earlier_submitter_of_a_change_stays_excluded_in_every_later_cycle()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(); var r = new MocRecord { MocNo = "FICTIONAL", ContentJson = "{}", AuthorsJson = RiskCommands.WithAuthor("[]", a) };
        string? Review(Guid actor) => MocPolicy.Review(MocPolicy.InReview, "SAFETY", "APPROVE", "FICTIONAL recorded reason", actor, RiskCommands.AuthorIds(r.AuthorsJson), r.SubmittedBy, []).Failure;
        MocEndpoints.Submitted(r, b, 1); Assert.Equal((b, 1L), (r.SubmittedBy!.Value, r.RiskRevision!.Value));
        MocEndpoints.Reopened(r); Assert.Null(r.SubmittedBy); Assert.Null(r.RiskRevision);
        MocEndpoints.Submitted(r, c, 2);
        foreach (var excluded in new[] { a, b, c }) Assert.Equal("separation_of_duties", Review(excluded));
        Assert.Null(Review(Guid.NewGuid()));
        // A submission without an edit in between replaces the current submitter; the earlier one stays excluded as well.
        MocEndpoints.Submitted(r, a, 2); Assert.Equal("separation_of_duties", Review(c));
    }
}
