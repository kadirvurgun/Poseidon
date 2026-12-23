namespace Poseidon.Domain;

// 63.05 §6-8: what was really measured, against a starting value measured in the same way. The company defines each measure; the arithmetic is fixed here.
// No money, saving or success is calculated. A missing value is missing, never zero and never 100 percent.
public static class CustomerValuePolicy
{
    public const string ReadPermission = "value.dashboard.read", WritePermission = "value.measurement.write", VerifyPermission = "value.measurement.verify";
    public const string SearchTime = "EVIDENCE_SEARCH_TIME", DuplicateEntry = "DUPLICATE_ENTRY", TaskSuccess = "TASK_SUCCESS", AiCorrection = "AI_CORRECTION";
    public static readonly string[] Measures = [TaskSuccess, SearchTime, DuplicateEntry, "EVIDENCE_COMPLETENESS", "READINESS_ACCURACY", "OFFLINE_SUCCESS", AiCorrection, "ADOPTION"];
    public const string Percent = "PERCENT", Seconds = "SECONDS", Count = "COUNT";
    public static string Unit(string measure) => measure switch { SearchTime => Seconds, DuplicateEntry => Count, _ => Percent };
    public static readonly string[] Modes = ["SHIP", "TUG"], Phases = [Baseline, Current];
    public const string Baseline = "BASELINE", Current = "CURRENT";
    public const string Recorded = "RECORDED", Confirmed = "CONFIRMED", Rejected = "REJECTED", Replaced = "REPLACED";
    public static readonly string[] States = [Recorded, Confirmed, Rejected, Replaced];
    public const int MaxSamples = 500, MaxTotal = 1_000_000, MaxSeconds = 2_592_000;

    // The raw numbers of one measurement. Percent: part of total. Count: how often, in how many looked-at tasks. Seconds: the single times.
    public sealed record Raw(int? Part, int? Total, int[]? Samples);
    public static bool Valid(string measure, Raw r) => Unit(measure) switch {
        Seconds => r is { Part: null, Total: null, Samples: { Length: > 0 and <= MaxSamples } } && r.Samples.All(s => s is >= 0 and <= MaxSeconds),
        // A total of zero can be recorded as it is, but it has no value.
        Percent => r is { Part: >= 0, Total: >= 0 and <= MaxTotal, Samples: null } && r.Part <= r.Total,
        _ => r is { Part: >= 0 and <= MaxTotal, Total: >= 0 and <= MaxTotal, Samples: null }
    };
    public static (decimal? Value, int Sample) Compute(string measure, Raw r) => Unit(measure) switch {
        Seconds => (Median(r.Samples!), r.Samples!.Length),
        Percent => (r.Total > 0 ? decimal.Round(r.Part!.Value * 100m / r.Total!.Value, 1, MidpointRounding.ToEven) : null, r.Total!.Value),
        _ => (r.Total > 0 ? r.Part!.Value : null, r.Total!.Value)
    };
    public static decimal Median(IReadOnlyCollection<int> values)
    {
        var sorted = values.Order().ToArray(); var middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2m;
    }
    // A full calendar period of the method that is already over.
    public static bool ValidPeriod(DateOnly start, int months, DateOnly today) => start.Day == 1 && (start.Month - 1) % months == 0 && start.Year >= 2000 && start.AddMonths(months) <= today;

    public sealed record Measurement(Guid Id, Guid RuleId, decimal? Value, int Sample);
    public const string Comparable = "COMPARABLE", NotComparable = "NOT_COMPARABLE", NotMeasured = "NOT_MEASURED", TooFew = "TOO_FEW";
    public static readonly string[] Comparisons = [Comparable, NotComparable, NotMeasured, TooFew];
    // Both sides measured, with the method in force, enough cases and, for a count, the same number of tasks.
    public static (string State, decimal? Delta) Compare(string measure, Measurement? baseline, Measurement? current, Guid rule, int minimum) =>
        baseline?.Value == null || current?.Value == null ? (NotMeasured, null) : baseline.Sample < minimum || current.Sample < minimum ? (TooFew, null) :
        baseline.RuleId != rule || current.RuleId != rule || Unit(measure) == Count && baseline.Sample != current.Sample ? (NotComparable, null) : (Comparable, current.Value - baseline.Value);
}
