using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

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
