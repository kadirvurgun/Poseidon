using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// MD-01 registry particulars (IMO number with check digit, MMSI, call sign, GT/NT/DWT, build year, port of registry, tug bollard
// pull) on POST /api/v1/vessels/{id}/registry-particulars. Real host and owned PostgreSQL; synthetic FICTIONAL values only
// (IMO 1000xxx with a valid check digit, MMSI on the unallocated MID 200). AUTHORED; execution DEFERRED when Docker/PostgreSQL is unavailable.
public sealed partial class DirectoryWorkspaceTests
{
    private Task<HttpResponseMessage> SendParticulars(HttpClient client, Guid vessel, object body, string? key = null) =>
        Send(client, $"vessels/{vessel}/registry-particulars", body, key);

    private static object Particulars(uint version, string? imoNumber = null, string? mmsi = null, string? callSign = null, decimal? grossTonnage = null,
        decimal? netTonnage = null, decimal? deadweight = null, int? buildYear = null, string? portOfRegistry = null, decimal? bollardPullTonnes = null) =>
        new { imoNumber, mmsi, callSign, grossTonnage, netTonnage, deadweight, buildYear, portOfRegistry, bollardPullTonnes, expectedVersion = version };

    private async Task<string> ParticularError(HttpResponseMessage response, string field) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("errors").GetProperty(field)[0].GetString()!;

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Registry_particulars_are_validated_saved_replayed_listed_and_searchable()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var ship = await RegistryVessel(client, "MD01-PART-S", "Ship");

        // A new definition carries no particulars: unknown (null), never 0.
        var fresh = (await client.GetFromJsonAsync<VesselRegistryRowDto>($"/api/v1/vessel-registry/{ship.Id}", Ct))!;
        Assert.Equal(new VesselRegistryParticularsDto(null, null, null, null, null, null, null, null, null), fresh.RegistryParticulars);

        using (var badImo = await SendParticulars(client, ship.Id, Particulars(ship.Version, imoNumber: "1000018")))
        {
            Assert.Equal(HttpStatusCode.BadRequest, badImo.StatusCode); Assert.Equal("validation_failed", await RegistryCode(badImo));
            Assert.Equal("invalid_check_digit", await ParticularError(badImo, "imoNumber"));
        }
        using (var bad = await SendParticulars(client, ship.Id, Particulars(ship.Version, imoNumber: "12345", mmsi: "2000", callSign: "f-1",
            grossTonnage: 0, netTonnage: 10, buildYear: 1700, bollardPullTonnes: 40)))
        {
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
            Assert.Equal("seven_digits_required", await ParticularError(bad, "imoNumber"));
            Assert.Equal("nine_digits_required", await ParticularError(bad, "mmsi"));
            Assert.Equal("invalid_call_sign", await ParticularError(bad, "callSign"));
            Assert.Equal("out_of_range", await ParticularError(bad, "grossTonnage"));
            Assert.Equal("out_of_range", await ParticularError(bad, "buildYear"));
            Assert.Equal("tug_only", await ParticularError(bad, "bollardPullTonnes"));
        }
        using (var mass = await Send(client, $"vessels/{ship.Id}/registry-particulars", new { imoNumber = "1000019", tenantId = Guid.NewGuid(), expectedVersion = ship.Version }))
            Assert.Equal(HttpStatusCode.BadRequest, mass.StatusCode);

