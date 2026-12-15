using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// What a person writes down from a named source. Units are fixed: knots, metres and nautical miles. A value that the source does not give stays null.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherInputs([property: JsonRequired] string Kind, [property: JsonRequired] string Source, [property: JsonRequired] DateTimeOffset IssuedAt, [property: JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonRequired] DateTimeOffset ValidTo, [property: JsonRequired] string Location, decimal? WindKnots, decimal? GustKnots, decimal? WaveMetres, decimal? VisibilityMiles, decimal? CurrentKnots, string? Notes)
{ public override string ToString() => nameof(TugWeatherInputs); }
// One current record as the check reads it, wherever it came from (a person today, a provider adapter later).
public sealed record TugWeatherReading(Guid Id, long Revision, string Kind, string Source, string Location, DateTimeOffset IssuedAt, DateTimeOffset ValidFrom, DateTimeOffset ValidTo,
    decimal? WindKnots, decimal? GustKnots, decimal? WaveMetres, decimal? VisibilityMiles, decimal? CurrentKnots);
public sealed record TugWeatherLimits(decimal WindKnots, decimal GustKnots, decimal WaveMetres, decimal VisibilityMiles, decimal CurrentKnots);
public sealed record TugWeatherRule(Guid Id, long Revision, int MaximumAgeMinutes, IReadOnlyDictionary<string, TugWeatherLimits> Limits);

// NP-02. 60.02 Rev2 §9 (paragraph 172-181): the whole planned window is evaluated against a forecast; an observation says only what was seen. A missing
// metric is UNKNOWN, a known excess is FAIL, equality is within the limit. The limits are the company's, never a default of the product.
public static class TugWeatherPolicy
{
    public const string SourceLocator = "60.02/paragraph:172-181,196";
    public const string Forecast = "FORECAST", Observation = "OBSERVATION";
    public static readonly string[] Kinds = [Forecast, Observation];
    public const string Recorded = "RECORDED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Recorded, Withdrawn], Actions = ["CREATE", "CORRECT", "WITHDRAW"];
    public const int SourceMax = 200, LocationMax = 200, NotesMax = 2000, MaxRecords = 200, MaxSpanDays = 16;
    public const decimal MaxKnots = 250, MaxMetres = 40, MaxMiles = 100;
    public const string Wind = "WIND_MAX", Gust = "GUST_MAX", Wave = "WAVE_MAX", Visibility = "VISIBILITY_MIN", Current = "CURRENT_MAX";
    public static readonly string[] Metrics = [Wind, Gust, Wave, Visibility, Current];

    // Areas of the company rule: one limit of one type of work, for example HARBOUR_TOWAGE__WIND_MAX.
    private const string Separator = "__";
    public static string Operation(string jobType) => jobType.ToUpperInvariant().Replace(' ', '_');
    public static string Area(string jobType, string metric) => Operation(jobType) + Separator + metric;
    public static readonly string[] Areas = [.. TugRequestPolicy.JobTypes.SelectMany(j => Metrics.Select(m => Area(j, m)))];
    public static bool Limit(string? area, string? text, out decimal value) => PermitToWorkPolicy.Decimal(text, out value) && value >= 0 &&
        value <= (area?.EndsWith(Wave, StringComparison.Ordinal) == true ? MaxMetres : area?.EndsWith(Visibility, StringComparison.Ordinal) == true ? MaxMiles : MaxKnots);

    // Null: a type of work with only some of its five limits, a limit given twice or not a number, or a gust limit below the wind limit. Types without any limit stay out.
    public static IReadOnlyDictionary<string, TugWeatherLimits>? Limits(IEnumerable<(string? Area, string? Text)> items)
    {
        var all = items.ToArray(); var result = new Dictionary<string, TugWeatherLimits>(StringComparer.Ordinal);
        foreach (var job in TugRequestPolicy.JobTypes)
        {
            var own = Metrics.Select(m => all.Where(i => i.Area == Area(job, m)).ToArray()).ToArray();
            if (own.All(o => o.Length == 0)) continue;
            var values = new decimal[Metrics.Length];
            for (var i = 0; i < Metrics.Length; i++) if (own[i].Length != 1 || !Limit(own[i][0].Area, own[i][0].Text, out values[i])) return null;
            if (values[1] < values[0]) return null;
            result[job] = new(values[0], values[1], values[2], values[3], values[4]);
        }
        return result.Count == 0 ? null : result;
    }

    private static bool Text(string? value, int max, bool lines = false) => value is { Length: > 0 } && value.Length <= max && value.Trim() == value && !value.Any(c => char.IsControl(c) && !(lines && c is '\r' or '\n' or '\t'));
    private static bool Value(decimal? value, decimal max) => value is null || value >= 0 && value <= max && decimal.Round(value.Value, 2) == value;
    // The fields that cannot be stored, by the name a person knows them by.
    public static string[] Invalid(TugWeatherInputs x, DateTimeOffset now)
    {
        var errors = new List<string>();
        if (!Kinds.Contains(x.Kind, StringComparer.Ordinal)) errors.Add("kind");
        if (!Text(x.Source, SourceMax)) errors.Add("source");
        if (!Text(x.Location, LocationMax)) errors.Add("location");
        if (x.Notes != null && !Text(x.Notes, NotesMax, true)) errors.Add("notes");
        if (x.IssuedAt > now) errors.Add("issued_at");
        if (x.ValidTo <= x.ValidFrom || x.ValidTo - x.ValidFrom > TimeSpan.FromDays(MaxSpanDays)) errors.Add("valid_to");
        // 60.02 paragraph 173: nobody has measured the future. A forecast that ended before it was issued forecasts nothing.
        else if (x.Kind == Observation && x.ValidTo > x.IssuedAt || x.Kind == Forecast && x.ValidTo <= x.IssuedAt) errors.Add("valid_to");
        if (!Value(x.WindKnots, MaxKnots)) errors.Add("wind");
        if (!Value(x.GustKnots, MaxKnots) || x.GustKnots < x.WindKnots) errors.Add("gust");
        if (!Value(x.WaveMetres, MaxMetres)) errors.Add("wave");
        if (!Value(x.VisibilityMiles, MaxMiles)) errors.Add("visibility");
        if (!Value(x.CurrentKnots, MaxKnots)) errors.Add("current");
        return [.. errors];
    }

