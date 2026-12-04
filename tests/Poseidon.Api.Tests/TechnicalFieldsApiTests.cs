using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// The fields of work orders, jobs, equipment and spares (14.02, 59.04 Rev2, 63.01): real host and owned PostgreSQL, FICTIONAL content only.
// AUTHORED; execution DEFERRED to CI (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] TechnicalFieldRights = ["equipment.read", "equipment.write", "equipment.history.read", "maintenance.read", "maintenance.write", "workorder.read", "workorder.write", "spare.read", "spare.write", "crew.read"];
    private async Task<Guid> Equipment(string code)
    {
        var id = Guid.NewGuid(); await using var db = Db();
        db.Assets.Add(new() { TenantId = db.TenantId, Id = id, VesselId = SeedVessel.Id, Level = "Equipment", Code = code, Name = "FICTIONAL pump" }); await db.SaveChangesAsync(Ct); return id;
    }
    private string JobsPath(string suffix = "") => $"pms/jobs{suffix}?vesselId={SeedVessel.Id}";
    private async Task<MaintenanceJobCard> JobSaved(HttpClient c, string path, object body)
    {
        using var r = await Send(c, path, body); Assert.Equal(HttpStatusCode.OK, r.StatusCode); return (await r.Content.ReadFromJsonAsync<MaintenanceJobCard>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_job_is_written_by_one_person_and_published_by_another_human()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, TechnicalFieldRights); await Token(c); var pump = await Equipment("FIC-JOB-1");
        var scope = (await Choices(c, "Job", "equipment_scope", "&search=FIC-JOB-1")).Items.Single(i => i.Id == pump).Token;
        var command = new MaintenanceJobSaveCommand(Guid.NewGuid(), null, "FIC-J-1", "FICTIONAL overhaul", new(JobType: "SERVICE", EquipmentScope: [scope], RequiredTools: ["FICTIONAL wrench"]));
        var job = await JobSaved(c, JobsPath(), command); Assert.Equal(("DRAFT", 2L, false), (job.State, job.Revision, job.CanDecide)); Assert.Contains("permit_required", job.Missing);
        await AssertCode(await Send(c, JobsPath(), command), HttpStatusCode.BadRequest, "validation_failed");
        await AssertCode(await Send(c, JobsPath(), command with { Id = Guid.NewGuid() }), HttpStatusCode.Conflict, "code_already_used");
        await AssertCode(await Send(c, JobsPath(), command with { Id = Guid.NewGuid(), Code = "FIC-J-2", Details = new(EquipmentScope: [new DailyReferencePin("equipment", Guid.NewGuid(), 1).Token]) }), HttpStatusCode.BadRequest, "linked_resource_unavailable");
        var edit = new MaintenanceJobSaveCommand(job.Id, 2, null, null, command.Details with { MaintenanceStrategy = "PREVENTIVE", TriggerType = "CALENDAR", CalendarInterval = 6, CalendarUnit = "MONTH", EstimatedMinutes = 90, PermitRequired = false, RiskAssessmentRequired = true });
        job = await JobSaved(c, JobsPath(), edit); Assert.Equal(["critical_job"], job.Missing); await AssertCode(await Send(c, JobsPath(), edit), HttpStatusCode.Conflict, "version_conflict");

        var decision = JobsPath($"/{job.Id}/decision"); var publish = new MaintenanceJobDecisionCommand(3, "PUBLISH", "FICTIONAL review"); Grant(host.Services, MaintenanceJobDetails.ApprovePermission); await Token(c);
        await AssertCode(await Send(c, decision, publish), HttpStatusCode.Forbidden, "separation_of_duties");
        var settings = host.Services.GetRequiredService<FederationSettings>(); var author = settings.Memberships[0]; settings.Memberships[0] = author with { ActorId = Guid.NewGuid() }; await Token(c);
        using (var r = await Send(c, decision, publish)) { Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode); Assert.Contains("critical_job", await r.Content.ReadAsStringAsync(Ct)); }
        settings.Memberships[0] = author; await Token(c); job = await JobSaved(c, JobsPath(), edit with { ExpectedVersion = 3, Details = edit.Details with { CriticalJob = true } });
        settings.Memberships[0] = author with { ActorId = Guid.NewGuid(), ActorKind = "AI" }; await Token(c); await AssertCode(await Send(c, decision, publish with { ExpectedVersion = 4 }), HttpStatusCode.Forbidden, "human_actor_required");
        settings.Memberships[0] = author with { ActorId = Guid.NewGuid() }; await Token(c); Assert.True((await Read<MaintenanceJobPool>(c, "/api/v1/" + JobsPath())).Items.Single(j => j.Id == job.Id).CanDecide);
        job = await JobSaved(c, decision, publish with { ExpectedVersion = 4 }); Assert.Equal(("PUBLISHED", 5L), (job.State, job.Revision));
        job = await JobSaved(c, decision, new MaintenanceJobDecisionCommand(5, "RETIRE", "FICTIONAL replaced")); Assert.Equal("RETIRED", job.State);
        // A retired job is no longer offered to a work order.
        Assert.DoesNotContain((await Choices(c, "WorkOrder", "job_id")).Items, i => i.Id == job.Id);
        await using var db = Db(); var id = job.Id; Assert.Equal(5, await db.MaintenanceJobRevisions.CountAsync(r => r.JobId == id, Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE technical."MaintenanceJobRevisions" SET "State"='PUBLISHED' WHERE "JobId"={id}""", Ct));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_work_order_links_equipment_job_and_a_person_on_board_today()
    {
        await using var host = OfficerHost(); using var c = Client(host); Grant(host.Services, TechnicalFieldRights); await Token(c); var pump = await Equipment("FIC-WO-1"); var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (person, _) = await DeclareOfficer(host.Services, c, today, today.AddDays(2)); Grant(host.Services, TechnicalFieldRights); await Token(c);
        var job = await JobSaved(c, JobsPath(), new MaintenanceJobSaveCommand(Guid.NewGuid(), null, "FIC-WJ-1", "FICTIONAL inspection", new()));
        var equipment = (await Choices(c, "WorkOrder", "equipment_id", "&search=FIC-WO-1")).Items.Single(i => i.Id == pump).Token; var task = (await Choices(c, "WorkOrder", "job_id")).Items.Single(i => i.Id == job.Id).Token;
        var assignee = (await Choices(c, "WorkOrder", "assigned_to")).Items.Single(i => i.Id == person); WorkOrderFact known(string v) => new("Known", v);
        var command = WorkOrderDraft() with { Fields = new() { ["equipment_id"] = known(equipment), ["job_id"] = known(task), ["assigned_to"] = known(assignee.Token), ["work_order_type"] = known("CORRECTIVE"), ["priority"] = known("P2"), ["criticality"] = known("IMPORTANT") } };
        using (var r = await WorkOrderSend(c, command)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var saved = (await c.GetFromJsonAsync<WorkOrderRecordDto>(WorkOrderPath(command.Id), Ct))!; Assert.Equal(("P2", assignee.Token), (saved.Fields["priority"].Value, saved.Fields["assigned_to"].Value));
        Assert.All(await Names(c, "WorkOrder", ("equipment_id", equipment), ("job_id", task), ("assigned_to", assignee.Token)), n => Assert.Equal("CURRENT", n.State));
        foreach (var (field, source) in new[] { ("equipment_id", "equipment"), ("job_id", "maintenance-job"), ("assigned_to", "crew-assignment") })
            using (var r = await WorkOrderSend(c, WorkOrderDraft() with { Fields = new() { [field] = known(new DailyReferencePin(source, Guid.NewGuid(), 1).Token) } })) await AssertCode(r, HttpStatusCode.BadRequest, "linked_resource_unavailable");
        // A plan and the chosen equipment must be the same equipment.
        var plan = new MaintenanceCommand(Guid.NewGuid(), null, SeedVessel.Id, null, null, new(), DateTimeOffset.UnixEpoch); using (var r = await Send(c, PlansUrl, plan)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var origin = (await c.GetFromJsonAsync<WorkOrderPlanContextDto>(WorkOrderPlanPath(plan.Id), Ct))!;
        using (var r = await WorkOrderSend(c, WorkOrderDraft() with { Plan = origin.Pin, Fields = new() { ["equipment_id"] = known(equipment) } })) await AssertCode(r, HttpStatusCode.UnprocessableEntity, "equipment_differs_from_plan");
        var context = (await ExecutionView(c, command.Id)).Context; Assert.Equal(("UNKNOWN", "ACCESS_REQUIRED", 0), (context.PermitState, context.RiskState, context.Risks.Length)); Assert.Empty(context.ExecutedBy); Assert.Null(context.VerifiedBy);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task Equipment_and_spare_facts_are_stored_and_an_older_client_does_not_clear_them()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, TechnicalFieldRights); await Token(c);
        var details = new AssetDetails("ACTIVE", "FIC-PN-1", ["SAFETY"], "PARTIAL", "CONDITION", new(2030, 1, 1), "FIC-GROUP"); var command = NewEquipment() with { Details = details };
        using (var r = await Send(c, EquipmentUrl, command)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        async Task<Asset> row() => (await c.GetFromJsonAsync<EquipmentSnapshot>("/api/v1/" + EquipmentUrl, Ct))!.Items.Single(a => a.Id == command.Id); var first = await row(); Assert.Equal("FIC-PN-1", first.Details!.PartNumber);
        using (var r = await Send(c, EquipmentUrl, command with { BaseVersion = first.Version, Details = null, Notes = "FICTIONAL note" })) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var second = await row(); Assert.Equal("PARTIAL", second.Details!.Redundancy);
        using (var r = await Send(c, EquipmentUrl, command with { BaseVersion = second.Version, Details = new(ManualRef: new DailyReferencePin("evidence", Guid.NewGuid(), 1).Token) })) await AssertCode(r, HttpStatusCode.BadRequest, "linked_resource_unavailable");
        var view = (await c.GetFromJsonAsync<AssetReliabilityView>(PmsPath("asset-reliability"), Ct))!.Items.Single(a => a.AssetId == command.Id); Assert.Equal(("FICTIONAL note", 2L), (view.Notes, view.Revision)); Assert.NotNull(view.SavedAt); Assert.Null(view.ReturnToService);

        var definition = new CriticalSpareDefinition("FIC-SP-9", "FICTIONAL seal", "pcs", "CRITICAL_DECLARED", command.Id, "2", "8", PartCode: "FIC-C-9", Manufacturer: "FICTIONAL Maker", ReorderPoint: "3", HazardState: "UNASSESSED", ShelfLifeDays: 365, Compatibility: [command.Id], Status: "ACTIVE");
        var spare = new CriticalSpareSaveCommand(Guid.NewGuid(), 0, 0, definition, new("1", DateTimeOffset.UtcNow.AddHours(-2), "FIC-LOT", new(2027, 1, 1), "77")); var path = "critical-spares?vesselId=" + SeedVessel.Id;
        using (var r = await Send(c, path, spare with { Id = Guid.NewGuid(), Definition = definition with { Compatibility = [Guid.NewGuid()] } })) await AssertCode(r, HttpStatusCode.Forbidden, "linked_resource_unavailable");
        using var created = await Send(c, path, spare); Assert.Equal(HttpStatusCode.OK, created.StatusCode); var saved = (await created.Content.ReadFromJsonAsync<CriticalSpareDto>(Ct))!;
        // What was expected is decided by the server: there was no stock before this first count.
        Assert.Equal(("1", (string?)null, (string?)null, "FIC-LOT"), (saved.Stock.Shortage, saved.Stock.Variance, saved.Count!.Expected, saved.Count.BatchNo));
        using var recount = await Send(c, $"critical-spares/{saved.Id}?vesselId=" + SeedVessel.Id, spare with { ExpectedVersion = saved.Version, ExpectedRevision = saved.Revision, Count = new("4", DateTimeOffset.UtcNow.AddMinutes(-5)) }, update: true);
        Assert.Equal(HttpStatusCode.OK, recount.StatusCode); Assert.Equal("3", (await recount.Content.ReadFromJsonAsync<CriticalSpareDto>(Ct))!.Stock.Variance);
    }
}
