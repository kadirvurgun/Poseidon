using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UX-SAFETY-GRID without a database: what the fleet rows say about a step comes from the rule of the record, not from the list.
public sealed class SafetyTugFleetContractTests
{
    [Fact]
    public void Only_preparation_steps_of_a_renewal_and_a_drydock_package_can_be_cancelled()
    {
        Assert.Equal(["DRAFT", "PREPARING", "READY_TO_APPLY"], CertificateRenewalWorkflow.States.Where(s => CertificateRenewalWorkflow.Allowed(s).Contains("CANCEL")));
        Assert.Equal([DrydockPolicy.Draft, DrydockPolicy.Planned], DrydockPolicy.States.Where(s => DrydockPolicy.Transition(s, "CANCEL").To != null));
        Assert.Equal([RecommendationPolicy.Open, RecommendationPolicy.InReview, RecommendationPolicy.Deferred],
            RecommendationPolicy.States.Where(s => RecommendationPolicy.Move(s, "CANCEL", "ten letters", null, null, new(2026, 12, 15)).ToState != null));
    }
}

// The same lists on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] SafetyFleetReads = ["certificate.read", "tug.read", "drydock.read", "hse.risk.read", "hse.safety_event.read"];
    private static readonly string[] SafetyFleetPaths = ["certificate-command-center/fleet", "renewal-workflow/fleet", "tug-daily-logs/fleet", "drydock-packages/fleet", "hse/safety-work/fleet", "hse/safety-controls/fleet"];
    private static void SafetyFleetActor(IServiceProvider services, Guid actor, params string[] permissions) {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorId = actor, ActorKind = "Human", Permissions = ["directory.read", "mode.tug", "mode.cross", .. permissions] };
    }

    [Fact]
    public async Task Safety_and_tug_fleet_lists_need_the_read_right_and_never_reach_another_tenant()
    {
        await using var host = Host(); using var client = Client(host); SafetyFleetActor(host.Services, actorId); await Token(client);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        foreach (var path in SafetyFleetPaths) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        SafetyFleetActor(host.Services, actorId, SafetyFleetReads); await Token(client);
        foreach (var path in SafetyFleetPaths) {
            foreach (var unknown in new[] { foreign, Guid.NewGuid() }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={unknown}", Ct)).StatusCode);
            foreach (var query in new[] { "vesselId=x", "offset=0", $"tenantId={SeedVessel.TenantId}" }) Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}?{query}", Ct)).StatusCode);
            using var page = JsonDocument.Parse(await client.GetStringAsync("/api/v1/" + path, Ct)); var fleet = page.RootElement.GetProperty("fleet").EnumerateArray().ToArray();
            Assert.Contains(fleet, v => v.GetProperty("id").GetGuid() == Tug.Id); Assert.DoesNotContain(foreign.ToString(), page.RootElement.GetRawText());
            // A reader without a write right of the module is offered no New on any vessel.
            Assert.All(fleet, v => Assert.False(v.GetProperty("canWrite").GetBoolean()));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/{path}?vesselId={Tug.Id}", Ct)).StatusCode);
        }
        // The daily log is kept by tugs: a ship is as unknown as a vessel of another company.
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/tug-daily-logs/fleet?vesselId={SeedVessel.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task Safety_and_tug_fleet_lists_keep_to_the_vessels_granted_to_the_reader()
    {
        await using var host = Host(); using var client = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        SafetyFleetActor(host.Services, actorId, SafetyFleetReads); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { TenantWideRead = false, TenantWideManage = false, VesselGrants = [new(Tug.Id, false)] }; await Token(client);
        foreach (var path in SafetyFleetPaths) {
            // A vessel of the same company that is not granted reads the same 404 as an unknown one, and its records are absent.
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={SeedVessel.Id}", Ct)).StatusCode);
            using var page = JsonDocument.Parse(await client.GetStringAsync("/api/v1/" + path, Ct));
            Assert.Equal([Tug.Id], page.RootElement.GetProperty("fleet").EnumerateArray().Select(v => v.GetProperty("id").GetGuid()));
            Assert.DoesNotContain(SeedVessel.Id.ToString(), page.RootElement.GetRawText());
        }
    }
}
