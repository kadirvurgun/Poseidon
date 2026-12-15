using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-05 (RAD-001-AC2): offline permit-to-work capture never moves a permit through its workflow and never turns an
// offline gas measurement into gate evidence. Synthetic FICTIONAL values only.
public sealed class PermitToWorkOfflineRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
    private static readonly PermitGasLimits Limits = new(19.5m, 23.5m, 1m, 1m, 25m, 120);
    private static readonly string[] Forbidden = [PermitToWorkPolicy.Submitted, PermitToWorkPolicy.Issued, PermitToWorkPolicy.Active, PermitToWorkPolicy.Suspended,
        PermitToWorkPolicy.HandbackPending, PermitToWorkPolicy.Closed, PermitToWorkPolicy.Cancelled, PermitToWorkPolicy.Rejected, PermitToWorkPolicy.Returned];

    public static TheoryData<string, string?> Cases()
    {
        var data = new TheoryData<string, string?>();
        foreach (var op in PermitToWorkOfflineRules.Operations)
        {
            data.Add(op, null);
            foreach (var state in PermitToWorkPolicy.States) data.Add(op, state);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void A_replay_never_changes_the_workflow_state_and_never_reaches_issue_activation_or_approval(string operation, string? state)
    {
        var after = PermitToWorkOfflineRules.StateAfter(operation, state);
        if (after == null) { Assert.False(PermitToWorkOfflineRules.StateAllows(operation, state)); return; }
        Assert.Equal(operation == PermitToWorkOfflineRules.Create ? PermitToWorkPolicy.Draft : state, after);
        if (state == null || state == PermitToWorkPolicy.Draft) Assert.Equal(PermitToWorkPolicy.Draft, after);
        if (after != state) Assert.DoesNotContain(after, Forbidden);
    }

    [Fact]
    public void Only_draft_capture_operations_exist_and_no_workflow_step_is_an_offline_operation()
    {
        Assert.Equal(4, PermitToWorkOfflineRules.Operations.Length);
        foreach (var step in PermitToWorkPolicy.Steps) Assert.False(PermitToWorkOfflineRules.IsOfflineOperation(step));
        foreach (var action in PermitToWorkPolicy.EventActions) Assert.False(PermitToWorkOfflineRules.IsOfflineOperation(action));
        Assert.False(PermitToWorkOfflineRules.IsOfflineOperation(null));
        Assert.False(PermitToWorkOfflineRules.IsOfflineOperation("permit-to-work.approve.v1"));
    }

    [Fact]
    public void Draft_edits_are_limited_to_editable_states_and_create_requires_a_new_permit()
    {
        Assert.True(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Create, null));
        Assert.False(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Create, PermitToWorkPolicy.Draft));
        Assert.True(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Edit, PermitToWorkPolicy.Draft));
        Assert.True(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Edit, PermitToWorkPolicy.Returned));
        foreach (var state in new[] { PermitToWorkPolicy.Submitted, PermitToWorkPolicy.Issued, PermitToWorkPolicy.Active, PermitToWorkPolicy.Closed })
            Assert.False(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Edit, state));
        Assert.False(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Edit, null));
        Assert.False(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Isolation, PermitToWorkPolicy.Issued));
        Assert.False(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Gas, PermitToWorkPolicy.Closed));
        Assert.False(PermitToWorkOfflineRules.StateAllows(PermitToWorkOfflineRules.Gas, PermitToWorkPolicy.HandbackPending));
        Assert.False(PermitToWorkOfflineRules.StateAllows("unknown", PermitToWorkPolicy.Draft));
    }

    [Fact]
    public void A_moved_permit_is_a_material_conflict_and_only_an_explicit_reasoned_choice_resolves_it()
    {
        Assert.Equal(PermitToWorkOfflineRules.Committed, PermitToWorkOfflineRules.Result(false, null, 3, 3));
        Assert.Equal(PermitToWorkOfflineRules.MaterialConflict, PermitToWorkOfflineRules.Result(false, null, 3, 4));
        Assert.Equal(PermitToWorkOfflineRules.ServerRetained, PermitToWorkOfflineRules.Result(true, PermitToWorkOfflineRules.KeepServer, 4, 4));
        Assert.Equal(PermitToWorkOfflineRules.Committed, PermitToWorkOfflineRules.Result(true, PermitToWorkOfflineRules.UseCaptured, 4, 4));
        Assert.True(PermitToWorkOfflineRules.ValidChoice(PermitToWorkOfflineRules.KeepServer, PermitToWorkOfflineRules.KeepServerReason));
        Assert.True(PermitToWorkOfflineRules.ValidChoice(PermitToWorkOfflineRules.UseCaptured, PermitToWorkOfflineRules.UseCapturedReason));
        Assert.False(PermitToWorkOfflineRules.ValidChoice(PermitToWorkOfflineRules.UseCaptured, PermitToWorkOfflineRules.KeepServerReason));
        Assert.False(PermitToWorkOfflineRules.ValidChoice(null, null));
        Assert.False(PermitToWorkOfflineRules.ValidChoice("lastWriteWins", PermitToWorkOfflineRules.UseCapturedReason));
    }

    [Fact]
    public void Measurement_time_is_judged_against_the_capture_time()
    {
        Assert.True(PermitToWorkOfflineRules.ValidMeasurementTime(Now.AddMinutes(-30), Now));
        Assert.True(PermitToWorkOfflineRules.ValidMeasurementTime(Now.AddMinutes(5), Now));
        Assert.False(PermitToWorkOfflineRules.ValidMeasurementTime(Now.AddMinutes(6), Now));
        Assert.False(PermitToWorkOfflineRules.ValidMeasurementTime(Now.AddHours(-25), Now));
    }

    [Fact]
    public void An_offline_gas_reading_is_never_acceptance_evidence_and_may_only_make_the_gate_stricter()
    {
        var onlineOk = new PermitGasValues(20.9m, 0m, 0m, 0m, DateOnly.FromDateTime(Now.UtcDateTime).AddDays(30), Now.AddHours(-1));
        var offlineOk = onlineOk with { MeasuredAt = Now };
        var offlineBad = offlineOk with { O2 = 17m };
        // A newer offline WITHIN reading never replaces the online evidence and never creates evidence on its own.
        Assert.Same(onlineOk, PermitToWorkOfflineRules.GasEvidence(Limits, onlineOk, offlineOk));
        Assert.Null(PermitToWorkOfflineRules.GasEvidence(Limits, null, offlineOk));
        // A newer offline OUTSIDE reading is read so the gate blocks until a person measures again online.
        Assert.Same(offlineBad, PermitToWorkOfflineRules.GasEvidence(Limits, onlineOk, offlineBad));
        Assert.Same(offlineBad, PermitToWorkOfflineRules.GasEvidence(Limits, null, offlineBad));
        Assert.Equal("OUTSIDE", PermitToWorkPolicy.GasResult(Limits, PermitToWorkOfflineRules.GasEvidence(Limits, onlineOk, offlineBad)!));
        // An older offline OUTSIDE reading does not override a newer online reading.
        Assert.Same(onlineOk, PermitToWorkOfflineRules.GasEvidence(Limits, onlineOk, offlineBad with { MeasuredAt = Now.AddHours(-2) }));
    }

    [Fact]
    public void Any_offline_outside_reading_newer_than_the_latest_online_reading_keeps_the_gas_gate_blocked()
    {
        // QA OFF-05 #1: 08:00 online WITHIN, 09:00 offline OUTSIDE (LEL 15 %), 09:30 offline WITHIN. The later offline
        // in-limits reading must not reopen the gate: only an online re-measurement after 09:00 does.
        var online0800 = new PermitGasValues(20.9m, 0m, 0m, 0m, DateOnly.FromDateTime(Now.UtcDateTime).AddDays(30), Now.AddHours(-2));
        var offline0900 = online0800 with { Lel = 15m, MeasuredAt = Now.AddHours(-1) };
        var offline0930 = online0800 with { MeasuredAt = Now.AddMinutes(-30) };
        var latest = PermitToWorkOfflineRules.GasEvidence(Limits, online0800, [offline0900, offline0930]);
        Assert.Same(offline0900, latest);
        Assert.Equal("OUTSIDE", PermitToWorkPolicy.GasResult(Limits, latest!));
        var content = PermitContent.Empty with { GasTestRequired = "YES" };
        Assert.Equal("BLOCKED", PermitToWorkPolicy.GasCheck(content, Limits, latest, Now).State);
        // Order of the offline rows does not matter, and with no online reading at all the OUTSIDE one is still read.
        Assert.Same(offline0900, PermitToWorkOfflineRules.GasEvidence(Limits, online0800, [offline0930, offline0900]));
        Assert.Same(offline0900, PermitToWorkOfflineRules.GasEvidence(Limits, null, [offline0930, offline0900]));
        // The newest of several OUTSIDE offline readings is read.
        var offline0945 = offline0900 with { MeasuredAt = Now.AddMinutes(-15), O2 = 17m };
        Assert.Same(offline0945, PermitToWorkOfflineRules.GasEvidence(Limits, online0800, [offline0900, offline0930, offline0945]));
        // A person measuring again online after the OUTSIDE reading is the only way back to the online evidence.
        var online0940 = online0800 with { MeasuredAt = Now.AddMinutes(-20) };
        Assert.Same(online0940, PermitToWorkOfflineRules.GasEvidence(Limits, online0940, [offline0900, offline0930]));
        Assert.Equal("OK", PermitToWorkPolicy.GasCheck(content, Limits, online0940, Now).State);
    }
}
