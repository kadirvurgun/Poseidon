using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-VOYAGE pure rules (60.01 paragraph:238-337).
public sealed class VoyageRecordPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Handover_is_offered_then_signed_and_an_accepted_one_is_only_corrected()
    {
        var allowed = (from s in WatchHandoverPolicy.States from a in WatchHandoverPolicy.Actions let n = WatchHandoverPolicy.Next(s, a) where n != null select (s, a, n)).ToArray();
        Assert.Equal(5, allowed.Length);
        Assert.Contains(("DRAFT", "OFFER", "OFFERED"), allowed); Assert.Contains(("RETURNED", "OFFER", "OFFERED"), allowed); Assert.Contains(("OFFERED", "ACCEPT", "ACCEPTED"), allowed);
        Assert.Contains(("OFFERED", "RETURN", "RETURNED"), allowed); Assert.Contains(("ACCEPTED", "CORRECT", "DRAFT"), allowed);
        Assert.False(WatchHandoverPolicy.Editable("OFFERED")); Assert.False(WatchHandoverPolicy.Editable("ACCEPTED"));
        Assert.True(WatchHandoverPolicy.NeedsReason("RETURN")); Assert.True(WatchHandoverPolicy.NeedsReason("CORRECT"));
    }

    [Fact]
    public void Handover_offer_needs_every_required_field_and_a_past_takeover_time()
    {
        Assert.Equal(["watchStart", "watchEnd", "navigationState", "machinery", "openOperations", "standingOrders"], WatchHandoverPolicy.Missing(null, null, null, " ", null, null));
        Assert.Empty(WatchHandoverPolicy.Missing(T0, T0.AddHours(4), "MOORED", "none", "none", "none"));
        Assert.False(WatchHandoverPolicy.Window(T0, T0)); Assert.True(WatchHandoverPolicy.Window(null, T0));
        Assert.True(WatchHandoverPolicy.TakenOver(null, T0, T0)); Assert.False(WatchHandoverPolicy.TakenOver(T0.AddMinutes(-1), T0, T0.AddHours(1))); Assert.False(WatchHandoverPolicy.TakenOver(T0.AddHours(2), T0, T0.AddHours(1)));
    }

    // F4: A writes and offers, B accepts, C corrects and offers the same text. Neither A nor C signs it; B and D may.
    [Fact]
    public void Nobody_who_ever_wrote_a_handover_signs_it_after_a_correction()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid();
        (Guid, string)[] steps = [(a, "SAVE"), (a, "OFFER"), (b, "ACCEPT"), (c, "CORRECT"), (c, "OFFER")];
        Assert.False(WatchHandoverPolicy.Independent(steps, a)); Assert.False(WatchHandoverPolicy.Independent(steps, c));
        Assert.True(WatchHandoverPolicy.Independent(steps, b)); Assert.True(WatchHandoverPolicy.Independent(steps, d));
    }

    [Theory]
    [InlineData("PLANNED", false, false, "NOT_OBSERVED")]
    [InlineData("DRAFT", true, false, "UNDERWAY")]
    [InlineData("PLANNED", true, true, "ARRIVED")]
    [InlineData("PLANNED", false, true, "ARRIVED")]
    [InlineData("CANCELLED", false, false, "NOT_OBSERVED")]
    [InlineData("CANCELLED", true, false, "CONFLICT")]
    public void Voyage_phase_comes_only_from_recorded_actual_times(string state, bool departed, bool arrived, string phase) =>
        Assert.Equal(phase, VoyagePolicy.Phase(state, departed ? T0 : null, arrived ? T0.AddHours(1) : null));

    [Fact]
    public void Voyage_times_never_lie_in_the_future_and_there_is_no_close()
    {
        Assert.False(VoyagePolicy.ActualTimes(T0.AddMinutes(1), null, T0)); Assert.False(VoyagePolicy.ActualTimes(T0, T0.AddHours(-1), T0)); Assert.True(VoyagePolicy.ActualTimes(null, T0, T0));
        Assert.False(VoyagePolicy.PlanTimes(T0, T0)); Assert.Equal(4, VoyagePolicy.Missing(null, "", null, null).Length);
        Assert.DoesNotContain("CLOSED", VoyagePolicy.States); Assert.DoesNotContain("CLOSE", VoyagePolicy.Actions);
        Assert.Null(VoyagePolicy.Next("CANCELLED", "PLAN")); Assert.Null(VoyagePolicy.Next("CANCELLED", "REVISE"));
    }

    [Fact]
    public void Arrival_assessment_is_never_ready_and_lists_every_missing_source()
    {
        var voyage = Guid.NewGuid(); DepartureCheck pass = new("crew", "PASS", "SAFE_MANNING_ELIGIBLE"), fail = new("technical", "FAIL", "FICTIONAL_FAILURE");
        var best = ArrivalAssessmentPolicy.Evaluate([pass, pass], voyage, 3, "CURRENT");
        Assert.Equal("REVIEW_REQUIRED", best.State); Assert.Equal(2, Assert.Single(best.Items, i => i.Component == "crew").Count);
        Assert.All(ArrivalAssessmentPolicy.OpenPoints, o => Assert.Contains(o, best.Items)); Assert.All(ArrivalAssessmentPolicy.OpenPoints, o => Assert.Equal("UNKNOWN", o.Result));
        var blocked = ArrivalAssessmentPolicy.Evaluate([pass, fail], voyage, 3, "CURRENT");
        Assert.Equal("BLOCKED", blocked.State); Assert.Equal("FAIL", blocked.Items[0].Result); Assert.NotEqual(best.Hash, blocked.Hash);
        // The result belongs to one voyage revision and one mode.
        Assert.NotEqual(best.Hash, ArrivalAssessmentPolicy.Evaluate([pass, pass], voyage, 4, "CURRENT").Hash); Assert.Equal(best.Hash, ArrivalAssessmentPolicy.Evaluate([pass, pass], voyage, 3, "CURRENT").Hash);
        Assert.DoesNotContain("READY", ArrivalAssessmentPolicy.States); Assert.DoesNotContain("RELEASE", ArrivalAssessmentPolicy.AllowedDecisions);
        Assert.Throws<ArgumentException>(() => ArrivalAssessmentPolicy.Evaluate([new("departure_decision", "PASS", "X_1")], voyage, 1, "CURRENT"));
    }

    // F1: the stored items carry facts of other modules. A reader sees a component only with the right to its source.
    [Fact]
    public void An_arrival_component_without_the_readers_source_right_shows_neither_result_reason_nor_number()
    {
        DepartureCheck[] checks = [new("crew", "FAIL", "FICTIONAL_CREW"), new("technical", "PASS", "FICTIONAL_TECHNICAL"), new("statutory", "CONDITIONAL", "FICTIONAL_STATUTORY"), new("safety", "FAIL", "SAFETY_EVENT:FICTIONAL")];
        ArrivalItem[] stored(IEnumerable<DepartureCheck> c) => ArrivalAssessmentPolicy.Evaluate(c, Guid.Empty, 1, "CURRENT").Items;
        ArrivalItemView[] see(IEnumerable<DepartureCheck> c, params string[] readable) => ArrivalAssessmentPolicy.Visible(stored(c), readable.ToHashSet());
        var nobody = see(checks);
        Assert.Equal(ArrivalAssessmentPolicy.SourceComponents, nobody.Where(i => i.AccessRequired).Select(i => i.Component).ToArray());
        Assert.All(nobody.Where(i => i.AccessRequired), i => Assert.Equal((null, null, null), (i.Result, i.Reason, i.Count)));
        Assert.DoesNotContain(nobody, i => !i.AccessRequired && ArrivalAssessmentPolicy.SourceComponents.Contains(i.Component));
        Assert.Contains(nobody, i => i is { Component: "checklist", Result: "UNKNOWN" });
        // More, fewer or other facts behind the withheld components change nothing for this reader, not even past the item limit.
        var many = Enumerable.Range(0, 700).Select(i => new DepartureCheck("statutory", "FAIL", "FICTIONAL_" + i));
        Assert.Equal(nobody, see([])); Assert.Equal(nobody, see([.. checks, .. checks])); Assert.Equal(nobody, see([.. checks, .. many]));
        var crew = see(checks, "crew"); Assert.Contains(crew, i => i is { Component: "crew", AccessRequired: false, Result: "FAIL", Reason: "FICTIONAL_CREW", Count: 1 });
        Assert.Equal(["technical", "statutory", "safety"], crew.Where(i => i.AccessRequired).Select(i => i.Component).ToArray());
        var all = see(checks, ArrivalAssessmentPolicy.SourceComponents); Assert.DoesNotContain(all, i => i.AccessRequired); Assert.Equal(stored(checks).Length, all.Length);
    }

    // F1: the safety line is the same with and without confidential reports, and the component is never positive.
    [Fact]
    public void Arrival_safety_always_states_that_confidential_reports_are_not_included()
    {
        foreach (var checks in new DepartureCheck[][] { [], [new("safety", "PASS", "NO_OPEN_HIGH_SEVERITY_EVENT")], [new("safety", "FAIL", "SAFETY_EVENT:FICTIONAL")] }) {
            var safety = ArrivalAssessmentPolicy.Evaluate(checks, Guid.Empty, 1, "CURRENT").Items.Where(i => i.Component == "safety").ToArray();
            Assert.Contains(new ArrivalItem("safety", "UNKNOWN", "CONFIDENTIAL_REPORTS_NOT_INCLUDED", 1), safety); Assert.DoesNotContain(safety, i => i.Result == "PASS");
        }
    }

    [Fact]
    public void Arrival_assessment_keeps_failures_when_the_list_is_cut()
    {
        var many = Enumerable.Range(0, 700).Select(i => new DepartureCheck("statutory", "PASS", "PASS_" + i)).Append(new("safety", "FAIL", "FICTIONAL_FAILURE"));
        var result = ArrivalAssessmentPolicy.Evaluate(many, Guid.NewGuid(), 1, "FORECAST");
        Assert.Equal(ArrivalAssessmentPolicy.MaxItems, result.Items.Length); Assert.Equal("FAIL", result.Items[0].Result); Assert.Equal("ASSESSMENT_ITEM_LIMIT_EXCEEDED", result.Items[^1].Reason);
        Assert.All(ArrivalAssessmentPolicy.OpenPoints, o => Assert.Contains(o, result.Items));
    }

    [Theory]
    [InlineData("PLANNED", "UNDERWAY", null)]
    [InlineData("PLANNED", "NOT_OBSERVED", null)]
    [InlineData("DRAFT", "UNDERWAY", "voyage_not_planned")]
    [InlineData("CANCELLED", "NOT_OBSERVED", "voyage_not_planned")]
    [InlineData("CANCELLED", "CONFLICT", "voyage_already_arrived")]
    [InlineData("PLANNED", "ARRIVED", "voyage_already_arrived")]
    public void Only_a_planned_voyage_that_has_not_arrived_is_assessed(string state, string phase, string? refusal) => Assert.Equal(refusal, ArrivalAssessmentPolicy.Refusal(state, phase));

    [Fact]
    public void Signing_rights_are_decision_authorities_and_never_part_of_a_bundle()
    {
        Assert.True(MembershipRoleBundles.IsDecisionAuthority(WatchHandoverPolicy.AcceptPermission)); Assert.True(MembershipRoleBundles.IsDecisionAuthority(ArrivalAssessmentPolicy.DecidePermission));
        Assert.False(MembershipRoleBundles.IsDecisionAuthority(VoyagePolicy.WritePermission)); Assert.False(MembershipRoleBundles.IsDecisionAuthority(WatchHandoverPolicy.PreparePermission));
    }
}
