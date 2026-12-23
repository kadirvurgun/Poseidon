using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

public sealed class DuePlanSelectionTests
{
    [Fact]
    [Trait("Requirement", "UX-OPS-GRID")]
    public void Due_plans_are_chosen_before_the_page_is_cut()
    {
        var day = new DateOnly(2026, 12, 1);
        (string State, DateOnly? Date, string Vessel, Guid Id) plan(string state, int? date, string vessel, int id) => (state, date is { } d ? day.AddDays(d) : null, vessel, new Guid(id, 0, 0, new byte[8]));
        var due = plan("Due", 0, "Z", 999); var older = plan("Due", -3, "Z", 998); var meter = plan("Due", null, "A", 1); var unknown = plan("ReviewRequired", null, "A", 2);
        var rows = Enumerable.Range(10, 300).Select(i => plan("NotDue", 5, "A", i)).Concat([due, unknown, meter, older]).ToArray();
        var page = TechnicalFleetLists.DueFirst(rows, x => x).Take(OperationFleet.Page).ToArray();
        Assert.Equal([older, due, meter, unknown], page[..4]); Assert.All(page[4..], p => Assert.Equal("NotDue", p.State));
        Assert.True(DuePlanScan.Default.Plans > OperationFleet.Page); Assert.InRange(DuePlanScan.Default.Sourced, OperationFleet.Page, DuePlanScan.Default.Plans);
    }
}

