using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SCREENS-SAFETY-READONLY: menu rules that need no database. Synthetic actors only; the reads themselves are covered by SafetyScreenApiTests.
public sealed class SafetyScreenPolicyTests
{
    private static readonly string[] Work = ["safety-inbox", "safety-workspace", "safety-command", "dpa-bridge", "masters-command"];
    private static readonly string[] Fleet = ["safety-performance", "fleet-risk-clusters", "fleet-learning"];
    private static readonly string[] Status = ["fleet-control-tower", "safety-intelligence"];
    private static readonly string[] All = [.. Work, .. Fleet, .. Status, "emergency-readiness", "safety-barrier-health", "my-safety-impact", "management-of-change"];
    private static TrustedActor Actor(params string[] permissions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), ["directory.read", .. permissions], true, false, []) { RoleContext = Guid.NewGuid().ToString("D") };
    private static string[] Offered(TrustedActor actor) => [.. WorkspaceEndpoints.Destinations(actor).Select(d => d.Key).Intersect(All).Order(StringComparer.Ordinal)];
    private static string[] Sorted(params string[] keys) => [.. keys.Order(StringComparer.Ordinal)];

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY-READONLY")]
    public void Each_safety_screen_is_offered_only_with_the_read_permission_of_its_own_data()
    {
        Assert.Empty(Offered(Actor()));
        Assert.Equal(Sorted([.. Work, "safety-barrier-health", "my-safety-impact"]), Offered(Actor("hse.risk.read")));
        // A person who may only report sees the own records, never the fleet or the barriers.
        Assert.Equal(Sorted([.. Work, "my-safety-impact"]), Offered(Actor(SafetyEventPolicy.ReportPermission)));
        Assert.Equal(Sorted([.. Work, .. Fleet, "safety-barrier-health", "my-safety-impact"]), Offered(Actor(SafetyEventPolicy.ReadPermission)));
        Assert.Equal(Sorted(Status), Offered(Actor("regulatory.draft.read", "control.read", "evidence.read", "file.read", "applicability.read")));
        Assert.Equal(["emergency-readiness"], Offered(Actor("equipment.read")));
        Assert.Equal(Sorted([.. Work, "management-of-change"]), Offered(Actor(MocPolicy.ReadPermission)));
        // A right to write, review or approve a change opens nothing without the right to read it.
        Assert.Empty(Offered(Actor(MocPolicy.WritePermission, MocPolicy.ReviewPermission, MocPolicy.ApprovePermission)));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY-READONLY")]
    public void Only_the_vessel_screens_carry_the_vessel()
    {
        var actor = Actor(SafetyEventPolicy.ReadPermission, MocPolicy.ReadPermission, "equipment.read", "regulatory.draft.read", "control.read", "evidence.read", "file.read", "applicability.read"); var vessel = Guid.NewGuid();
        var items = WorkspaceLensPolicy.Available(actor, vessel, VesselKind.Ship).Where(i => All.Contains(i.Key)).ToDictionary(i => i.Key);
        Assert.Equal(All.Length, items.Count);
        foreach (var key in All)
            Assert.Equal(Fleet.Contains(key) || key is "fleet-control-tower" or "my-safety-impact" ? "/app/" + key : $"/app/{key}/{vessel}", items[key].Href);
        Assert.Equal("review", items["management-of-change"].Group);
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY-READONLY")]
    public void A_defect_review_counts_only_for_the_declaration_revision_it_reviewed()
    {
        var at = new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(("EFFECTIVE", (DateTimeOffset?)at), SafetyInsightEndpoints.DefectReview("EFFECTIVENESS", "EFFECTIVE", 3, 3, at));
        Assert.Equal(("UNKNOWN", (DateTimeOffset?)at), SafetyInsightEndpoints.DefectReview("EFFECTIVENESS", null, 3, 3, at));
        // The declaration was edited after the review, or a newer corrective action was recorded.
        Assert.Equal(("PENDING", (DateTimeOffset?)null), SafetyInsightEndpoints.DefectReview("EFFECTIVENESS", "EFFECTIVE", 3, 4, at));
        Assert.Equal(("PENDING", (DateTimeOffset?)null), SafetyInsightEndpoints.DefectReview("ACTION", null, 3, 3, at));
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY-READONLY")]
    public void One_unreadable_record_makes_the_whole_source_unknown_and_other_errors_still_surface()
    {
        static int Read(int value) => value switch { 0 => throw new System.Text.Json.JsonException(), 1 => throw new InvalidDataException(), 2 => throw new InvalidOperationException(), _ => value };
        Assert.Equal([3, 4], SafetyInsightEndpoints.Readable(() => new[] { 3, 4 }.Select(Read))!);
        Assert.Null(SafetyInsightEndpoints.Readable(() => new[] { 3, 0 }.Select(Read)));
        Assert.Null(SafetyInsightEndpoints.Readable(() => new[] { 3, 1 }.Select(Read)));
        Assert.Throws<InvalidOperationException>(() => SafetyInsightEndpoints.Readable(() => new[] { 2 }.Select(Read)));
    }
    // 50.01 Rev3 §14-15 (180, 191, 195). No database: the real host registration and the real policy.
    [Fact]
    [Trait("Requirement", "SCREENS-MOC")]
    public async Task The_product_registers_only_an_unknown_impact_and_a_finished_change_is_refused_with_it()
    {
        await using var host = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Test"));
        var source = Assert.IsType<UnavailableMocImpactSource>(Assert.Single(host.Services.GetServices<IMocImpactSource>()));
        Assert.Equal(typeof(UnavailableMocImpactSource), Assert.Single(typeof(Startup).Assembly.GetTypes(), t => t.IsClass && typeof(IMocImpactSource).IsAssignableFrom(t)));
        var vessel = Guid.NewGuid(); var start = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        var content = new MocContent("EQUIPMENT", "FICTIONAL pump change", "FICTIONAL description", "FICTIONAL justification", "Chief Engineer", [vessel], [], ["FICTIONAL-SRC-1"], start, start.AddDays(2), false, null,
            ["FICTIONAL-BASE-1"], ["FICTIONAL-TARGET-1"], Guid.NewGuid(), "FICTIONAL rollback", ["FICTIONAL flow test"], "FICTIONAL toolbox talk", []);
        await using var db = new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql("Host=127.0.0.1;Port=1;Database=unreachable").Options, Guid.NewGuid(), new ActorContext("user", "User", "request"));
        var impact = await source.StateAsync(db, new MocRecord { VesselId = vessel }, TestContext.Current.CancellationToken); Assert.Equal(MocImpact.Unknown, impact);
        var refused = MocPolicy.Submit(MocPolicy.Draft, MocPolicy.SubmitMissing(content, true, impact));
        Assert.Equal(((string?)null, "moc_incomplete"), (refused.ToState, refused.Failure)); Assert.Equal(["impact_snapshot"], refused.Missing);
    }

    // A code that the audit vocabulary does not know turns a refusal into a failure of the audit itself.
    [Fact]
    [Trait("Requirement", "SCREENS-MOC")]
    public void Every_refusal_of_a_change_command_is_a_known_audit_result()
    {
        string[] codes = ["invalid_request", "invalid_query", "invalid_state", "invalid_idempotency_key", "idempotency_key_reused", "csrf_invalid", "permission_denied", "resource_not_found", "version_conflict",
            "duplicate_code", "linked_resource_unavailable", "scope_incomplete", "separation_of_duties", "review_exists", "moc_incomplete", "moc_reviews_incomplete", "risk_assessment_changed",
            "service_unavailable", "command_outcome_withheld", "Attempted", "Success"];
        Assert.All(codes, code => Assert.True(SecurityEventCodes.Allows("MocCommand", code), code));
        Assert.All(new[] { "invalid_query", "permission_denied", "resource_not_found", "Success" }, code => Assert.True(SecurityEventCodes.Allows("MocRead", code), code));
    }
}
