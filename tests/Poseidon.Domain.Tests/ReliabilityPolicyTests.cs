using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// 13.05 reliability-analytics; 59.04 Rev2 paragraphs 243-244 (PMS_RELIABILITY_V1). Missing data is never zero.
[Trait("Requirement", "DEV-056")]
public sealed class ReliabilityPolicyTests
{
    private static readonly DateTimeOffset From = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), To = new(2026, 7, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Guid Asset = Guid.Parse("11111111-1111-1111-1111-111111111111"), Other = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static DateTimeOffset At(int month, int day, int hour = 0) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);
    private static ReliabilityDowntime Down(DateTimeOffset? start, DateTimeOffset? end, bool verified = true, bool technical = true) => new(Guid.NewGuid(), start, end, verified, technical);
    private static ReliabilityDefect Defect(Guid asset, bool assessed, bool released, params ReliabilityDowntime[] downtimes) => new(Guid.NewGuid(), asset, assessed, released, downtimes);

    [Fact]
    public void Equipment_without_defect_linked_downtime_in_the_period_has_no_row_instead_of_zero_failures()
    {
        Assert.Empty(ReliabilityPolicy.Evaluate([], From, To));
        Assert.Empty(ReliabilityPolicy.Evaluate([Defect(Asset, true, true), Defect(Asset, true, true, Down(At(8, 1), At(8, 2)))], From, To));
    }

    [Fact]
    public void Confirmed_failures_use_the_interval_union_and_mttr_while_mtbf_and_repeat_rate_stay_unknown()
    {
        var row = Assert.Single(ReliabilityPolicy.Evaluate([
            Defect(Asset, true, true, Down(At(2, 1), At(2, 1, 10)), Down(At(2, 1, 5), At(2, 1, 12))),
            Defect(Asset, true, true, Down(At(3, 1), At(3, 1, 6)))], From, To));
        Assert.Equal(((int?)2, (int?)2, (int?)0, 0), (row.FailureCount, row.RestoredFailureCount, row.OpenFailureCount, row.UnconfirmedFailures));
        Assert.Equal(new ReliabilityMetric("KNOWN", "18"), row.DowntimeHours);
        Assert.Equal(new ReliabilityMetric("KNOWN", "9"), row.MttrHours);
        Assert.Equal(new ReliabilityMetric("UNKNOWN", null), row.MtbfHours);
        Assert.Equal(new ReliabilityMetric("UNKNOWN", null), row.RepeatDefectRate);
        Assert.Equal(1, row.BadActorRank); Assert.Equal("PARTIAL", row.State);
        Assert.Contains("METER_READINGS_NOT_VALIDATED", row.MissingReasons);
    }

    [Theory]
    [InlineData(false, true, "DEFECT_NOT_ASSESSED")]
    [InlineData(true, false, "DOWNTIME_NOT_VERIFIED")]
    public void An_unassessed_defect_or_unverified_downtime_is_an_unconfirmed_candidate_and_never_a_failure_or_a_zero(bool assessed, bool verified, string reason)
    {
        var row = Assert.Single(ReliabilityPolicy.Evaluate([Defect(Asset, assessed, false, Down(At(2, 1), At(2, 2), verified))], From, To));
        Assert.Equal(("UNKNOWN", (int?)null, 1, (int?)null), (row.State, row.FailureCount, row.UnconfirmedFailures, row.BadActorRank));
        Assert.Equal("UNKNOWN", row.MttrHours.State); Assert.Contains(reason, row.MissingReasons);
    }

    [Fact]
    public void An_end_time_without_return_to_service_stays_open_and_open_downtime_is_not_estimated()
    {
        var ended = Assert.Single(ReliabilityPolicy.Evaluate([Defect(Asset, true, false, Down(At(2, 1), At(2, 2)))], From, To));
        Assert.Equal(((int?)1, (int?)0, (int?)1), (ended.FailureCount, ended.RestoredFailureCount, ended.OpenFailureCount)); Assert.Equal("NOT_ESTIMABLE", ended.MttrHours.State);
        var open = Assert.Single(ReliabilityPolicy.Evaluate([Defect(Asset, true, true, Down(At(2, 1), null))], From, To));
        Assert.Equal(((int?)1, (int?)0), (open.FailureCount, open.RestoredFailureCount)); Assert.Equal("UNKNOWN", open.DowntimeHours.State); Assert.Contains("OPEN_DOWNTIME_EXCLUDED", open.MissingReasons);
        Assert.Null(open.BadActorRank);
    }

    [Fact]
    public void The_period_is_half_open_downtime_is_clipped_and_only_non_technical_downtime_is_a_known_zero()
    {
        var clipped = Assert.Single(ReliabilityPolicy.Evaluate([Defect(Asset, true, true, Down(From.AddHours(-5), From.AddHours(3)))], From, To));
        Assert.Equal(0, clipped.FailureCount); Assert.Equal("3", clipped.DowntimeHours.Value); Assert.Equal("NOT_ESTIMABLE", clipped.MtbfHours.State);
        Assert.Empty(ReliabilityPolicy.Evaluate([Defect(Asset, true, true, Down(To, To.AddHours(1)))], From, To));
        var planned = Assert.Single(ReliabilityPolicy.Evaluate([Defect(Asset, true, true, Down(At(2, 1), At(2, 2), technical: false))], From, To));
        Assert.Equal(0, planned.FailureCount);
    }

    [Fact]
    public void Rank_orders_by_failures_then_downtime_and_one_unknown_row_removes_every_rank()
    {
        var two = Defect(Asset, true, true, Down(At(2, 1), At(2, 1, 1))); var again = Defect(Asset, true, true, Down(At(3, 1), At(3, 1, 1))); var one = Defect(Other, true, true, Down(At(2, 1), At(2, 5)));
        Assert.Equal(new[] { (Asset, 1), (Other, 2) }, ReliabilityPolicy.Evaluate([one, two, again], From, To).Select(r => (r.AssetId, r.BadActorRank!.Value)).ToArray());
        Assert.All(ReliabilityPolicy.Evaluate([one, Defect(Asset, false, false, Down(At(2, 1), At(2, 2)))], From, To), r => Assert.Null(r.BadActorRank));
    }
}
