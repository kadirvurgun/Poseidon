using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Sixth safety QA of NP-01/02 (a8970294): every second-person step that can make RELEASE or GO ready compares persons both ways (PersonAccounts.Distinct), and the
// readers count such a step only when it did (PersonAccounts.Counted). Each test is refused before HR knows the persons and allowed with two linked persons.
// FICTIONAL content only; the links are a test-side HR precondition (synthetic persons, one new person per call).
public sealed partial class DirectoryWorkspaceTests
{
    private const string HrPrecondition = "hr-precondition";
    // An approved link to a new synthetic person; active: the account decides, otherwise an ended link that only resolves the account. Idempotent per account.
    private async Task HrLinkPrecondition(Guid account, bool active)
    {
        await using var db = Db(); var tenant = seed.Tenants[0].Id; var now = DateTimeOffset.UtcNow;
        if (await db.HrPersonAccounts.AnyAsync(l => l.AccountId == account && l.ApprovedBy != null && (!active || l.State == "Active"), Ct)) return;
        var person = Guid.NewGuid(); var employment = Guid.NewGuid();
        db.Persons.Add(new() { TenantId = tenant, Id = person, Provenance = "SyntheticUnverified" });
        db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
            StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = active ? "Active" : "Ended",
            Authors = [HrPrecondition], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now, EndedBy = active ? null : "synthetic-approver", EndedAt = active ? null : now });
        await db.SaveChangesAsync(Ct);
    }
    // HR ends the precondition link again; it stays approved, so the account keeps its person.
    private async Task HrEndLinkPrecondition(Guid account)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow;
        foreach (var link in await db.HrPersonAccounts.Where(l => l.AccountId == account && l.State == "Active" && l.Authors.Contains(HrPrecondition)).ToArrayAsync(Ct)) { link.State = "Ended"; link.EndedBy = "synthetic-approver"; link.EndedAt = now; }
        await db.SaveChangesAsync(Ct);
    }
    private async Task<Guid> ActivePerson(Guid account)
    {
        await using var db = Db(); return await db.HrPersonAccounts.Where(l => l.AccountId == account && l.State == "Active").Select(l => l.PersonId).SingleAsync(Ct);
    }

    // Finding 1: an unlinked second account of the writer verifies the evidence (minimum manning, crew role, tow equipment documents): refused until HR knows the writer,
    // refused as the same person when the writer turns out to be the verifier's person; with two persons the verification goes on to its own next check.
    [Fact]
    [Trait("Requirement", "NP-01")]
    [Trait("Requirement", "NP-02")]
    public async Task An_evidence_verification_compares_persons_with_the_writer_and_the_submitter()
    {
        await using var host = Host(); using var c = Client(host); GraphPermissionsForTest(host.Services); await Token(c); var (ev, co) = await ReviewInputs(c);
        PersonLinks.Skip(actorId); // the writer and submitter of the evidence has no person link yet
        ProvisionSyntheticHuman(host.Services, ev.Id, co.Id); var pending = await PendingReview(c, host.Services, ev, co);
        var verifier = Guid.NewGuid(); ProvisionSyntheticHuman(host.Services, ev.Id, co.Id, newActor: verifier);
        async Task<HttpResponseMessage> Verify() => await Send(c, GraphRoute($"verifications/{pending.Id}/events"),
            (await CurrentReviewCommand(c, host.Services, ev, co, pending, "human.verify")) with { State = "VERIFIED", ReasonCode = "HUMAN_VERIFIED" });
        using (var unlinked = await Verify()) { Assert.Equal(HttpStatusCode.Conflict, unlinked.StatusCode); Assert.Contains(PersonAccounts.WriterLinkRequired, await unlinked.Content.ReadAsStringAsync(Ct)); }
        // HR links the writer to a person of its own: two persons, the verification reaches its next check.
        await SamePerson(actorId);
        using (var known = await Verify()) { Assert.Equal(HttpStatusCode.Conflict, known.StatusCode); Assert.Contains("authoritative_evaluation_unavailable", await known.Content.ReadAsStringAsync(Ct)); }
        // The writer was a second account of the verifier all along (an ended link counts): the same person.
        await LinkTo(actorId, await ActivePerson(verifier), ended: true);
        using (var same = await Verify()) { Assert.Equal(HttpStatusCode.Conflict, same.StatusCode); Assert.Contains("separation_of_duties", await same.Content.ReadAsStringAsync(Ct)); }
        await using var db = Db(); Assert.DoesNotContain(await db.HumanReviewEvents.Where(e => e.Id == pending.Id).ToArrayAsync(Ct), e => e.State == "VERIFIED");
    }

    // Finding 2: a critical defect is verified, reviewed and closed only by persons other than those who recorded the corrective action, and the tug GO reader counts
    // a closure only while that holds.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task A_critical_defect_closure_compares_persons_with_the_action_and_the_reader_counts_only_such_a_closure()
    {
        await using var host = Host(); using var c = Client(host);
        Guid engineer = Guid.NewGuid(), verifier = Guid.NewGuid(), second = Guid.NewGuid(), chief = Guid.NewGuid(); PersonLinks.Skip(engineer);
        TechActor(host.Services, engineer, TechnicalRecordPermissions); await Token(c);
        var defect = await CriticalDefect(c); await Token(c);
        var started = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/start"), new DefectLifecycleCommand(0, DefectRevision: defect.Revision)));
        var assessed = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/assess"), new DefectLifecycleCommand(started.Revision, "Critical", Text: "FICTIONAL loss of steering risk")));
        var guarded = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/safeguards"), new DefectLifecycleCommand(assessed.Revision, MeasureKind: "SAFEGUARD", Text: "FICTIONAL standby steering pump", Temporary: false)));
        var acted = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/actions"), new DefectLifecycleCommand(guarded.Revision, Text: "FICTIONAL replaced hydraulic hose")));
        TechActor(host.Services, verifier, "equipment.read", "defect.read", "defect.verify", "defect.effectiveness"); await Token(c);
        var verify = new DefectLifecycleCommand(acted.Revision, Text: "FICTIONAL pressure test held", Outcome: "VERIFIED");
        Assert.False((await c.GetFromJsonAsync<DefectLifecycleDto>("/api/v1/" + Lifecycle(defect.Id), Ct))!.Can.Verify);
        await AssertCode(await Send(c, Lifecycle(defect.Id, "/verify"), verify), HttpStatusCode.Conflict, PersonAccounts.WriterLinkRequired);
        // The engineer was a second account of the verifier: the same person, refused with the module's own code.
        await LinkTo(engineer, await ActivePerson(verifier), ended: true);
        await AssertCode(await Send(c, Lifecycle(defect.Id, "/verify"), verify), HttpStatusCode.Forbidden, "separation_of_duties");
        // Another person verifies, reviews the effectiveness, and a third closes.
        TechActor(host.Services, second, "equipment.read", "defect.read", "defect.verify", "defect.effectiveness"); await Token(c);
        var verified = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/verify"), verify));
        var effective = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/effectiveness"), new DefectLifecycleCommand(verified.Revision, Text: "FICTIONAL no recurrence", Outcome: "EFFECTIVE")));
        TechActor(host.Services, chief, "equipment.read", "defect.read", "defect.close"); await Token(c);
        var closed = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/close"), new DefectLifecycleCommand(effective.Revision, Text: "FICTIONAL returned to service")));
        Assert.Equal("CLOSED", closed.Stage);
        await using (var db = Db()) Assert.True((await DefectLifecycleReader.ClosedRevisions(db, SeedVessel.Id, [defect.Id], Ct)).ContainsKey(defect.Id));
        // Later HR finds that the closing account belongs to the engineer's person: the closure no longer counts for GO.
        await LinkTo(chief, await ActivePerson(verifier), ended: true);
        await using (var db = Db()) Assert.Empty(await DefectLifecycleReader.ClosedRevisions(db, SeedVessel.Id, [defect.Id], Ct));
    }

    // Finding 3: the review of the investigation of a high event compares persons with its author.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task An_investigation_approval_compares_persons_with_the_investigator()
    {
        await using var host = Host(); using var c = Client(host);
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), reviewer = Guid.NewGuid(), other = Guid.NewGuid(); PersonLinks.Skip(lead);
        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var draft = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, new SafetyEventDraftFields(Category: "NEAR_MISS"))));
        var edited = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}"), new SafetyEventUpdateCommand(draft.Version, NearMiss(DateTimeOffset.UtcNow.AddHours(-3))), update: true));
        var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(edited.Version, edited.Hash)));
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "HIGH", "YES", "FICTIONAL line failure, potential serious injury")));
        var opened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(0, new(null, [], [], [], [], [])), update: true));
        var saved = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"),
            new SafetyInvestigationSaveCommand(opened.Investigation!.Version, SafetyInvestigationContent(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())), update: true));
        var inReview = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/submit"), new SafetyInvestigationSubmitCommand(saved.Investigation!.Version, saved.Investigation.Hash)));
        var review = new SafetyInvestigationReviewCommand(inReview.Investigation!.Version, inReview.Investigation.Hash, "APPROVE", "FICTIONAL findings supported by the records");
        SafetyActor(host.Services, reviewer, SafetyPermissions); await Token(c);
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review), HttpStatusCode.Conflict, PersonAccounts.WriterLinkRequired);
        await LinkTo(lead, await ActivePerson(reviewer), ended: true); // the investigator was a second account of the reviewer
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review), HttpStatusCode.Forbidden, "separation_of_duties");
        SafetyActor(host.Services, other, SafetyPermissions); await Token(c);
        var approved = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), review));
        Assert.Equal(("ACTION_TRACKING", "APPROVED"), (approved.State, approved.Investigation!.State));
    }

    // Finding 4: a person-account link is approved by a linked person who is neither the proposer's person nor the person being linked; never by accounts alone.
    [Fact]
    [Trait("Requirement", "NP-01")]
    [Trait("Requirement", "NP-02")]
    public async Task Hr_a_link_approval_needs_a_linked_approver_a_known_proposer_and_another_person()
    {
        await using var authorHost = HrHost(extra: HrFollowUp); await using var approverHost = HrHost(approver: true, extra: HrFollowUp);
        using var author = Client(authorHost); using var approver = Client(approverHost); await Token(author); await Token(approver);
        var (_, one, onePerson) = await HrActiveEmployment(author, approver);
        await HrEndLinkPrecondition(HrApprover);
        var proposed = await HrJson(await HrSend(author, "hr/person-accounts", new { employmentId = one, accountId = actorId }));
        var path = $"person-accounts/{proposed.GetProperty("id").GetGuid()}/decision";
        // No active link of the approver: nobody can tell its accounts apart.
        if (!await AnyActive(HrApprover)) Assert.Equal(PersonAccounts.LinkRequired, await HrStepRefused(approver, path, proposed, "Approve", HttpStatusCode.Conflict));
        await HrLinkPrecondition(HrApprover, active: true);
        // The proposer is not known as a person yet.
        Assert.False(await AnyResolved(actorId)); Assert.Equal(PersonAccounts.WriterLinkRequired, await HrStepRefused(approver, path, proposed, "Approve", HttpStatusCode.Conflict));
        // The approver was once linked to the person being linked (an ended link counts): the same person.
        await using (var db = Db())
        {
            var now = DateTimeOffset.UtcNow; var employment = await db.Employments.Where(e => e.Id == one).Select(e => new { e.Id, e.LegalEntityId }).SingleAsync(Ct);
            db.HrPersonAccounts.Add(new() { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), EmploymentId = employment.Id, PersonId = onePerson, LegalEntityId = employment.LegalEntityId, AccountId = HrApprover, State = "Ended",
                Authors = [HrPrecondition], CreatedBy = "synthetic-test", CreatedAt = now.AddDays(-2), ApprovedBy = "synthetic-approver", ApprovedAt = now.AddDays(-2), EndedBy = "synthetic-approver", EndedAt = now.AddDays(-1) });
            await db.SaveChangesAsync(Ct);
        }
        await HrLinkPrecondition(actorId, active: false);
        Assert.Equal("separation_of_duties", await HrStepRefused(approver, path, proposed, "Approve", HttpStatusCode.Forbidden));
        Assert.DoesNotContain("Approve", HrActions(Assert.Single((await HrGet(approver, $"hr/person-accounts?employmentId={one}")).GetProperty("items").EnumerateArray(), x => x.GetProperty("state").GetString() == "Proposed")));
        await HrStep(author, $"person-accounts/{proposed.GetProperty("id").GetGuid()}/status", proposed, "Cancel", "EnteredByMistake");
        // Another employment (a new person): the approver is a different, linked person and the proposer is known, so the link is approved.
        var (_, two, _) = await HrActiveEmployment(author, approver);
        var next = await HrJson(await HrSend(author, "hr/person-accounts", new { employmentId = two, accountId = actorId }));
        var approved = await HrStep(approver, $"person-accounts/{next.GetProperty("id").GetGuid()}/decision", next, "Approve");
        Assert.Equal("Active", approved.GetProperty("state").GetString());
        await HrStep(approver, $"person-accounts/{next.GetProperty("id").GetGuid()}/status", approved, "End", "Other");
        await HrEndLinkPrecondition(HrApprover);
    }
    private async Task<bool> AnyActive(Guid account) { await using var db = Db(); return await db.HrPersonAccounts.AnyAsync(l => l.AccountId == account && l.State == "Active" && l.ApprovedBy != null, Ct); }
    private async Task<bool> AnyResolved(Guid account) { await using var db = Db(); return await db.HrPersonAccounts.AnyAsync(l => l.AccountId == account && l.ApprovedBy != null, Ct); }
}