        var key = Guid.NewGuid().ToString();
        var body = Particulars(ship.Version, imoNumber: "IMO 1000019", mmsi: "200000019", callSign: "fic 0001", grossTonnage: 12000, netTonnage: 6400,
            deadweight: 17500.5m, buildYear: 2011, portOfRegistry: "  KURGUSAL Liman A ");
        using var saved = await SendParticulars(client, ship.Id, body, key);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var row = (await saved.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!;
        Assert.Equal(new VesselRegistryParticularsDto("1000019", "200000019", "FIC0001", 12000m, 6400m, 17500.5m, 2011, "KURGUSAL Liman A", null), row.RegistryParticulars);
        Assert.NotEqual(ship.Version, row.Version);
        using (var replay = await SendParticulars(client, ship.Id, body, key))
        {
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode); Assert.Equal("true", replay.Headers.GetValues("Idempotency-Replayed").Single());
        }
        using (var reused = await SendParticulars(client, ship.Id, Particulars(ship.Version, imoNumber: "1000033"), key))
        {
            Assert.Equal(HttpStatusCode.Conflict, reused.StatusCode); Assert.Equal("idempotency_key_reused", await RegistryCode(reused));
        }
        using (var stale = await SendParticulars(client, ship.Id, Particulars(ship.Version, imoNumber: "1000019")))
        {
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode); Assert.Equal("version_conflict", await RegistryCode(stale));
        }

        // Grid: the registry IMO number, MMSI and call sign are searchable and sortable; unknown values sort last.
        Assert.Equal([ship.Id], (await Registry(client, "?q=1000019")).Items.Select(x => x.Id));
        Assert.Equal([ship.Id], (await Registry(client, "?q=200000019")).Items.Select(x => x.Id));
        Assert.Equal([ship.Id], (await Registry(client, "?q=fic0001")).Items.Select(x => x.Id));
        foreach (var sort in new[] { "imoNumber", "mmsi", "callSign" })
            foreach (var dir in new[] { "asc", "desc" })
            {
                var items = (await Registry(client, $"?sort={sort}&dir={dir}&limit=100")).Items;
                var known = items.Select(x => (sort switch { "imoNumber" => x.RegistryParticulars.ImoNumber, "mmsi" => x.RegistryParticulars.Mmsi, _ => x.RegistryParticulars.CallSign }) != null).ToArray();
                Assert.Contains(items, x => x.Id == ship.Id);
                Assert.Equal(known.OrderByDescending(x => x), known);
            }

        // One IMO number identifies one ship within the tenant; a cleared record frees it again.
        var other = await RegistryVessel(client, "MD01-PART-O", "Ship");
        using (var duplicate = await SendParticulars(client, other.Id, Particulars(other.Version, imoNumber: "1000019")))
        {
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode); Assert.Equal("duplicate_imo", await RegistryCode(duplicate));
            Assert.Equal("duplicate_imo", await ParticularError(duplicate, "imoNumber"));
        }
        using (var cleared = await SendParticulars(client, ship.Id, Particulars(row.Version)))
        {
            Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
            Assert.Null((await cleared.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!.RegistryParticulars.ImoNumber);
        }
        using (var taken = await SendParticulars(client, other.Id, Particulars(other.Version, imoNumber: "1000019")))
            Assert.Equal(HttpStatusCode.OK, taken.StatusCode);

        // A tug carries bollard pull; the tug profile measurement used by planning is not written.
        var tug = await RegistryVessel(client, "MD01-PART-T", "Tug");
        using (var tugSaved = await SendParticulars(client, tug.Id, Particulars(tug.Version, bollardPullTonnes: 65.5m)))
        {
            Assert.Equal(HttpStatusCode.OK, tugSaved.StatusCode);
            Assert.Equal(65.5m, (await tugSaved.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!.RegistryParticulars.BollardPullTonnes);
        }

        await using var db = Db();
        Assert.False(await db.TugProfiles.AnyAsync(p => p.VesselId == tug.Id, Ct));
        Assert.False(await db.RegulatoryDrafts.AnyAsync(d => d.VesselId == ship.Id, Ct));
        // The audit records which fields changed, never their values.
        var audit = await db.AuditEvents.Where(e => e.EntityType == "Vessel" && e.ResourceId == ship.Id).ToArrayAsync(Ct);
        Assert.Contains(audit, e => e.ChangeSummary != null && e.ChangeSummary.Contains("\"ImoNumber\"", StringComparison.Ordinal) && e.ChangeSummary.Contains("ValuesWithheld", StringComparison.Ordinal));
        var serialized = JsonSerializer.Serialize(audit);
        Assert.DoesNotContain("200000019", serialized); Assert.DoesNotContain("KURGUSAL Liman A", serialized);
        Assert.Contains(await db.Set<SecurityEvent>().ToArrayAsync(Ct), e => e.Action == "VesselParticularsChange" && e.Result == "validation_failed");
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Registry_particulars_need_the_vessel_edit_right_csrf_and_stay_inside_the_tenant()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        var ship = await RegistryVessel(client, "MD01-PART-X", "Ship");
        using (var noCsrf = Client(host))
        using (var refused = await SendParticulars(noCsrf, ship.Id, Particulars(ship.Version, imoNumber: "1000045")))
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using (var noKey = await SendParticulars(client, ship.Id, Particulars(ship.Version, imoNumber: "1000045"), ""))
            Assert.Equal(HttpStatusCode.BadRequest, noKey.StatusCode);
        using (var saved = await SendParticulars(client, ship.Id, Particulars(ship.Version, imoNumber: "1000045")))
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        // Another tenant may record the same IMO number on its own vessel and never sees this one.
        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { TenantId = seed.Tenants[1].Id };
        await Token(client);
        using (var foreign = await SendParticulars(client, ship.Id, Particulars(ship.Version + 1, imoNumber: "1000057")))
            Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Empty((await Registry(client, "?q=1000045")).Items);
    }
}
