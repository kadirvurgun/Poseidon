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

// OFF-03 / RAD-001-AC4 crew certificate offline lookup snapshot on the actual host and real PostgreSQL
// (Integration via DirectoryWorkspaceTests). AUTHORED; execution DEFERRED (no Docker in this session).
public sealed partial class DirectoryWorkspaceTests
{
    private string OfflineCertificateSnapshot(Guid vessel) => $"/api/v1/vessels/{vessel}/crew-certificate-offline/snapshot";

    [Fact]
    [Trait("Requirement", "RAD-001-AC4")]
    public async Task Offline_certificate_snapshot_carries_server_time_expiry_and_stored_states_without_health_or_personal_fields()
    {
        await using var host = Host(crewRead: true, crewWrite: true, crewIdentity: true, certificateRead: true, certificateWrite: true); using var client = Client(host);
        CrewCompliancePermissions(host.Services); await Token(client);
        var coc = Guid.NewGuid(); var medical = Guid.NewGuid(); var linked = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{CrewBase}/{SeedVessel.Id}/certificates", new CredentialSaveCommand(coc, null,
            new(new("FICTIONAL-COC", "FICTIONAL-NO-1", "FICTIONAL issuer", new(2025, 1, 1), new(2030, 1, 1)))))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{CrewBase}/{SeedVessel.Id}/certificates", new CredentialSaveCommand(medical, null,
            new(new("FICTIONAL MEDICAL FITNESS", "FICTIONAL-MED-1", null, new(2025, 1, 1), new(2027, 1, 1)))))).StatusCode);
        // A type referenced by a MEDICAL requirement is a health category even without a health word.
        var requirement = new CrewCompetenceRequirementCommand(Guid.NewGuid(), null, SeedVessel.Id, CrewRequirementTypes.Medical, "FICTIONAL-ML5", true, null, null, null, null, null, "ACTIVE");
        Assert.Equal(HttpStatusCode.OK, (await Send(client, CrewBase + "/competence-matrix", requirement)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{CrewBase}/{SeedVessel.Id}/certificates", new CredentialSaveCommand(linked, null,
            new(new("FICTIONAL-ML5", "FICTIONAL-ML5-1", null, new(2025, 1, 1), new(2027, 1, 1)))))).StatusCode);

        using var response = await client.GetAsync(OfflineCertificateSnapshot(SeedVessel.Id), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var raw = await response.Content.ReadAsStringAsync(Ct);
        var snapshot = JsonSerializer.Deserialize<CrewCertificateOfflineSnapshotDto>(raw, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal(SeedVessel.Id, snapshot.VesselId);
        Assert.Equal(CrewCertificateOfflineSnapshotPolicy.Version, snapshot.PolicyVersion);
        Assert.Equal(snapshot.SnapshotAt + CrewCertificateOfflineSnapshotPolicy.Lifetime, snapshot.NotAfter);
        Assert.InRange(snapshot.SnapshotAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
        var row = Assert.Single(snapshot.Items, i => i.CredentialId == coc);
        // Certificate numbers are not part of the device copy (minimization, §7.4).
        Assert.DoesNotContain("FICTIONAL-NO-1", raw, StringComparison.Ordinal);
        // Stored state passes through unchanged; an unverified declaration is never positive.
        Assert.Equal("Unverified", row.VerificationState); Assert.Null(row.AssertionState); Assert.Equal("UNVERIFIED", row.StatusAtSnapshot);
        Assert.DoesNotContain(snapshot.Items, i => i.CredentialId == medical || i.CredentialId == linked);
        Assert.Equal(2, snapshot.ExcludedHealthCount);
        Assert.False(snapshot.Truncated);
        // No excluded value anywhere in the response; no personal or health field in a device item. The declared
        // ExcludedFields list names (never carries) those fields, so field names are checked in the items only.
        foreach (var hidden in new[] { "FICTIONAL issuer", "FICTIONAL-MED-1", "FICTIONAL-ML5-1" }) Assert.DoesNotContain(hidden, raw, StringComparison.OrdinalIgnoreCase);
        var items = JsonDocument.Parse(raw).RootElement.GetProperty("items");
        Assert.All(items.EnumerateArray().SelectMany(i => i.EnumerateObject()), p => Assert.Contains(p.Name, CrewCertificateOfflineSnapshotPolicy.ProjectedFields));
        foreach (var hidden in new[] { "dateOfBirth", "passport", "email", "phone", "address", "issuer\"", "limitations" })
            Assert.DoesNotContain(hidden, items.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CrewCertificateOfflineSnapshotPolicy.ExcludedFields, snapshot.ExcludedFields);
        await using var db = Db();
        Assert.Contains(await db.Set<SecurityEvent>().Where(e => e.Action == "CredentialOfflineSnapshotRead").Select(e => e.Result).ToArrayAsync(Ct), r => r == "Success");
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC4")]
    public async Task Offline_certificate_snapshot_needs_certificate_rights_vessel_scope_and_own_tenant()
    {
        await using (var noRight = Host(crewRead: true, crewIdentity: true)) {
            using var c = Client(noRight); await Token(c);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(OfflineCertificateSnapshot(SeedVessel.Id), Ct)).StatusCode);
        }
        await using var host = Host(crewRead: true, crewIdentity: true, certificateRead: true); using var client = Client(host); await Token(client);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(OfflineCertificateSnapshot(Guid.NewGuid()), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(OfflineCertificateSnapshot(SeedVessel.Id) + "?vessel=" + SeedVessel.Id, Ct)).StatusCode);
        var foreign = seed.Vessels.First(v => v.TenantId == seed.Tenants[1].Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(OfflineCertificateSnapshot(foreign.Id), Ct)).StatusCode);
        // The same vessel id seen from another tenant's membership is not in scope either.
        var settings = host.Services.GetRequiredService<FederationSettings>();
        settings.Memberships = [settings.Memberships[0] with { TenantId = seed.Tenants[1].Id }];
        await Token(client);
        using var crossTenant = await client.GetAsync(OfflineCertificateSnapshot(SeedVessel.Id), Ct);
        Assert.Contains(crossTenant.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Forbidden });
    }

    [Fact]
    [Trait("Requirement", "RAD-001-AC4")]
    public async Task Offline_certificate_snapshot_leaves_out_ended_assignments()
    {
        await using var host = Host(crewRead: true, crewWrite: true, crewIdentity: true, certificateRead: true, certificateWrite: true); using var client = Client(host);
        CrewCompliancePermissions(host.Services); await Token(client);
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, (await Send(client, $"{CrewBase}/{SeedVessel.Id}/certificates", new CredentialSaveCommand(id, null,
            new(new("FICTIONAL-GOC", "FICTIONAL-GOC-1", null, new(2025, 1, 1), new(2030, 1, 1)))))).StatusCode);
        Assert.Contains((await client.GetFromJsonAsync<CrewCertificateOfflineSnapshotDto>(OfflineCertificateSnapshot(SeedVessel.Id), Ct))!.Items, i => i.CredentialId == id);
        // Test-only period end on the synthetic assignment, through the audited SaveChanges path.
        await using (var db = Db()) {
            var assignment = await db.CrewAssignments.SingleAsync(a => a.VesselId == SeedVessel.Id && a.Id == SeedVessel.Id, Ct);
            assignment.From ??= DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);
            assignment.To = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);
            await db.SaveChangesAsync(Ct);
        }
        Assert.DoesNotContain((await client.GetFromJsonAsync<CrewCertificateOfflineSnapshotDto>(OfflineCertificateSnapshot(SeedVessel.Id), Ct))!.Items, i => i.CredentialId == id);
    }
}
