using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-15 AIS observations: "not available" and impossible values are dropped, never corrected; the newest usable broadcast per MMSI counts.
[Trait("Requirement", "NP-15")]
public sealed class AisPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static AisObservation O(double lat = 41.0, double lon = 29.0, double? sog = 7.5, double? cog = 180, double? hdg = 179, string? status = "UNDER_WAY_USING_ENGINE", string mmsi = "271000001", int minutesAgo = 5) =>
        new(mmsi, lat, lon, sog, cog, hdg, status, Now.AddMinutes(-minutesAgo));

    [Fact]
    public void A_valid_observation_is_kept_as_it_was_broadcast() => Assert.Equal(O(), AisPolicy.Accept(O(), Now));

    [Theory]
    [InlineData(91, 29)]
    [InlineData(41, 181)]
    [InlineData(-90.5, 0)]
    [InlineData(double.NaN, 0)]
    public void Positions_outside_the_globe_or_marked_not_available_are_dropped(double lat, double lon) => Assert.Null(AisPolicy.Accept(O(lat, lon), Now));

    [Fact]
    public void Not_available_speed_course_heading_and_unknown_status_become_unknown_not_zero()
    {
        var o = AisPolicy.Accept(O(sog: 102.3, cog: 360, hdg: 511, status: "DRIFTING"), Now)!;
        Assert.Equal(((double?)null, (double?)null, (double?)null, (string?)null), (o.SpeedKnots, o.CourseDegrees, o.HeadingDegrees, o.NavigationalStatus));
        Assert.Equal((41.0, 29.0), (o.Latitude, o.Longitude));
    }

    [Fact]
    public void A_bad_mmsi_or_a_broadcast_from_the_future_is_not_shown()
    {
        Assert.Null(AisPolicy.Accept(O(mmsi: "12345"), Now));
        Assert.Null(AisPolicy.Accept(O(minutesAgo: -10), Now));
        Assert.NotNull(AisPolicy.Accept(O(minutesAgo: -4), Now));
        Assert.False(AisPolicy.IsMmsi("27100000A")); Assert.True(AisPolicy.IsMmsi("271000001"));
    }

    [Fact]
    public void The_newest_usable_observation_per_vessel_counts()
    {
        var latest = AisPolicy.Latest([O(minutesAgo: 30, lat: 40), O(minutesAgo: 2, lat: 91), O(minutesAgo: 10, lat: 41.5), O(mmsi: "271000002", lat: 36)], Now);
        Assert.Equal(2, latest.Count);
        Assert.Equal(41.5, latest["271000001"].Latitude);
        Assert.Equal(36, latest["271000002"].Latitude);
    }
}
