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
            "hr.contract.verify", "hr.contract.activate", "hr.employment.approve", "hr.transfer.approve", "hr.rule.approve", "hr.person.account.approve",
            "training.verify", "hr.qualification.decide", "crew.credential.verify"], HrEndpoints.DecisionPermissions);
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
            r => r.SourceReference = "X", r => r.RegulatoryReference = "X", r => r.ValidityMonths = 1, r => r.Scale = "X",
            r => r.Knowledge = "X", r => r.EvaluationCriteria = "X"];
        Assert.Equal(typeof(CompetenceDefinitionContent).GetProperties().Length, fields.Length);
        foreach (var set in fields) {
            Guid writer = Guid.NewGuid(), other = Guid.NewGuid(); CompetenceDefinitionRevision Row(long revision, string action, Guid actor) { var r = new CompetenceDefinitionRevision { Revision = revision, Action = action, ActorId = actor }; if (revision > 1) set(r); return r; }
            CompetenceDefinitionRevision[] history = [Row(1, "SAVE", other), Row(2, "SAVE", writer), Row(3, "PUBLISH", Guid.NewGuid()), Row(4, "REVISE", other)];
            Assert.True(CompetencePoolEndpoints.Authored(history, writer));
        }
    }

    // An invited account is a person only with the whole proof in this request's own snapshot. Every other combination stays closed.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public void An_invited_account_counts_as_a_person_only_with_an_accepted_invitation_and_no_other_membership()
    {
        const string issuer = "https://fictional.example", subject = "fictional-invited"; var actor = Actor([.. HrEndpoints.DecisionPermissions, "hse.risk_method.publish"]);
        var grant = new ProvisionedGrant(1, ["read-only"], [], ["directory.read"], true, false, null, []);
        var snapshot = new MembershipSnapshot(actor.Id, Guid.NewGuid(), Tenant, MembershipStatus.Active, 1, null, null, [], false, grant, true);
        bool Person(MembershipSnapshot? s, bool denied = false, params Membership[] configured) => HumanMembership.Is(new FederationSettings { Memberships = configured }, new(issuer, subject, s, denied), actor);
        Membership Entry(string entrySubject, Guid id, string kind, Guid? tenant = null) => new(issuer, entrySubject, id, tenant ?? Tenant, []) { ActorKind = kind };

        Assert.True(Person(snapshot));
        Assert.True(Person(snapshot, configured: Entry("fictional-other", Guid.NewGuid(), "AI"))); // somebody else's entry changes nothing
        Assert.False(HumanMembership.Is(new FederationSettings(), null, actor)); Assert.False(Person(null)); Assert.False(Person(snapshot, denied: true));
        Assert.False(Person(snapshot with { InvitationAccepted = false })); Assert.False(Person(snapshot with { Grant = null })); Assert.False(Person(snapshot with { IdentityConflict = true }));
        foreach (var status in Enum.GetValues<MembershipStatus>()) Assert.Equal(status == MembershipStatus.Active, Person(snapshot with { Status = status }));
        Assert.False(Person(snapshot with { AccountId = Guid.NewGuid() })); Assert.False(Person(snapshot with { TenantId = Guid.NewGuid() }));
        foreach (var kind in new[] { "Human", "AI", "Service", "Unspecified" })
        {
            Assert.False(Person(snapshot, configured: Entry("fictional-other", actor.Id, kind))); // both kinds of membership for one actor
            Assert.False(Person(snapshot, configured: Entry(subject, Guid.NewGuid(), kind, Guid.NewGuid()))); // the operator entry governs this identity
            Assert.False(Person(snapshot, configured: [Entry("fictional-a", actor.Id, kind), Entry("fictional-b", actor.Id, kind)]));
        }
        // An imported operator membership keeps the operator rule: its snapshot holds no database grant.
        var imported = snapshot with { Grant = null, InvitationAccepted = false };
        Assert.True(Person(imported, configured: Entry(subject, actor.Id, "Human"))); Assert.False(Person(imported, configured: Entry(subject, actor.Id, "AI")));

        // The same rule answers in the request: commands and flags of every module use it.
        var h = Context(actor); Assert.False(HumanMembership.Is(h, actor)); h.Items[MembershipSession.OverlayItem] = new MembershipOverlay(issuer, subject, snapshot, false);
        Assert.True(CertificateRenewalEndpoints.Human(h, actor)); Assert.True(FieldOpsCommands.Human(h, actor)); Assert.True(CertificateExtractionAccess.Human(h, actor)); Assert.True(PilotAccess.Human(h, actor));
        Assert.True(RegulatoryReviewAccess.Human(h, actor)); Assert.True(HrEndpoints.Decides(h, actor, "hr.leave.approve")); Assert.True(RiskTemplateEndpoints.CanPublishMethod(h, actor));
        Assert.False(CertificateRenewalEndpoints.Human(h, Actor())); // never for another actor of the same request
    }

    // An appointment is an operator record. The accepted invitation makes a person, not a Product Owner or a qualified reviewer.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public void An_invited_account_gets_no_appointment()
    {
        var actor = Actor("pilot.gate.read", "pilot.gate.decide", "pilot.program.read", "pilot.program.decide", "regulatory.review.read", "regulatory.review.verdict"); var settings = new FederationSettings();
        Assert.Null(HumanMembership.Configured(settings, actor)); Assert.Empty(PilotAccess.Resolve(settings, actor, DateTimeOffset.UnixEpoch)); Assert.Empty(PilotProgramAccess.Resolve(settings, actor, DateTimeOffset.UnixEpoch));
        foreach (var scope in RegulatoryReviewPolicy.Scopes) Assert.Empty(RegulatoryReviewAccess.Reviewers(settings, actor, scope, DateTimeOffset.UnixEpoch));
    }

    [Theory]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    [InlineData(true, "Human")]
    [InlineData(false, "AI")]
    [InlineData(false, "Service")]
    [InlineData(false, "Unspecified")]
    [InlineData(false, "Human", "Human")]
    [InlineData(false)]
    public void A_risk_decision_is_offered_only_to_exactly_one_human_membership(bool offered, params string[] kinds)
    {
        var actor = Actor("hse.risk.read", "hse.risk.approve", "hse.risk_template.read", "hse.risk_template.publish", "hse.risk_method.publish"); var h = Context(actor, kinds);
        Assert.Equal((offered, offered, offered), (RiskAssessmentEndpoints.CanApprove(h, actor), RiskTemplateEndpoints.CanPublish(h, actor), RiskTemplateEndpoints.CanPublishMethod(h, actor)));
        var reader = Actor("hse.risk.read", "hse.risk_template.read"); var r = Context(reader, "Human"); // the human membership never replaces the permission
        Assert.Equal((false, false, false), (RiskAssessmentEndpoints.CanApprove(r, reader), RiskTemplateEndpoints.CanPublish(r, reader), RiskTemplateEndpoints.CanPublishMethod(r, reader)));
        Assert.False(RiskAssessmentEndpoints.CanApprove(r, null)); Assert.False(RiskTemplateEndpoints.CanPublish(r, null)); Assert.False(RiskTemplateEndpoints.CanPublishMethod(r, null));
    }

    // A wrote revision 1, B submitted it and C published it. D revises it: the copy still contains A's text.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public void Every_author_and_submitter_of_any_revision_stays_excluded_from_publishing_a_risk_template()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        RiskTemplateRevision[] revisions = [new() { Revision = 1, AuthorsJson = RiskCommands.WithAuthor("[]", a), SubmittedBy = b, PublishedBy = c }, new() { Revision = 2, AuthorsJson = RiskCommands.WithAuthor("[]", d) }];
        var authors = RiskTemplateEndpoints.Authors(revisions); Assert.Equal(new[] { a, b, d }.Order(), authors.Order());
        foreach (var excluded in new[] { a, b, d }) Assert.Equal("separation_of_duties", RiskPolicy.TemplateReview(RiskPolicy.InReview, "PUBLISH", excluded, authors, d, "FICTIONAL recorded reason").Failure);
        Assert.Equal(RiskPolicy.Published, RiskPolicy.TemplateReview(RiskPolicy.InReview, "PUBLISH", c, authors, d, "FICTIONAL recorded reason").ToState);
    }

    // Service reports and towage plans use the same revision codes as the risk assessment; a reviewer's own revision does not make an author.
    [Fact]
    [Trait("Requirement", "DECISION-ACTORS-01")]
    public void The_revision_history_names_every_author_of_a_service_report_and_a_towage_plan()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        foreach (var decision in new[] { "VERIFY", "APPROVE", "RETURN" })
            Assert.Equal(new[] { a, b, d }.Order(), RiskPolicy.Authors([(a, "CREATE"), (a, "EDIT"), (b, "SUBMIT"), (c, decision), (d, "AMEND"), (d, "SUBMIT")]).Order());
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
