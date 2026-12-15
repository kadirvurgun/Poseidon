using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// OFF-01 / RAD-001-AC6: replayed capture time is judged against the issued lease-window
// history; a renewal never retroactively authorizes an expired gap.
public sealed class OfflineLeaseWindowsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 13, 0, 0, 0, TimeSpan.Zero);
    private static readonly string[] Required = ["crew.read", "crew.write"];
    // Enrolled at T0 for 1h; lease expired at T0+1h; renewed only at T0+3h for 1h (gap 1h..3h).
    private static OfflineLeaseWindow[] Gapped(IReadOnlyCollection<string>? grants = null) =>
        [new(T0, T0.AddHours(1), grants), new(T0.AddHours(3), T0.AddHours(4), grants)];

    [Theory]
    [InlineData(0, OfflineLeaseJudgement.Inside)]          // first window start (inclusive)
    [InlineData(59, OfflineLeaseJudgement.Inside)]
    [InlineData(60, OfflineLeaseJudgement.OutsideWindow)]  // first window end (exclusive)
    [InlineData(120, OfflineLeaseJudgement.OutsideWindow)] // expired gap, later "covered" by renewed ExpiresAt
    [InlineData(180, OfflineLeaseJudgement.Inside)]        // renewed window
    [InlineData(-1, OfflineLeaseJudgement.OutsideWindow)]  // before enrollment
    public void Capture_is_judged_against_the_window_valid_at_its_claimed_time(int minutes, OfflineLeaseJudgement expected) =>
        Assert.Equal(expected, OfflineLeaseWindows.Judge(T0.AddMinutes(minutes), 180, T0.AddHours(3.5), Gapped()));

    [Fact]
    public void Old_single_expiry_check_would_have_accepted_the_gap_but_window_history_does_not()
    {
        var gap = T0.AddHours(2); var received = T0.AddHours(3.5);
        // Previous rule: captured >= enrolled && captured <= received && captured < CURRENT (renewed) expiry.
        Assert.True(OfflineWatchCapture.ValidCaptureTime(gap, 0, T0, received, T0.AddHours(4)));
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow, OfflineLeaseWindows.Judge(gap, 0, received, Gapped()));
    }

    [Fact]
    public void Contiguous_renewal_before_expiry_keeps_the_union_covered()
    {
        OfflineLeaseWindow[] windows = [new(T0, T0.AddHours(1)), new(T0.AddMinutes(50), T0.AddMinutes(110))];
        Assert.Equal(OfflineLeaseJudgement.Inside, OfflineLeaseWindows.Judge(T0.AddMinutes(100), 0, T0.AddHours(2), windows));
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow, OfflineLeaseWindows.Judge(T0.AddMinutes(110), 0, T0.AddHours(2), windows));
    }

    [Fact]
    public void No_history_or_malformed_windows_never_auto_accept()
    {
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow, OfflineLeaseWindows.Judge(T0, 0, T0.AddMinutes(1), []));
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow,
            OfflineLeaseWindows.Judge(T0.AddMinutes(1), 0, T0.AddMinutes(2), [new(T0.AddHours(1), T0)]));
    }

    [Theory]
    [InlineData(841)]
    [InlineData(-841)]
    public void Offset_out_of_range_is_invalid(int offset) =>
        Assert.Equal(OfflineLeaseJudgement.InvalidTime, OfflineLeaseWindows.Judge(T0.AddMinutes(1), offset, T0.AddMinutes(2), Gapped()));

    [Fact]
    public void Future_or_non_utc_claims_are_invalid()
    {
        Assert.Equal(OfflineLeaseJudgement.InvalidTime, OfflineLeaseWindows.Judge(T0.AddMinutes(30), 0, T0.AddMinutes(10), Gapped()));
        Assert.Equal(OfflineLeaseJudgement.InvalidTime,
            OfflineLeaseWindows.Judge(T0.AddMinutes(10).ToOffset(TimeSpan.FromHours(3)), 180, T0.AddMinutes(20), Gapped()));
    }

    [Fact]
    public void Both_the_issued_snapshot_and_current_authority_must_allow()
    {
        var at = T0.AddMinutes(10); var received = T0.AddMinutes(20);
        Assert.Equal(OfflineLeaseJudgement.Inside, OfflineLeaseWindows.Judge(at, 0, received, Gapped(Required), Required, Required));
        // Revoked since issue: current authority lacks crew.write.
        Assert.Equal(OfflineLeaseJudgement.AuthorityWithdrawn, OfflineLeaseWindows.Judge(at, 0, received, Gapped(Required), Required, ["crew.read"]));
        // The copy issued for the covering window never allowed the write.
        Assert.Equal(OfflineLeaseJudgement.AuthorityWithdrawn, OfflineLeaseWindows.Judge(at, 0, received, Gapped(["crew.read"]), Required, Required));
        // Missing snapshot (null grants) or missing current authority fails closed.
        Assert.Equal(OfflineLeaseJudgement.AuthorityWithdrawn, OfflineLeaseWindows.Judge(at, 0, received, Gapped(), Required, Required));
        Assert.Equal(OfflineLeaseJudgement.AuthorityWithdrawn, OfflineLeaseWindows.Judge(at, 0, received, Gapped(Required), Required, null));
        // Time is judged before authority: outside the windows stays OutsideWindow.
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow, OfflineLeaseWindows.Judge(T0.AddHours(2), 0, T0.AddHours(3.5), Gapped(Required), Required, Required));
    }

    // QA fix: legacy (pre-history) enrollment derives exactly its current window from the latest issuance event.
    [Fact]
    public void Legacy_window_is_latest_issuance_to_current_expiry_and_never_widened()
    {
        var w = OfflineLeaseWindows.Legacy(T0.AddHours(3), T0.AddHours(4), Required)!;
        Assert.Equal((T0.AddHours(3), T0.AddHours(4)), (w.IssuedAt, w.ExpiresAt));
        Assert.Equal(Required, w.Grants);
        // Honest capture under the legacy lease is judgeable; time before the latest issuance (older,
        // unrecorded pre-history windows) stays refused - fail closed, never reconstructed.
        Assert.Equal(OfflineLeaseJudgement.Inside, OfflineLeaseWindows.Judge(T0.AddHours(3.5), 0, T0.AddHours(3.6), [w]));
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow, OfflineLeaseWindows.Judge(T0.AddHours(2), 0, T0.AddHours(3.6), [w]));
    }

    [Fact]
    public void Legacy_window_with_unknown_issuance_or_empty_range_derives_nothing()
    {
        Assert.Null(OfflineLeaseWindows.Legacy(null, T0.AddHours(1)));
        Assert.Null(OfflineLeaseWindows.Legacy(T0, T0));
        Assert.Null(OfflineLeaseWindows.Legacy(T0.AddHours(1), T0));
    }

    [Fact]
    public void Renewal_of_a_legacy_enrollment_keeps_pre_renewal_captures_judgeable()
    {
        // Legacy lease [T0, T0+1h) preserved before the renewal at T0+3h issues [T0+3h, T0+4h).
        OfflineLeaseWindow[] windows = [OfflineLeaseWindows.Legacy(T0, T0.AddHours(1))!, new(T0.AddHours(3), T0.AddHours(4))];
        Assert.Equal(OfflineLeaseJudgement.Inside, OfflineLeaseWindows.Judge(T0.AddMinutes(30), 0, T0.AddHours(3.5), windows));
        Assert.Equal(OfflineLeaseJudgement.OutsideWindow, OfflineLeaseWindows.Judge(T0.AddHours(2), 0, T0.AddHours(3.5), windows));
    }

    [Fact]
    public void Legacy_window_id_is_deterministic_per_module_and_enrollment()
    {
        var a = Guid.Parse("8f5a6c1e-2b3d-4e5f-8a9b-0c1d2e3f4a5b"); var b = Guid.Parse("1f5a6c1e-2b3d-4e5f-8a9b-0c1d2e3f4a5b");
        Assert.Equal(OfflineLeaseWindows.LegacyWindowId("Crew", a), OfflineLeaseWindows.LegacyWindowId("Crew", a));
        Assert.NotEqual(OfflineLeaseWindows.LegacyWindowId("Crew", a), OfflineLeaseWindows.LegacyWindowId("Tug", a));
        Assert.NotEqual(OfflineLeaseWindows.LegacyWindowId("Crew", a), OfflineLeaseWindows.LegacyWindowId("Crew", b));
        Assert.NotEqual(Guid.Empty, OfflineLeaseWindows.LegacyWindowId("Crew", a));
    }

    [Fact]
    public void Empty_requirement_never_counts_as_allowed() =>
        Assert.False(OfflineLeaseWindows.Allows(["crew.read"], []));
}
