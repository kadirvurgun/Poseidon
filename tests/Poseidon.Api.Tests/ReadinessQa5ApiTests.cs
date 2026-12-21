using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// Fifth safety QA of NP-01/02 (fd753b7b): every finding has a regression step here, in SecondPersonGuardTests or in the named domain/component test. FICTIONAL content only.
public sealed partial class DirectoryWorkspaceTests
{
    // Finding 1: the comparison of persons is symmetric. A writer account without a person link makes the second-person step wait for HR (409 writer_person_link_required),
    // in the program and in the database; once HR links it to another person the step works; linked to the person of the decider it is refused as the same person.
    [Fact]
    [Trait("Requirement", "NP-01")]
    [Trait("Requirement", "NP-02")]
    public async Task An_unlinked_writer_blocks_the_second_person_until_hr_links_it_and_a_link_to_the_deciders_person_is_the_same_person()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var c = Client(host); var services = host.Services;
        Guid writer = Guid.NewGuid(), decider = Guid.NewGuid(), third = Guid.NewGuid(); PersonLinks.Skip(writer, third);
        async Task<Guid> Lowered(Guid by)
        {
            Be(services, by); await Token(c); var asset = await PmsAsset(c, "CRITICAL");
            var a = (await c.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Items.Single(x => x.Id == asset);
            await PmsOk<TechnicalSaved>(await Send(c, EquipmentUrl, NewEquipment(asset, SeedVessel.Id) with { BaseVersion = a.Version, Code = a.Code, Criticality = "STANDARD" }));
            return asset;
        }
        var first = await Lowered(writer); var second = await Lowered(third);
        Be(services, decider); await SamePerson(decider); await Token(c);
        Assert.Equal((true, false, PersonAccounts.WriterLinkRequired), await Can(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, first));
        await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, first), HttpStatusCode.Conflict, PersonAccounts.WriterLinkRequired);
        await RefusedByDatabase(ReadinessEasingPolicy.Equipment, SeedVessel.Id, first, (await Changes(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, first)).Sequence, decider);
        // No dead end: HR links the writer to its own person, and the same decider confirms.
        await SamePerson(writer); await ConfirmedChange(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, first);
        // The other writer turns out to be a second account of the decider: the same person, refused.
        Guid person; await using (var db = Db()) person = await db.HrPersonAccounts.Where(l => l.AccountId == decider && l.State == "Active").Select(l => l.PersonId).SingleAsync(Ct);
        await LinkTo(third, person, ended: true);
        Assert.Equal((true, false, "separation_of_duties"), await Can(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, second));
        await AssertCode(await ConfirmChange(c, ReadinessEasingPolicy.Equipment, SeedVessel.Id, second), HttpStatusCode.Forbidden, "separation_of_duties");
    }

    // Finding 1 on a step that did not ask for links before: a work order executed by an unlinked account is not verified until HR links that account.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task A_work_order_done_by_an_unlinked_account_is_verified_only_after_hr_links_it()
    {
        await using var host = Host(); using var client = Client(host);
        Guid engineer = Guid.NewGuid(), verifier = Guid.NewGuid(); PersonLinks.Skip(engineer);
        var (order, released) = await ReleasedWorkOrder(client, host.Services, Guid.NewGuid(), ["READING"]);
        ExecutionActor(host.Services, engineer, "Human", "workorder.execute"); await Token(client);
        var started = await ExecutionOk(await ExecutionTransition(client, released, "START"));
        var saved = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, started.Version, started.Revision,
            new([new("VIBRATION", "4.2", "mm/s")], [], [], "FICTIONAL bearing check")), update: true));
        var submitted = await ExecutionOk(await ExecutionTransition(client, saved, "SUBMIT", saved.EvidenceHash));
        ExecutionActor(host.Services, verifier, "Human", "workorder.verify"); await Token(client);
        await AssertCode(await ExecutionTransition(client, submitted, "VERIFY", submitted.EvidenceHash), HttpStatusCode.Conflict, PersonAccounts.WriterLinkRequired);
        await SamePerson(engineer);
        Assert.Equal("VERIFIED", (await ExecutionOk(await ExecutionTransition(client, submitted, "VERIFY", submitted.EvidenceHash))).State);
    }

    // Finding 3: after a return a lower spare quantity does not lower the counted consumption, online and submitted again, until another person verifies it.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task A_lowered_spare_quantity_after_a_return_keeps_the_highest_submitted_consumption_until_another_person_verifies_it()
    {
        await using var host = Host(); using var client = Client(host); Guid engineer = Guid.NewGuid(), verifier = Guid.NewGuid();
        var (order, spare, returned, evidence, projected) = await ReturnedWithSpares(client, host.Services, engineer, verifier);
        ExecutionActor(host.Services, engineer, "Human", "workorder.execute", "spare.write"); await Token(client);
        var lowered = await ExecutionOk(await Send(client, ExecutionPath(order, "/evidence"), new WorkOrderExecutionEvidenceCommand(order, returned.Version, returned.Revision,
            evidence with { Spares = [new(spare.Id, spare.Revision, "1")] }), update: true));
        Assert.Equal("1", await projected());
        var again = await ExecutionOk(await ExecutionTransition(client, lowered, "SUBMIT", lowered.EvidenceHash));
        Assert.Equal("1", await projected());
        ExecutionActor(host.Services, verifier, "Human", "workorder.verify"); await Token(client);
        Assert.Equal("VERIFIED", (await ExecutionOk(await ExecutionTransition(client, again, "VERIFY", again.EvidenceHash))).State);
        Assert.Equal("2", await projected());
    }

    // Finding 3, offline: the same rule for evidence that an offline device syncs after the return.
    [Fact]
    [Trait("Requirement", "NP-02")]
    public async Task A_lowered_spare_quantity_synced_offline_after_a_return_keeps_the_highest_submitted_consumption()
    {
        var clock = new DailyOfflineClock(); Guid engineer = Guid.NewGuid(), verifier = Guid.NewGuid(); await using var host = WorkOrderOfflineHost(clock, engineer); using var c = Client(host);
        var (order, spare, returned, evidence, projected) = await ReturnedWithSpares(c, host.Services, engineer, verifier);
        ExecutionActor(host.Services, engineer, "Human", "workorder.execute", "spare.write"); await Token(c);
        var e = await EnrollWorkOrderOffline(c, order); Assert.Equal(returned.Version, e.BaseVersion);
        using (var synced = await DeliverWorkOrder(c, e, WorkOrderCaptured(e, evidence with { Spares = [new(spare.Id, spare.Revision, "1")] })))
            Assert.Equal("Committed", (await synced.Content.ReadFromJsonAsync<WorkOrderOfflineResult>(Ct))!.Result);
        Assert.Equal("1", Assert.Single((await ExecutionView(c, order)).Current!.Evidence.Spares).Quantity);
        Assert.Equal("1", await projected());
    }

    // A spare counted 3, used 2 by a submitted execution that another person returned: 1 is projected.
    private async Task<(Guid Order, CriticalSpareDto Spare, WorkOrderExecutionDto Returned, WorkOrderEvidence Evidence, Func<Task<string?>> Projected)> ReturnedWithSpares(HttpClient client, IServiceProvider services, Guid engineer, Guid verifier)
    {
        var (order, released) = await ReleasedWorkOrder(client, services, Guid.NewGuid(), ["SPARES_RECORD"]);
        ExecutionActor(services, engineer, "Human", "workorder.execute", "spare.write"); var spare = await SpareCreate(client, "1", "5", "3");
        var started = await ExecutionOk(await ExecutionTransition(client, released, "START"));
        var evidence = new WorkOrderEvidence([], [new(spare.Id, spare.Revision, "2")], [], "FICTIONAL seal replaced", null);
        var saved = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, started.Version, started.Revision, evidence), update: true));
        var submitted = await ExecutionOk(await ExecutionTransition(client, saved, "SUBMIT", saved.EvidenceHash));
        async Task<string?> Projected() => (await client.GetFromJsonAsync<CriticalSpareDto>($"/api/v1/critical-spares/{spare.Id:D}?vesselId={SeedVessel.Id:D}", Ct))!.Stock.Projected;
        Assert.Equal("1", await Projected());
        ExecutionActor(services, verifier, "Human", "workorder.verify"); await Token(client);
        var returned = await ExecutionOk(await ExecutionTransition(client, submitted, "RETURN", submitted.EvidenceHash, "EVIDENCE_INSUFFICIENT"));
        Assert.Equal("IN_PROGRESS", returned.State); Assert.Equal("1", await Projected());
        return (order.Id, spare, returned, evidence, Projected);
    }
}
