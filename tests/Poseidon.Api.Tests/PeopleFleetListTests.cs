using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// UX-PEOPLE-GRID without a database: a fleet row names no personal or certificate data that the list of one vessel does not show.
public sealed class PeopleFleetContractTests
{
    [Fact]
    public void Crew_fleet_rows_carry_no_identifier_beyond_the_one_vessel_lists()
    {
        static string[] Names(Type row) => [.. row.GetProperties().Select(p => p.Name)];
        string[] vessel = ["VesselId", "VesselCode", "VesselName", "CanEdit"];
        Assert.Empty(Names(typeof(CrewRosterFleetRow)).Except(vessel).Except(Names(typeof(CrewRow))));
        Assert.Empty(Names(typeof(CrewCertificateFleetRow)).Except(vessel).Except(["Id"]).Except(Names(typeof(CrewCertificateRegisterRow))));
        // Not shown in the roster grid, so not sent to it: the employee number, the person key and the contract dates.
        foreach (var hidden in new[] { "EmployeeNo", "PersonId", "ContractEndDate", "WatchGroup" }) Assert.DoesNotContain(hidden, Names(typeof(CrewRosterFleetRow)));
        foreach (var hidden in new[] { "Number", "CertificateNumber", "Issuer", "PersonId" }) Assert.DoesNotContain(hidden, Names(typeof(CrewCertificateFleetRow)));
    }

    [Fact]
    public void Rights_of_a_read_change_when_a_finer_right_is_lost()
    {
        var full = Actor("crew.read", "crew.identity.read", "file.read"); var less = Actor("crew.read", "file.read");
        Assert.NotEqual(PeopleFleet.Rights(full, "crew."), PeopleFleet.Rights(less, "crew."));
        Assert.Equal(PeopleFleet.Rights(full, "file."), PeopleFleet.Rights(less, "file."));
    }
    private static TrustedActor Actor(params string[] permissions) => new(Guid.NewGuid(), Guid.NewGuid(), permissions, true, false, []);
}

// The same lists on the actual host and real PostgreSQL (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] PeopleFleetReads = ["crew.read", "crew.certificate.read", "crew.identity.read", CyberAssetPolicy.ReadPermission, CyberControlPolicy.ReadPermission,
        CyberIncidentPolicy.ReadPermission, AssurancePolicy.ReadPermission, "file.read"];
    private static readonly string[] PeopleFleetPaths = ["crew-roster/fleet", "crew-certificates/fleet", "cyber-controls/fleet", "cyber-incidents/fleet", "industry-assurance/fleet", "controlled-documents/fleet"];

    [Fact]
    public async Task People_and_assurance_fleet_lists_need_the_read_right_and_never_reach_another_tenant()
    {
        await using var host = Host(); using var client = Client(host); SafetyFleetActor(host.Services, actorId); await Token(client);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id;
        foreach (var path in PeopleFleetPaths) Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        // The roster right alone opens neither the certificates nor another module.
        SafetyFleetActor(host.Services, actorId, "crew.read"); await Token(client);
        foreach (var path in PeopleFleetPaths) Assert.Equal(path == "crew-roster/fleet" ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/" + path, Ct)).StatusCode);
        SafetyFleetActor(host.Services, actorId, PeopleFleetReads); await Token(client);
        foreach (var path in PeopleFleetPaths) {
            foreach (var unknown in new[] { foreign, Guid.NewGuid() }) Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={unknown}", Ct)).StatusCode);
            foreach (var query in new[] { "vesselId=x", "offset=0", "q=name", $"tenantId={SeedVessel.TenantId}" }) Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/v1/{path}?{query}", Ct)).StatusCode);
            using var page = JsonDocument.Parse(await client.GetStringAsync("/api/v1/" + path, Ct)); var fleet = page.RootElement.GetProperty("fleet").EnumerateArray().ToArray();
            Assert.Contains(fleet, v => v.GetProperty("id").GetGuid() == SeedVessel.Id); Assert.DoesNotContain(foreign.ToString(), page.RootElement.GetRawText());
            // A reader without a write right of the module is offered no New on any vessel.
            Assert.All(fleet, v => Assert.False(v.GetProperty("canWrite").GetBoolean()));
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/{path}?vesselId={SeedVessel.Id}", Ct)).StatusCode);
        }
    }

    [Fact]
    public async Task People_and_assurance_fleet_lists_keep_to_the_vessels_granted_to_the_reader()
    {
        await using var host = Host(); using var client = Client(host); var settings = host.Services.GetRequiredService<FederationSettings>();
        SafetyFleetActor(host.Services, actorId, PeopleFleetReads); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { TenantWideRead = false, TenantWideManage = false, VesselGrants = [new(Tug.Id, false)] }; await Token(client);
        foreach (var path in PeopleFleetPaths) {
            // A vessel of the same company that is not granted reads the same 404 as an unknown one, and its records are absent.
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/{path}?vesselId={SeedVessel.Id}", Ct)).StatusCode);
            using var page = JsonDocument.Parse(await client.GetStringAsync("/api/v1/" + path, Ct));
            Assert.Equal([Tug.Id], page.RootElement.GetProperty("fleet").EnumerateArray().Select(v => v.GetProperty("id").GetGuid()));
            Assert.DoesNotContain(SeedVessel.Id.ToString(), page.RootElement.GetRawText());
        }
    }
}
