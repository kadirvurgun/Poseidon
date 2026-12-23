using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-REPORTS (13.05 screen 4; 55.01 paragraph:543-562, 990, 997, 1184-1185). Real host, antiforgery and owned
// PostgreSQL; synthetic memberships and FICTIONAL records only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string ReportsPath = "/api/v1/reporting/standard-reports";
    private static void ReportingActor(IServiceProvider services, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { ActorKind = "Human", Permissions = [.. m.Permissions, .. permissions] };
    }
    private async Task<ExecutiveDashboardDto> ExecutiveDashboard(HttpClient client, Guid? vessel = null)
    {
        using var response = await client.GetAsync("/api/v1/executive-dashboard" + (vessel == null ? "" : "?vesselId=" + vessel), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<ExecutiveDashboardDto>(Ct))!;
    }
    private async Task<CertificateDto> DatedCertificate(HttpClient client, string name, DateOnly? issue, DateOnly? expiry)
    {
        using var response = await Send(client, CertificatePath(), new CertificateSaveCommand(Guid.NewGuid(), 0,
            new(new(new(Issuer: "FICTIONAL issuer", IssueDate: issue, ExpiryDate: expiry)), DocumentName: name), "INITIAL_AUTHORING"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CertificateDto>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REPORTS")]
    public async Task Executive_dashboard_counts_owning_records_and_never_turns_missing_data_into_zero()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, "certificate.read", "certificate.write", SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission);
        await Token(client);

        var before = await ExecutiveDashboard(client, SeedVessel.Id);
        Assert.Equal([SeedVessel.Id], before.Vessels.Select(v => v.Id));
        // Only metrics whose module the actor may read; defects, work orders, spares and tug jobs are omitted.
        Assert.Equal([MetricRegistry.CertificatesExpired, MetricRegistry.CertificatesDue30, MetricRegistry.SafetyEventsOpen, MetricRegistry.SafetyActionsOverdue],
            before.Indicators.Select(i => i.Metric.MetricId));
        Assert.All(before.Indicators, i => {
            Assert.Equal((MetricStates.Unknown, (string?)null), (i.Metric.State, i.Metric.Value));
            Assert.Contains("SOURCE_NOT_COLLECTED", i.Metric.Reasons);
            Assert.Null(Assert.Single(i.ByVessel).Value);
        });

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await DatedCertificate(client, "FICTIONAL expired", new(2020, 1, 1), new(2021, 1, 1));
        await DatedCertificate(client, "FICTIONAL due", new(2020, 1, 1), today.AddDays(10));
        await DatedCertificate(client, "FICTIONAL undated", null, null);
        var fields = NearMiss(DateTimeOffset.UtcNow.AddHours(-3));
        await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, fields)));
        var draft = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, fields)));
        await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));

        var after = (await ExecutiveDashboard(client, SeedVessel.Id)).Indicators.ToDictionary(i => i.Metric.MetricId, i => i.Metric);
        // The undated certificate stays an unknown value: the counts are lower bounds, not complete totals.
        foreach (var id in new[] { MetricRegistry.CertificatesExpired, MetricRegistry.CertificatesDue30 })
        {
            Assert.Equal(("1", MetricQualities.Partial, 1), (after[id].Value, after[id].Quality, after[id].UnknownCount));
            Assert.Contains("UNKNOWN_SOURCE_VALUES", after[id].Reasons);
        }
        // The other draft belongs to its reporter and is not counted.
        Assert.Equal(("1", MetricQualities.Complete), (after[MetricRegistry.SafetyEventsOpen].Value, after[MetricRegistry.SafetyEventsOpen].Quality));
        Assert.Equal("0", after[MetricRegistry.SafetyActionsOverdue].Value);
        // Dashboard and scalar endpoint share one reader.
        Assert.Equal("1", (await Metric(client, MetricRegistry.CertificatesExpired, SeedVessel.Id)).Value);

        var fleet = await ExecutiveDashboard(client);
        Assert.DoesNotContain(fleet.Vessels, v => seed.Vessels.Any(s => s.Id == v.Id && s.TenantId != SeedVessel.TenantId));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REPORTS")]
    public async Task Executive_dashboard_refuses_foreign_scope_spoofed_queries_and_actors_without_an_operational_metric()
    {
        await using var host = Host(); using var client = Client(host);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        await AssertCode(await client.GetAsync("/api/v1/executive-dashboard", Ct), HttpStatusCode.Forbidden, "permission_denied");
        var menu = (await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!;
        Assert.DoesNotContain(menu.Destinations, d => d.Key is "executive-dashboard" or "analytics-reports" or "metric-catalog");
        ReportingActor(host.Services, "certificate.read");
        menu = (await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!;
        Assert.Equal(3, menu.Destinations.Count(d => d.Key is "executive-dashboard" or "analytics-reports" or "metric-catalog"));
        await AssertCode(await client.GetAsync("/api/v1/executive-dashboard?vesselId=" + foreign.Id, Ct), HttpStatusCode.NotFound, "resource_not_found");
        foreach (var query in new[] { "?tenantId=" + foreign.TenantId, "?vesselId=x", "?vesselId=" + Guid.Empty, $"?vesselId={SeedVessel.Id}&vesselId={SeedVessel.Id}" })
            await AssertCode(await client.GetAsync("/api/v1/executive-dashboard" + query, Ct), HttpStatusCode.BadRequest, "invalid_query");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REPORTS")]
    public async Task Standard_reports_filter_scope_keep_unknown_rows_and_export_the_same_rows_only_with_the_export_right()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, "certificate.read", "certificate.write"); await Token(client);
        var library = (await client.GetFromJsonAsync<StandardReportListDto>(ReportsPath, Ct))!;
        Assert.False(library.CanExport);
        Assert.DoesNotContain(library.Items, r => r.Id == StandardReports.SafetyActions); // No hse.safety_event.read.
        Assert.DoesNotContain(library.Vessels, v => seed.Vessels.Any(s => s.Id == v.Id && s.TenantId != SeedVessel.TenantId));
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-05", Ct), HttpStatusCode.Forbidden, "permission_denied");
        // NP-10: STD-04 reads the PMS module (no maintenance right here); STD-03 still has no owning dataset.
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-04", Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-03", Ct), HttpStatusCode.Conflict, "report_dataset_not_active");
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-99", Ct), HttpStatusCode.NotFound, "resource_not_found");

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await DatedCertificate(client, "=FICTIONAL formula", new(2020, 1, 1), today.AddDays(10));
        await DatedCertificate(client, "FICTIONAL far", new(2020, 1, 1), today.AddDays(400));
        await DatedCertificate(client, "FICTIONAL undated", null, null);
        var period = $"?vesselId={SeedVessel.Id}&from={StandardReports.Date(today)}&to={StandardReports.Date(today.AddDays(30))}";
        var result = (await client.GetFromJsonAsync<StandardReportResultDto>($"{ReportsPath}/STD-02{period}", Ct))!;
        Assert.Equal(["=FICTIONAL formula", "FICTIONAL undated"], result.Rows.Select(r => r.Cells[2]!)); // Dated first; the undated one is never dropped.
        var undated = result.Rows[1].Cells;
        Assert.Null(undated[5]); Assert.Equal(("REVIEW_REQUIRED", "NOT_RECORDED"), (undated[6], undated[7]));
        Assert.Equal((2, 1, 1, 0), (result.Total, result.Coverage.Vessels, result.Coverage.Read, result.Coverage.NotCollected));
        foreach (var query in new[] { "?from=2026-13-01", "?from=2026-02-01&to=2026-01-01", "?offset=-1", "?tenantId=" + seed.Tenants[1].Id })
            await AssertCode(await client.GetAsync($"{ReportsPath}/STD-02{query}", Ct), HttpStatusCode.BadRequest, "invalid_query");
        // The inventory has no period and records no administrative state.
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-01?from=2026-01-01", Ct), HttpStatusCode.BadRequest, "invalid_query");
        var fleet = (await client.GetFromJsonAsync<StandardReportResultDto>($"{ReportsPath}/STD-01?vesselId={SeedVessel.Id}", Ct))!;
        Assert.Equal(SeedVessel.Code, Assert.Single(fleet.Rows).Cells[0]); Assert.Null(fleet.Rows[0].Cells[^1]);
        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-01?vesselId={seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId).Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");

        await AssertCode(await client.GetAsync($"{ReportsPath}/STD-02/export{period}", Ct), HttpStatusCode.Forbidden, "permission_denied");
        ReportingActor(host.Services, StandardReports.ExportPermission);
        using var export = await client.GetAsync($"{ReportsPath}/STD-02/export{period}", Ct);
        Assert.Equal(HttpStatusCode.OK, export.StatusCode); Assert.Equal("text/csv", export.Content.Headers.ContentType?.MediaType);
        var lines = (await export.Content.ReadAsStringAsync(Ct)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Contains("\"'=FICTIONAL formula\"", lines[1]); Assert.Contains("\"UNKNOWN\"", lines[2]);
    }
}
