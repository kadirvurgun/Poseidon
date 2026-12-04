using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-READONLY-B (13.05 screens 26, 42, 54, 64, 65, 96, 122, 137, 166). Real host and owned PostgreSQL; synthetic
// memberships and FICTIONAL records only. AUTHORED; execution DEFERRED (no local Docker).
public sealed partial class DirectoryWorkspaceTests
{
    private static CommandSectionDto PlatformSection(CommandDashboardDto dto, string key) => dto.Sections.Single(s => s.Key == key);

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public async Task Pilot_and_go_live_screens_need_their_own_permission_and_never_turn_a_missing_record_into_zero()
    {
        await using var host = Host(); using var client = Client(host); await Token(client);
        foreach (var screen in new[] { "pilot-mode", "production-readiness", "controlled-knowledge", "integration-hub", "decision-center", "mobile-operations", "management-review", "cyber-incident" })
            await AssertCode(await client.GetAsync(CommandPath + screen, Ct), HttpStatusCode.Forbidden, "permission_denied");
        await AssertCode(await client.GetAsync($"{CommandPath}evidence-quality?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.Forbidden, "permission_denied");

        ReportingActor(host.Services, "pilot.program.read", "pilot.program.manage", "uat.read", "pilot.gate.read");
        var menu = (await client.GetFromJsonAsync<WorkspaceDto>("/api/v1/workspace", Ct))!.Destinations.Select(d => d.Key).ToArray();
        Assert.Contains("pilot-mode", menu); Assert.Contains("production-readiness", menu); Assert.DoesNotContain("decision-center", menu);
        // Company screens take no vessel.
        await AssertCode(await client.GetAsync($"{CommandPath}pilot-mode?vesselId={SeedVessel.Id}", Ct), HttpStatusCode.BadRequest, "invalid_query");

        Assert.All((await Command(client, "pilot-mode")).Sections, s => Assert.Equal((CommandDashboards.NotCollected, (int?)null), (s.State, s.Total)));
        var check = await Command(client, "production-readiness");
        Assert.All(check.Sections.Where(s => s.Key is "uat_findings_open" or "uat_runs_submitted" or "support_items_open" or "pilot_gate_decisions"),
            s => Assert.Equal((CommandDashboards.NotCollected, (int?)null), (s.State, s.Total)));
        Assert.Equal(CommandDashboards.NotConfigured, PlatformSection(check, "release_records").State);
        // The notification service needs the system health permission, so its list is left out.
        Assert.DoesNotContain("notification_dispatch", check.Sections.Select(s => s.Key));

        var program = await PilotOk<PilotProgramDto>(await Send(client, "pilot-programs", new PilotProgramCreateCommand("FICTIONAL overview pilot", SeedVessel.Id, null, new DateOnly(2026, 12, 1), "UTC")));
        var overview = await Command(client, "pilot-mode");
        var row = Assert.Single(PlatformSection(overview, "pilot_programs").Rows);
        Assert.Equal((program.Id, "FICTIONAL overview pilot", $"/app/pilot-program/{program.Id}", (Guid?)null), (row.SourceId, row.Title, row.Href, row.VesselId));
        // A program without an issue has zero open issues; a program without a decision has no decision record.
        Assert.Equal((int?)0, PlatformSection(overview, "pilot_issues_open").Total);
        Assert.Equal(CommandDashboards.NotCollected, PlatformSection(overview, "pilot_decisions").State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public async Task Support_list_counts_only_marked_items_and_stays_a_lower_bound_while_an_item_has_no_mark()
    {
        await using var host = Host(); using var client = Client(host); ReportingActor(host.Services, "pilot.gate.read");
        PilotSupportCheck Mark(string item, string state) => new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), Item = item, Sequence = 1, State = state, Note = "FICTIONAL support mark for a test",
            EvidenceReference = state == PilotGatePolicy.SupportReady ? "FICTIONAL-EVIDENCE" : null, ActorId = actorId, RecordedAt = DateTimeOffset.UtcNow };
        await using (var db = Db())
        {
            db.PilotSupportChecks.AddRange(Mark("SUPPORT_CONTACTS", PilotGatePolicy.SupportReady), Mark("ROLLBACK_OWNER", PilotGatePolicy.SupportNotReady));
            await db.SaveChangesAsync(Ct);
        }
        var section = PlatformSection(await Command(client, "production-readiness"), "support_items_open");
        Assert.Equal(((int?)1, true), (section.Total, section.Partial));
        Assert.Equal(("ROLLBACK_OWNER", PilotGatePolicy.SupportNotReady), (Assert.Single(section.Rows).Reference, section.Rows[0].State));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public async Task Cyber_screen_lists_only_cyber_events_and_hides_the_cases_without_their_own_permission()
    {
        await using var host = Host(); using var client = Client(host);
        ReportingActor(host.Services, SafetyEventPolicy.ReadPermission, SafetyEventPolicy.ReportPermission); await Token(client);
        var fields = NearMiss(DateTimeOffset.UtcNow.AddHours(-3));
        async Task<SafetyEventDto> Submitted(SafetyEventDraftFields content)
        {
            var draft = await RiskOk<SafetyEventDto>(await Send(client, SafetyPath(), new SafetyEventCreateCommand(Guid.NewGuid(), SafetyEventPolicy.Named, content)));
            return await RiskOk<SafetyEventDto>(await Send(client, SafetyPath($"/{draft.Id}/submit"), new SafetyEventSubmitCommand(draft.Version, draft.Hash)));
        }
        await Submitted(fields);
        var before = PlatformSection(await Command(client, "cyber-incident", SeedVessel.Id), "cyber_events");
        Assert.Equal((CommandDashboards.Available, (int?)0), (before.State, before.Total));
        var cyber = await Submitted(fields with { Category = "CYBER" });

        var screen = await Command(client, "cyber-incident", SeedVessel.Id);
        Assert.Equal(cyber.Id, Assert.Single(PlatformSection(screen, "cyber_events").Rows).SourceId);
        // SCREENS-CYBER: the case exists as a record now and needs its own read right.
        Assert.DoesNotContain(screen.Sections, s => s.Key == "cyber_case");
        // Reading events does not open the review preparation screen of the safety team.
        await AssertCode(await client.GetAsync(CommandPath + "management-review", Ct), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public async Task Mobile_screen_shows_only_own_valid_offline_permissions_without_a_device_or_a_key()
    {
        await using var host = Host(); using var client = Client(host); ReportingActor(host.Services, "certificate.read", SafetyEventPolicy.ReportPermission);
        var empty = await Command(client, "mobile-operations");
        Assert.All(empty.Sections, s => Assert.Null(s.Total));

        var now = DateTimeOffset.UtcNow;
        SafetyEventOfflineEnrollment Permission(Guid actor, DateTimeOffset expires, DateTimeOffset? revoked = null) => new() { TenantId = SeedVessel.TenantId, Id = Guid.NewGuid(), ActorId = actor, VesselId = SeedVessel.Id,
            DeviceId = Guid.NewGuid(), KeyId = Guid.NewGuid(), Challenge = "FICTIONAL-CHALLENGE", PublicKey = "FICTIONAL-KEY", PolicyVersion = "FICTIONAL-1", PolicyDigest = new('a', 64), AuthorityDigest = new('b', 64),
            SourceVersion = "FICTIONAL-SOURCE", CreatedAt = now.AddDays(-3), ExpiresAt = expires, RetainUntil = expires.AddDays(1), RevokedAt = revoked };
        var own = Permission(actorId, now.AddDays(2));
        await using (var db = Db())
        {
            db.SafetyEventOfflineEnrollments.AddRange(own, Permission(Guid.NewGuid(), now.AddDays(2)), Permission(actorId, now.AddDays(-1)), Permission(actorId, now.AddDays(2), now));
            await db.SaveChangesAsync(Ct);
        }
        var screen = await Command(client, "mobile-operations");
        var row = Assert.Single(PlatformSection(screen, "offline_permissions").Rows);
        Assert.Equal((own.Id, "safetyEvent", CommandDashboards.NotExpired), (row.SourceId, row.Title, row.State));
        Assert.Equal(CommandDashboards.NotConfigured, PlatformSection(screen, "device_queue").State);
        var body = JsonSerializer.Serialize(screen);
        Assert.DoesNotContain(own.DeviceId.ToString(), body, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain(own.KeyId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FICTIONAL-KEY", body, StringComparison.Ordinal); Assert.DoesNotContain("FICTIONAL-CHALLENGE", body, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public async Task Knowledge_screen_hides_security_plan_documents_without_their_permission()
    {
        await using var host = Host(); using var client = Client(host); ReportingActor(host.Services, "file.read");
        // The database accepts a document only together with its custody event, so it is written by its owner.
        async Task Document(string code, bool isps)
        {
            await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), SeedVessel.TenantId, new(actorId.ToString(), "User", "inspection"));
            ControlledDocumentChain.Create(db, actorId, SeedVessel.Id, code, "FICTIONAL " + code, isps ? "RESTRICTED" : "INTERNAL").IspsRestricted = isps;
            await db.SaveChangesAsync(Ct);
        }
        await Document("SYN-PLAN", true);
        // The hidden document is not counted either: the list says that nothing is recorded for this reader.
        var hidden = PlatformSection(await Command(client, "controlled-knowledge", SeedVessel.Id), "documents_effective");
        Assert.Equal((CommandDashboards.NotCollected, (int?)null), (hidden.State, hidden.Total));
        await Document("SYN-OPEN", false);
        var screen = await Command(client, "controlled-knowledge", SeedVessel.Id);
        // A document without a published revision is not an effective document.
        Assert.Equal((CommandDashboards.Available, (int?)0), (PlatformSection(screen, "documents_effective").State, PlatformSection(screen, "documents_effective").Total));
        Assert.DoesNotContain("SYN-PLAN", JsonSerializer.Serialize(screen), StringComparison.Ordinal);
        Assert.Equal(CommandDashboards.NotConfigured, PlatformSection(screen, "knowledge_review").State);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-READONLY-B")]
    public async Task Decision_screen_lists_only_readable_decisions_and_keeps_recorded_ones_out_of_the_queue()
    {
        await using var host = Host(); using var client = Client(host); ReportingActor(host.Services, "hse.risk.read");
        var screen = await Command(client, "decision-center", SeedVessel.Id);
        Assert.Equal(["risk_reviews", "risk_decisions", "workflow_tasks", "ai_suggestions"], screen.Sections.Select(s => s.Key));
        Assert.All(screen.Sections.Where(s => s.Key is "workflow_tasks" or "ai_suggestions"), s => Assert.Equal((CommandDashboards.NotConfigured, (int?)null), (s.State, s.Total)));
        Assert.DoesNotContain(screen.Queue, r => CommandDashboards.Section(r.Section).Kind == CommandDashboards.Record);
        // Nothing was read: the number of waiting decisions is unknown, not zero.
        Assert.Null(screen.OpenTasks.Value);
    }
}
