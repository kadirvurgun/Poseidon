using Poseidon.Domain;
using Xunit;
namespace Poseidon.Domain.Tests;

// NP-02: weather of a towage window against the approved limits of the company, and the GO of the Tug Master. FICTIONAL numbers only.
[Trait("Requirement", "NP-02")]
public sealed class TugWeatherPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero), Start = Now.AddHours(2), End = Now.AddHours(8);
    private static readonly TugWeatherRule Rule = new(Guid.NewGuid(), 3, 360, new Dictionary<string, TugWeatherLimits> { ["Harbour Towage"] = new(25, 35, 1.5m, 1, 2) });
    private static TugWeatherReading Reading(DateTimeOffset? from = null, DateTimeOffset? to = null, DateTimeOffset? issued = null, string source = "FICTIONAL office", string location = "FICTIONAL bay") =>
        new(Guid.NewGuid(), 1, TugWeatherPolicy.Forecast, source, location, issued ?? Now.AddHours(-1), from ?? Start, to ?? End, 10, 15, 0.5m, 5, 1);
    private static TugReadinessCheck[] Checks(TugWeatherReading[]? r, TugWeatherRule? rule, string? job = "Harbour Towage") => TugWeatherPolicy.Checks(r, rule, job, Start, End, Now);
    private static TugReadinessOutcome Outcome(TugReadinessCheck[] weather) => TugReadinessEngine.Evaluate([.. weather, .. TugReadinessEngine.Categories.Where(c => c != "weather").Select(c => new TugReadinessCheck(c, TugReadinessEngine.Pass, "FictionalPass"))]);
    private static string? Go(TugReadinessCheck[] weather) => TugReadinessDecisionPolicy.Refusal("GO", Outcome(weather).State, "FICTIONAL reason of the Tug Master");

    [Fact]
    public void Fresh_records_over_the_whole_window_within_the_limits_allow_a_GO()
    {
        Assert.Null(Go(Checks([Reading()], Rule)));
        // Two records that meet exactly cover the window together, and every value may reach its limit.
        Assert.Null(Go(Checks([Reading(to: Start.AddHours(3)), Reading(from: Start.AddHours(3)) with { WindKnots = 25, GustKnots = 35, WaveMetres = 1.5m, VisibilityMiles = 1, CurrentKnots = 2 }], Rule)));
        // A record is fresh up to exactly the greatest age.
        Assert.Null(Go(Checks([Reading(issued: Now.AddMinutes(-360))], Rule)));
    }

    public static TheoryData<string, string, string> Gaps() => new()
    {
        { "none", "UNKNOWN", "WeatherRecordMissing" }, { "outside", "UNKNOWN", "WeatherWindowNotCovered" }, { "gap", "UNKNOWN", "WeatherWindowNotCovered" }, { "late", "UNKNOWN", "WeatherWindowNotCovered" }, { "stale", "UNKNOWN", "WeatherRecordStale" },
        { "unreadable", "UNKNOWN", "WeatherSourceUnavailable" }, { "norule", "UNKNOWN", "WeatherLimitSettingMissing" }, { "nojob", "UNKNOWN", "WeatherOperationTypeMissing" }, { "otherjob", "UNKNOWN", "WeatherLimitMissingForOperation" }, { "toomany", "UNKNOWN", "WeatherRecordLimitExceeded" },
        { "nowind", "UNKNOWN", "WeatherValueMissing:Wind" }, { "nogust", "UNKNOWN", "WeatherValueMissing:Gust" }, { "nowave", "UNKNOWN", "WeatherValueMissing:Wave" }, { "novisibility", "UNKNOWN", "WeatherValueMissing:Visibility" }, { "nocurrent", "UNKNOWN", "WeatherValueMissing:WaterCurrent" },
        { "wind", "FAIL", "WeatherAboveLimit:Wind" }, { "gust", "FAIL", "WeatherAboveLimit:Gust" }, { "wave", "FAIL", "WeatherAboveLimit:Wave" }, { "visibility", "FAIL", "WeatherBelowLimit:Visibility" }, { "current", "FAIL", "WeatherAboveLimit:WaterCurrent" }
    };

    [Theory, MemberData(nameof(Gaps))]
    public void Every_single_missing_fact_or_excess_refuses_the_GO_and_names_itself(string gap, string result, string reason)
    {
        var r = Reading(); var checks = gap switch
        {
            "none" => Checks([], Rule), "outside" => Checks([Reading(End, End.AddHours(2))], Rule), "gap" => Checks([Reading(to: Start.AddHours(2)), Reading(from: Start.AddHours(2).AddMinutes(1))], Rule), "late" => Checks([Reading(from: Start.AddMinutes(1))], Rule),
            "stale" => Checks([Reading(issued: Now.AddMinutes(-361))], Rule), "unreadable" => Checks(null, Rule), "norule" => Checks([r], null), "nojob" => Checks([r], Rule, null), "otherjob" => Checks([r], Rule, "Escort"),
            "toomany" => Checks([.. Enumerable.Range(0, TugWeatherPolicy.MaxRecords + 1).Select(_ => r)], Rule),
            "nowind" => Checks([r with { WindKnots = null }], Rule), "nogust" => Checks([r with { GustKnots = null }], Rule), "nowave" => Checks([r with { WaveMetres = null }], Rule), "novisibility" => Checks([r with { VisibilityMiles = null }], Rule), "nocurrent" => Checks([r with { CurrentKnots = null }], Rule),
            "wind" => Checks([r with { WindKnots = 25.01m }], Rule), "gust" => Checks([r with { GustKnots = 35.01m }], Rule), "wave" => Checks([r with { WaveMetres = 1.51m }], Rule), "visibility" => Checks([r with { VisibilityMiles = 0.99m }], Rule), _ => Checks([r with { CurrentKnots = 2.01m }], Rule)
        };
        Assert.Equal("tug_go_not_permitted", Go(checks)); var only = Assert.Single(checks); Assert.Equal(("weather", result, reason), (only.Category, only.Result, only.Reason));
    }

    [Fact]
    public void The_newest_issue_of_one_source_counts_and_the_worst_of_several_sources()
    {
        var old = Reading(issued: Now.AddHours(-3)) with { WindKnots = 30, GustKnots = 34 };
        Assert.Null(Go(Checks([old, Reading()], Rule)));
        Assert.Contains(Checks([old with { Source = "Another FICTIONAL office" }, Reading()], Rule), c => c.Reason == "WeatherAboveLimit:Wind" && c.SourceId == old.Id);
        Assert.Contains(Checks([old with { Location = "FICTIONAL open sea" }, Reading()], Rule), c => c.Reason == "WeatherAboveLimit:Wind");
        // A newer record that says worse replaces a better one.
        Assert.Contains(Checks([Reading(issued: Now.AddHours(-2)), old with { IssuedAt = Now }], Rule), c => c.Reason == "WeatherAboveLimit:Wind");
    }

    [Fact]
    public void A_correction_or_a_new_limit_changes_the_assessment_that_a_decision_is_bound_to()
    {
        var r = Reading(); var hash = Outcome(Checks([r], Rule)).Hash;
        Assert.NotEqual(hash, Outcome(Checks([r with { Revision = 2, WindKnots = 11 }], Rule)).Hash); Assert.NotEqual(hash, Outcome(Checks([r], Rule with { Revision = 4 })).Hash);
    }

    [Fact]
    public void Nobody_measures_the_future_and_impossible_values_are_refused()
    {
        var x = new TugWeatherInputs(TugWeatherPolicy.Forecast, "FICTIONAL office", Now.AddHours(-1), Start, End, "FICTIONAL bay", 10, 15, 0.5m, 5, 1, null);
        Assert.Empty(TugWeatherPolicy.Invalid(x, Now)); Assert.Empty(TugWeatherPolicy.Invalid(x with { WindKnots = null, GustKnots = null, WaveMetres = null, VisibilityMiles = null, CurrentKnots = null }, Now));
        Assert.Equal(["valid_to"], TugWeatherPolicy.Invalid(x with { Kind = TugWeatherPolicy.Observation }, Now)); Assert.Empty(TugWeatherPolicy.Invalid(x with { Kind = TugWeatherPolicy.Observation, ValidFrom = Now.AddHours(-2), ValidTo = Now.AddHours(-1) }, Now));
        Assert.Equal(["issued_at"], TugWeatherPolicy.Invalid(x with { IssuedAt = Now.AddMinutes(1) }, Now)); Assert.Equal(["valid_to"], TugWeatherPolicy.Invalid(x with { ValidTo = Start }, Now)); Assert.Equal(["gust"], TugWeatherPolicy.Invalid(x with { GustKnots = 9 }, Now));
        Assert.Equal(["kind", "source", "location", "wave"], TugWeatherPolicy.Invalid(x with { Kind = "GUESS", Source = " ", Location = "", WaveMetres = -1 }, Now)); Assert.Equal(["wind"], TugWeatherPolicy.Invalid(x with { WindKnots = 10.123m }, Now));
    }

    [Fact]
    public void The_limit_setting_needs_all_five_limits_of_a_type_of_work_and_a_greatest_age()
    {
        RuleItem[] Items(string job) => [.. TugWeatherPolicy.Metrics.Select((m, i) => new RuleItem("L" + i, (i + 1).ToString(), TugWeatherPolicy.Area(job, m), null, null))];
        var c = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL", ValidityMinutes = 360, Items = Items("Harbour Towage") }; const string kind = CompanyRulePolicy.TugWeather;
        Assert.True(CompanyRulePolicy.ValidDraft(kind, c)); Assert.Empty(CompanyRulePolicy.Missing(kind, c)); Assert.Equal(["validity"], CompanyRulePolicy.Missing(kind, c with { ValidityMinutes = null }));
        var half = c with { Items = [.. Items("Harbour Towage").Skip(1)] }; Assert.True(CompanyRulePolicy.ValidDraft(kind, half)); Assert.Contains("limits", CompanyRulePolicy.Missing(kind, half));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, c with { Items = [new("L", "strong", TugWeatherPolicy.Areas[0], null, null)] }));
        Assert.Equal(["Harbour Towage"], TugWeatherPolicy.Limits(c.Items.Select(i => (i.Area, i.Text)))!.Keys); Assert.Equal(TugRequestPolicy.JobTypes.Length * 5, TugWeatherPolicy.Areas.Distinct().Count());
    }

    [Fact]
    public void Open_questions_are_answered_only_by_the_qualified_record_they_ask_for()
    {
        TugReadinessCheck[] crew = [.. TugCrewCompetencePolicy.Criteria.Select(c => new TugReadinessCheck(c == TugCrewCompetencePolicy.MinimumManning ? "crew" : "crew_competence", TugReadinessEngine.Pass, c + ":Fictional"))];
        Assert.True(TugReadinessEvidencePolicy.CrewProven(true, crew)); Assert.False(TugReadinessEvidencePolicy.CrewProven(false, crew)); Assert.False(TugReadinessEvidencePolicy.CrewProven(true, [])); Assert.False(TugReadinessEvidencePolicy.CrewProven(true, crew[1..]));
        for (var i = 0; i < crew.Length; i++) { var one = crew.ToArray(); one[i] = one[i] with { Result = TugReadinessEngine.Unknown }; Assert.False(TugReadinessEvidencePolicy.CrewProven(true, one)); one[i] = one[i] with { Result = TugReadinessEngine.Condition }; Assert.False(TugReadinessEvidencePolicy.CrewProven(true, one)); }
        TugReadinessCheck Fact(string reason, string result = TugReadinessEngine.Unknown) => new("crew", result, reason); var asked = Fact("CrewAssignment:ManningFitnessRestCompetenceQualificationRequired");
        Assert.Equal(TugReadinessEngine.Pass, TugReadinessEvidencePolicy.Crew(asked, true).Result); Assert.Equal(asked, TugReadinessEvidencePolicy.Crew(asked, false));
        foreach (var other in new[] { Fact("Crew:CrewCoverageMissing"), Fact("Crew:CurrentCrewCertificateAccessRequired"), Fact("CrewCertificate:DeclaredCertificateExpiresBeforeWindowEnd", TugReadinessEngine.Fail) }) Assert.Equal(other, TugReadinessEvidencePolicy.Crew(other, true));

        var asset = new TugReadinessCheck("equipment", TugReadinessEngine.Unknown, "Equipment:EquipmentConditionQualificationRequired", true, Guid.NewGuid(), 2); var changed = Now;
        string State((string, DateTimeOffset?)[] items, DateTimeOffset? at) => TugReadinessEvidencePolicy.Equipment(asset, items, at).Result;
        Assert.Equal(TugReadinessEngine.Pass, State([(TugReadinessEngine.Pass, Now)], changed));
        // Not linked, one linked record open, verified before the last change, or a change nobody can date: still a question.
        Assert.Equal(TugReadinessEngine.Unknown, State([], changed)); Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, Now), (TugReadinessEngine.Condition, Now)], changed));
        Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, Now.AddMinutes(-1))], changed)); Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, Now)], null)); Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, null)], changed));
    }
}
