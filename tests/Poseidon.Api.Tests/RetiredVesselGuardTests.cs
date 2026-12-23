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

// B1 (independent QA, MD-01; product-ux-gap §2.2): a retired ("Pasif") vessel keeps every record readable but takes no NEW
// operational record (409 vessel_retired from the audited SaveChanges path); work already open on it can still be updated, and
// reactivation lifts the refusal. Real host and owned PostgreSQL, FICTIONAL data only. AUTHORED; execution DEFERRED without Docker.
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "MD-01")]
    public async Task Retired_vessel_refuses_new_records_keeps_updates_and_reads_and_reactivation_lifts_the_refusal()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        DefectPermissions(host.Services);
        var settings = host.Services.GetRequiredService<FederationSettings>(); var member = settings.Memberships[0];
        settings.Memberships[0] = member with { Permissions = [.. member.Permissions, "mode.tug", "mode.cross"] };
        var vessel = await RegistryVessel(client, "B1-SOLD", SeedVessel.Kind.ToString());
        Assert.Equal(VesselRegistryPolicy.Active, vessel.Status);

        // Open work before the sale.
        var open = DefectDraft() with { Fields = new() { ["notes"] = new("Known", "FICTIONAL open defect before sale") } };
        using var created = await DefectSend(client, open, vessel: vessel.Id);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var saved = (await created.Content.ReadFromJsonAsync<DefectRecordDto>(Ct))!;

        await Token(client);
        using var retire = await SendStatus(client, vessel.Id, VesselRegistryPolicy.Retired, RetireReason, vessel.Version);
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        var retired = (await retire.Content.ReadFromJsonAsync<VesselRegistryRowDto>(Ct))!;

        // Pickers can tell the retired vessel apart (directory list and detail).
        var listed = (await client.GetFromJsonAsync<PageDto<VesselDto>>("/api/v1/vessels?q=B1-SOLD", Ct))!;
        Assert.Equal(VesselRegistryPolicy.Retired, listed.Items.Single(v => v.Id == vessel.Id).Status);
        Assert.Equal(VesselRegistryPolicy.Retired, (await client.GetFromJsonAsync<VesselDto>($"/api/v1/vessels/{vessel.Id}", Ct))!.Status);

        // A new record is refused with the one fixed code; nothing of it is written.
        var refusedCommand = DefectDraft();
        using (var refused = await DefectSend(client, refusedCommand, vessel: vessel.Id))
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal(VesselRegistryPolicy.RetiredRefusal, JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("code").GetString());
        }
        await using (var db = Db())
        {
            Assert.False(await db.Defects.AnyAsync(d => d.Id == refusedCommand.Id, Ct));
            Assert.False(await db.DefectReceipts.AnyAsync(r => r.DefectId == refusedCommand.Id, Ct));
            Assert.Contains(await db.Set<SecurityEvent>().Where(e => e.Action == "AccessDenied" && e.Result == VesselRegistryPolicy.RetiredRefusal).ToArrayAsync(Ct),
                e => e.ResourceId == vessel.Id);
        }

        // Closing out open work after the sale stays possible: an update of the existing record is accepted.
        var edit = open with { ExpectedVersion = saved.Version, Fields = new() { ["notes"] = new("Known", "FICTIONAL defect closed out after sale") } };
        using (var updated = await DefectSend(client, edit, update: true, vessel: vessel.Id))
            Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        // History stays readable.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(DefectPath(saved.Id, "/history", vessel.Id), Ct)).StatusCode);

        // Reactivation lifts the refusal.
        await Token(client);
        using (var reactivate = await SendStatus(client, vessel.Id, VesselRegistryPolicy.Active, null, retired.Version))
            Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        using (var again = await DefectSend(client, refusedCommand, vessel: vessel.Id))
            Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        await using (var db = Db())
            Assert.Equal(vessel.Id, (await db.Defects.SingleAsync(d => d.Id == refusedCommand.Id, Ct)).VesselId);
    }
}