    // The same source replaces its own earlier statement for the same place and time. Different sources and places stand side by side and the worst one counts.
    private static string Series(TugWeatherReading r) => string.Join('\n', r.Kind, r.Source.Trim().ToUpperInvariant(), r.Location.Trim().ToUpperInvariant());

    // Readings null: a source could not be read. PASS only when the whole window is covered by fresh records that give every value within the approved limits.
    public static TugReadinessCheck[] Checks(IReadOnlyCollection<TugWeatherReading>? readings, TugWeatherRule? rule, string? jobType, DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        TugReadinessCheck Check(string result, string reason, TugWeatherReading? r = null) => new("weather", result, reason, true, r?.Id, r?.Revision);
        var result = new List<TugReadinessCheck>(); var used = new List<TugWeatherReading>(); TugWeatherLimits? limits = null;
        if (rule == null) result.Add(Check(TugReadinessEngine.Unknown, "WeatherLimitSettingMissing"));
        else if (jobType == null) result.Add(Check(TugReadinessEngine.Unknown, "WeatherOperationTypeMissing") with { SourceId = rule.Id, SourceRevision = rule.Revision });
        else if (!rule.Limits.TryGetValue(jobType, out limits)) result.Add(Check(TugReadinessEngine.Unknown, "WeatherLimitMissingForOperation") with { SourceId = rule.Id, SourceRevision = rule.Revision });
        if (readings == null) return [.. result, Check(TugReadinessEngine.Unknown, "WeatherSourceUnavailable")];
        if (readings.Count > MaxRecords) return [.. result, Check(TugReadinessEngine.Unknown, "WeatherRecordLimitExceeded")];
        if (end <= start) return [.. result, Check(TugReadinessEngine.Unknown, "WeatherWindowInvalid")];
        var inside = readings.Where(r => r.ValidFrom < end && r.ValidTo > start).ToArray();
        if (inside.Length == 0) return [.. result, Check(TugReadinessEngine.Unknown, readings.Count == 0 ? "WeatherRecordMissing" : "WeatherWindowNotCovered")];
        // Without an approved setting there is no allowed age, so nothing can be called fresh.
        bool Fresh(TugWeatherReading r) => rule != null && r.IssuedAt <= now && now - r.IssuedAt <= TimeSpan.FromMinutes(rule.MaximumAgeMinutes);
        var points = inside.SelectMany(r => new[] { r.ValidFrom, r.ValidTo }).Where(t => t > start && t < end).Append(start).Append(end).Distinct().Order().ToArray();
        for (var i = 0; i + 1 < points.Length; i++)
        {
            var covering = inside.Where(r => r.ValidFrom <= points[i] && r.ValidTo >= points[i + 1]).ToArray();
            if (covering.Length == 0) { result.Add(Check(TugReadinessEngine.Unknown, "WeatherWindowNotCovered")); continue; }
            if (rule == null) continue;
            var latest = covering.GroupBy(Series).Select(g => g.OrderByDescending(r => r.IssuedAt).ThenByDescending(r => r.Revision).ThenBy(r => r.Id).First()).ToArray();
            var fresh = latest.Where(Fresh).ToArray();
            if (fresh.Length == 0) { result.Add(Check(TugReadinessEngine.Unknown, "WeatherRecordStale", latest.OrderByDescending(r => r.IssuedAt).ThenBy(r => r.Id).First())); continue; }
            used.AddRange(fresh);
            foreach (var r in fresh)
                foreach (var (metric, value, over) in new (string, decimal?, bool)[] { ("Wind", r.WindKnots, r.WindKnots > limits?.WindKnots), ("Gust", r.GustKnots, r.GustKnots > limits?.GustKnots), ("Wave", r.WaveMetres, r.WaveMetres > limits?.WaveMetres),
                    ("Visibility", r.VisibilityMiles, r.VisibilityMiles < limits?.VisibilityMiles), ("WaterCurrent", r.CurrentKnots, r.CurrentKnots > limits?.CurrentKnots) })
                    if (value == null) result.Add(Check(TugReadinessEngine.Unknown, "WeatherValueMissing:" + metric, r));
                    else if (over) result.Add(Check(TugReadinessEngine.Fail, metric == "Visibility" ? "WeatherBelowLimit:Visibility" : "WeatherAboveLimit:" + metric, r));
        }
        return result.Count > 0 ? [.. result.Distinct()] : 
            // A decision is bound to every record and to the version of the limits it rests on: a correction or a new limit makes it stale.
            [Check(TugReadinessEngine.Pass, "WholeWindowWithinApprovedLimits") with { SourceId = rule!.Id, SourceRevision = rule.Revision }, .. used.DistinctBy(r => r.Id).Select(r => Check(TugReadinessEngine.Pass, "WholeWindowWithinApprovedLimits", r))];
    }
}
