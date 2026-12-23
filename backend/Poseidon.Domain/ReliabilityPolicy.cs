using System.Globalization;

namespace Poseidon.Domain;

// 13.05 asset-reliability / reliability-analytics; 59.04 Rev2 paragraphs 243-244 (PMS_RELIABILITY_V1) and
// ReliabilitySourceProjectionV1. Recorded facts only: a confirmed failure is a defect with a human assessment AND a human
// verified "Technical Failure" downtime; an open defect alone is never a failure. The source needs validated running-hours
// boundaries for MTBF. This product does not validate readings, so MTBF stays UNKNOWN and is never estimated here.
public sealed record ReliabilityDowntime(Guid DowntimeId, DateTimeOffset? StartedAt, DateTimeOffset? EndedAt, bool Verified, bool TechnicalFailure);
public sealed record ReliabilityDefect(Guid DefectId, Guid AssetId, bool Assessed, bool Released, ReliabilityDowntime[] Downtimes);
public sealed record ReliabilityMetric(string State, string? Value);
public sealed record ReliabilityRow(Guid AssetId, string State, int? FailureCount, int? RestoredFailureCount, int? OpenFailureCount, int UnconfirmedFailures,
    ReliabilityMetric DowntimeHours, ReliabilityMetric MtbfHours, ReliabilityMetric MttrHours, ReliabilityMetric RepeatDefectRate, int? BadActorRank, string[] MissingReasons);

public static class ReliabilityPolicy
{
    public const string Algorithm = "PMS_RELIABILITY_V1";
    public const string SourceVersion = "59.04-Rev2:fa795bfb06694d9265dccd28c797be0f6f8cb7ecbbe036d07e070f00c9727553:p243-244,ReliabilitySourceProjectionV1";
    public const string FailureDowntimeType = "Technical Failure";
    public const string Known = "KNOWN", Unknown = "UNKNOWN", NotEstimable = "NOT_ESTIMABLE", Partial = "PARTIAL";
    private static readonly ReliabilityMetric UnknownMetric = new(Unknown, null), NotEstimableMetric = new(NotEstimable, null);

    private static string Hours(long ticks) =>
        Math.Round(ticks / (decimal)TimeSpan.TicksPerHour, 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture);

    // Overlapping intervals of the same equipment count once. The caller passes closed intervals only.
    private static long UnionTicks(IEnumerable<(DateTimeOffset From, DateTimeOffset To)> intervals)
    {
        long total = 0; DateTimeOffset? end = null;
        foreach (var (from, to) in intervals.Where(i => i.To > i.From).OrderBy(i => i.From))
        {
            var start = end is { } e && e > from ? e : from;
            if (to <= start) continue;
            total += (to - start).Ticks; end = to;
        }
        return total;
    }

    // Period is [from, to). One row per equipment that has a defect-linked downtime record in or touching the period.
    // Equipment without such a record gets no row: missing history is not a zero failure count.
    public static ReliabilityRow[] Evaluate(IEnumerable<ReliabilityDefect> defects, DateTimeOffset from, DateTimeOffset to)
    {
        var rows = new List<ReliabilityRow>();
        foreach (var group in defects.GroupBy(d => d.AssetId))
        {
            int failures = 0, restored = 0, unconfirmed = 0, touched = 0; long restorationTicks = 0;
            var intervals = new List<(DateTimeOffset, DateTimeOffset)>(); var missing = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var defect in group)
            {
                // A record without a start cannot be placed outside the period, so it stays visible as missing data.
                var relevant = defect.Downtimes.Where(d => d.StartedAt == null || d.StartedAt < to && (d.EndedAt == null || d.EndedAt > from || d.StartedAt >= from)).ToArray();
                if (relevant.Length == 0) continue;
                touched++;
                foreach (var d in relevant)
                {
                    if (!d.Verified) { missing.Add("DOWNTIME_NOT_VERIFIED"); continue; }
                    if (d.StartedAt is not { } start) { missing.Add("DOWNTIME_START_MISSING"); continue; }
                    if (d.EndedAt is not { } end) { missing.Add("OPEN_DOWNTIME_EXCLUDED"); continue; }
                    intervals.Add((start < from ? from : start, end > to ? to : end));
                }
                var technical = defect.Downtimes.Where(d => d.TechnicalFailure).ToArray();
                if (technical.Length == 0) continue;
                var verified = technical.Where(d => d.Verified && d.StartedAt != null).ToArray();
                if (!defect.Assessed || verified.Length == 0)
                {
                    if (!defect.Assessed) missing.Add("DEFECT_NOT_ASSESSED");
                    if (relevant.Any(d => d.TechnicalFailure)) unconfirmed++;
                    continue;
                }
                var failedAt = verified.Min(d => d.StartedAt!.Value);
                if (failedAt < from || failedAt >= to) continue;
                failures++;
                var allVerified = defect.Downtimes.Where(d => d.Verified).ToArray();
                if (defect.Released && allVerified.All(d => d.EndedAt != null) && allVerified.Max(d => d.EndedAt!.Value) is var restoredAt && restoredAt >= failedAt)
                { restored++; restorationTicks += (restoredAt - failedAt).Ticks; }
            }
            if (touched == 0) continue;
            missing.Add("METER_READINGS_NOT_VALIDATED"); missing.Add("FAILURE_MODE_NOT_RECORDED");
            // Nothing confirmed while candidates wait for a human: the count is unknown, not zero.
            var known = failures > 0 || unconfirmed == 0;
            rows.Add(new(group.Key, known ? Partial : Unknown, known ? failures : null, known ? restored : null, known ? failures - restored : null, unconfirmed,
                intervals.Count == 0 ? UnknownMetric : new ReliabilityMetric(Known, Hours(UnionTicks(intervals))),
                known && failures == 0 ? NotEstimableMetric : UnknownMetric,
                !known ? UnknownMetric : restored == 0 ? NotEstimableMetric : new ReliabilityMetric(Known, Hours(restorationTicks / restored)),
                known && failures == 0 ? NotEstimableMetric : UnknownMetric, null, [.. missing]));
        }
        var ordered = rows.OrderByDescending(r => r.FailureCount ?? -1).ThenByDescending(r => r.DowntimeHours.Value == null ? -1m : decimal.Parse(r.DowntimeHours.Value, CultureInfo.InvariantCulture))
            .ThenBy(r => r.AssetId).ToArray();
        // The source order needs every count and duration: one unknown row makes every rank unknown.
        return ordered.Any(r => r.FailureCount == null || r.DowntimeHours.Value == null || r.UnconfirmedFailures > 0) ? ordered
            : ordered.Select((r, i) => r with { BadActorRank = i + 1 }).ToArray();
    }
}
