using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-REMAINING-A (13.05 rows 64, 100, 148, 181, 182). Menu and channel rules without a database.
public sealed class RemainingScreensPolicyTests
{
    private static readonly Guid Vessel = Guid.Parse("30000000-0000-0000-0000-000000000001");
    private static TrustedActor Actor(params string[] extra) => new(Guid.NewGuid(), Guid.Parse("10000000-0000-0000-0000-000000000001"), ["directory.read", .. extra], true, false, []);
    private static string? Href(TrustedActor actor, string key, VesselKind kind = VesselKind.Ship) => WorkspaceLensPolicy.Available(actor, Vessel, kind).SingleOrDefault(i => i.Key == key)?.Href;

    [Fact]
    public void New_menu_items_need_the_permission_of_their_records()
    {
        string[] keys = ["crew-competence", "confidential-reporting", "qr-asset-scan", "mobile-task-center", "seafarer-welfare"];
        Assert.DoesNotContain(WorkspaceEndpoints.Destinations(Actor()), d => keys.Contains(d.Key));
        Assert.Contains(WorkspaceEndpoints.Destinations(Actor("equipment.read")), d => d.Key == "qr-asset-scan" && d.Href == "/app/qr-asset-scan");
        Assert.Equal($"/app/qr-asset-scan/{Vessel}", Href(Actor("equipment.read"), "qr-asset-scan"));
        // Reading safety events does not open the reporting channel; reporting does.
        Assert.Null(Href(Actor(SafetyEventPolicy.ReadPermission), "confidential-reporting"));
        Assert.Equal("/app/confidential-reporting", Href(Actor(SafetyEventPolicy.ReportPermission), "confidential-reporting"));
        // The overview and the requirement matrix are two menu items with their own addresses.
        var crew = Actor("crew.read", "crew.competence.read");
        Assert.Equal($"/app/crew-competence/{Vessel}", Href(crew, "crew-competence")); Assert.Equal($"/app/training-position-matrix/{Vessel}", Href(crew, "training-position-matrix"));
        Assert.Null(Href(Actor("crew.read"), "crew-competence"));
    }

    [Fact]
    public void Confidential_channel_states_only_facts_about_the_channel()
    {
        var open = ConfidentialReportingChannelDto.For(Vessel, true); var closed = ConfidentialReportingChannelDto.For(Vessel, false);
        Assert.Equal(["CONFIDENTIAL"], open.SupportedIdentityModes); Assert.Equal(["AUTHENTICATED_PROTECTED"], open.SubmitRouteKeys);
        Assert.All(new[] { open, closed }, c => Assert.Equal(("UNAVAILABLE", "NOT_CONFIGURED", "NOT_CONFIGURED"), (c.AnonymousChannel, c.PrivacyNotice, c.Procedure)));
        Assert.Equal("UNAVAILABLE", closed.State); Assert.Empty(closed.SupportedIdentityModes); Assert.Empty(closed.SubmitRouteKeys); Assert.Empty(closed.ContactPreferences);
        var rule = CompanyRuleEndpoints.Ref(new CompanyRule { Id = Guid.NewGuid(), Kind = CompanyRulePolicy.Reporting, Revision = 2, State = CompanyRulePolicy.Approved, ApprovedAt = DateTimeOffset.UnixEpoch,
            ContentJson = JsonSerializer.Serialize(Poseidon.Persistence.Seeding.CompanyRuleFixtures.Example(CompanyRulePolicy.Reporting), JsonSerializerOptions.Web) })!;
        var named = ConfidentialReportingChannelDto.For(Vessel, true, rule); Assert.Equal(("UNAVAILABLE", "AVAILABLE", "AVAILABLE", 2L), (named.AnonymousChannel, named.PrivacyNotice, named.Procedure, named.Rule!.Revision));
        Assert.Equal(10, typeof(ConfidentialReportingChannelDto).GetProperties().Length);
    }
}

