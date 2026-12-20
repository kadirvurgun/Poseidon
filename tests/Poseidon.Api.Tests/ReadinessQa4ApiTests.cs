using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Fourth safety QA of NP-01/02 (b0232cdf): every finding has a regression step here or in the named test. FICTIONAL content only.
public sealed partial class DirectoryWorkspaceTests
{
    // An approved link between an account and one exact person; ended links count for separation of duties.
    private async Task LinkTo(Guid account, Guid person, bool ended)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow; var employment = Guid.NewGuid();
        db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
            StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
        db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = ended ? "Ended" : "Active",
            Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now, EndedBy = ended ? "synthetic-approver" : null, EndedAt = ended ? now : null });
        await db.SaveChangesAsync(Ct);
    }

    // Finding 5 and 6: the holder of a credential never verifies it, also through an ended link; an account without a person link is refused with its own code.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task The_holder_never_verifies_the_own_credential_and_an_unlinked_verifier_is_refused()
    {
        var root = PersonFileRoot(); using var peer = new ScanPeer("stream: OK\0"); using var host = PersonFileHost(root, peer.Port); using var client = Client(host);
        PersonFilePermissions(host.Services); var grant = CrewGrant("CredentialVerification", "Crewing"); CrewCompliancePermissions(host.Services, grant); await Token(client);
        var filePath = PersonalVersion("CertificateDocument");
        var stage = (await (await Send(client, filePath, PersonalPng("CertificateDocument"))).Content.ReadFromJsonAsync<FileDto>(Ct))!;
        Assert.Equal(HttpStatusCode.OK, (await PutPersonalPng(client, filePath, stage.Id)).StatusCode);
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{CrewBase}/{SeedVessel.Id}/certificates", new CredentialSaveCommand(id, null,
            new(new("FICTIONAL-COC", null, null, new(2025, 1, 1), new(2030, 1, 1)), DocumentReference: stage.Id)))).StatusCode);
        Guid holder; await using (var db = Db()) holder = (await db.Credentials.SingleAsync(c => c.Id == id, Ct)).PersonId;
        var path = $"{CrewBase}/{SeedVessel.Id}/certificates/{id}/verification"; var command = new CrewCredentialAssertionCommand(1, 0, grant.Id, "Verified", "FICTIONAL independent document check");
        var own = Guid.NewGuid(); await LinkTo(own, holder, ended: true); CrewComplianceActor(host.Services, own, grant); await Token(client);
        await AssertCode(await Send(client, path, command), HttpStatusCode.Conflict, "credential_holder_cannot_verify");
        var unlinked = Guid.NewGuid(); CrewComplianceActor(host.Services, unlinked, grant); await Token(client);
        await AssertCode(await Send(client, path, command), HttpStatusCode.Conflict, PersonAccounts.LinkRequired);
        await using (var db = Db()) Assert.Equal(0, await db.CrewCredentialAssertions.CountAsync(a => a.CredentialId == id, Ct));
        var verifier = Guid.NewGuid(); CrewComplianceActor(host.Services, verifier, grant); await SamePerson(verifier); await Token(client);
        using (var recorded = await Send(client, path, command)) Assert.Equal(HttpStatusCode.OK, recorded.StatusCode);
        File.Delete(Path.Combine(root, SeedVessel.TenantId.ToString("N") + "-" + stage.Id.ToString("N") + ".object")); Directory.Delete(root, false);
    }

    // Finding 5 and 6: a competence sign-off counts the ended link to the person the record is about, and asks for a person link.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task A_competence_sign_off_counts_ended_links_and_needs_a_person_link()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host);
        var grant = CrewGrant("CompetenceAssessment", "Assessor"); CrewCompliancePermissions(host.Services); await Token(client);
        var requirement = new CrewCompetenceRequirementCommand(Guid.NewGuid(), null, SeedVessel.Id, CrewRequirementTypes.Familiarization, "FICTIONAL-FAM", true, null, null, null, null, null, "ACTIVE");
        Assert.Equal(HttpStatusCode.OK, (await Send(client, CrewBase + "/competence-matrix", requirement)).StatusCode);
        var record = new CrewCompetenceRecordCommand(Guid.NewGuid(), null, requirement.Id, CrewCompetenceKinds.Familiarization, new(2026, 1, 1), null, null);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{CrewBase}/{SeedVessel.Id}/competence", record)).StatusCode);
        Guid person; await using (var db = Db()) person = (await db.CrewCompetenceRecords.SingleAsync(r => r.Id == record.Id, Ct)).PersonId;
        var path = $"{CrewBase}/{SeedVessel.Id}/competence/{record.Id}/sign-off"; var signOff = new CrewCompetenceSignOffCommand(1, 0, grant.Id, "CONFIRMED", "FICTIONAL assessor rationale");
        var self = Guid.NewGuid(); await LinkTo(self, person, ended: true); CrewComplianceActor(host.Services, self, grant); await Token(client);
        await AssertCode(await Send(client, path, signOff), HttpStatusCode.Forbidden, "separation_of_duties");
        var unlinked = Guid.NewGuid(); CrewComplianceActor(host.Services, unlinked, grant); await Token(client);
        await AssertCode(await Send(client, path, signOff), HttpStatusCode.Conflict, PersonAccounts.LinkRequired);
        await using (var db = Db()) Assert.Equal(0, await db.CrewCompetenceSignOffs.CountAsync(s => s.RecordId == record.Id, Ct));
    }

    // Finding 3 and 6: a second account of the executor is the same person; a verifier without a person link is refused; spares stay consumed after a return.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task Work_order_verification_compares_persons_and_returned_work_keeps_its_spares_consumed()
    {
        await using var host = Host(); using var client = Client(host);
        Guid releaser = Guid.NewGuid(), engineer = Guid.NewGuid(), second = Guid.NewGuid(), verifier = Guid.NewGuid();
        var (order, released) = await ReleasedWorkOrder(client, host.Services, releaser, ["SPARES_RECORD"]);
        ExecutionActor(host.Services, engineer, "Human", "workorder.execute", "spare.write"); var spare = await SpareCreate(client, "1", "5", "3");
        var started = await ExecutionOk(await ExecutionTransition(client, released, "START"));
        var evidence = new WorkOrderEvidence([], [new(spare.Id, spare.Revision, "2")], [], "FICTIONAL seal replaced", null);
        var saved = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, started.Version, started.Revision, evidence), update: true));
        var submitted = await ExecutionOk(await ExecutionTransition(client, saved, "SUBMIT", saved.EvidenceHash));
        async Task<string?> Projected() => (await client.GetFromJsonAsync<CriticalSpareDto>($"/api/v1/critical-spares/{spare.Id:D}?vesselId={SeedVessel.Id:D}", Ct))!.Stock.Projected;
        Assert.Equal("1", await Projected());
        await SamePerson(engineer, second);
        ExecutionActor(host.Services, second, "Human", "workorder.verify"); await Token(client);
        await AssertCode(await ExecutionTransition(client, submitted, "VERIFY", submitted.EvidenceHash, linkVerifier: false), HttpStatusCode.Conflict, "separation_of_duties");
        ExecutionActor(host.Services, verifier, "Human", "workorder.verify"); await Token(client);
        await AssertCode(await ExecutionTransition(client, submitted, "VERIFY", submitted.EvidenceHash, linkVerifier: false), HttpStatusCode.Conflict, PersonAccounts.LinkRequired);
        // The verifier returns the work (stricter, no link needed): the two spares already left the store.
        var returned = await ExecutionOk(await ExecutionTransition(client, submitted, "RETURN", submitted.EvidenceHash, "EVIDENCE_INSUFFICIENT"));
        Assert.Equal("IN_PROGRESS", returned.State); Assert.Equal("1", await Projected());
        ExecutionActor(host.Services, engineer, "Human", "workorder.execute", "spare.write"); await Token(client);
        await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, returned.Version, returned.Revision, evidence with { Spares = [] }), update: true));
        Assert.Equal("1", await Projected());
    }

    // Finding 6: the second person of the easing rule needs a person link; the panel says so instead of offering the form.
    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task An_account_without_a_person_link_cannot_confirm_an_easing()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var c = Client(host); var services = host.Services; Guid author = Guid.NewGuid(), unlinked = Guid.NewGuid(), linked = Guid.NewGuid();
        Be(services, author); await Token(c); var asset = await PmsAsset(c, "CRITICAL");
        var a = (await c.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Items.Single(x => x.Id == asset);
        await PmsOk<TechnicalSaved>(await Send(c, EquipmentUrl, NewEquipment(asset, SeedVessel.Id) with { BaseVersion = a.Version, Code = a.Code, Criticality = "STANDARD" }));
        // Finding 7: the fleet list shows the criticality in force with the waiting flag, not the lowered one as settled.
        var row = (await c.GetFromJsonAsync<OperationFleetPage<EquipmentFleetRow>>("/api/v1/pms/equipment/fleet", Ct))!.Items.Single(r => r.Id == asset);
        Assert.Equal(("CRITICAL", true), (row.Criticality, row.Waiting));
        Be(services, unlinked); await Token(c);
        Assert.Equal((true, false, PersonAccounts.LinkRequired), await Can(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, asset));
        await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, asset, link: false), HttpStatusCode.Conflict, PersonAccounts.LinkRequired);
        Be(services, linked); await SamePerson(linked); await Token(c); await ConfirmedChange(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, asset);
        row = (await c.GetFromJsonAsync<OperationFleetPage<EquipmentFleetRow>>("/api/v1/pms/equipment/fleet", Ct))!.Items.Single(r => r.Id == asset);
        Assert.Equal(("STANDARD", false), (row.Criticality, row.Waiting));
    }
}
