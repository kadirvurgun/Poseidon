using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Seventh safety QA of NP-01/02 (a95ec3fc). FICTIONAL content only; second persons are accounts linked to new synthetic persons (one active link per person).
// AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    // Finding 1 (the QA repro): an event that pins a critical drill finding is triaged LOW without investigation and closed by its assessor alone. The policy says LOW
    // does not block, but the closure waits for a second person: the shared reader (ReadinessEasing.ClosedEvents, used by the emergency reader and the scenario line)
    // does not count it as closed and the blocker source keeps it as a review item, until a second person confirms.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task A_low_event_that_its_assessor_closed_alone_closes_no_drill_finding_until_a_second_person_confirms()
    {
        await using var host = Host(); using var c = Client(host);
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), second = Guid.NewGuid();
        var policy = await PublishDefinition(c, host.Services, TenantDefinitionPolicy.SeverityPolicy, SafetyEventSeverityPolicy.Code, new("FICTIONAL policy", [], [],
            [new("LOW", SafetyEventSeverityPolicy.NotBlocking), new("MEDIUM", SafetyEventSeverityPolicy.Review), new("HIGH", SafetyEventSeverityPolicy.Blocking), new("CRITICAL", SafetyEventSeverityPolicy.Blocking)]));
        Assert.Equal("PUBLISHED", policy.State);
        SafetyActor(host.Services, reporter, SafetyPermissions); await Token(c);
        var created = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-2)))));
        var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/submit"), new SafetyEventSubmitCommand(created.Version, created.Hash)));
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        var triaged = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "LOW", "NO", "FICTIONAL drill pump finding, judged low")));
        if ((await Changes(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id)).Waiting)
        {
            // A severity below the reporter's claim waits on its own; another person confirms it first, so only the closure is under test.
            SafetyActor(host.Services, Guid.NewGuid(), SafetyPermissions); await Token(c); await ConfirmedChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id);
            SafetyActor(host.Services, lead, SafetyPermissions); await Token(c); triaged = (await c.GetFromJsonAsync<SafetyEventDto>("/api/v1/" + SafetyPath($"/{created.Id}"), Ct))!;
        }
        var closed = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{created.Id}/close"), new SafetyEventReasonCommand(triaged.Version, "FICTIONAL closed by the assessor alone")));
        Assert.Equal("CLOSED", closed.State);
        await using (var db = Db()) Assert.Empty(await ReadinessEasing.ClosedEvents(db, SeedVessel.Id, [created.Id], Ct));
        var blockers = (await c.GetFromJsonAsync<SafetyEventPageDto>("/api/v1/" + SafetyPath(), Ct))!.Blockers!;
        Assert.Contains(blockers.Items, b => b.EventId == created.Id && b.Reason == SafetyEventPolicy.ClosureWaitingReason && b.Waiting && !b.Blocking);
        Assert.NotEqual("NO_OPEN_HIGH_SEVERITY_EVENT", blockers.State);
        // The assessor cannot confirm his own closure; a second person can.
        await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id), HttpStatusCode.Forbidden, "separation_of_duties");
        SafetyActor(host.Services, second, SafetyPermissions); await Token(c); await ConfirmedChange(c, ReadinessEasingPolicy.SafetyEvent, SeedVessel.Id, created.Id);
        await using (var db = Db()) Assert.Equal([created.Id], await ReadinessEasing.ClosedEvents(db, SeedVessel.Id, [created.Id], Ct));
        Assert.DoesNotContain((await c.GetFromJsonAsync<SafetyEventPageDto>("/api/v1/" + SafetyPath(), Ct))!.Blockers!.Items, b => b.EventId == created.Id);
    }

    // Findings 4 and 6: action VERIFY and EFFECTIVENESS compare persons with the owner and the completer; the closure after an investigation compares persons with the reporter.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task Action_steps_and_the_closure_after_an_investigation_compare_persons_with_owner_completer_and_reporter()
    {
        await using var host = Host(); using var c = Client(host);
        Guid reporter = Guid.NewGuid(), lead = Guid.NewGuid(), reviewer = Guid.NewGuid(), owner = Guid.NewGuid(), ownerSecond = Guid.NewGuid(), verifier = Guid.NewGuid(), verifierSecond = Guid.NewGuid(),
            assessor = Guid.NewGuid(), reporterSecond = Guid.NewGuid(), closer = Guid.NewGuid();
        SafetyActor(host.Services, reporter, SafetyEventPolicy.ReportPermission); await Token(c);
        var draft = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, new SafetyEventDraftFields(Category: "NEAR_MISS"))));
        var edited = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}"), new SafetyEventUpdateCommand(draft.Version, NearMiss(DateTimeOffset.UtcNow.AddHours(-3))), update: true));
        var submitted = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(edited.Version, edited.Hash)));
        SafetyActor(host.Services, lead, SafetyPermissions); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/triage"), new SafetyEventTriageCommand(submitted.Version, "TRIAGE", "HIGH", "YES", "FICTIONAL line failure, potential serious injury")));
        Guid factor = Guid.NewGuid(), cause = Guid.NewGuid(), barrier = Guid.NewGuid();
        var opened = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(0, new(null, [], [], [], [], [])), update: true));
        var saved = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation"), new SafetyInvestigationSaveCommand(opened.Investigation!.Version, SafetyInvestigationContent(factor, cause, barrier)), update: true));
        var inReview = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/submit"), new SafetyInvestigationSubmitCommand(saved.Investigation!.Version, saved.Investigation.Hash)));
        SafetyActor(host.Services, reviewer, SafetyPermissions); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/investigation/review"), new SafetyInvestigationReviewCommand(inReview.Investigation!.Version, inReview.Investigation.Hash, "APPROVE", "FICTIONAL findings supported by the records")));
        SafetyMember(host.Services, owner); var actionId = Guid.NewGuid();
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/actions"), new SafetyActionCreateCommand(actionId, "CORRECTIVE", "FICTIONAL inspect lines",
            "FICTIONAL inspect and retire mooring lines per criteria", owner, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14)), [cause], [barrier])));
        var federation = host.Services.GetRequiredService<FederationSettings>(); federation.Memberships = [federation.Memberships[0]];
        SafetyActor(host.Services, owner, SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ActionWritePermission); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/actions/{actionId}/steps"), new SafetyActionStepCommand(1, "COMPLETE", null, "FICTIONAL lines inspected and two retired")));
        // A second account of the owner (who also completed) verifies: the same person.
        await SamePerson(ownerSecond, owner);
        SafetyActor(host.Services, ownerSecond, SafetyPermissions); await Token(c);
        var verify = new SafetyActionStepCommand(2, "VERIFY", "VERIFIED", "FICTIONAL retirement records checked onboard");
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/actions/{actionId}/steps"), verify), HttpStatusCode.Forbidden, "separation_of_duties");
        SafetyActor(host.Services, verifier, SafetyPermissions); await Token(c);
        await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/actions/{actionId}/steps"), verify));
        // A second account of the verifier reviews the effectiveness: the same person.
        await SamePerson(verifierSecond, verifier);
        SafetyActor(host.Services, verifierSecond, SafetyPermissions); await Token(c);
        var effectiveness = new SafetyActionStepCommand(3, "EFFECTIVENESS", "EFFECTIVE", "FICTIONAL no recurrence over the review window");
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/actions/{actionId}/steps"), effectiveness), HttpStatusCode.Forbidden, "separation_of_duties");
        SafetyActor(host.Services, assessor, SafetyPermissions); await Token(c);
        var effective = await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/actions/{actionId}/steps"), effectiveness));
        Assert.Empty(effective.ClosureBlockers);
        // Finding 4: a second account of the reporter closes the event: the same person (an ended link counts).
        await SamePerson(reporterSecond, reporter);
        SafetyActor(host.Services, reporterSecond, SafetyPermissions); await Token(c);
        var close = new SafetyEventReasonCommand(effective.Version, "FICTIONAL all actions verified and effective");
        await AssertCode(await Send(c, SafetyPath($"/{draft.Id}/close"), close), HttpStatusCode.Forbidden, "separation_of_duties");
        SafetyActor(host.Services, closer, SafetyPermissions); await Token(c);
        Assert.Equal("CLOSED", (await RiskOk<SafetyEventDto>(await Send(c, SafetyPath($"/{draft.Id}/close"), close))).State);
        await using var db = Db(); Assert.Equal([draft.Id], await ReadinessEasing.ClosedEvents(db, SeedVessel.Id, [draft.Id], Ct));
    }

    // Finding 2: the departure technical input (PMS command center) counts a defect closure only as GO does. A closure that the person-checked reader no longer counts
    // (HR found that the closer is the person who recorded the corrective action) is a critical item again, never quiet.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task The_departure_technical_input_counts_a_defect_closure_only_through_the_person_checked_reader()
    {
        await using var host = Host(); using var c = Client(host);
        Guid engineer = Guid.NewGuid(), verifier = Guid.NewGuid(), second = Guid.NewGuid(), chief = Guid.NewGuid();
        TechActor(host.Services, engineer, TechnicalRecordPermissions); await Token(c);
        var defect = await CriticalDefect(c); await Token(c);
        var started = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/start"), new DefectLifecycleCommand(0, DefectRevision: defect.Revision)));
        var assessed = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/assess"), new DefectLifecycleCommand(started.Revision, "Critical", Text: "FICTIONAL loss of steering risk")));
        var guarded = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/safeguards"), new DefectLifecycleCommand(assessed.Revision, MeasureKind: "SAFEGUARD", Text: "FICTIONAL standby steering pump", Temporary: false)));
        var acted = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/actions"), new DefectLifecycleCommand(guarded.Revision, Text: "FICTIONAL replaced hydraulic hose")));
        TechActor(host.Services, second, "equipment.read", "defect.read", "defect.verify", "defect.effectiveness"); await Token(c);
        var verified = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/verify"), new DefectLifecycleCommand(acted.Revision, Text: "FICTIONAL pressure test held", Outcome: "VERIFIED")));
        var effective = await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/effectiveness"), new DefectLifecycleCommand(verified.Revision, Text: "FICTIONAL no recurrence", Outcome: "EFFECTIVE")));
        TechActor(host.Services, chief, "equipment.read", "defect.read", "defect.close"); await Token(c);
        Assert.Equal("CLOSED", (await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, "/close"), new DefectLifecycleCommand(effective.Revision, Text: "FICTIONAL returned to service")))).Stage);
        async Task<PmsCommandItem?> Alert()
        {
            TechActor(host.Services, verifier, TechnicalRecordPermissions); await Token(c);
            return (await c.GetFromJsonAsync<PmsCommandCenterDto>($"/api/v1/pms/command-center?vesselId={SeedVessel.Id}", Ct))!.Sections.Single(s => s.Key == "condition_alerts").Items.SingleOrDefault(i => i.SourceId == defect.Id);
        }
        Assert.Null(await Alert());
        // The closer was a second account of the engineer all along (an ended link counts): GO and RELEASE both read the defect as open.
        await LinkTo(chief, await AnyPerson(engineer), ended: true);
        await using (var db = Db()) Assert.Empty(await DefectLifecycleReader.ClosedRevisions(db, SeedVessel.Id, [defect.Id], Ct));
        var alert = await Alert();
        Assert.NotNull(alert); Assert.Equal("CRITICAL", alert!.Severity); Assert.Contains(alert.Why, w => w.Code == PmsCommandCenterPolicy.ClosureUnconfirmed);
    }

    // A person the account is linked to (an approved link; an ended one counts).
    private async Task<Guid> AnyPerson(Guid account)
    {
        await using var db = Db(); return await db.HrPersonAccounts.Where(l => l.AccountId == account && l.ApprovedBy != null).OrderBy(l => l.CreatedAt).Select(l => l.PersonId).FirstAsync(Ct);
    }

    // Finding 2: the tow equipment reader counts a verification for GO only while the verifier is another person than every writer of the item.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task A_tow_equipment_verification_counts_for_go_only_while_the_verifier_is_another_person_than_the_declarer()
    {
        using var host = ReadinessHost(true); using var c = Client(host); await Token(c);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var declarer = settings.Memberships[0].ActorId;
        // Absent equipment has no SWL, test dates, asset or certificate (TowEquipmentPolicy.Invalid refuses them with validation_failed).
        var inputs = new TowEquipmentInputs("Winch", "FICTIONAL spare winch", null, null, null, TowEquipmentPolicy.NotFitted, true, null, null, null);
        TowEquipmentDto saved;
        using (var declared = await Send(c, $"tug-tow-equipment?vessel={Tug.Id}", new TowEquipmentSaveCommand(Guid.NewGuid(), null, inputs)))
        { Assert.True(declared.IsSuccessStatusCode, await declared.Content.ReadAsStringAsync(Ct)); saved = (await declared.Content.ReadFromJsonAsync<TowEquipmentDto>(Ct))!; }
        var master = Guid.NewGuid(); settings.Memberships[0] = settings.Memberships[0] with { ActorId = master }; await Token(c);
        using (var verify = await Send(c, $"tug-tow-equipment/{saved.Id}/verifications?vessel={Tug.Id}", new TowEquipmentVerifyCommand(saved.Version, saved.Revision, "VERIFIED", ChiefEngineerGrant)))
            Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        async Task<string> Reason() => (await c.GetFromJsonAsync<TowEquipmentView>($"/api/v1/tug-equipment-readiness?vessel={Tug.Id}", Ct))!.Assessment.Items.Single(i => i.Id == saved.Id).Check.Reason;
        Assert.Equal("Winch:NotFittedPlanRequirementUnknown", await Reason());
        // HR finds that the declarer is a second account of the verifier: the verification no longer counts.
        await LinkTo(declarer, await ActivePerson(master), ended: true);
        Assert.Equal("Winch:ChiefEngineerVerificationMissing", await Reason());
    }
}
