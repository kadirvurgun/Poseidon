using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// Eighth safety QA of NP-01/02 (1ebacb58). FICTIONAL content only; second persons are accounts linked to new synthetic persons.
// AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    // Finding 1: a recorded certificate "Verified" counts for RELEASE (CertificateAssertions.Decorate -> departure CERTIFICATE_VALID_VERIFIED) only while the verifier and
    // every writer of the certificate are distinct resolved persons. HR later finds that the writer is a second account of the verifier: the assertion is no longer current,
    // so the departure reads CERTIFICATE_HUMAN_VERIFICATION_MISSING (UNKNOWN), never CERTIFICATE_VALID_VERIFIED.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task A_recorded_certificate_verification_stops_counting_once_the_writer_is_known_as_the_verifiers_person()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-np01-qa8-certificate-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var scanner = new ScanPeer("stream: OK\0", repeat: true); await using var host = FileHost(root, scanner.Port); using var client = Client(host);
            FilePermissions(host.Services); CertificatePermissions(host.Services); await Token(client); var certificate = await CertificateWithScannedFile(client);
            var writer = (await client.GetFromJsonAsync<EffectiveAccessDto>("/api/v1/access/me", Ct))!.ActorId;
            var verifier = Guid.NewGuid(); await SamePerson(verifier);
            Be(host.Services, verifier); var grant = AssertionAppointment(host.Services, certificate.Id); await Token(client);
            var head = (await client.GetFromJsonAsync<CertificateAssertionCapabilities>("/api/v1/" + CertificatePath(certificate.Id) + "/verification-capabilities", Ct))!;
            using (var verified = await Send(client, AssertionPath(certificate.Id), new CertificateAssertionCommand(certificate.Version, certificate.Revision, head.AssertionVersion, grant.Id, "Verified", "FICTIONAL independent document check")))
                Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
            async Task<CertificateVerificationDto> Read() => (await client.GetFromJsonAsync<CertificateDto>("/api/v1/" + CertificatePath(certificate.Id), Ct))!.Verification!;
            var before = await Read(); Assert.True(before.Current); Assert.Equal("VERIFIED", StandardReportEndpoints.Verification(before));
            // The writer was a second account of the verifier all along (an ended link counts).
            await LinkTo(writer, await ActivePerson(verifier), ended: true);
            var after = await Read();
            Assert.Equal("Verified", after.State); Assert.False(after.Current); Assert.Equal("NOT_CURRENT", StandardReportEndpoints.Verification(after));
            Assert.Contains("RECORDED_ASSERTION_NOT_CURRENT", after.Blockers);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    // Finding 2: a reporter or uploader who left without a person link can be identified again. One HR person proposes a link of the former account to the ended employment,
    // another linked person approves it; the approved link is Ended from birth: it resolves the account to the person and grants nothing.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task Hr_a_historical_link_of_a_leaver_is_proposed_by_one_person_approved_by_another_and_only_identifies()
    {
        await using var authorHost = HrHost(extra: HrFollowUp); await using var approverHost = HrHost(approver: true, extra: HrFollowUp);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var tenant = seed.Tenants[0].Id; var leaver = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
        // The former account: an operator membership declared Human, no longer able to act (no role).
        foreach (var h in new[] { authorHost, approverHost })
        {
            var settings = h.Services.GetRequiredService<FederationSettings>();
            settings.Memberships = [.. settings.Memberships, new Membership("https://directory-test.example", "fictional-leaver", leaver, tenant, ["directory.read"]) { ActorKind = "Human" }];
        }
        Guid person = Guid.NewGuid(), employment = Guid.NewGuid();
        await using (var db = Db())
        {
            db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" });
            db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
                StartAt = now.AddDays(-400), EndAt = now.AddDays(-30), State = "Ended", ActivatedBy = "synthetic-hr-approver", ActivatedAt = now.AddDays(-400), CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-400) });
            await db.SaveChangesAsync(Ct);
        }
        await HrLinkPrecondition(HrApprover, active: true); await HrLinkPrecondition(actorId, active: false);
        // An account nobody knows as a human account is never linked.
        Assert.Equal("validation_failed", await HrRefused(author, "person-accounts", new { employmentId = employment, accountId = Guid.NewGuid() }, HttpStatusCode.BadRequest));
        var proposed = await HrJson(await HrSend(author, "hr/person-accounts", new { employmentId = employment, accountId = leaver }));
        Assert.Equal("Proposed", proposed.GetProperty("state").GetString());
        var path = $"person-accounts/{proposed.GetProperty("id").GetGuid()}/decision";
        // No single-person route: the proposer never approves.
        await HrJson(await HrSend(author, "hr/" + path, new { expectedVersion = HrVersion(proposed), action = "Approve", reasonCode = (string?)null }), HttpStatusCode.Forbidden);
        var approved = await HrStep(approver, path, proposed, "Approve");
        Assert.Equal("Ended", approved.GetProperty("state").GetString());
        Assert.DoesNotContain("End", HrActions(approved));
        await using (var db = Db())
        {
            Assert.Contains(leaver, await PersonAccounts.Resolved(db, [leaver], Ct));
            Assert.False(await PersonAccounts.Linked(db, leaver, Ct));
            Assert.Equal([person], await PersonAccounts.Persons(db, leaver, Ct));
            var link = await db.HrPersonAccounts.AsNoTracking().SingleAsync(l => l.AccountId == leaver, Ct);
            Assert.Equal(("Ended", HrApprover.ToString(), HrApprover.ToString()), (link.State, link.ApprovedBy, link.EndedBy));
            Assert.True(await db.HrStateChanges.AsNoTracking().AnyAsync(s => s.SubjectId == link.Id && s.FromState == "Proposed" && s.ToState == "Ended", Ct));
        }
        await HrEndLinkPrecondition(HrApprover);
    }

    // Finding 5: the authors of the control are compared with the verifier both ways: an unlinked control author is UNKNOWN, a verifier linked to the person of a control
    // author is the same person, and a control author linked to the person of the verifier is the same person.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task An_evidence_verification_compares_the_control_authors_with_the_verifier_both_ways()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var me = settings.Memberships[0]; var author = Guid.NewGuid(); PersonLinks.Skip(author);
        var pin = new RequirementPin(RegulatoryRegisterFixtures.RequirementId(seed.Tenants[0].Id), 1, RegulatoryRegisterFixtures.SourceId(seed.Tenants[0].Id), 1);
        settings.Memberships[0] = me with { ActorId = author }; await Token(c);
        var co = await GraphSave(c, "controls", GraphCommand() with { Requirements = [pin] });
        settings.Memberships[0] = me; await Token(c);
        var ev = await GraphSave(c, "evidence", GraphCommand() with { Requirements = [pin], Links = [new("Control", co.Id, co.Revision, co.Version)] });
        ProvisionSyntheticHuman(host.Services, ev.Id, co.Id); var pending = await PendingReview(c, host.Services, ev, co);
        async Task<string> Verify(Guid who)
        {
            ProvisionSyntheticHuman(host.Services, ev.Id, co.Id, newActor: who); await Token(c);
            using var response = await Send(c, GraphRoute($"verifications/{pending.Id}/events"), (await CurrentReviewCommand(c, host.Services, ev, co, pending, "human.verify")) with { State = "VERIFIED", ReasonCode = "HUMAN_VERIFIED" });
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); return await response.Content.ReadAsStringAsync(Ct);
        }
        var verifier = Guid.NewGuid();
        Assert.Contains(PersonAccounts.WriterLinkRequired, await Verify(verifier));
        // HR knows the control author as a person of its own: two persons, the verification reaches its next check.
        await HrLinkPrecondition(author, active: false);
        Assert.Contains("authoritative_evaluation_unavailable", await Verify(verifier));
        // A verifier whose account HR links to the control author's person: the same person.
        var second = Guid.NewGuid(); await LinkTo(second, await AnyPerson(author), ended: false);
        Assert.Contains("separation_of_duties", await Verify(second));
        // The control author turns out to be a second account of the first verifier: the same person.
        await LinkTo(author, await ActivePerson(verifier), ended: true);
        Assert.Contains("separation_of_duties", await Verify(verifier));
        await using var db = Db(); Assert.DoesNotContain(await db.HumanReviewEvents.Where(e => e.Id == pending.Id).ToArrayAsync(Ct), e => e.State == "VERIFIED");
    }

    // Finding 5: IN_FORCE compares the reviewer with every author of the rule up to the revision under review, not only the latest one, by account and by person.
    [Fact]
    [Trait("Requirement", "NP-01")]
    [Trait("Requirement", "NP-02")]
    public async Task In_force_is_refused_to_the_author_of_an_earlier_rule_revision_and_to_a_second_account_of_that_author()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var me = settings.Memberships[0] with { Permissions = [.. GraphPermissions, "rules.write", "applicability.evaluate"] };
        var early = Guid.NewGuid(); settings.Memberships[0] = me with { ActorId = early }; await Token(c);
        var (rule, source, _) = await AdmissionInputs(c);
        // A later revision of the rule by another account: the latest author is no longer the early one.
        settings.Memberships[0] = me; await Token(c);
        using (var amended = await Send(c, $"rules/{rule.Current.Id}", new RuleAuthorCommand(rule.Version, ApplicabilityEngine.Contract, FictionalRule(2), rule.Current.SourceId, rule.Current.SourceRevision,
                   rule.Current.RequirementId, rule.Current.RequirementRevision, "AUTHORING_CORRECTION"), update: true))
        { Assert.Equal(HttpStatusCode.OK, amended.StatusCode); rule = (await amended.Content.ReadFromJsonAsync<RuleDraftDto>(Ct))!; }
        Assert.Equal(2L, rule.Current.Revision);
        var author = Guid.NewGuid(); RegulatoryHuman(host.Services, rule.Current.Id, source.Current.Id, source.Current.Revision, author); await Token(c);
        var content = new QualificationContent(Convert.ToBase64String("FICTIONAL source bytes, no maritime authority"u8.ToArray()), "FICTIONAL publisher", "1", author, ReviewRole,
            "FICTIONAL software review", [new("vessel.flag", "Declared")], new(ReviewRole, "FICTIONAL frequency", "FICTIONAL evidence policy", "FICTIONAL independent review", 24, false, false, "synthetic/policy"),
            ImpactReview: "FICTIONAL impact review", PrimarySource: SyntheticPrimarySource);
        var draft = await Qualify(c, host.Services, rule, "DRAFT", content);
        var owner = settings.Memberships[0] with { Subject = "synthetic-non-session-owner" }; settings.Memberships = [settings.Memberships[0], owner];
        var future = await Advance(c, host.Services, rule, source, draft, "FUTURE_EFFECTIVE", Guid.NewGuid(), Guid.NewGuid());
        async Task<HttpResponseMessage> InForce(Guid who)
        {
            RegulatoryHuman(host.Services, rule.Current.Id, source.Current.Id, source.Current.Revision, who); await Token(c);
            var grant = host.Services.GetRequiredService<FederationSettings>().Memberships[0].RegulatoryAuthorities.Single(g => g.VesselId == null);
            return await Send(c, $"regulatory-source-governance/{rule.Current.Id}/events", new QualificationCommand(future.Version, rule.Current.Revision, grant.Id, "IN_FORCE", null, SyntheticTransitionEvidence));
        }
        await AssertCode(await InForce(early), HttpStatusCode.Conflict, "independent_reviewer_required");
        var earlySecond = Guid.NewGuid(); await SamePerson(early, earlySecond);
        await AssertCode(await InForce(earlySecond), HttpStatusCode.Conflict, "independent_reviewer_required");
        using var accepted = await InForce(Guid.NewGuid()); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    // Finding 5 (QA7 finding 4): the investigation APPROVE compares persons with every uploader of an investigation file, not only accounts.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task An_investigation_approval_is_refused_to_a_second_account_of_an_investigation_file_uploader()
    {
        var root = Path.Combine(Path.GetTempPath(), "poseidon-np01-qa8-files-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            using var clean = new ScanPeer("stream: OK\0", repeat: true);
            await using var host = HrWithFiles(Host(), root, clean.Port); using var c = Client(host);
            Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), uploader = Guid.NewGuid(), uploaderSecond = Guid.NewGuid(); var now = DateTimeOffset.UtcNow;
            SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
            var draft = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(now.AddHours(-2)))));
            var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
            SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
            await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "HIGH", "YES", "FICTIONAL potential for serious injury")));
            var opened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(0, new(null, [], [], [], [], [])), update: true));
            var saved = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"),
                new SafetyInvestigationSaveCommand(opened.Investigation!.Version, SafetyInvestigationContent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())), update: true));
            SafetyActor(host.Services, uploader, SafetyPermissions); await Token(c);
            var added = await RiskOk<SafetyEventFileDto>(await Send(c, SafetyPath($"/{draft.Id}/files"), SafetyStage("INVESTIGATION")));
            added = await RiskOk<SafetyEventFileDto>(await SafetyPutFile(c, SafetyPath($"/{draft.Id}/files/{added.Id}/bytes"))); Assert.Equal(uploader, added.UploadedBy);
            SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
            var sent = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/submit"), new SafetyInvestigationSubmitCommand(saved.Investigation!.Version, saved.Investigation.Hash)));
            var review = new SafetyInvestigationReviewCommand(sent.Investigation!.Version, sent.Investigation.Hash, "APPROVE", "FICTIONAL findings supported by the records");
            // A second account of the uploader (an ended link counts): another account, the same person.
            await SamePerson(uploader, uploaderSecond);
            SafetyActor(host.Services, uploaderSecond, SafetyPermissions); await Token(c);
            await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review), HttpStatusCode.Forbidden, "separation_of_duties");
            SafetyActor(host.Services, Guid.NewGuid(), SafetyPermissions); await Token(c);
            Assert.Equal("APPROVED", (await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review))).Investigation!.State);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    // Finding 5 (QA7 finding 4): a closure that waits for a second person is never confirmed by a second account of the reporter.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task A_waiting_closure_is_not_confirmed_by_a_second_account_of_the_reporter()
    {
        await using var host = Host(); using var c = Client(host);
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), reporterSecond = Guid.NewGuid(), second = Guid.NewGuid();
        var policy = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.SeverityPolicy, SafetyEventSeverityPolicy.Code, new("FICTIONAL policy", [], [],
            [new("LOW", SafetyEventSeverityPolicy.NotBlocking), new("MEDIUM", SafetyEventSeverityPolicy.Review), new("HIGH", SafetyEventSeverityPolicy.Blocking), new("CRITICAL", SafetyEventSeverityPolicy.Blocking)]));
        Assert.Equal("PUBLISHED", policy.State);
        SafetyActor(host.Services, reporter, SafetyPermissions); await Token(c);
        var created = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)))));
        var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/submit"), new SafetyEventSubmitCommand(created.Version, created.Hash)));
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        var triaged = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "LOW", "NO", "FICTIONAL minor finding, judged low")));
        if ((await Changes(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id)).Waiting)
        {
            SafetyActor(host.Services, Guid.NewGuid(), SafetyPermissions); await Token(c); await ConfirmedChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id);
            SafetyActor(host.Services, lead, SafetyPermissions); await Token(c); triaged = (await c.GetFromJsonAsync<SafetyEventDto>("/api/v1/" + SafetyPath($"/{created.Id}"), Ct))!;
        }
        Assert.Equal("CLOSED", (await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/close"), new SafetyEventReasonCommand(triaged.Version, "FICTIONAL closed by the assessor alone")))).State);
        // The reporter has a second account (an ended link counts): it never confirms the closure of the own report.
        await SamePerson(reporter, reporterSecond);
        SafetyActor(host.Services, reporterSecond, SafetyPermissions); await Token(c);
        await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id, link: false), HttpStatusCode.Forbidden, "separation_of_duties");
        await using (var db = Db()) Assert.Empty(await ReadinessEasing.ClosedEvents(db, SeedVessel.Id, [created.Id], Ct));
        SafetyActor(host.Services, second, SafetyPermissions); await Token(c); await ConfirmedChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id);
        await using (var db = Db()) Assert.Equal([created.Id], await ReadinessEasing.ClosedEvents(db, SeedVessel.Id, [created.Id], Ct));
    }
}
