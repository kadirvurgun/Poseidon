using System.Net;
using System.Net.Http.Json;
using Poseidon.Persistence;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-COMMAND (13.05 screens 5-14, 68, 126; 61.03 §14-27). Real host, antiforgery and owned PostgreSQL; synthetic
// memberships and FICTIONAL records only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private const string CommandPath = "/api/v1/command-dashboards/";
    private async Task<CommandDashboardDto> Command(HttpClient client, string screen, Guid? vessel = null)
    {
        using var response = await client.GetAsync(CommandPath + screen + (vessel == null ? "" : "?vesselId=" + vessel), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<CommandDashboardDto>(Ct))!;
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMMAND")]
    public async Task Command_screens_need_a_readable_list_and_the_menu_offers_only_those_screens()
    {
        await using var host = Host(); using var client = Client(host);
        string[] Offered(WorkspaceDto menu) => menu.Destinations.Select(d => d.Key).Where(k => CommandDashboards.Find(k) != null).ToArray();
        // The vessel profile and type screens open with the directory read; every other screen needs a module list.
        string[] directory = ["my-vessel", "vessel-type-hub", "tanker-workspace", "oil-tanker-workspace", "chemical-tanker-workspace", "gas-tanker-workspace", "bulk-workspace", "container-workspace", "special-ship-profile"];
        Assert.Equal(directory, Offered((await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!));
        foreach (var screen in CommandDashboards.Screens.Where(s => !directory.Contains(s.Id)))
            await AssertCode(await client.GetAsync(CommandPath + screen.Id, Ct), HttpStatusCode.Forbidden, "permission_denied");

        ReportingActor(host.Services, "regulatory.review.read");
        string[] withReview = ["auditor-dashboard", .. directory, "regulatory-ai-governance"];
        Assert.Equal(withReview, Offered((await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!));
        await AssertCode(await client.GetAsync(CommandPath + "master-dashboard", Ct), HttpStatusCode.Forbidden, "permission_denied");
        var auditor = await Command(client, "auditor-dashboard");
        // Lists the actor may not read are left out, not shown as empty.
        Assert.Equal(["regulatory_reviews"], auditor.Sections.Select(s => s.Key));
        Assert.Empty(auditor.Indicators); Assert.Empty(auditor.Queue);
        Assert.DoesNotContain(auditor.Links, l => l.Key is "industry-assurance" or "audit-ready");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMMAND")]
    public async Task Command_screens_refuse_unknown_screens_foreign_vessels_and_spoofed_queries()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, "certificate.read", SafetyEventPolicy.ReadPermission);
        var foreign = seed.Vessels.First(v => v.TenantId != SeedVessel.TenantId);
        foreach (var screen in new[] { "cyber-score", "Vessel-Dashboard", "executive-dashboard" })
            await AssertCode(await client.GetAsync(CommandPath + screen, Ct), HttpStatusCode.NotFound, "resource_not_found");
        await AssertCode(await client.GetAsync($"{CommandPath}vessel-dashboard?vesselId={foreign.Id}", Ct), HttpStatusCode.NotFound, "resource_not_found");
        foreach (var query in new[] { "vessel-dashboard?tenantId=" + foreign.TenantId, "vessel-dashboard?vesselId=x", "vessel-dashboard?vesselId=" + Guid.Empty,
            $"vessel-dashboard?vesselId={SeedVessel.Id}&vesselId={SeedVessel.Id}", $"crew-dashboard?vesselId={SeedVessel.Id}", $"admin-dashboard?vesselId={SeedVessel.Id}" })
            await AssertCode(await client.GetAsync(CommandPath + query, Ct), HttpStatusCode.BadRequest, "invalid_query");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMMAND")]
    public async Task Vessel_screen_asks_for_a_vessel_and_missing_sources_are_never_zero()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, "certificate.read", "certificate.write", SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission); await Token(client);
        var picker = await Command(client, "production-home");
        Assert.Null(picker.VesselId); Assert.NotEmpty(picker.Vessels); Assert.Null(picker.OpenTasks.Value);
        Assert.Empty(picker.Sections); Assert.Empty(picker.Indicators); Assert.Empty(picker.Queue); Assert.Empty(picker.Context);
        Assert.DoesNotContain(picker.Vessels, v => v.Id == seed.Vessels.First(x => x.TenantId != SeedVessel.TenantId).Id);

        var before = await Command(client, "production-home", SeedVessel.Id);
        var sections = before.Sections.ToDictionary(s => s.Key);
        Assert.Equal((CommandDashboards.NotCollected, (int?)null, "SOURCE_NOT_COLLECTED"), (sections["certificates"].State, sections["certificates"].Total, sections["certificates"].Reason));
        // The voyage record has its own read right; without it the section is left out instead of being shown as empty.
        Assert.DoesNotContain("voyage", sections.Keys);
        Assert.DoesNotContain("departure_decisions", sections.Keys);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await DatedCertificate(client, "FICTIONAL far", new(2020, 1, 1), today.AddDays(400));
        await DatedCertificate(client, "FICTIONAL undated", null, null);
        await DatedCertificate(client, "FICTIONAL expired", new(2020, 1, 1), new(2021, 1, 1));
        var after = await Command(client, "production-home", SeedVessel.Id);
        var certificates = after.Sections.Single(s => s.Key == "certificates");
        Assert.Equal((CommandDashboards.Available, (int?)2), (certificates.State, certificates.Total));
        // The undated certificate needs review and stays visible; it is not treated as valid.
        Assert.Equal(["EXPIRED", "REVIEW_REQUIRED"], certificates.Rows.Select(r => r.State).Order());
        Assert.Equal(new DateOnly(2021, 1, 1), after.Queue[0].DueDate);
        Assert.Equal(2, after.Queue.Length); Assert.All(after.Queue, r => Assert.Equal(SeedVessel.Id, r.VesselId));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMMAND")]
    public async Task Master_screen_of_the_assigned_tug_lists_a_proposal_for_a_job_owned_by_another_vessel()
    {
        var other = Guid.NewGuid();
        await using (var db = Db())
        {
            db.Vessels.Add(new() { TenantId = Tug.TenantId, Id = other, CompanyId = Tug.CompanyId, Code = "SYN-TUG-CMD", Name = "FICTIONAL assigned tug", Kind = VesselKind.Tug });
            await db.SaveChangesAsync(Ct);
        }
        using var host = ReadinessHost(false); using var client = Client(host); await Token(client);
        var job = await SubmittedJob(client);
        using var proposed = await Send(client, $"tug-assignments?vessel={Tug.Id}", Proposal(job) with { TugId = other });
        Assert.True(proposed.IsSuccessStatusCode, await proposed.Content.ReadAsStringAsync(Ct));

        var assigned = (await Command(client, "master-dashboard", other)).Sections.Single(s => s.Key == "tug_assignments_pending");
        var row = Assert.Single(assigned.Rows); Assert.Equal(other, row.VesselId); Assert.Equal((int?)1, assigned.Total);
        Assert.Equal($"/app/tug-assignment?vessel={Tug.Id}&job={job.Id}", row.Href);
        // The vessel that owns the job is not the assigned tug: its own master has nothing to acknowledge.
        Assert.Empty((await Command(client, "master-dashboard", Tug.Id)).Sections.Single(s => s.Key == "tug_assignments_pending").Rows);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-COMMAND")]
    public async Task Crew_screen_lists_own_reports_and_the_safety_team_screen_lists_submitted_ones()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission); await Token(client);
        var fields = NearMiss(DateTimeOffset.UtcNow.AddHours(-3));
        var open = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, fields)));
        var sent = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, fields)));
        await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{sent.Id}/submit"), new SafetyEventSubmitCommand(sent.Version, sent.Hash)));

        var crew = await Command(client, "crew-dashboard");
        Assert.Equal(open.Id, Assert.Single(crew.Sections.Single(s => s.Key == "own_reports").Rows).SourceId);
        // Accounts are not linked to crew persons: duty and training stay unknown instead of empty or fit.
        Assert.All(crew.Sections.Where(s => s.Key is "crew_duty" or "crew_training"), s => Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (s.State, s.Total)));
        // Reading events does not make the actor part of the safety team.
        await AssertCode(await client.GetAsync(CommandPath + "dpa-dashboard", Ct), HttpStatusCode.Forbidden, "permission_denied");

        ReportingActor(host.Services, SafetyEventPolicy.TriagePermission);
        var triage = (await Command(client, "dpa-dashboard", SeedVessel.Id)).Sections.Single(s => s.Key == "safety_events_triage");
        Assert.Equal(sent.Id, Assert.Single(triage.Rows).SourceId);
        Assert.Equal($"/app/safety-events?vessel={SeedVessel.Id}&event={sent.Id}", triage.Rows[0].Href);
    }
}
