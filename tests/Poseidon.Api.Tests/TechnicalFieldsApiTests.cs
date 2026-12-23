using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
    private static readonly string[] TechnicalFieldRights = ["equipment.read", "equipment.write", "equipment.history.read", "maintenance.read", "maintenance.write", "maintenance.history.read", "workorder.read", "workorder.write", "spare.read", "spare.write", "crew.read"];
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
        settings.Memberships[0] = author with { ActorId = Guid.NewGuid() }; await Token(c); Assert.True((await Read<MaintenanceJobPool>(c, JobsPath())).Items.Single(j => j.Id == job.Id).CanDecide);
        job = await JobSaved(c, decision, publish with { ExpectedVersion = 4 }); Assert.Equal(("PUBLISHED", 5L, 5L), (job.State, job.Revision, job.InForce!.Revision));
        await AssertCode(await Send(c, decision, publish with { ExpectedVersion = 5 }), HttpStatusCode.Conflict, "invalid_state");
        job = await JobSaved(c, decision, new MaintenanceJobDecisionCommand(5, "RETIRE", "FICTIONAL replaced")); Assert.Equal("RETIRED", job.State); Assert.Null(job.InForce); Assert.False(job.CanDecide);
        // A retired job is no longer offered to a work order.
        Assert.DoesNotContain((await Choices(c, "WorkOrder", "job_id")).Items, i => i.Id == job.Id);
        await using var db = Db(); var id = job.Id; Assert.Equal(5, await db.MaintenanceJobRevisions.CountAsync(r => r.JobId == id, Ct));
        Assert.DoesNotContain("FICTIONAL", JsonSerializer.Serialize(await db.AuditEvents.Where(e => e.ResourceId == id).ToArrayAsync(Ct)));
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlAsync($"""UPDATE technical."MaintenanceJobRevisions" SET "State"='PUBLISHED' WHERE "JobId"={id}""", Ct));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_published_job_stays_in_force_until_another_person_publishes_the_new_content()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, [.. TechnicalFieldRights, MaintenanceJobDetails.ApprovePermission]); await Token(c);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var writer = settings.Memberships[0]; var reviewer = writer with { ActorId = Guid.NewGuid() };
        async Task As(Membership m) { settings.Memberships[0] = m; await Token(c); }
        var pump = await Equipment("FIC-FORCE-1"); var scope = (await Choices(c, "Job", "equipment_scope", "&search=FIC-FORCE-1")).Items.Single().Token;
        var content = new MaintenanceJobDetails("SERVICE", "PREVENTIVE", "CALENDAR", 6, "MONTH", EstimatedMinutes: 90, PermitRequired: false, RiskAssessmentRequired: true, CriticalJob: false, Instructions: "FICTIONAL first text", EquipmentScope: [scope]);
        var job = await JobSaved(c, JobsPath(), new MaintenanceJobSaveCommand(Guid.NewGuid(), null, "FIC-FORCE", "FICTIONAL service", content)); Assert.Null(job.InForce); var decision = JobsPath($"/{job.Id}/decision");
        await As(reviewer); job = await JobSaved(c, decision, new MaintenanceJobDecisionCommand(2, "PUBLISH", "FICTIONAL first review"));
        await As(writer); job = await JobSaved(c, JobsPath(), new MaintenanceJobSaveCommand(job.Id, 3, null, null, content with { Instructions = "FICTIONAL second text" }));
        Assert.Equal(("DRAFT", 4L, 3L, "FICTIONAL first text", "FICTIONAL second text"), (job.State, job.Revision, job.InForce!.Revision, job.InForce.Details.Instructions, job.Details.Instructions));
        // Work orders are offered the published revision; a link to it is current while the draft is open.
        var offered = (await Choices(c, "WorkOrder", "job_id")).Items.Single(i => i.Id == job.Id); Assert.Equal(3, offered.Revision); Assert.Contains("PUBLISHED", offered.Label);
        Assert.Equal("CURRENT", Assert.Single(await Names(c, "WorkOrder", ("job_id", offered.Token))).State);
        await AssertCode(await Send(c, decision, new MaintenanceJobDecisionCommand(4, "PUBLISH", "FICTIONAL own review")), HttpStatusCode.Forbidden, "separation_of_duties");

        // The equipment was changed and then retired after the draft was saved: a newer revision is no obstacle, a retired one is.
        await using (var db = Db()) { var row = await db.Assets.SingleAsync(a => a.Id == pump, Ct); row.Revision++; await db.SaveChangesAsync(Ct); }
        await As(reviewer); job = await JobSaved(c, decision, new MaintenanceJobDecisionCommand(4, "PUBLISH", "FICTIONAL second review")); Assert.Equal((5L, "FICTIONAL second text"), (job.InForce!.Revision, job.InForce.Details.Instructions));
        Assert.Equal("CHANGED", Assert.Single(await Names(c, "WorkOrder", ("job_id", offered.Token))).State);
        await As(writer); job = await JobSaved(c, JobsPath(), new MaintenanceJobSaveCommand(job.Id, 5, null, null, content with { Instructions = "FICTIONAL third text" }));
        await using (var db = Db()) { var row = await db.Assets.SingleAsync(a => a.Id == pump, Ct); row.Revision++; row.Details = new(Status: AssetDetails.Retired); await db.SaveChangesAsync(Ct); }
        Assert.DoesNotContain((await Choices(c, "Job", "equipment_scope")).Items, i => i.Id == pump); Assert.Equal("REVIEW_REQUIRED", Assert.Single(await Names(c, "Job", ("equipment_scope", scope))).State);
        await As(reviewer);
        using (var r = await Send(c, decision, new MaintenanceJobDecisionCommand(6, "PUBLISH", "FICTIONAL third review")))
        { Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode); var body = await r.Content.ReadFromJsonAsync<JsonElement>(Ct); Assert.Equal("linked_resource_unavailable", body.GetProperty("code").GetString()); Assert.True(body.GetProperty("errors").TryGetProperty("equipment_scope", out _)); }

        var history = await Read<MaintenanceJobHistory>(c, JobsPath($"/{job.Id}/history")); Assert.False(history.HasMore);
        Assert.Equal([(6L, "DRAFT"), (5L, "PUBLISHED"), (4L, "DRAFT"), (3L, "SUPERSEDED"), (2L, "DRAFT")], history.Items.Select(i => (i.Revision, i.State)));
        Assert.Equal(("FICTIONAL first text", "FICTIONAL first review"), (history.Items[3].Details.Instructions, history.Items[3].Reason)); var text = JsonSerializer.Serialize(history); Assert.DoesNotContain(writer.ActorId.ToString(), text); Assert.DoesNotContain(reviewer.ActorId.ToString(), text);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/v1/" + JobsPath($"/{Guid.NewGuid()}/history"), Ct)).StatusCode);
        Assert.True((await Read<MaintenanceJobPool>(c, JobsPath())).CanReadHistory);
        // The same right as the history of a maintenance plan.
        await As(reviewer with { Permissions = [.. reviewer.Permissions.Except(["maintenance.history.read"])] }); Assert.False((await Read<MaintenanceJobPool>(c, JobsPath())).CanReadHistory); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + JobsPath($"/{job.Id}/history"), Ct)).StatusCode);
        await As(reviewer with { Permissions = [.. reviewer.Permissions.Except(["maintenance.read"])] }); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/" + JobsPath($"/{job.Id}/history"), Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_job_that_was_only_declared_is_retired_by_somebody_who_did_not_declare_it()
    {
        await using var host = Host(); using var c = Client(host); Grant(host.Services, [.. TechnicalFieldRights, MaintenanceJobDetails.ApprovePermission]); await Token(c); var id = Guid.NewGuid();
        using (var r = await Send(c, $"maintenance-plan/{SeedVessel.Id}/jobs", new MaintenanceJobCommand(id, "FIC-BARE", "FICTIONAL name only"))) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var decision = JobsPath($"/{id}/decision"); var retire = new MaintenanceJobDecisionCommand(1, "RETIRE", "FICTIONAL never used"); async Task<MaintenanceJobCard> Card() => (await Read<MaintenanceJobPool>(c, JobsPath())).Items.Single(j => j.Id == id);
        Assert.False((await Card()).CanDecide); await AssertCode(await Send(c, decision, retire), HttpStatusCode.Forbidden, "separation_of_duties");
        var settings = host.Services.GetRequiredService<FederationSettings>(); var declarer = settings.Memberships[0]; settings.Memberships[0] = declarer with { ActorId = Guid.NewGuid() }; await Token(c); Assert.True((await Card()).CanDecide);
        await AssertCode(await Send(c, decision, retire with { Action = "PUBLISH" }), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        await AssertCode(await Send(c, decision, retire with { ExpectedVersion = 2 }), HttpStatusCode.Conflict, "version_conflict");
        var job = await JobSaved(c, decision, retire); Assert.Equal(("RETIRED", 2L), (job.State, job.Revision));
        await using var db = Db(); Assert.Equal(declarer.ActorId, (await db.MaintenanceJobRevisions.SingleAsync(r => r.JobId == id, Ct)).AuthorId);
        await AssertCode(await Send(c, JobsPath($"/{Guid.NewGuid()}/decision"), retire), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task A_return_to_service_is_shown_only_while_its_decision_covers_the_defect()
    {
        await using var host = Host(technicalRead: true, technicalWrite: true); using var c = Client(host); DefectPermissions(host.Services); var asset = await DefectEquipment(c); Guid engineer = Guid.NewGuid(), verifier = Guid.NewGuid(), chief = Guid.NewGuid();
        TechActor(host.Services, engineer, TechnicalRecordPermissions); await Token(c); var command = DefectDraft() with { Asset = asset.Pin, Fields = new() { ["criticality"] = new("Known", "Critical") } };
        using var created = await DefectSend(c, command); Assert.Equal(HttpStatusCode.OK, created.StatusCode); var defect = (await created.Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!; await Token(c);
        async Task<DefectLifecycleDto> Step(string step, DefectLifecycleCommand body) => await TechOk<DefectLifecycleDto>(await Send(c, Lifecycle(defect.Id, step), body));
        async Task<AssetReturnToService?> Shown() => (await c.GetFromJsonAsync<AssetReliabilityView>(PmsPath("asset-reliability"), Ct))!.Items.Single(a => a.AssetId == asset.Pin.Id).ReturnToService;
        var at = await Step("/start", new(0, DefectRevision: defect.Revision)); at = await Step("/assess", new(at.Revision, "Critical", Text: "FICTIONAL risk"));
        at = await Step("/safeguards", new(at.Revision, MeasureKind: "SAFEGUARD", Text: "FICTIONAL standby pump", Temporary: false)); at = await Step("/actions", new(at.Revision, Text: "FICTIONAL new seal"));
        TechActor(host.Services, verifier, "equipment.read", "defect.read", "defect.verify", "defect.effectiveness"); await Token(c);
        at = await Step("/verify", new(at.Revision, Text: "FICTIONAL test held", Outcome: "VERIFIED")); at = await Step("/effectiveness", new(at.Revision, Text: "FICTIONAL no recurrence", Outcome: "EFFECTIVE")); Assert.Null(await Shown());
        TechActor(host.Services, chief, "equipment.read", "defect.read", "defect.close"); await Token(c); await Step("/close", new(at.Revision, Text: "FICTIONAL returned to service")); Assert.Equal(defect.Id, (await Shown())!.DefectId);
        // UAT2 T34: after the human closure the declaration is read-only (409 defect_closed), so the decision keeps covering it;
        // a recurrence is reported as a new defect.
        TechActor(host.Services, engineer, "equipment.read", "defect.read", "defect.write"); var head = (await c.GetFromJsonAsync<DefectRecordDto>(DefectPath(defect.Id), Ct))!;
        await AssertCode(await DefectSend(c, command with { ExpectedVersion = head.Version, Fields = new(command.Fields) { ["notes"] = new("Known", "FICTIONAL leaks again") } }, update: true),
            HttpStatusCode.Conflict, "defect_closed");
        Assert.Equal(defect.Id, (await Shown())!.DefectId);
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
        // The same holds for the job, when the plan names one.
        var planned = new MaintenanceCommand(Guid.NewGuid(), null, SeedVessel.Id, SeedVessel.Id, null, new(), DateTimeOffset.UnixEpoch); using (var r = await Send(c, PlansUrl, planned)) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var plannedOrigin = (await c.GetFromJsonAsync<WorkOrderPlanContextDto>(WorkOrderPlanPath(planned.Id), Ct))!; var own = (await Choices(c, "WorkOrder", "job_id")).Items.Single(i => i.Id == SeedVessel.Id).Token;
        using (var r = await WorkOrderSend(c, WorkOrderDraft() with { Plan = plannedOrigin.Pin, Fields = new() { ["job_id"] = known(task) } })) await AssertCode(r, HttpStatusCode.UnprocessableEntity, "job_differs_from_plan");
        using (var r = await WorkOrderSend(c, WorkOrderDraft() with { Plan = plannedOrigin.Pin, Fields = new() { ["job_id"] = known(own) } })) Assert.Equal(HttpStatusCode.OK, r.StatusCode);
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
        // Retired equipment gets no new spare.
        var old = await Equipment("FIC-RETIRED-1"); await using (var db = Db()) { (await db.Assets.SingleAsync(a => a.Id == old, Ct)).Details = new(Status: AssetDetails.Retired); await db.SaveChangesAsync(Ct); }
        foreach (var refused in new[] { definition with { AssetId = old }, definition with { Compatibility = [old] } })
            using (var r = await Send(c, path, spare with { Id = Guid.NewGuid(), Definition = refused })) await AssertCode(r, HttpStatusCode.Forbidden, "linked_resource_unavailable");
        using var created = await Send(c, path, spare); Assert.Equal(HttpStatusCode.OK, created.StatusCode); var saved = (await created.Content.ReadFromJsonAsync<CriticalSpareDto>(Ct))!;
        // What was expected is decided by the server: there was no stock before this first count.
        Assert.Equal(("1", (string?)null, (string?)null, "FIC-LOT"), (saved.Stock.Shortage, saved.Stock.Variance, saved.Count!.Expected, saved.Count.BatchNo));
        using var recount = await Send(c, $"critical-spares/{saved.Id}?vesselId=" + SeedVessel.Id, spare with { ExpectedVersion = saved.Version, ExpectedRevision = saved.Revision, Count = new("4", DateTimeOffset.UtcNow.AddMinutes(-5)) }, update: true);
        Assert.Equal(HttpStatusCode.OK, recount.StatusCode); var counted = (await recount.Content.ReadFromJsonAsync<CriticalSpareDto>(Ct))!; Assert.Equal("3", counted.Stock.Variance);
        // A typing error in a count is corrected with the time of that count: the expected quantity stays.
        using var corrected = await Send(c, $"critical-spares/{saved.Id}?vesselId=" + SeedVessel.Id, spare with { ExpectedVersion = counted.Version, ExpectedRevision = counted.Revision, Count = counted.Count! with { Quantity = "1" } }, update: true);
        Assert.Equal(HttpStatusCode.OK, corrected.StatusCode); var right = (await corrected.Content.ReadFromJsonAsync<CriticalSpareDto>(Ct))!; Assert.Equal(("1", "1", "0", counted.Count.CountedAt), (right.Count!.Quantity, right.Count.Expected, right.Stock.Variance, right.Count.CountedAt));
    }

    // Both decisions have read the same head of the job before one of them writes.
    private sealed class JobDecisionBarrier : DbCommandInterceptor
    {
        private readonly TaskCompletionSource both = new(TaskCreationOptions.RunContinuationsAsynchronously); private int readers; public volatile bool Armed;
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (Armed && command.CommandText.StartsWith("SELECT", StringComparison.Ordinal) && command.CommandText.Contains("\"MaintenanceJobRevisions\"", StringComparison.Ordinal))
            {
                var count = Interlocked.Increment(ref readers); if (count == 2) both.TrySetResult(); if (count <= 2) await both.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public async Task Two_people_who_decide_on_the_same_job_at_the_same_time_leave_one_decision()
    {
        // Two hosts over one database: each has its own signed-in person.
        var barrier = new JobDecisionBarrier(); await using var one = Host(interceptor: barrier); await using var two = Host(interceptor: barrier); using var first = Client(one); using var second = Client(two);
        foreach (var host in new[] { one, two }) Grant(host.Services, [.. TechnicalFieldRights, MaintenanceJobDetails.ApprovePermission]);
        await Token(first); await Equipment("FIC-RACE-1"); var scope = (await Choices(first, "Job", "equipment_scope", "&search=FIC-RACE-1")).Items.Single().Token;
        var job = await JobSaved(first, JobsPath(), new MaintenanceJobSaveCommand(Guid.NewGuid(), null, "FIC-RACE", "FICTIONAL race", new("SERVICE", "PREVENTIVE", "CALENDAR", 6, "MONTH", EstimatedMinutes: 90, PermitRequired: false, RiskAssessmentRequired: true, CriticalJob: false, Instructions: "FICTIONAL text", EquipmentScope: [scope])));
        foreach (var host in new[] { one, two }) { var members = host.Services.GetRequiredService<FederationSettings>().Memberships; members[0] = members[0] with { ActorId = Guid.NewGuid() }; }
        await Token(first); await Token(second); barrier.Armed = true; var decision = JobsPath($"/{job.Id}/decision");
        var results = await Task.WhenAll(Send(first, decision, new MaintenanceJobDecisionCommand(2, "PUBLISH", "FICTIONAL publish")), Send(second, decision, new MaintenanceJobDecisionCommand(2, "RETIRE", "FICTIONAL retire")));
        barrier.Armed = false; Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK); await AssertCode(results.Single(r => r.StatusCode != HttpStatusCode.OK), HttpStatusCode.Conflict, "version_conflict");
        await using var db = Db(); var row = Assert.Single(await db.MaintenanceJobRevisions.Where(r => r.JobId == job.Id && r.Action != "SAVE").ToArrayAsync(Ct)); Assert.Equal((3L, results[0].StatusCode == HttpStatusCode.OK ? "PUBLISH" : "RETIRE"), (row.Revision, row.Action));
        foreach (var r in results) r.Dispose();
    }
}
