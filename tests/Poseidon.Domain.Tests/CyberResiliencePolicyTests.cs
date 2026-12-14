using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-003-B: the per-vessel restore test overview of the cyber resilience center. Targets and the period come only from the approved list.
[Trait("Requirement", "RAD-003")]
public sealed class CyberResiliencePolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly CyberRestorePolicy.Targets Targets = new(240, 60, 6);
    private static readonly CyberReadinessPolicy.List List = new([new("FICTIONAL-C1", CompanyRulePolicy.ControlArea)], ["HIGH", "CRITICAL"], Targets, Now.AddMonths(-1));
    private static readonly CyberResiliencePolicy.Asset Nav = new(Guid.NewGuid(), "HIGH"), Engine = new(Guid.NewGuid(), "CRITICAL"), Printer = new(Guid.NewGuid(), "LOW");

    private static CyberRestoreContent Restore(int minutes = 120, int? loss = 30, string integrity = "PASS", string coverage = "COMPLETE", int daysAgo = 3) => new("FICTIONAL restore",
        Now.AddDays(-daysAgo).AddMinutes(-600), Now.AddDays(-daysAgo).AddMinutes(-minutes), Now.AddDays(-daysAgo).AddMinutes(-minutes), Now.AddDays(-daysAgo),
        loss is { } m ? Now.AddDays(-daysAgo).AddMinutes(-minutes - m) : null, loss == null ? "FICTIONAL log was lost" : null, integrity, coverage);
    private static CyberReadinessPolicy.Test Test(CyberResiliencePolicy.Asset asset, string state = "VERIFIED", CyberRestoreContent? content = null, int recordedDaysAgo = 2) =>
        new(asset.Id, state, content ?? Restore(), Now.AddDays(-recordedDaysAgo), Guid.NewGuid());

    [Fact]
    public void Without_the_approved_list_a_vessel_is_not_configured_and_never_ok()
    {
        var s = CyberResiliencePolicy.Assess([Nav], [Test(Nav)], null, Now);
        Assert.Equal((CyberResiliencePolicy.NotConfigured, true), (s.Status, s.ReviewRequired));
        // Nothing is counted against an invented period or target.
        Assert.Equal((0, 0, 0, (DateTimeOffset?)null), (s.Required, s.Passing, s.Overdue, s.NextDueAt));
        Assert.Equal(Now.AddDays(-3), s.NewestTestAt);
        Assert.Equal(CyberResiliencePolicy.NotConfigured, CyberResiliencePolicy.Assess([], [], null, Now).Status);
    }

    [Fact]
    public void Every_required_system_with_a_checked_current_test_inside_the_targets_meets_them()
    {
        var s = CyberResiliencePolicy.Assess([Nav, Engine, Printer], [Test(Nav), Test(Engine, content: Restore(daysAgo: 10))], List, Now);
        Assert.Equal((CyberResiliencePolicy.TargetsMet, false), (s.Status, s.ReviewRequired));
        // The printer's criticality is not one the list names, so it needs no test and is not counted.
        Assert.Equal((2, 2), (s.Required, s.Passing));
        Assert.Equal(Now.AddDays(-10).AddMonths(6), s.NextDueAt);
    }

    [Fact]
    public void A_test_older_than_the_period_of_the_approved_list_is_overdue()
    {
        var s = CyberResiliencePolicy.Assess([Nav], [Test(Nav, content: Restore(daysAgo: 200))], List, Now);
        Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1, 0), (s.Status, s.Overdue, s.Passing));
        Assert.True(s.NextDueAt < Now);
        // The period is the list's own: with a longer period the same test is current.
        Assert.Equal(CyberResiliencePolicy.TargetsMet, CyberResiliencePolicy.Assess([Nav], [Test(Nav, content: Restore(daysAgo: 200))], List with { Targets = Targets with { MaxAgeMonths = 12 } }, Now).Status);
    }

    [Fact]
    public void A_failed_newest_test_fails_the_vessel_also_before_it_is_checked_and_also_when_it_is_old()
    {
        foreach (var test in new[] { Test(Nav, "RECORDED", Restore(minutes: 300)), Test(Nav, content: Restore(integrity: "FAIL")), Test(Nav, content: Restore(loss: 90, daysAgo: 300)) }) {
            var s = CyberResiliencePolicy.Assess([Nav], [test], List, Now);
            Assert.Equal((CyberResiliencePolicy.Failed, 1, 0), (s.Status, s.Failed, s.Overdue));
        }
        // The newest test decides: an older failure does not count after a newer passing test, and a newer failure is never hidden by an older pass.
        Assert.Equal(CyberResiliencePolicy.TargetsMet, CyberResiliencePolicy.Assess([Nav], [Test(Nav, content: Restore(minutes: 300, daysAgo: 20)), Test(Nav)], List, Now).Status);
        Assert.Equal(CyberResiliencePolicy.Failed, CyberResiliencePolicy.Assess([Nav], [Test(Nav, content: Restore(daysAgo: 20)), Test(Nav, content: Restore(minutes: 300))], List, Now).Status);
    }

    [Fact]
    public void Unchecked_unknown_missing_and_unclassified_never_look_ok()
    {
        CyberResiliencePolicy.Summary Of(CyberResiliencePolicy.Asset[] assets, params CyberReadinessPolicy.Test[] tests) => CyberResiliencePolicy.Assess(assets, tests, List, Now);
        var recorded = Of([Nav], Test(Nav, "RECORDED")); Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1), (recorded.Status, recorded.NotConfirmed));
        var returned = Of([Nav], Test(Nav, "RETURNED")); Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1), (returned.Status, returned.NotConfirmed));
        foreach (var content in new[] { Restore(loss: null), Restore(integrity: "UNKNOWN"), Restore(coverage: "PARTIAL") }) {
            var s = Of([Nav], Test(Nav, content: content)); Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1, 0), (s.Status, s.Unknown, s.Passing));
        }
        var missing = Of([Nav, Engine], Test(Nav)); Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1, 1), (missing.Status, missing.Missing, missing.Passing));
        // A system whose criticality nobody chose may need a test: the vessel stays review-required.
        var unclassified = Of([Nav, new(Guid.NewGuid(), CyberAssetPolicy.Unknown)], Test(Nav)); Assert.Equal((CyberResiliencePolicy.ReviewRequired, 1), (unclassified.Status, unclassified.Unclassified));
        // No system recorded at all is unknown, not "nothing to test".
        Assert.Equal(CyberResiliencePolicy.ReviewRequired, Of([]).Status);
        Assert.Equal((CyberResiliencePolicy.NoRequiredSystems, false), (Of([Printer]).Status, Of([Printer]).ReviewRequired));
    }

    [Fact]
    public void Asset_state_orders_failure_before_age_before_confirmation()
    {
        Assert.Equal(CyberResiliencePolicy.Missing, CyberResiliencePolicy.AssetState(null, List, Now));
        Assert.Equal(CyberResiliencePolicy.Overdue, CyberResiliencePolicy.AssetState(Test(Nav, "RECORDED", Restore(daysAgo: 300)), List, Now));
        Assert.Equal(CyberResiliencePolicy.Fail, CyberResiliencePolicy.AssetState(Test(Nav, "RECORDED", Restore(minutes: 300, daysAgo: 300)), List, Now));
        Assert.Equal(CyberResiliencePolicy.Pass, CyberResiliencePolicy.AssetState(Test(Nav), List, Now));
        Assert.Equal(CyberResiliencePolicy.AssetStates.Length, CyberResiliencePolicy.AssetStates.Distinct().Count());
    }
}
