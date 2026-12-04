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
    private static readonly string[] All = [.. Work, .. Fleet, .. Status, "emergency-readiness", "safety-barrier-health", "my-safety-impact"];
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
    }

    [Fact]
    [Trait("Requirement", "SCREENS-SAFETY-READONLY")]
    public void Only_the_vessel_screens_carry_the_vessel_and_change_management_is_not_part_of_this_version()
    {
        var actor = Actor(SafetyEventPolicy.ReadPermission, "equipment.read", "regulatory.draft.read", "control.read", "evidence.read", "file.read", "applicability.read"); var vessel = Guid.NewGuid();
        var items = WorkspaceLensPolicy.Available(actor, vessel, VesselKind.Ship).Where(i => All.Contains(i.Key)).ToDictionary(i => i.Key);
        Assert.Equal(All.Length, items.Count);
        foreach (var key in All)
            Assert.Equal(Fleet.Contains(key) || key is "fleet-control-tower" or "my-safety-impact" ? "/app/" + key : $"/app/{key}/{vessel}", items[key].Href);
        Assert.DoesNotContain(WorkspaceEndpoints.Destinations(actor), d => d.Key == "management-of-change");
        Assert.DoesNotContain(WorkspaceDestinationLabels.Labels.Keys, k => k == "management-of-change");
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
}