// UX-OPS-GRID: the equipment, plan, meter and reliability lists of every vessel in scope, on the actual host and real PostgreSQL. AUTHORED;
// execution DEFERRED to CI (no local Docker). All data FICTIONAL.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] TechnicalFleetPaths = ["pms/equipment/fleet", "pms/maintenance-plans/fleet", "pms/running-hours/fleet", "pms/condition-points/fleet", "pms/asset-reliability/fleet"];

    [Fact]
    [Trait("Requirement", "UX-OPS-GRID")]
    public async Task Technical_fleet_rows_name_their_vessel_and_keep_unknown_results_unknown()
    {
        using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); PmsActor(host.Services, Guid.NewGuid(), "maintenance.measurement.write"); await Token(client);
        var asset = await PmsAsset(client, null); var tail = asset.ToString("N")[..6]; var only = "?vesselId=" + SeedVessel.Id;
        var counter = new MeasurementPointSaveCommand(Guid.NewGuid(), null, asset, "FICTIONAL-RH-" + tail, "RUNNING_HOURS", "HOUR", "MANUAL", 1, null, null);
        var temperature = new MeasurementPointSaveCommand(Guid.NewGuid(), null, asset, "FICTIONAL-EXH-" + tail, "TEMPERATURE", "CEL", "MANUAL", 1, "-50", "700");
        await PmsOk<MeasurementPointOutcome>(await Send(client, PointsUrl, counter)); await PmsOk<MeasurementPointOutcome>(await Send(client, PointsUrl, temperature));
        await PmsOk<MeasurementReadingOutcome>(await Send(client, $"{PointsUrl}/{temperature.Id}/readings", new MeasurementReadingCommand(Guid.NewGuid(), "460.0", DateTimeOffset.UtcNow.AddMinutes(-5), "MANUAL")));
        var plan = new MaintenanceCommand(Guid.NewGuid(), null, asset, SeedVessel.Id, PmsOwnerRole, new(TriggerType: "Condition", TimeZone: "UTC", Provenance: "SyntheticDeclaration", MeasurementPointId: temperature.Id, TriggerOn: "WARNING"), DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.Equal(HttpStatusCode.OK, (await Send(client, PlansUrl, plan)).StatusCode);

        var equipment = Assert.Single((await Read<OperationFleetPage<EquipmentFleetRow>>(client, TechnicalFleetPaths[0] + only)).Items, r => r.Id == asset);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, "UNKNOWN", true), (equipment.VesselId, equipment.VesselCode, equipment.Criticality, equipment.CanEdit));
        // Without a policy nothing is "not due" and no reading is "normal".
        var due = Assert.Single((await Read<OperationFleetPage<MaintenancePlanFleetRow>>(client, TechnicalFleetPaths[1] + only)).Items, r => r.Id == plan.Id);
        Assert.Equal((asset, "ReviewRequired", "MeasurementPolicyUnconfigured", true), (due.AssetId, due.DueState, due.DueReason, due.CanEdit));
        var counters = (await Read<OperationFleetPage<MeasurementPointFleetRow>>(client, TechnicalFleetPaths[2] + only)).Items; var conditions = (await Read<OperationFleetPage<MeasurementPointFleetRow>>(client, TechnicalFleetPaths[3] + only)).Items;
        Assert.Contains(counters, r => r.Id == counter.Id); Assert.DoesNotContain(counters, r => r.Id == temperature.Id); Assert.DoesNotContain(conditions, r => r.Id == counter.Id);
        var read = Assert.Single(conditions, r => r.Id == temperature.Id); Assert.Equal(("UNCONFIGURED", "460.0", SeedVessel.Id), (read.Point.Band, read.Point.Latest!.Value, read.VesselId));
        // A source the reader may not open says so; it is never an empty result.
        ScreenActor(host.Services, "equipment.read"); await Token(client);
        var reliability = Assert.Single((await Read<OperationFleetPage<AssetReliabilityFleetRow>>(client, TechnicalFleetPaths[4] + only)).Items, r => r.Id == asset);
        Assert.Equal(("ACCESS_REQUIRED", "ACCESS_REQUIRED", "ACCESS_REQUIRED"), (reliability.MaintenanceState, reliability.DefectState, reliability.ConditionState)); Assert.Null(reliability.Entry.OpenDefects); Assert.Null(reliability.Entry.Condition);
        Assert.False(Assert.Single((await Read<OperationFleetPage<EquipmentFleetRow>>(client, TechnicalFleetPaths[0] + only)).Items, r => r.Id == asset).CanEdit);
    }

    // QA M3: more plans than one page, and the due one is the last by its id.
    [Fact]
    [Trait("Requirement", "UX-OPS-GRID")]
    public async Task A_due_plan_is_on_the_page_although_more_plans_exist_than_it_holds()
    {
        using var host = Host(technicalRead: true, technicalWrite: true); using var client = Client(host); await Token(client);
        var template = CurrentCalendar(); var today = DateOnly.FromDateTime(DateTime.UtcNow); var late = template with { Id = Guid.Parse("ffffffff-ffff-4fff-bfff-fffffffffff1") };
        var calm = template with { Id = Guid.NewGuid(), Inputs = template.Inputs with { IntervalValue = "300", LastDoneDate = today.AddDays(-1) } };
        foreach (var plan in new[] { late, calm }) { Assert.Equal(HttpStatusCode.OK, (await Send(client, PlansUrl, plan)).StatusCode); await Token(client); }
        await using (var db = Db())
        {
            var source = await db.MaintenancePlans.AsNoTracking().SingleAsync(p => p.Id == calm.Id, Ct); var revision = await db.MaintenancePlanRevisions.AsNoTracking().SingleAsync(r => r.PlanId == calm.Id, Ct);
            foreach (var _ in Enumerable.Range(0, OperationFleet.Page + 5))
            {
                var copy = new MaintenancePlan { TenantId = source.TenantId, VesselId = source.VesselId, Id = Guid.NewGuid(), AssetId = source.AssetId, JobId = source.JobId, OwnerRoleId = source.OwnerRoleId, ContentJson = source.ContentJson, Status = source.Status, Provenance = source.Provenance };
                db.MaintenancePlans.Add(copy); db.MaintenancePlanRevisions.Add(copy.Snapshot(revision.ReferenceAt, revision.AssetRevision, revision.SavedAt));
            }
            await db.SaveChangesAsync(Ct);
        }
        foreach (var path in new[] { "", "?vesselId=" + SeedVessel.Id })
        {
            var page = await Read<OperationFleetPage<MaintenancePlanFleetRow>>(client, TechnicalFleetPaths[1] + path);
            Assert.True(page.Truncated); Assert.Equal(OperationFleet.Page, page.Items.Length); Assert.DoesNotContain(TechnicalFleetLists.DueSelectionLimited, page.Coverage);
            Assert.Contains(page.Items, p => p.Id == late.Id && p.DueState == "Due");
            Assert.Equal(page.Items.OrderBy(p => p.DueState == "Due" ? 0 : p.DueState == "NotDue" ? 2 : 1).Select(p => p.Id), page.Items.Select(p => p.Id));
        }
    }

    // FICTIONAL ships, each with one machine, a counter with its readings and the same number of calendar and meter plans. None of them is due.
    private async Task<int> SeedFleetPlans(int ships, int plansPerShip)
    {
        await using var db = Db(); var now = DateTimeOffset.UtcNow; var today = DateOnly.FromDateTime(now.UtcDateTime);
        foreach (var s in Enumerable.Range(0, ships))
        {
            var ship = new Vessel { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), CompanyId = SeedVessel.CompanyId, Code = $"FIC-PLAN-{s}", Name = $"FICTIONAL plan ship {s}", Kind = VesselKind.Ship };
            var machine = new Asset { TenantId = ship.TenantId, VesselId = ship.Id, Id = Guid.NewGuid(), Code = $"FIC-ENG-{s}", Name = "FICTIONAL engine" };
            var hours = new MeasurementPoint { TenantId = ship.TenantId, VesselId = ship.Id, Id = Guid.NewGuid(), AssetId = machine.Id, Code = $"FIC-RH-{s}", Kind = PmsMeasurementPolicy.RunningHours, Unit = "HOUR", SavedAt = now };
            db.Vessels.Add(ship); db.Assets.Add(machine); db.AssetRevisions.Add(machine.Snapshot(now)); db.MeasurementPoints.Add(hours);
            foreach (var r in Enumerable.Range(0, 20))
                db.MeasurementReadings.Add(new MeasurementReading { TenantId = ship.TenantId, VesselId = ship.Id, Id = Guid.NewGuid(), PointId = hours.Id, AssetId = machine.Id, Value = (100 + r).ToString(System.Globalization.CultureInfo.InvariantCulture), Unit = "HOUR", MeasuredAt = now.AddDays(r - 21), RecordedAt = now.AddDays(r - 21) });
            foreach (var n in Enumerable.Range(0, plansPerShip))
            {
                var inputs = n % 2 == 0 ? new MaintenanceInputs(TriggerType: "Calendar", IntervalValue: "300", IntervalUnit: "Day", LastDoneDate: today.AddDays(-1), TimeZone: "UTC", Provenance: "SyntheticDeclaration")
                    : new MaintenanceInputs(TriggerType: "Meter", IntervalValue: "5000", IntervalUnit: "HOUR", LastDoneMeter: "100", TimeZone: "UTC", Provenance: "SyntheticDeclaration", MeasurementPointId: hours.Id);
                var plan = new MaintenancePlan { TenantId = ship.TenantId, VesselId = ship.Id, Id = Guid.NewGuid(), AssetId = machine.Id, ContentJson = System.Text.Json.JsonSerializer.Serialize(inputs) };
                db.MaintenancePlans.Add(plan); db.MaintenancePlanRevisions.Add(plan.Snapshot(now, machine.Revision, now));
            }
            await db.SaveChangesAsync(Ct); db.ChangeTracker.Clear();
        }
        return ships * (plansPerShip / 2);
    }

    // Past the bound of the calculation the due plan inside it still comes first, and the answer says that another one may be missing.
    [Fact]
    [Trait("Requirement", "UX-OPS-GRID")]
    public async Task Past_the_bound_of_the_due_calculation_the_list_says_that_a_due_plan_may_be_missing()
    {
        var meters = await SeedFleetPlans(ships: 3, plansPerShip: 8); using var plain = Host(technicalRead: true, technicalWrite: true); using var client = Client(plain); await Token(client);
        var due = CurrentCalendar() with { Id = Guid.Parse("ffffffff-ffff-4fff-bfff-fffffffffff2") }; Assert.Equal(HttpStatusCode.OK, (await Send(client, PlansUrl, due)).StatusCode);
        var all = await Read<OperationFleetPage<MaintenancePlanFleetRow>>(client, TechnicalFleetPaths[1]);
        Assert.Equal(("Due", due.Id), (all.Items[0].DueState, all.Items[0].Id)); Assert.False(all.Truncated); Assert.DoesNotContain(TechnicalFleetLists.DueSelectionLimited, all.Coverage);
        Assert.True(meters == all.Items.Count(p => p.TriggerType == "Meter" && p.VesselCode.StartsWith("FIC-PLAN-", StringComparison.Ordinal)), "every meter plan is calculated below the bound");
        // Calendar plans need no query of their own: they are all calculated although only five meter plans are.
        var few = await Limited(new(2000, 5)); Assert.Equal(due.Id, few.Items[0].Id); Assert.True(few.Truncated); Assert.Contains(TechnicalFleetLists.DueSelectionLimited, few.Coverage);
        Assert.Equal(5, few.Items.Count(p => p.TriggerType == "Meter")); Assert.Equal(all.Items.Count(p => p.TriggerType != "Meter"), few.Items.Count(p => p.TriggerType != "Meter"));
        var cut = await Limited(new(all.Items.Length - 1, 2000)); Assert.Equal(all.Items.Length - 1, cut.Items.Length); Assert.True(cut.Truncated); Assert.Contains(TechnicalFleetLists.DueSelectionLimited, cut.Coverage);

        async Task<OperationFleetPage<MaintenancePlanFleetRow>> Limited(DuePlanScan scan)
        {
            using var host = Host(technicalRead: true).WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton(scan))); using var reader = Client(host); await Token(reader);
            return await Read<OperationFleetPage<MaintenancePlanFleetRow>>(reader, TechnicalFleetPaths[1]);
        }
    }

    [Fact]
    [Trait("Requirement", "UX-OPS-GRID")]
    public async Task Technical_fleet_lists_stay_inside_the_tenant_the_scope_and_the_read_permission()
    {
        using var host = Host(technicalRead: true); using var client = Client(host); await Token(client);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        foreach (var path in TechnicalFleetPaths) {
            foreach (var unknown in new[] { foreign, Guid.NewGuid() }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={unknown}", Ct)).StatusCode);
            foreach (var query in new[] { "vesselId=x", "vessel=" + SeedVessel.Id, "tenantId=" + Guid.NewGuid() }) Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}?{query}", Ct)).StatusCode);
            var page = await Read<OperationFleetPage<FleetRowId>>(client, path);
            Assert.DoesNotContain(page.Fleet, v => v.Id == foreign); Assert.DoesNotContain(page.Items, r => r.VesselId == foreign); Assert.Contains(page.Fleet, v => v.Id == SeedVessel.Id);
        }
        ScreenActor(host.Services, "defect.read"); await Token(client);
        foreach (var path in TechnicalFleetPaths) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
    }
}
