using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// Coordinator decision 16.12.2026. The two decision gates are in ReadinessEndToEndApiTests; here the work that was really done and the confirmation itself.
public sealed partial class DirectoryWorkspaceTests
{
    private static MaintenanceInputs DoneDaysAgo(int days, string criticality = "DeclaredCritical", string interval = "30") => new(TriggerType: "Calendar", IntervalValue: interval, IntervalUnit: "day",
        LastDoneDate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-days), TimeZone: "UTC", Provenance: "FICTIONAL work record", Criticality: criticality);

    [Fact]
    [Trait("Requirement", "NP-01")]
    public async Task Due_maintenance_ends_with_independently_verified_work_and_not_with_an_edit()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); Guid planner = Guid.NewGuid(), engineer = Guid.NewGuid(), id = Guid.NewGuid();
        async Task As(Guid who, params string[] extra) { ExecutionActor(host.Services, who, "Human", ["maintenance.write", .. extra]); await Token(client); }
        async Task<MaintenanceRow> Row() => (await client.GetFromJsonAsync<MaintenancePage>("/api/v1/" + PlansUrl, Ct))!.Items.Single(p => p.Id == id);
        async Task Save(uint? version, MaintenanceInputs inputs) { using var saved = await Send(client, PlansUrl, new MaintenanceCommand(id, version, SeedVessel.Id, null, null, inputs, DateTimeOffset.UtcNow.AddMinutes(-1))); Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync(Ct)); }
        async Task<HttpResponseMessage> Confirm(uint version, string reason = "FICTIONAL looked at the equipment") => await Send(client, $"maintenance-plan/{SeedVessel.Id}/{id}/confirm", new MaintenancePlanConfirmCommand(version, reason));
        await As(planner); await Save(null, DoneDaysAgo(90)); Assert.Null((await Row()).Confirmation);

        // The work order of the due plan: written, done and verified by three people. Until it is verified the edit changes nothing.
        var pin = (await client.GetFromJsonAsync<WorkOrderPlanContextDto>(WorkOrderPlanPath(id), Ct))!.Pin; using var created = await WorkOrderSend(client, WorkOrderDraft() with { Plan = pin }); Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct)); var order = (await created.Content.ReadFromJsonAsync<WorkOrderRecordDto>(Ct))!;
        await Save((await Row()).Version, DoneDaysAgo(1)); var waiting = await Row(); Assert.Equal(("Due", MaintenanceDueRemovalPolicy.Reason, 1L, true, false), (waiting.Due.State, waiting.Due.Reason, waiting.Confirmation!.DueRevision, waiting.Confirmation.Critical, waiting.Confirmation.CanConfirm));
        // Writing plans is not the right to confirm, and a short reason is no reason.
        await AssertCode(await Confirm(waiting.Version), HttpStatusCode.Forbidden, "permission_denied"); await As(engineer, "maintenance.postponement.decide"); Assert.True((await Row()).Confirmation!.CanConfirm); await AssertCode(await Confirm(waiting.Version, "short"), (HttpStatusCode)422, "invalid_reason"); await AssertCode(await Confirm(waiting.Version + 1), HttpStatusCode.Conflict, "version_conflict");
        await As(Guid.NewGuid(), "workorder.release"); var step = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/transitions"), new WorkOrderExecutionTransitionCommand(order.Id, "RELEASE", 0, 0, order.Revision, order.Version, ["WORK_DONE"])));
        await As(engineer, "workorder.execute"); step = await ExecutionOk(await ExecutionTransition(client, step, "START")); step = await ExecutionOk(await Send(client, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, step.Version, step.Revision, new([], [], [], "FICTIONAL filter replaced", null)), update: true));
        step = await ExecutionOk(await ExecutionTransition(client, step, "SUBMIT", step.EvidenceHash)); Assert.NotNull((await Row()).Confirmation);
        await As(Guid.NewGuid(), "workorder.verify"); Assert.Equal("VERIFIED", (await ExecutionOk(await ExecutionTransition(client, step, "VERIFY", step.EvidenceHash))).State);
        var done = await Row(); Assert.Null(done.Confirmation); Assert.NotEqual("Due", done.Due.State);

        // Later the plan is due again and edited again: the old work says nothing about that. The confirmation is stored once and never changes.
        await As(planner); await Save(done.Version, DoneDaysAgo(60)); await Save((await Row()).Version, DoneDaysAgo(1)); waiting = await Row(); Assert.Equal((3L, 3L), (waiting.Confirmation!.FromRevision, waiting.Confirmation.DueRevision));
        await As(engineer, "maintenance.postponement.decide"); using (var ok = await Confirm(waiting.Version)) { Assert.True(ok.IsSuccessStatusCode, await ok.Content.ReadAsStringAsync(Ct)); Assert.Null((await ok.Content.ReadFromJsonAsync<MaintenanceRow>(Ct))!.Confirmation); }
        await AssertCode(await Confirm(waiting.Version), HttpStatusCode.Conflict, "invalid_state");
        await using var db = Db(); var kept = await db.MaintenancePlanConfirmations.SingleAsync(x => x.PlanId == id, Ct); Assert.Equal((4L, 3L, engineer), (kept.Revision, kept.FromRevision, kept.ActorId));
        Assert.Contains("immutable", (await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"DELETE FROM technical.\"PlanConfirmations\" WHERE \"PlanId\"={id}", Ct))).MessageText);
    }
}
