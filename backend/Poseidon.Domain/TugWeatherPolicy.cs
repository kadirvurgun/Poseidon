using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// What a person writes down from a named source. Units are fixed: knots, metres and nautical miles. A value that the source does not give stays null.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TugWeatherInputs([property: JsonRequired] string Kind, [property: JsonRequired] string Source, [property: JsonRequired] DateTimeOffset IssuedAt, [property: JsonRequired] DateTimeOffset ValidFrom,
    [property: JsonRequired] DateTimeOffset ValidTo, [property: JsonRequired] string Location, decimal? WindKnots, decimal? GustKnots, decimal? WaveMetres, decimal? VisibilityMiles, decimal? CurrentKnots, string? Notes)
{ public override string ToString() => nameof(TugWeatherInputs); }
// One current record as the check reads it, wherever it came from (a person today, a provider adapter later).
// JobRevision and Area: the revision of the request and its operation area when the record was written.
public sealed record TugWeatherReading(Guid Id, long Revision, string State, long JobRevision, string? Area, string Kind, string Source, string Location, DateTimeOffset IssuedAt, DateTimeOffset ValidFrom, DateTimeOffset ValidTo,
    decimal? WindKnots, decimal? GustKnots, decimal? WaveMetres, decimal? VisibilityMiles, decimal? CurrentKnots);
public sealed record TugWeatherLimits(decimal WindKnots, decimal GustKnots, decimal WaveMetres, decimal VisibilityMiles, decimal CurrentKnots);
public sealed record TugWeatherJob(string? Type, string? Area, long Revision);
// MaximumAge: of a forecast since it was issued. ObservationAge: since the observation ended. StartWithin: how long before the planned start an observation may end.
public sealed record TugWeatherRule(Guid Id, long Revision, int MaximumAgeMinutes, int ObservationAgeMinutes, int StartWithinMinutes, IReadOnlyDictionary<string, TugWeatherLimits> Limits);

// NP-02. 60.02 Rev2 §9 (paragraph 172-181, 194, 412-413): the whole planned window is evaluated against a forecast and the start against a current observation. A missing
// metric is UNKNOWN, a known excess is FAIL, equality is within the limit. The limits are the company's, never a default of the product.
public static class TugWeatherPolicy
{
    public const string SourceLocator = "60.02/paragraph:172-181,194,412-413";
    public const string Forecast = "FORECAST", Observation = "OBSERVATION";
    public static readonly string[] Kinds = [Forecast, Observation];
    public const string Draft = "DRAFT", Verified = "VERIFIED", Returned = "RETURNED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Verified, Returned, Withdrawn], Actions = ["CREATE", "CORRECT", "VERIFY", "RETURN", "WITHDRAW"];
    public const int SourceMax = 200, LocationMax = 200, NotesMax = 2000, MaxRecords = 200, MaxSpanDays = 16, MaxObservationMinutes = 1440;
    public const decimal MaxKnots = 250, MaxMetres = 40, MaxMiles = 100;
    public const string Wind = "WIND_MAX", Gust = "GUST_MAX", Wave = "WAVE_MAX", Visibility = "VISIBILITY_MIN", Current = "CURRENT_MAX";
    public static readonly string[] Metrics = [Wind, Gust, Wave, Visibility, Current];

    // Areas of the company rule: one limit of one type of work, for example HARBOUR_TOWAGE__WIND_MAX.
    private const string Separator = "__";
    public static string Operation(string jobType) => jobType.ToUpperInvariant().Replace(' ', '_');
    public static string Area(string jobType, string metric) => Operation(jobType) + Separator + metric;
    // Two times that belong to every type of work, in whole minutes.
    public const string ObservationAge = "OBSERVATION_MAX_AGE_MINUTES", StartWithin = "OBSERVATION_BEFORE_START_MINUTES";
    public static readonly string[] Areas = [.. TugRequestPolicy.JobTypes.SelectMany(j => Metrics.Select(m => Area(j, m))), ObservationAge, StartWithin];
    public static bool Limit(string? area, string? text, out decimal value) => PermitToWorkPolicy.Decimal(text, out value) && value >= 0 && (area is ObservationAge or StartWithin ? value is >= 5 and <= MaxObservationMinutes && decimal.Truncate(value) == value :
        value <= (area?.EndsWith(Wave, StringComparison.Ordinal) == true ? MaxMetres : area?.EndsWith(Visibility, StringComparison.Ordinal) == true ? MaxMiles : MaxKnots));
    public static (int Age, int StartWithin)? Times(IEnumerable<(string? Area, string? Text)> items)
    {
        var all = items.ToArray(); var own = new[] { ObservationAge, StartWithin }.Select(a => all.Where(i => i.Area == a).ToArray()).ToArray();
        return own.All(o => o.Length == 1) && Limit(ObservationAge, own[0][0].Text, out var age) && Limit(StartWithin, own[1][0].Text, out var within) ? ((int)age, (int)within) : null;
    }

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

