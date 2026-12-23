using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// 13.05 "Teknik ve PMS" read projections. Real host and owned PostgreSQL; FICTIONAL content only.
// AUTHORED; execution DEFERRED to the bundle gate (no Docker in this package).
public sealed partial class DirectoryWorkspaceTests
{
    private string PmsPath(string route, Guid? vessel = null, string extra = "") => $"/api/v1/pms/{route}?vesselId={vessel ?? SeedVessel.Id}{extra}";
    private const string ReliabilityPeriod = "&periodFrom=2026-01-01T00:00:00Z&periodTo=2026-07-01T00:00:00Z";
    private void ScreenActor(IServiceProvider services, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>();
        // Keep the directory rights of the fixture; every module right this test names is exactly what it grants.
        string[] modules = ["equipment.", "maintenance.", "workorder.", "defect.", "operations.downtime.", "spare."];
        settings.Memberships[0] = settings.Memberships[0] with { Permissions = [.. settings.Memberships[0].Permissions.Where(p => !modules.Any(m => p.StartsWith(m, StringComparison.Ordinal))), .. permissions] };
    }

    [Fact]
    [Trait("Requirement", "DEV-054")]
    public async Task Maintenance_history_lists_only_independently_verified_work_without_actor_identities()
    {
        await using var host = Host(); using var c = Client(host);
        var engineer = Guid.NewGuid(); var verifier = Guid.NewGuid();
        var (order, released) = await ReleasedWorkOrder(c, host.Services, Guid.NewGuid(), ["WORK_DONE"]);
        ExecutionActor(host.Services, engineer, "Human", "workorder.execute"); await Token(c);
        var started = await ExecutionOk(await ExecutionTransition(c, released, "START"));
        var evidence = new WorkOrderEvidence([], [new(null, null, "2", "FICTIONAL gasket")], [], "FICTIONAL pump overhauled", "FICTIONAL wear");
        var saved = await ExecutionOk(await Send(c, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, started.Version, started.Revision, evidence), update: true));
        var submitted = await ExecutionOk(await ExecutionTransition(c, saved, "SUBMIT", saved.EvidenceHash));
        Assert.Empty((await c.GetFromJsonAsync<MaintenanceHistoryView>(PmsPath("maintenance-history"), Ct))!.Items);

        ExecutionActor(host.Services, verifier, "Human", "workorder.verify"); await Token(c);
        await ExecutionOk(await ExecutionTransition(c, submitted, "VERIFY", submitted.EvidenceHash));
        using var response = await c.GetAsync(PmsPath("maintenance-history"), Ct); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct); Assert.DoesNotContain(engineer.ToString(), body); Assert.DoesNotContain(verifier.ToString(), body);
        var view = (await response.Content.ReadFromJsonAsync<MaintenanceHistoryView>(Ct))!; var row = Assert.Single(view.Items);
        Assert.Equal(("AVAILABLE", order.Id, "VERIFIED", 1, "UNKNOWN"), (view.State, row.WorkOrderId, row.State, row.ExecutorCount, row.RepeatDefect));
        Assert.Equal("FICTIONAL pump overhauled", row.WorkDone); Assert.Equal("FICTIONAL gasket", Assert.Single(row.PartsUsed).Description);
        // No finish date was declared: the verification time never replaces it.
        Assert.Null(row.ActualFinish); Assert.NotNull(row.VerifiedAt); Assert.Null(row.AssetId);

        ScreenActor(host.Services, "equipment.read", "maintenance.read"); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(PmsPath("maintenance-history"), Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "DEV-056")]
    public async Task Asset_reliability_gates_each_source_by_its_own_permission_and_never_returns_zero_for_a_hidden_source()
    {
        await using var host = Host(); using var c = Client(host);
        ScreenActor(host.Services, "equipment.read"); await Token(c);
        var limited = (await c.GetFromJsonAsync<AssetReliabilityView>(PmsPath("asset-reliability"), Ct))!;
        Assert.Equal(("ACCESS_REQUIRED", "ACCESS_REQUIRED", "ACCESS_REQUIRED"), (limited.MaintenanceState, limited.HistoryState, limited.DefectState));
        Assert.NotEmpty(limited.Items); Assert.All(limited.Items, a => { Assert.Null(a.OpenDefects); Assert.Null(a.NextDue); Assert.Null(a.LastMaintenance); });
        Assert.Equal("ACCESS_REQUIRED", limited.ConditionState); Assert.All(limited.Items, a => { Assert.Null(a.Condition); Assert.Null(a.ReturnToService); Assert.Null(a.VerifiedBy); });
        ScreenActor(host.Services, "equipment.read", "maintenance.read", "workorder.read", "defect.read"); await Token(c);
        var full = (await c.GetFromJsonAsync<AssetReliabilityView>(PmsPath("asset-reliability"), Ct))!;
        Assert.Equal(("AVAILABLE", "AVAILABLE", "AVAILABLE"), (full.MaintenanceState, full.HistoryState, full.DefectState)); Assert.All(full.Items, a => Assert.NotNull(a.OpenDefects));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync(PmsPath("asset-reliability", Guid.NewGuid()), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(PmsPath("asset-reliability", extra: "&tenantId=" + Guid.NewGuid()), Ct)).StatusCode);
        ScreenActor(host.Services, "defect.read"); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(PmsPath("asset-reliability"), Ct)).StatusCode);
        await using var db = Db();
        Assert.True(await db.Set<SecurityEvent>().AnyAsync(e => e.Action == "AssetReliabilityRead" && e.Result == "Success" && e.ResourceId == SeedVessel.Id, Ct));
    }

    [Fact]
    [Trait("Requirement", "DEV-056")]
    public async Task Reliability_requires_an_explicit_period_and_discloses_unlinked_technical_downtime_instead_of_counting_it()
    {
        await using var host = Host(); using var c = Client(host);
        DowntimePermissions(host.Services); DefectPermissions(host.Services);
        var unlinked = DowntimeDraft() with { Fields = new() { ["downtime_type"] = new("Known", "Technical Failure"), ["start_at"] = new("Known", "2026-02-01T00:00:00Z"), ["end_at"] = new("Known", "2026-02-02T00:00:00Z") } };
        using (var saved = await DowntimeSend(c, unlinked)) Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var view = (await c.GetFromJsonAsync<ReliabilityAnalyticsView>(PmsPath("reliability", extra: ReliabilityPeriod), Ct))!;
        Assert.Equal(("AVAILABLE", ReliabilityPolicy.Algorithm, 1), (view.State, view.Algorithm, view.DowntimesWithoutDefect)); Assert.Empty(view.Items);
        foreach (var extra in new[] { "", "&periodFrom=2026-07-01T00:00:00Z&periodTo=2026-01-01T00:00:00Z", "&periodFrom=2026-01-01T00:00:00Z&periodTo=2999-01-01T00:00:00Z", "&periodFrom=2026-01-01&periodTo=2026-07-01" })
            Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync(PmsPath("reliability", extra: extra), Ct)).StatusCode);
        ScreenActor(host.Services, "equipment.read", "defect.read"); await Token(c);
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(PmsPath("reliability", extra: ReliabilityPeriod), Ct)).StatusCode);
    }
}
