using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-005 (docs/requirements/po-rad-20261210.md, PO source L43-L46): the digital infrastructure inventory is the SCREENS-CYBER system list
// with device fields, read across every vessel in scope (OP-01). Real host and owned PostgreSQL, FICTIONAL data only.
// AUTHORED; execution DEFERRED (no Docker on this machine).
public sealed partial class DirectoryWorkspaceTests
{
    private static CyberAssetContent Device(string code, string? software = null, DateOnly? checkedOn = null) =>
        new(code, "FICTIONAL network switch", null, "IT", "HIGH", "FICTIONAL engine control zone", null, null, null, "NETWORK_DEVICE", "FICTIONAL maker", "FICTIONAL model", software, "FICTIONAL TA ref", "CONNECTED", checkedOn);

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public async Task Digital_inventory_reads_every_vessel_in_scope_with_its_vessel_and_never_more()
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId, [.. CyberAll, "equipment.read"]); await Token(client);
        var first = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW1"));
        var second = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW2", "v4.12 build 7", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3))));
        await Accepted(client, VesselPath(SeedVessel.Id) + "/cyber-assets", first);
        await Accepted(client, VesselPath(SecondVessel.Id) + "/cyber-assets", second);

        var all = (await client.GetFromJsonAsync<CyberFleetAssetPage>("/api/v1/cyber-assets", Ct))!;
        var a = Assert.Single(all.Items, i => i.Asset.Id == first.Id); var b = Assert.Single(all.Items, i => i.Asset.Id == second.Id);
        Assert.Equal((SeedVessel.Id, SeedVessel.Code, SeedVessel.Name), (a.VesselId, a.VesselCode, a.VesselName));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code, SecondVessel.Name), (b.VesselId, b.VesselCode, b.VesselName));
        // An unknown software version and check day keep the entry REVIEW_REQUIRED; a full declaration says only DECLARED_COMPLETE.
        Assert.Equal(("REVIEW_REQUIRED", new[] { "softwareVersion", "lastVerifiedOn" }), (a.Asset.InventoryReview, a.Asset.InventoryGaps));
        Assert.Equal(("DECLARED_COMPLETE", Array.Empty<string>()), (b.Asset.InventoryReview, b.Asset.InventoryGaps));
        Assert.Equal(("NETWORK_DEVICE", "CONNECTED"), (b.Asset.Content.DeviceClass, b.Asset.Content.ConnectionState));
        Assert.DoesNotContain(all.Vessels, v => v.Id == ForeignVessel.Id);
        Assert.True(all.CanWrite); Assert.Empty(all.Coverage); Assert.Equal(CyberAssetPolicy.DeviceClasses, all.DeviceClasses);
        // No company system is listed in the fleet inventory.
        Assert.All(all.Items, i => Assert.Null(i.Asset.CompanyId));

        // With a vessel the page is that vessel's rows with the same values as its own list.
        var one = (await client.GetFromJsonAsync<CyberFleetAssetPage>($"/api/v1/cyber-assets?vesselId={SeedVessel.Id}", Ct))!;
        Assert.All(one.Items, i => Assert.Equal(SeedVessel.Id, i.VesselId));
        var own = await Read<CyberAssetList>(client, VesselPath(SeedVessel.Id) + "/cyber-assets");
        Assert.Equal(JsonSerializer.Serialize(own.Items.Single(i => i.Id == first.Id)), JsonSerializer.Serialize(one.Items.Single(i => i.Asset.Id == first.Id).Asset));

        // Foreign or unknown vessel: one generic 404; malformed or extra keys: 400.
        await AssertCode(await client.GetAsync($"/api/v1/cyber-assets?vesselId={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await client.GetAsync($"/api/v1/cyber-assets?vesselId={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await client.GetAsync("/api/v1/cyber-assets?vesselId=not-a-guid", Ct), HttpStatusCode.BadRequest, "invalid_query");
        await AssertCode(await client.GetAsync($"/api/v1/cyber-assets?tenantId={SeedVessel.TenantId}", Ct), HttpStatusCode.BadRequest, "invalid_query");

        // A reader granted one vessel sees that vessel only.
        OnlySeedVessel(host.Services); await Token(client);
        var narrow = (await client.GetFromJsonAsync<CyberFleetAssetPage>("/api/v1/cyber-assets", Ct))!;
        Assert.Contains(narrow.Items, i => i.Asset.Id == first.Id); Assert.DoesNotContain(narrow.Items, i => i.Asset.Id == second.Id);
        Assert.Equal(SeedVessel.Id, Assert.Single(narrow.Vessels).Id);
        await AssertCode(await client.GetAsync($"/api/v1/cyber-assets?vesselId={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // Without the inventory right: 403 before anything is read.
        CyberActor(host.Services, actorId); await Token(client);
        await AssertCode(await client.GetAsync("/api/v1/cyber-assets", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public async Task Digital_inventory_refuses_bad_device_fields_and_a_future_check_and_keeps_the_values_out_of_the_audit()
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId, CyberAll); await Token(client);
        var path = VesselPath(SeedVessel.Id) + "/cyber-assets"; var command = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW3", "v2.0 build 1"));
        Assert.Contains("validation_failed", await Refused(client, path, command with { Content = command.Content with { DeviceClass = "ROUTER" } }, HttpStatusCode.BadRequest));
        Assert.Contains("validation_failed", await Refused(client, path, command with { Content = command.Content with { ConnectionState = "UNKNOWN" } }, HttpStatusCode.BadRequest));
        Assert.Contains("lastVerifiedOn", await Refused(client, path, command with { Content = command.Content with { LastVerifiedOn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2)) } }, HttpStatusCode.BadRequest));
        Assert.Contains("network_detail_not_allowed", await Refused(client, path, command with { Content = command.Content with { SoftwareVersion = "10.20.30.40" } }, HttpStatusCode.UnprocessableEntity));
        var saved = await Accepted(client, path, command);
        await using (var db = Db()) {
            var head = await db.CyberAssets.SingleAsync(x => x.Id == command.Id, Ct);
            Assert.Equal(("NETWORK_DEVICE", "CONNECTED", (DateOnly?)null), (head.DeviceClass, head.ConnectionState, head.LastVerifiedOn));
        }
        // Clearing a value is a recorded change back to UNKNOWN, never a default.
        await Accepted(client, path, command with { ExpectedVersion = saved.Version, Content = command.Content with { ConnectionState = null } });
        Assert.Null((await Read<CyberAssetList>(client, path)).Items.Single(i => i.Id == command.Id).Content.ConnectionState);
        await using var audit = Db(); var events = JsonSerializer.Serialize(await audit.AuditEvents.Where(e => e.ResourceId == command.Id).ToArrayAsync(Ct));
        Assert.DoesNotContain("FICTIONAL", events); Assert.DoesNotContain("v2.0 build 1", events);
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public async Task A_retired_vessel_takes_no_new_inventory_entry_but_an_existing_one_can_still_be_corrected()
    {
        await using var host = Host(); using var client = Client(host);
        CyberActor(host.Services, actorId, [.. CyberAll, "mode.tug", "mode.cross"]); await Token(client);
        var vessel = await RegistryVessel(client, "RAD5-SOLD", SeedVessel.Kind.ToString());
        var path = VesselPath(vessel.Id) + "/cyber-assets"; var open = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW4"));
        var saved = await Accepted(client, path, open);
        await Token(client);
        using (var retire = await SendStatus(client, vessel.Id, VesselRegistryPolicy.Retired, RetireReason, vessel.Version)) Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        var refused = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW5"));
        Assert.Contains(VesselRegistryPolicy.RetiredRefusal, await Refused(client, path, refused, HttpStatusCode.Conflict));
        await using (var db = Db()) Assert.False(await db.CyberAssets.AnyAsync(a => a.Id == refused.Id, Ct));
        await Accepted(client, path, open with { ExpectedVersion = saved.Version, Content = open.Content with { ConnectionState = "DISCONNECTED" } });
        // The retired vessel stays in the fleet filter with its status; New is not offered for it on the client.
        var page = (await client.GetFromJsonAsync<CyberFleetAssetPage>("/api/v1/cyber-assets", Ct))!;
        Assert.Equal(VesselRegistryPolicy.Retired, page.Vessels.Single(v => v.Id == vessel.Id).Status);
        Assert.Contains(page.Items, i => i.Asset.Id == open.Id);
    }

    // QA RAD-005 m1/m2: the company's approved CYBER_INVENTORY_RULE sets the age limit of the last check and may allow a dotted four-part version
    // in the software version field only. Without it nothing is old and the dotted version stays a network address.
    [Fact]
    [Trait("Requirement", "RAD-005")]
    public async Task The_company_inventory_rule_sets_the_age_limit_and_allows_dotted_versions_in_the_version_field_only()
    {
        await using var host = Host(); using var client = Client(host); CyberActor(host.Services, actorId, CyberAll); await Token(client);
        var path = VesselPath(SeedVessel.Id) + "/cyber-assets"; var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var old = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW6", "v1.0 build 2", today.AddDays(-400)));
        await Accepted(client, path, old);
        var page = (await client.GetFromJsonAsync<CyberFleetAssetPage>("/api/v1/cyber-assets", Ct))!;
        Assert.Null(page.InventoryRule); Assert.Null(page.VerificationMaxAgeDays); Assert.False(page.DottedVersionsAllowed);
        Assert.Equal(("DECLARED_COMPLETE", Array.Empty<string>()), (page.Items.Single(i => i.Asset.Id == old.Id).Asset.InventoryReview, page.Items.Single(i => i.Asset.Id == old.Id).Asset.InventoryGaps));
        var dotted = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW7", "2.1.0.4", today));
        Assert.Contains("network_detail_not_allowed", await Refused(client, path, dotted, HttpStatusCode.UnprocessableEntity));

        // A draft changes nothing; the version approved by another person does.
        var rule = await OpenRule(client, host.Services, CompanyRulePolicy.CyberInventory, CompanyRuleFixtures.Example(CompanyRulePolicy.CyberInventory) with {
            Items = [new("MAX-AGE", "FICTIONAL yearly check", CompanyRulePolicy.VerificationMaxAge, null, null, IntervalDays: 365)], AcceptableAreas = [CompanyRulePolicy.DottedVersions] });
        CyberActor(host.Services, actorId, CyberAll); await Token(client);
        page = (await client.GetFromJsonAsync<CyberFleetAssetPage>("/api/v1/cyber-assets", Ct))!;
        Assert.Equal((rule.Id, (int?)365, true), (page.InventoryRule!.Id, page.VerificationMaxAgeDays, page.DottedVersionsAllowed));
        var stale = page.Items.Single(i => i.Asset.Id == old.Id).Asset;
        Assert.Equal(("REVIEW_REQUIRED", new[] { CyberAssetPolicy.LastVerifiedStale }), (stale.InventoryReview, stale.InventoryGaps));
        // The vessel list gives the same answer as the fleet list.
        Assert.Equal([CyberAssetPolicy.LastVerifiedStale], (await Read<CyberAssetList>(client, path)).Items.Single(i => i.Id == old.Id).InventoryGaps);

        await Accepted(client, path, dotted);
        Assert.Equal("2.1.0.4", (await Read<CyberAssetList>(client, path)).Items.Single(i => i.Id == dotted.Id).Content.SoftwareVersion);
        // Every other field keeps the network check, and the version field keeps every other check.
        var other = new CyberAssetCommand(Guid.NewGuid(), null, Device("FICTIONAL-SW8", "2.1.0.4"));
        Assert.Contains("network_detail_not_allowed", await Refused(client, path, other with { Content = other.Content with { Notes = "FICTIONAL uplink 2.1.0.4" } }, HttpStatusCode.UnprocessableEntity));
        Assert.Contains("network_detail_not_allowed", await Refused(client, path, other with { Content = other.Content with { SoftwareVersion = "10.0.0.0/24" } }, HttpStatusCode.UnprocessableEntity));
        Assert.Contains("secret_material_not_allowed", await Refused(client, path, other with { Content = other.Content with { SoftwareVersion = "2.1.0.4 password: x1" } }, HttpStatusCode.UnprocessableEntity));
        await using var db = Db(); Assert.False(await db.CyberAssets.AnyAsync(a => a.Id == other.Id, Ct));
    }
}