    private static string Norm(string text) => string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    // Readings null: a source could not be read. PASS needs both halves of 60.02 paragraph 179 and 194, for every place that is named: a fresh forecast over the whole planned
    // window, and a current observation near the start. Records of one place never fill a hole of another place. Only a record that a second person verified counts, and only for the
    // request revision and the area it was written for.
    public static TugReadinessCheck[] Checks(IReadOnlyCollection<TugWeatherReading>? readings, TugWeatherRule? rule, TugWeatherJob job, DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        TugReadinessCheck Check(string result, string reason, TugWeatherReading? r = null) => new("weather", result, reason, true, r?.Id, r?.Revision);
        const string U = TugReadinessEngine.Unknown; var result = new List<TugReadinessCheck>(); var used = new List<TugWeatherReading>(); TugWeatherLimits? limits = null;
        if (rule == null) result.Add(Check(U, "WeatherLimitSettingMissing"));
        else if (job.Type == null) result.Add(Check(U, "WeatherOperationTypeMissing") with { SourceId = rule.Id, SourceRevision = rule.Revision });
        else if (!rule.Limits.TryGetValue(job.Type, out limits)) result.Add(Check(U, "WeatherLimitMissingForOperation") with { SourceId = rule.Id, SourceRevision = rule.Revision });
        if (string.IsNullOrWhiteSpace(job.Area)) result.Add(Check(U, "WeatherAreaMissing"));
        if (readings == null) return [.. result, Check(U, "WeatherSourceUnavailable")];
        if (readings.Count > MaxRecords) return [.. result, Check(U, "WeatherRecordLimitExceeded")];
        if (end <= start) return [.. result, Check(U, "WeatherWindowInvalid")];

        // Without an approved setting there is no allowed age, so nothing can be called fresh.
        var forecastAge = TimeSpan.FromMinutes(rule?.MaximumAgeMinutes ?? 0); var observationAge = TimeSpan.FromMinutes(rule?.ObservationAgeMinutes ?? MaxObservationMinutes);
        bool Touches(TugWeatherReading r) => r.Kind == Forecast ? r.ValidFrom < end && r.ValidTo > start : r.Kind != Observation || now - r.ValidTo <= observationAge;
        bool Own(TugWeatherReading r) => r.JobRevision == job.Revision && r.Area != null && job.Area != null && Norm(r.Area) == Norm(job.Area);
        var touching = readings.Where(r => r.State != Withdrawn && Touches(r)).ToArray(); var own = touching.Where(Own).ToArray();
        // Something that nobody checked yet may say that it is worse than the verified records do.
        foreach (var r in own.Where(r => r.State != Verified || !Kinds.Contains(r.Kind, StringComparer.Ordinal))) result.Add(Check(U, "WeatherRecordAwaitingVerification", r));
        var verified = own.Where(r => r.State == Verified && Kinds.Contains(r.Kind, StringComparer.Ordinal)).ToArray();
        if (verified.Length == 0)
        {
            if (own.Length == 0) result.Add(Check(U, touching.Length > 0 ? "WeatherRecordForOtherRequest" : readings.Any(r => r.Kind == Forecast && r.State != Withdrawn) ? "WeatherWindowNotCovered" : "WeatherRecordMissing"));
            return [.. result];
        }

        void Values(TugWeatherReading r)
        {
            used.Add(r);
            foreach (var (metric, value, over) in new (string, decimal?, bool)[] { ("Wind", r.WindKnots, r.WindKnots > limits?.WindKnots), ("Gust", r.GustKnots, r.GustKnots > limits?.GustKnots), ("Wave", r.WaveMetres, r.WaveMetres > limits?.WaveMetres),
                ("Visibility", r.VisibilityMiles, r.VisibilityMiles < limits?.VisibilityMiles), ("WaterCurrent", r.CurrentKnots, r.CurrentKnots > limits?.CurrentKnots) })
                if (value == null) result.Add(Check(U, "WeatherValueMissing:" + metric, r));
                else if (over) result.Add(Check(TugReadinessEngine.Fail, metric == "Visibility" ? "WeatherBelowLimit:Visibility" : "WeatherAboveLimit:" + metric, r));
        }
        foreach (var place in verified.GroupBy(r => Norm(r.Location)).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var forecasts = place.Where(r => r.Kind == Forecast).ToArray();
            var points = forecasts.SelectMany(r => new[] { r.ValidFrom, r.ValidTo }).Where(t => t > start && t < end).Append(start).Append(end).Distinct().Order().ToArray();
            for (var i = 0; i + 1 < points.Length; i++)
            {
                var covering = forecasts.Where(r => r.ValidFrom <= points[i] && r.ValidTo >= points[i + 1]).ToArray();
                if (covering.Length == 0) { result.Add(Check(U, "WeatherWindowNotCovered")); continue; }
                if (rule == null) continue;
                // A source replaces its own earlier statement. Different sources stand side by side and the worst one counts.
                var latest = covering.GroupBy(r => Norm(r.Source)).Select(g => g.OrderByDescending(r => r.IssuedAt).ThenByDescending(r => r.Revision).ThenBy(r => r.Id).First()).ToArray();
                var fresh = latest.Where(r => r.IssuedAt <= now && now - r.IssuedAt <= forecastAge).ToArray();
                if (fresh.Length == 0) { result.Add(Check(U, "WeatherRecordStale", latest.OrderByDescending(r => r.IssuedAt).ThenBy(r => r.Id).First())); continue; }
                foreach (var r in fresh) Values(r);
            }
            // An observation is as old as the moment it ends at, not as the moment it was written down.
            var seen = readings.Where(r => r.Kind == Observation && r.State == Verified && Own(r) && Norm(r.Location) == place.Key && r.ValidTo <= now && r.IssuedAt <= now)
                .GroupBy(r => Norm(r.Source)).Select(g => g.OrderByDescending(r => r.ValidTo).ThenByDescending(r => r.IssuedAt).ThenBy(r => r.Id).First()).ToArray();
            if (seen.Length == 0) { result.Add(Check(U, "WeatherObservationMissing")); continue; }
            if (rule == null) continue;
            var newest = seen.OrderByDescending(r => r.ValidTo).ThenBy(r => r.Id).First(); var current = seen.Where(r => now - r.ValidTo <= observationAge).ToArray();
            if (current.Length == 0) { result.Add(Check(U, "WeatherObservationStale", newest)); continue; }
            if (current.All(r => r.ValidTo < start - TimeSpan.FromMinutes(rule.StartWithinMinutes))) { result.Add(Check(U, "WeatherObservationNotNearStart", newest)); continue; }
            // One of them is near the start; a worse one from another source that is still current counts too.
            foreach (var r in current) Values(r);
        }
        return result.Count > 0 ? [.. result.Distinct()] :
            // A decision is bound to every record and to the version of the limits it rests on: a correction or a new limit makes it stale.
            [Check(TugReadinessEngine.Pass, "WholeWindowWithinApprovedLimits") with { SourceId = rule!.Id, SourceRevision = rule.Revision }, .. used.DistinctBy(r => r.Id).Select(r => Check(TugReadinessEngine.Pass, "WholeWindowWithinApprovedLimits", r))];
    }

    // 60.02 paragraph 180: another person compares the record with its source. Whoever wrote any revision of it is not that person.
    public static bool Authored(string action) => action is "CREATE" or "CORRECT";
    public static string? Review(string state, string decision, Guid actor, IReadOnlyCollection<Guid> authors) => decision is not ("VERIFY" or "RETURN") ? "invalid_request" : state != Draft ? "invalid_state" :
        actor == Guid.Empty || authors.Contains(actor) ? "separation_of_duties" : null;
    public static string After(string action) => action switch { "VERIFY" => Verified, "RETURN" => Returned, "WITHDRAW" => Withdrawn, _ => Draft };
}
