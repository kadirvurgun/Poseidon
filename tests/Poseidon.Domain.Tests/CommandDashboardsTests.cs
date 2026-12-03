using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-COMMAND: 13.05 screens 5-14, 68 and 126; 61.03 §14-27. AUTHORED; execution DEFERRED.
public sealed class CommandDashboardsTests
{
    private static CommandRow Row(string section, DateOnly? due = null, DateTimeOffset? at = null, string? severity = null) =>
        new(section, "FictionalRow", Guid.NewGuid(), null, null, null, "OPEN", severity, due, at, [], null);

    [Fact]
    public void Registry_names_only_known_sections_metrics_and_screens()
    {
        Assert.Equal(12, CommandDashboards.Screens.Select(s => s.Id).Distinct().Count());
        Assert.Equal(CommandDashboards.Sections.Length, CommandDashboards.Sections.Select(s => s.Key).Distinct().Count());
        Assert.All(CommandDashboards.Screens, screen => {
            Assert.Equal(screen.Sections.Length, screen.Sections.Distinct().Count());
            Assert.All(screen.Sections, key => CommandDashboards.Section(key));
            // A screen opens only through a real, shown list; a source that does not exist never opens one.
            Assert.All(screen.Anchors, key => { Assert.Contains(key, screen.Sections); Assert.True(CommandDashboards.Section(key).Configured); });
            Assert.All(screen.Metrics, id => Assert.Contains(id, MetricRegistry.Operational));
        });
        // No cyber assessment record exists in the product, so no cyber screen is offered.
        Assert.Null(CommandDashboards.Find("cyber-readiness-dashboard"));
        Assert.Null(CommandDashboards.Find("Master-Dashboard"));
        Assert.Null(CommandDashboards.Find(null));
    }

    [Fact]
    public void Role_screens_differ_by_their_work_lists_and_the_crew_screen_holds_own_records_only()
    {
        Assert.Equal(CommandDashboards.Screens.Length, CommandDashboards.Screens.Select(s => string.Join(',', s.Sections.Order())).Distinct().Count());
        Assert.All(CommandDashboards.Find("crew-dashboard")!.Sections, key => Assert.Equal("OWN", CommandDashboards.Section(key).Group));
        Assert.All(CommandDashboards.Find("admin-dashboard")!.Sections, key => Assert.Equal("ADMINISTRATION", CommandDashboards.Section(key).Group));
        Assert.DoesNotContain(CommandDashboards.Screens.Where(s => s.Id != "crew-dashboard").SelectMany(s => s.Sections), key => CommandDashboards.Section(key).Group == "OWN");
    }

    [Fact]
    public void Queue_orders_by_due_date_then_age_never_by_severity_and_excludes_recorded_decisions()
    {
        var at = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var late = Row("safety_actions", new(2026, 12, 20), at); var soon = Row("safety_actions", new(2026, 12, 5), at.AddDays(1));
        var old = Row("risk_reviews", at: at.AddDays(-9)); var critical = Row("safety_events_triage", at: at, severity: "CRITICAL");
        var decision = Row("departure_decisions", new(2026, 1, 1), at);
        Assert.Equal([soon.SourceId, late.SourceId, old.SourceId, critical.SourceId], CommandDashboards.Queue([critical, decision, old, late, soon]).Select(r => r.SourceId));
        Assert.Equal(CommandDashboards.MaxRows, CommandDashboards.Queue(Enumerable.Range(0, 40).Select(_ => Row("risk_reviews"))).Length);
    }

    [Fact]
    public void Due_and_decision_reasons_state_facts_and_never_declare_a_current_release()
    {
        var today = new DateOnly(2026, 12, 4);
        Assert.Equal([CommandDashboards.Overdue], CommandDashboards.DueReasons(today.AddDays(-1), today));
        Assert.Empty(CommandDashboards.DueReasons(today, today));
        Assert.Empty(CommandDashboards.DueReasons(null, today));
        Assert.Equal(CommandDashboards.WindowPassed, CommandDashboards.DecisionReason(today.AddDays(-1), today));
        Assert.Equal(CommandDashboards.CurrentUseNotChecked, CommandDashboards.DecisionReason(today, today));
    }

    [Fact]
    public void Vessel_address_rule_covers_vessel_screens_only()
    {
        Assert.Equal(["fleet-dashboard", "crew-dashboard", "admin-dashboard"], CommandDashboards.Screens.Where(s => !CommandDashboards.VesselHref(s.Id)).Select(s => s.Id));
        Assert.False(CommandDashboards.VesselHref("today"));
    }
}