// Real host and owned PostgreSQL; synthetic memberships and FICTIONAL records only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-A")]
    public async Task Confidential_channel_needs_the_report_permission_and_stays_the_same_after_a_confidential_report()
    {
        await using var host = Host(); using var client = Client(host); var path = "/api/v1/confidential-reporting?vesselId=" + SeedVessel.Id;
        await AssertCode(await client.GetAsync(path, Ct), HttpStatusCode.Forbidden, "permission_denied");
        ReportingActor(host.Services, SafetyEventPolicy.ReportPermission); await Token(client);
        await AssertCode(await client.GetAsync("/api/v1/confidential-reporting", Ct), HttpStatusCode.BadRequest, "invalid_query");
        await AssertCode(await client.GetAsync(path + "&event=" + Guid.NewGuid(), Ct), HttpStatusCode.BadRequest, "invalid_query");
        await AssertCode(await client.GetAsync("/api/v1/confidential-reporting?vesselId=" + Guid.NewGuid(), Ct), HttpStatusCode.NotFound, "resource_not_found");
        using var response = await client.GetAsync(path, Ct); Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var before = await response.Content.ReadAsStringAsync(Ct);
        Assert.Equal(("AVAILABLE", "NOT_CONFIGURED"), (JsonSerializer.Deserialize<ConfidentialReportingChannelDto>(before, JsonSerializerOptions.Web)!.State, JsonSerializer.Deserialize<ConfidentialReportingChannelDto>(before, JsonSerializerOptions.Web)!.Procedure));
        var draft = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Confidential, NearMiss(DateTimeOffset.UtcNow.AddHours(-1)), "IN_APP_FOLLOW_UP")));
        await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
        Assert.Equal(before, await client.GetStringAsync(path, Ct));
        // Opening the channel is audited like any other safety event read: the audit list does not show who looked for confidentiality.
        await using var db = Db(); Assert.DoesNotContain(await db.Set<SecurityEvent>().Select(e => e.Action).Distinct().ToArrayAsync(Ct), a => a.Contains("Confidential", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-A")]
    public async Task Welfare_screen_shows_dates_and_record_states_without_a_person()
    {
        await using var host = Host(crewRead: true, crewWrite: true); using var client = Client(host); CrewPlanningActor(host.Services, actorId, "crew.work_rest.write"); await Token(client);
        // The seeded person shares its id with the vessel, so a person with an id of their own shows whether the screen names people.
        Guid person = Guid.NewGuid(), duty = Guid.NewGuid();
        await using (var arrange = Db())
        {
            arrange.Persons.Add(new() { TenantId = SeedVessel.TenantId, Id = person, Provenance = "SyntheticUnverified" }); await arrange.SaveChangesAsync(Ct);
            var other = new CrewAssignment { TenantId = SeedVessel.TenantId, Id = duty, VesselId = SeedVessel.Id, PersonId = person, PositionId = SeedVessel.Id, Provenance = "SyntheticUnverified" };
            arrange.CrewAssignments.Add(other); arrange.CrewAssignmentRevisions.Add(other.Snapshot(DateTimeOffset.UtcNow)); await arrange.SaveChangesAsync(Ct);
        }
        // Duty records need their own permission; without it the list is left out.
        var terms = await Command(client, "seafarer-welfare", SeedVessel.Id);
        Assert.Contains("crew_terms", terms.Sections.Select(s => s.Key)); Assert.DoesNotContain("rest_records", terms.Sections.Select(s => s.Key));
        CrewPlanningActor(host.Services, actorId, "crew.work_rest.read", "crew.work_rest.write");
        var end = new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero); var start = end.AddDays(-1);
        var ledger = new DutyLedgerCommand(Guid.NewGuid(), null, duty, start, end, [new(start, end, "REST")], "FICTIONAL-SHEET");
        await Accepted(client, CrewBase + "/work-rest/ledgers", ledger);

        var screen = await Command(client, "seafarer-welfare", SeedVessel.Id);
        var row = Assert.Single(PlatformSection(screen, "rest_records").Rows, r => r.SourceId == ledger.Id);
        Assert.Equal(("DRAFT", $"/app/watchkeeping/{SeedVessel.Id}", (string?)null), (row.State, row.Href, row.Title));
        var assignment = Assert.Single(PlatformSection(screen, "crew_terms").Rows, r => r.SourceId == duty);
        Assert.Equal((CommandDashboards.Declared, $"/app/crew-roster/{SeedVessel.Id}"), (assignment.State, assignment.Href));
        Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (PlatformSection(screen, "onboard_complaints").State, PlatformSection(screen, "onboard_complaints").Total));
        // Welfare and DMLC records need the welfare read right; without it those lists are left out.
        Assert.All(new[] { "employment_agreements", "wage_repatriation", "welfare_inspections", "medical_access", "dmlc_records" }, key => Assert.DoesNotContain(key, screen.Sections.Select(s => s.Key)));
        Assert.DoesNotContain(person.ToString(), JsonSerializer.Serialize(screen), StringComparison.OrdinalIgnoreCase);
        Assert.Empty(screen.Queue);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-REMAINING-A")]
    public async Task Mobile_task_screen_queues_only_own_work_and_takes_no_vessel()
    {
        await using var host = Host(); using var client = Client(host);
        await AssertCode(await client.GetAsync(CommandPath + "mobile-task-center", Ct), HttpStatusCode.Forbidden, "permission_denied");
        ReportingActor(host.Services, SafetyEventPolicy.ReportPermission); await Token(client);
        await AssertCode(await client.GetAsync($"{CommandPath}mobile-task-center?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.BadRequest, "invalid_query");
        var draft = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, NearMiss(DateTimeOffset.UtcNow.AddHours(-1)))));
        var screen = await Command(client, "mobile-task-center");
        Assert.Equal(draft.Id, Assert.Single(PlatformSection(screen, "own_reports").Rows).SourceId); Assert.Contains(screen.Queue, r => r.SourceId == draft.Id);
        Assert.All(screen.Queue, r => Assert.Equal("OWN", CommandDashboards.Section(r.Section).Group));
        Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (PlatformSection(screen, "assigned_work_orders").State, PlatformSection(screen, "assigned_work_orders").Total));
    }
}
