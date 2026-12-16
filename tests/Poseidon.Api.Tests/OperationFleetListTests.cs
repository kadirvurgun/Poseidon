using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UX-OPS-GRID without a database: the fleet lists know one query key, and a page says how many rows it holds at most.
public sealed class OperationFleetContractTests
{
    private static IQueryCollection Q(params (string Key, string[] Values)[] pairs) => new QueryCollection(pairs.ToDictionary(p => p.Key, p => new StringValues(p.Values)));

    [Fact]
    public void Fleet_lists_accept_one_vessel_id_and_nothing_else()
    {
        var vessel = Guid.NewGuid(); Guid? read;
        Assert.True(OperationVesselList.KnownKeys(Q()) && OperationVesselList.OptionalVessel(Q(), out read) && read == null);
        var one = Q(("vesselId", [vessel.ToString()])); Assert.True(OperationVesselList.KnownKeys(one) && OperationVesselList.OptionalVessel(one, out read) && read == vessel);
        foreach (var bad in new[] { Q(("vesselId", ["x"])), Q(("vesselId", [vessel.ToString(), vessel.ToString()])), Q(("vesselId", [Guid.Empty.ToString()])), Q(("tenantId", [vessel.ToString()])), Q(("offset", ["0"])) })
            Assert.False(OperationVesselList.KnownKeys(bad) && OperationVesselList.OptionalVessel(bad, out _));
        Assert.Equal(200, OperationFleet.Page);
    }
}

// The same lists on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] FleetReads = ["operations.voyage.read", "operations.watch.read", "operations.arrival.read", CargoCasePolicy.ReadPermission, ShipRecordPolicy.ReadPermission, "departure.readiness.read", "operations.downtime.read"];
    private static readonly string[] FleetPaths = ["voyages", "watch-handovers", "arrival-assessments", "cargo-cases", $"ship-records/{ShipRecordPolicy.Operation}/fleet", "departure-decisions", "operational-downtime/fleet"];
    private static void FleetActor(IServiceProvider services, Guid actor, params string[] permissions) {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Except(FleetReads).Except(VoyageAll), .. permissions] };
    }
    private sealed record FleetRowId(Guid Id, Guid VesselId);

    [Fact]
    public async Task Operation_fleet_lists_need_the_read_right_and_never_reach_another_tenant()
    {
        await using var host = Host(); using var client = Client(host); FleetActor(host.Services, actorId); await Token(client);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        foreach (var path in FleetPaths) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        FleetActor(host.Services, actorId, FleetReads); await Token(client);
        foreach (var path in FleetPaths) {
            foreach (var unknown in new[] { foreign, Guid.NewGuid() }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={unknown}", Ct)).StatusCode);
            foreach (var query in new[] { "vesselId=x", "offset=0", $"tenantId={SeedVessel.TenantId}" }) Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}?{query}", Ct)).StatusCode);
            var page = await Read<OperationFleetPage<FleetRowId>>(client, path);
            Assert.Contains(page.Fleet, v => v.Id == SeedVessel.Id); Assert.DoesNotContain(page.Fleet, v => v.Id == foreign); Assert.All(page.Items, r => Assert.NotEqual(foreign, r.VesselId));
            // A reader without the write right of the module is offered no New on any ship.
            Assert.False(page.CanWrite); Assert.All(page.Fleet, v => Assert.False(v.CanWrite));
        }
        // These modules are kept for ships: a tug is as unknown as a vessel of another company.
        foreach (var path in FleetPaths.Where(p => !p.StartsWith("ship-records", StringComparison.Ordinal))) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={Tug.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/ship-records/NOT_A_BOOK/fleet", Ct)).StatusCode);
    }

    [Fact]
    public async Task Voyage_and_handover_fleet_rows_offer_only_what_the_one_vessel_read_allows()
    {
        await using var host = Host(); using var client = Client(host); FleetActor(host.Services, actorId, VoyageAll); await Token(client);
        var voyage = new VoyageCommand(Guid.NewGuid(), null, new("FICTIONAL-FLEET", "FICTIONAL port A", null, null, null, null)); await Accepted(client, VesselPath(SeedVessel.Id) + "/voyages", voyage);
        var draft = new WatchHandoverCommand(Guid.NewGuid(), null, Handover(new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(-1))); var saved = await Accepted(client, VesselPath(SeedVessel.Id) + "/watch-handovers", draft);

        var voyages = await Read<OperationFleetPage<VoyageFleetRow>>(client, "voyages"); var row = Assert.Single(voyages.Items, v => v.Id == voyage.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, "DRAFT", true, true), (row.VesselId, row.VesselCode, row.State, row.CanEdit, row.CanCancel)); Assert.True(voyages.CanWrite); Assert.True(row.MissingCount > 0);
        Assert.Equal(voyages.Items.Where(v => v.VesselId == SeedVessel.Id).Select(v => v.Id), (await Read<OperationFleetPage<VoyageFleetRow>>(client, $"voyages?vesselId={SeedVessel.Id}")).Items.Select(v => v.Id));
        // No assessment is told as no assessment, never as ready.
        var arrival = Assert.Single((await Read<OperationFleetPage<ArrivalFleetRow>>(client, "arrival-assessments")).Items, v => v.Id == voyage.Id);
        Assert.Equal((null, false, null, false), (arrival.AssessmentState, arrival.AssessmentCurrent, arrival.Decision, arrival.DecisionCurrent));
        // The arrival page opens one voyage by its id; an unknown voyage is not found and another key is refused.
        var one = VesselPath(SeedVessel.Id) + "/arrival-assessments"; Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/{one}?voyageId={voyage.Id}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{one}?voyageId={Guid.NewGuid()}", Ct)).StatusCode); Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{one}?voyage={voyage.Id}", Ct)).StatusCode);

        // An offered handover waits for its signature: it is no longer edited.
        Assert.True(Assert.Single((await Read<OperationFleetPage<WatchHandoverFleetRow>>(client, "watch-handovers")).Items, w => w.Id == draft.Id).CanEdit);
        await Accepted(client, $"{VesselPath(SeedVessel.Id)}/watch-handovers/{draft.Id}/state", new WatchHandoverStateCommand(saved.Version, "OFFER", null, false, null));
        Assert.False(Assert.Single((await Read<OperationFleetPage<WatchHandoverFleetRow>>(client, "watch-handovers")).Items, w => w.Id == draft.Id).CanEdit);

        // A reader sees the same rows without any action.
        FleetActor(host.Services, actorId, [.. VoyageAll.Where(p => p.EndsWith(".read", StringComparison.Ordinal))]); await Token(client);
        var reader = Assert.Single((await Read<OperationFleetPage<VoyageFleetRow>>(client, "voyages")).Items, v => v.Id == voyage.Id); Assert.False(reader.CanEdit || reader.CanCancel);
    }
}
