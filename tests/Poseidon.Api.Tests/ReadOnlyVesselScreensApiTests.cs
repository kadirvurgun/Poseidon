using System.Net;
using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-READONLY-A (13.05 "Filo ve Varlıklar" and "Operasyonlar"; 59.01, 60.01, 60.02). Real host and owned PostgreSQL;
// synthetic memberships and FICTIONAL records only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-A")]
    public async Task Type_screens_list_a_ship_only_by_its_recorded_type_and_keep_the_others_visible()
    {
        // The actor sees ships and tugs, so the refused tug below is refused by the screen and not by the actor scope.
        await using var host = Host(tugMode: true); using var client = Client(host); ReportingActor(host.Services, "certificate.read"); await Token(client);
        CommandSectionDto Section(CommandDashboardDto dto, string key) => dto.Sections.Single(s => s.Key == key);

        var draft = await SaveProfile(client, await Profile(client), new RegulatoryDraftContent { ShipType = new("Known", "Oil tanker") });
        foreach (var screen in new[] { "tanker-workspace", "oil-tanker-workspace" })
        {
            var tanker = await Command(client, screen);
            var row = Assert.Single(Section(tanker, "vessel_types").Rows, r => r.SourceId == SeedVessel.Id);
            Assert.Equal((CommandDashboards.Declared, "Oil tanker", $"/app/fleet/{SeedVessel.Id}"), (row.State, row.Title, row.Href));
            Assert.Contains("certificates", tanker.Sections.Select(s => s.Key));
            Assert.Equal(CommandDashboards.NotConfigured, Section(tanker, "cargo_profile").State);
            Assert.DoesNotContain(tanker.Vessels, v => v.Id == Tug.Id);
        }
        var gas = await Command(client, "gas-tanker-workspace", SeedVessel.Id);
        Assert.Empty(Section(gas, "vessel_types").Rows);
        // No ship of the type: its work lists are left out instead of showing the records of another type.
        Assert.DoesNotContain("certificates", gas.Sections.Select(s => s.Key));

        // An unknown or unrecognised type is never placed in a type workspace.
        draft = await SaveProfile(client, draft, new RegulatoryDraftContent { ShipType = new("Unknown") });
        var unknown = await Command(client, "tanker-workspace", SeedVessel.Id);
        Assert.Equal((CommandDashboards.NotCollected, (int?)null), (Section(unknown, "vessel_types").State, Section(unknown, "vessel_types").Total));
        Assert.Equal("UNKNOWN", Assert.Single(Section(unknown, "vessel_types_missing").Rows).State);
        await SaveProfile(client, draft, new RegulatoryDraftContent { ShipType = new("Known", "FICTIONAL research ship") });
        var special = Assert.Single(Section(await Command(client, "special-ship-profile", SeedVessel.Id), "vessel_types_other").Rows);
        Assert.Equal([CommandDashboards.TypeNotMatched], special.Reasons);
        Assert.Equal("FICTIONAL research ship", (await Command(client, "my-vessel", SeedVessel.Id)).Context.Single(f => f.Key == "shipType").Value);

        // A vessel of the other kind answers like a vessel that does not exist.
        await AssertCode(await client.GetAsync($"{CommandPath}tanker-workspace?vesselId={Tug.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-A")]
    public async Task Operation_screens_show_declared_log_values_without_a_live_position_or_an_accepted_handover()
    {
        await using var host = Host(); using var client = Client(host); DailyPermissions(host.Services);
        var note = "FICTIONAL handover " + new string('x', 600);
        var command = new DailyDraftCommand(Guid.NewGuid(), 0, new() { ["log_date"] = new("Known", "2026-12-04"), ["position"] = new("Known", "FICTIONAL position"), ["speed"] = new("Unknown", null),
            ["handover_note"] = new("Known", note) }, "INITIAL_AUTHORING");
        using var saved = await DailySend(client, "deck-daily-logs", command, Guid.NewGuid().ToString("D")); Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        var colreg = await Command(client, "colreg-navigation", SeedVessel.Id);
        var row = Assert.Single(colreg.Sections.Single(s => s.Key == "deck_navigation").Rows, r => r.SourceId == command.Id);
        // The unknown speed is left out; it is neither zero nor a safe value.
        Assert.Equal([new CommandRowFact("position", "FICTIONAL position")], row.Facts);
        Assert.Equal(CommandDashboards.Declared, row.State); Assert.StartsWith("2026-12-04", row.Reference, StringComparison.Ordinal);
        Assert.All(colreg.Sections.Where(s => s.Key is "vessel_position"), s => Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (s.State, s.Total)));
        // Navigation observations are ship records under their own read right; without it the list is left out.
        Assert.DoesNotContain("navigation_observation", colreg.Sections.Select(s => s.Key));

        var watch = await Command(client, "watch-handover", SeedVessel.Id);
        var handover = Assert.Single(watch.Sections.Single(s => s.Key == "deck_handover_notes").Rows, r => r.SourceId == command.Id);
        Assert.Equal(500, Assert.Single(handover.Facts).Value.Length); Assert.Equal([CommandDashboards.TextShortened], handover.Reasons);
        // A log note is not a signed handover: without the handover read right that section is left out.
        Assert.DoesNotContain("handover", watch.Sections.Select(s => s.Key));
        // The log holds no environmental value: the source was read, the list is empty and nothing is invented.
        Assert.DoesNotContain(watch.Queue, r => r.SourceId == command.Id);
        Assert.DoesNotContain((await Command(client, "environmental-ops", SeedVessel.Id)).Sections.Single(s => s.Key == "environment_deck").Rows, r => r.SourceId == command.Id);

        // Without the owning module permission neither the list nor the screen opens.
        await AssertCode(await client.GetAsync($"{CommandPath}ship-operations?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await client.GetAsync(CommandPath + "tug-workspace", Ct), HttpStatusCode.Forbidden, "permission_denied");
        Assert.DoesNotContain("READY", JsonSerializer.Serialize(await Command(client, "arrival-readiness", SeedVessel.Id)), StringComparison.Ordinal);
    }
}
