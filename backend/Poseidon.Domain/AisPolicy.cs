namespace Poseidon.Domain;

// NP-15 AIS position and map. A provider contract is required (operator setting Ais:*); without one every answer is NOT_CONFIGURED and no position
// is ever made up. An AIS position is an observation of the transponder broadcast relayed by a third party: it does not replace a human record
// (noon report, deck log) and is shown and returned only as "AIS gözlemi" with its observation time. Values the AIS standard uses for "not
// available" (latitude 91, longitude 181, speed 102.3, course 360, heading 511) and impossible values are dropped, never corrected.
public sealed record AisObservation(string Mmsi, double Latitude, double Longitude, double? SpeedKnots, double? CourseDegrees, double? HeadingDegrees, string? NavigationalStatus, DateTimeOffset ObservedAt);

public static class AisPolicy
{
    public const string NotConfigured = "NOT_CONFIGURED", Configured = "CONFIGURED", SecretUnavailable = "SECRET_UNAVAILABLE", Ok = "OK", Unavailable = "UNAVAILABLE";
    public static readonly string[] ProviderStates = [NotConfigured, Ok, Unavailable, SecretUnavailable];
    public const string Observed = "OBSERVED", NoMmsi = "NO_MMSI", NoObservation = "NO_OBSERVATION";
    public const string Source = "AIS_OBSERVATION";
    public const int MaxVessels = 200;
    // A broadcast stamped more than this in the future is a clock or provider error and is not shown.
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);
    public static readonly string[] NavigationalStatuses = ["UNDER_WAY_USING_ENGINE", "AT_ANCHOR", "NOT_UNDER_COMMAND", "RESTRICTED_MANOEUVRABILITY", "CONSTRAINED_BY_DRAUGHT",
        "MOORED", "AGROUND", "ENGAGED_IN_FISHING", "UNDER_WAY_SAILING", "AIS_SART", "NOT_DEFINED"];

    public static bool IsMmsi(string? value) => value is { Length: 9 } && value.All(char.IsAsciiDigit);

    // The observation as it may be shown, or null when its position cannot be used. Optional values outside their range become null (unknown).
    public static AisObservation? Accept(AisObservation o, DateTimeOffset now)
    {
        if (!IsMmsi(o.Mmsi) || double.IsNaN(o.Latitude) || double.IsNaN(o.Longitude) || o.Latitude is < -90 or > 90 || o.Longitude is < -180 or > 180) return null;
        if (o.ObservedAt > now + FutureTolerance) return null;
        double? Range(double? v, double min, double maxExclusive) => v is { } x && !double.IsNaN(x) && x >= min && x < maxExclusive ? x : null;
        var status = o.NavigationalStatus != null && NavigationalStatuses.Contains(o.NavigationalStatus) ? o.NavigationalStatus : null;
        return o with { SpeedKnots = Range(o.SpeedKnots, 0, 102.3), CourseDegrees = Range(o.CourseDegrees, 0, 360), HeadingDegrees = Range(o.HeadingDegrees, 0, 360), NavigationalStatus = status };
    }

    // The newest usable observation per MMSI.
    public static Dictionary<string, AisObservation> Latest(IEnumerable<AisObservation> observations, DateTimeOffset now) =>
        observations.Select(o => Accept(o, now)).OfType<AisObservation>().GroupBy(o => o.Mmsi, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.ObservedAt).First(), StringComparer.Ordinal);
}
