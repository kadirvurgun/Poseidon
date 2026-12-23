using System.Net;
using System.Net.Http.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// RAD-003-B (docs/requirements/po-rad-20261210.md RAD-003, PO source L27-L38): the cyber resilience center reads the restore tests of every
// vessel in scope and one overview row per vessel. Real host and owned PostgreSQL, FICTIONAL data only. AUTHORED; execution DEFERRED (no Docker).
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "RAD-003")]
    public async Task Resilience_reads_every_vessel_in_scope_is_never_ok_without_the_approved_list_and_never_reads_outside_the_scope()
    {
        await using var host = Host(); using var client = Client(host); Guid author = actorId, checker = Guid.NewGuid(); CyberActor(host.Services, author, CyberAll); await Token(client);
        async Task<Guid> SystemOn(Guid vessel, string code) { var command = new CyberAssetCommand(Guid.NewGuid(), null, System1(code, "OT")); await Accepted(client, VesselPath(vessel) + "/cyber-assets", command); return command.Id; }
        var seedSystem = await SystemOn(SeedVessel.Id, "FICTIONAL-RES1"); var secondSystem = await SystemOn(SecondVessel.Id, "FICTIONAL-RES2"); var end = DateTimeOffset.UtcNow.AddDays(-1);
        CyberRestoreContent Content() => new("FICTIONAL restore on board", end.AddMinutes(-900), end.AddMinutes(-120), end.AddMinutes(-120), end, end.AddMinutes(-150), null, "PASS", "COMPLETE");
        var seedTest = new CyberRestoreCommand(Guid.NewGuid(), seedSystem, Content()); var secondTest = new CyberRestoreCommand(Guid.NewGuid(), secondSystem, Content());
        var recorded = await Accepted(client, VesselPath(SeedVessel.Id) + "/cyber-restore-tests", seedTest); await Accepted(client, VesselPath(SecondVessel.Id) + "/cyber-restore-tests", secondTest);

        // Without an approved list nothing is OK: every vessel is NOT_CONFIGURED and review-required, no target is shown and nothing passes.
        var overview = (await client.GetFromJsonAsync<CyberResilienceOverview>("/api/v1/cyber-resilience", Ct))!;
        Assert.Null(overview.Required); Assert.Equal("AVAILABLE", overview.IncidentsState); Assert.DoesNotContain(overview.Items, i => i.VesselId == ForeignVessel.Id);
        foreach (var id in new[] { SeedVessel.Id, SecondVessel.Id }) {
            var row = Assert.Single(overview.Items, i => i.VesselId == id); Assert.Equal((CyberResiliencePolicy.NotConfigured, true, (DateTimeOffset?)null), (row.Status, row.ReviewRequired, row.NextDueAt));
        }
        var fleet = (await client.GetFromJsonAsync<CyberFleetRestoreTestPage>("/api/v1/cyber-restore-tests", Ct))!;
        var a = Assert.Single(fleet.Items, i => i.Id == seedTest.Id); var b = Assert.Single(fleet.Items, i => i.Id == secondTest.Id);
        Assert.Equal((SeedVessel.Code, "FICTIONAL-RES1", "UNKNOWN", (int?)null, (bool?)null, false), (a.VesselCode, a.AssetCode, a.Outcome, a.TargetRecoveryMinutes, a.Required, a.Overdue));
        Assert.Equal((SecondVessel.Id, SecondVessel.Code), (b.VesselId, b.VesselCode)); Assert.True(a.Newest); Assert.Empty(fleet.Coverage); Assert.DoesNotContain(fleet.Vessels, v => v.Id == ForeignVessel.Id);

        // With the approved list another person checks one test: that system passes, the other one is not confirmed yet.
        await OpenRule(client, host.Services, CompanyRulePolicy.CyberControls);
        CyberActor(host.Services, checker, CyberAll); await Token(client); await Accepted(client, $"{VesselPath(SeedVessel.Id)}/cyber-restore-tests/{seedTest.Id}/review", new CyberStateCommand(recorded.Version, "VERIFY", StepReason));
        overview = (await client.GetFromJsonAsync<CyberResilienceOverview>("/api/v1/cyber-resilience", Ct))!; Assert.NotNull(overview.Required);
        var seedRow = Assert.Single(overview.Items, i => i.VesselId == SeedVessel.Id); var secondRow = Assert.Single(overview.Items, i => i.VesselId == SecondVessel.Id);
        Assert.Equal((1, 0, 0), (seedRow.Passing, seedRow.Failed, seedRow.Overdue)); Assert.Equal(end.AddMonths(overview.Required!.PeriodMonths), seedRow.NextDueAt);
        Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1, 0), (secondRow.Status, secondRow.NotConfirmed, secondRow.Passing));
        fleet = (await client.GetFromJsonAsync<CyberFleetRestoreTestPage>("/api/v1/cyber-restore-tests?outcome=PASS", Ct))!;
        var passed = Assert.Single(fleet.Items); Assert.Equal((seedTest.Id, (bool?)true, overview.Required.RecoveryMinutes), (passed.Id, passed.Required, passed.TargetRecoveryMinutes));
        var paged = (await client.GetFromJsonAsync<CyberFleetRestoreTestPage>("/api/v1/cyber-restore-tests?sort=vessel&dir=asc&page=1&pageSize=1", Ct))!;
        Assert.Equal((1, 1), (paged.Items.Length, paged.PageSize)); Assert.True(paged.Total >= 2);
        var one = (await client.GetFromJsonAsync<CyberFleetRestoreTestPage>($"/api/v1/cyber-restore-tests?vessel={SecondVessel.Id}", Ct))!; Assert.All(one.Items, i => Assert.Equal(SecondVessel.Id, i.VesselId));

        // Foreign or unknown vessel: one generic 404; malformed values or unknown keys: 400.
        foreach (var path in new[] { "cyber-restore-tests", "cyber-resilience" }) {
            await AssertCode(await client.GetAsync($"/api/v1/{path}?vessel={ForeignVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
            await AssertCode(await client.GetAsync($"/api/v1/{path}?vessel={Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, "resource_not_found");
            await AssertCode(await client.GetAsync($"/api/v1/{path}?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.BadRequest, "invalid_query");
        }
        foreach (var query in new[] { "outcome=No", "state=DONE", "pageSize=0", "pageSize=501", "sort=summary", "dir=up", "page=-1" })
            await AssertCode(await client.GetAsync($"/api/v1/cyber-restore-tests?{query}", Ct), HttpStatusCode.BadRequest, "invalid_query");

        // A reader granted one vessel sees that vessel only.
        OnlySeedVessel(host.Services); await Token(client);
        overview = (await client.GetFromJsonAsync<CyberResilienceOverview>("/api/v1/cyber-resilience", Ct))!; Assert.Equal(SeedVessel.Id, Assert.Single(overview.Items).VesselId);
        fleet = (await client.GetFromJsonAsync<CyberFleetRestoreTestPage>("/api/v1/cyber-restore-tests", Ct))!; Assert.DoesNotContain(fleet.Items, i => i.Id == secondTest.Id);
        await AssertCode(await client.GetAsync($"/api/v1/cyber-restore-tests?vessel={SecondVessel.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        // Without the incident right the open case count is withheld, never zero; without the control right nothing is read.
        CyberActor(host.Services, checker, [.. CyberAll.Where(p => !p.StartsWith("cyber.incident.", StringComparison.Ordinal))]); await Token(client);
        overview = (await client.GetFromJsonAsync<CyberResilienceOverview>("/api/v1/cyber-resilience", Ct))!; Assert.Equal("WITHHELD", overview.IncidentsState); Assert.All(overview.Items, i => Assert.Null(i.OpenIncidents));
        CyberActor(host.Services, checker, ["cyber.asset.read"]); await Token(client);
        foreach (var path in new[] { "cyber-restore-tests", "cyber-resilience" }) await AssertCode(await client.GetAsync($"/api/v1/{path}", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }
}
