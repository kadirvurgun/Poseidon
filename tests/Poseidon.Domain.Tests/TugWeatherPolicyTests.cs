using Poseidon.Domain;
using Xunit;
namespace Poseidon.Domain.Tests;

// NP-02: weather of a towage window against the approved limits of the company, and the GO of the Tug Master. FICTIONAL numbers only.
[Trait("Requirement", "NP-02")]
public sealed class TugWeatherPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero), Start = Now.AddHours(2), End = Now.AddHours(8);
    private static readonly TugWeatherRule Rule = new(Guid.NewGuid(), 3, 360, 60, 135, new Dictionary<string, TugWeatherLimits> { ["Harbour Towage"] = new(25, 35, 1.5m, 1, 2) });
    private static TugWeatherReading Reading(DateTimeOffset? from = null, DateTimeOffset? to = null, DateTimeOffset? issued = null, string source = "FICTIONAL office", string location = "FICTIONAL bay") =>
        new(Guid.NewGuid(), 1, TugWeatherPolicy.Verified, 4, "FICTIONAL harbour", TugWeatherPolicy.Forecast, source, location, issued ?? Now.AddHours(-1), from ?? Start, to ?? End, 10, 15, 0.5m, 5, 1);
    private static readonly TugWeatherJob Job = new("Harbour Towage", "FICTIONAL harbour", 4);
    // What was seen until a quarter of an hour ago, at the same place.
    private static readonly TugWeatherReading Seen = Reading(Now.AddMinutes(-30), Now.AddMinutes(-15), Now.AddMinutes(-10), "FICTIONAL tug") with { Kind = TugWeatherPolicy.Observation };
    private static TugReadinessCheck[] All(TugWeatherReading[]? r, TugWeatherRule? rule = null, TugWeatherJob? job = null) => TugWeatherPolicy.Checks(r, rule ?? Rule, job ?? Job, Start, End, Now);
    private static TugReadinessCheck[] Checks(TugWeatherReading[]? r, TugWeatherRule? rule, string? job = "Harbour Towage") => TugWeatherPolicy.Checks(r == null ? null : [.. r, Seen], rule, Job with { Type = job }, Start, End, Now);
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
            "none" => All([]), "outside" => Checks([Reading(End, End.AddHours(2))], Rule), "gap" => Checks([Reading(to: Start.AddHours(2)), Reading(from: Start.AddHours(2).AddMinutes(1))], Rule), "late" => Checks([Reading(from: Start.AddMinutes(1))], Rule),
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
        RuleItem[] Items(string job) => [.. TugWeatherPolicy.Metrics.Select((m, i) => new RuleItem("L" + i, (i + 1).ToString(), TugWeatherPolicy.Area(job, m), null, null)), new("AGE", "60", TugWeatherPolicy.ObservationAge, null, null), new("BEFORE", "120", TugWeatherPolicy.StartWithin, null, null)];
        var c = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL", ValidityMinutes = 360, Items = Items("Harbour Towage") }; const string kind = CompanyRulePolicy.TugWeather;
        Assert.True(CompanyRulePolicy.ValidDraft(kind, c)); Assert.Empty(CompanyRulePolicy.Missing(kind, c)); Assert.Equal(["validity"], CompanyRulePolicy.Missing(kind, c with { ValidityMinutes = null }));
        var half = c with { Items = [.. Items("Harbour Towage").Skip(1)] }; Assert.True(CompanyRulePolicy.ValidDraft(kind, half)); Assert.Contains("limits", CompanyRulePolicy.Missing(kind, half));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, c with { Items = [new("L", "strong", TugWeatherPolicy.Areas[0], null, null)] }));
        Assert.Equal(["Harbour Towage"], TugWeatherPolicy.Limits(c.Items.Select(i => (i.Area, i.Text)))!.Keys); Assert.Equal(TugRequestPolicy.JobTypes.Length * 5 + 2, TugWeatherPolicy.Areas.Distinct().Count());
        // The two times of an observation are part of the setting, in whole minutes between 5 and a day.
        Assert.Contains("limits", CompanyRulePolicy.Missing(kind, c with { Items = [.. c.Items.SkipLast(1)] })); foreach (var text in new[] { "4", "1441", "10.5" }) Assert.False(TugWeatherPolicy.Limit(TugWeatherPolicy.ObservationAge, text, out _));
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
        string State((string, DateTimeOffset?)[] found, DateTimeOffset? at) => TugReadinessEvidencePolicy.Equipment(asset, [.. found.Select(f => (TowEquipmentPolicy.OtherEquipment, f.Item1, f.Item2))], at).Result;
        Assert.Equal(TugReadinessEngine.Pass, State([(TugReadinessEngine.Pass, Now)], changed));
        // Not linked, one linked record open, verified before the last change, or a change nobody can date: still a question.
        Assert.Equal(TugReadinessEngine.Unknown, State([], changed)); Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, Now), (TugReadinessEngine.Condition, Now)], changed));
        Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, Now.AddMinutes(-1))], changed)); Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, Now)], null)); Assert.Equal(TugReadinessEngine.Unknown, State([(TugReadinessEngine.Pass, null)], changed));
        // A verified fender that somebody linked to the main engine says nothing about the main engine; a failed one still keeps the question open.
        Assert.Equal(TugReadinessEngine.Unknown, TugReadinessEvidencePolicy.Equipment(asset, [("Fender", TugReadinessEngine.Pass, Now)], changed).Result);
        Assert.Equal(TugReadinessEngine.Unknown, TugReadinessEvidencePolicy.Equipment(asset, [(TowEquipmentPolicy.OtherEquipment, TugReadinessEngine.Pass, Now), ("Fender", TugReadinessEngine.Fail, Now)], changed).Result);
    }

    // QA finding 1: 60.02 paragraph 179, 194, 412-413. A forecast alone is not the weather at the start.
    [Fact]
    public void A_GO_needs_the_forecast_and_a_current_observation_near_the_start()
    {
        Assert.Null(Go(All([Reading(), Seen])));
        void Open(string result, string reason, params TugWeatherReading[] r) { var c = All(r); Assert.Equal("tug_go_not_permitted", Go(c)); var only = Assert.Single(c); Assert.Equal((result, reason), (only.Result, only.Reason)); }
        Open("UNKNOWN", "WeatherObservationMissing", Reading()); Open("UNKNOWN", "WeatherWindowNotCovered", Seen);
        Open("FAIL", "WeatherAboveLimit:Wind", Reading(), Seen with { WindKnots = 60, GustKnots = 35 });
        Open("UNKNOWN", "WeatherObservationStale", Reading(), Seen with { ValidTo = Now.AddMinutes(-61), ValidFrom = Now.AddMinutes(-90) });
        // Written down now, but seen long ago: the time of the observation counts.
        Open("UNKNOWN", "WeatherObservationStale", Reading(), Seen with { ValidTo = Now.AddMinutes(-61), ValidFrom = Now.AddMinutes(-90), IssuedAt = Now });
        Assert.Contains(TugWeatherPolicy.Checks([Reading(to: End.AddHours(5)), Seen], Rule, Job, Start.AddMinutes(1), End, Now), c => c.Reason == "WeatherObservationNotNearStart");
        // The newest observation of a source counts, and the worst of two sources.
        Open("FAIL", "WeatherAboveLimit:Wave", Reading(), Seen, Seen with { Id = Guid.NewGuid(), ValidTo = Now.AddMinutes(-5), WaveMetres = 3 }); Open("FAIL", "WeatherAboveLimit:Wave", Reading(), Seen, Seen with { Id = Guid.NewGuid(), Source = "FICTIONAL other tug", ValidTo = Now.AddMinutes(-50), WaveMetres = 3 });
        Open("UNKNOWN", "WeatherValueMissing:Wind", Reading(), Seen with { WindKnots = null });
    }

    // QA finding 2: paragraph 180. Only what a second person verified counts, and an open record keeps the question open.
    [Fact]
    public void An_unverified_record_never_counts_and_its_author_never_verifies_it()
    {
        foreach (var state in new[] { TugWeatherPolicy.Draft, TugWeatherPolicy.Returned, "RECORDED" })
        {
            Assert.Contains(All([Reading() with { State = state }, Seen]), c => c.Result == "UNKNOWN" && c.Reason == "WeatherRecordAwaitingVerification"); Assert.NotNull(Go(All([Reading() with { State = state }, Seen])));
            Assert.NotNull(Go(All([Reading(), Seen, Seen with { Id = Guid.NewGuid(), State = state }])));
        }
        Assert.Null(Go(All([Reading(), Seen, Reading() with { State = TugWeatherPolicy.Withdrawn, WindKnots = 60 }])));
        Guid author = Guid.NewGuid(), other = Guid.NewGuid();
        Assert.Null(TugWeatherPolicy.Review(TugWeatherPolicy.Draft, "VERIFY", other, [author])); Assert.Equal("separation_of_duties", TugWeatherPolicy.Review(TugWeatherPolicy.Draft, "VERIFY", author, [other, author])); Assert.Equal("separation_of_duties", TugWeatherPolicy.Review(TugWeatherPolicy.Draft, "RETURN", Guid.Empty, []));
        Assert.Equal("invalid_state", TugWeatherPolicy.Review(TugWeatherPolicy.Returned, "VERIFY", other, [author])); Assert.Equal("invalid_request", TugWeatherPolicy.Review(TugWeatherPolicy.Draft, "APPROVE", other, [author]));
        Assert.Equal(TugWeatherPolicy.Draft, TugWeatherPolicy.After("CORRECT", "VERIFIED")); Assert.Equal(TugWeatherPolicy.Verified, TugWeatherPolicy.After("VERIFY", "DRAFT"));
    }

    // QA finding 8: paragraph 173.
    [Fact]
    public void A_record_counts_for_its_own_request_revision_and_area_and_never_completes_another_place()
    {
        foreach (var job in new[] { Job with { Revision = 5 }, Job with { Area = "FICTIONAL anchorage" } }) Assert.Equal("WeatherRecordForOtherRequest", Assert.Single(All([Reading(), Seen], job: job)).Reason);
        Assert.Contains(All([Reading(), Seen], job: Job with { Area = null }), c => c.Reason == "WeatherAreaMissing");
        // The forecast of one place and the observation of another, and two halves of the window at two places.
        Assert.Equal(["WeatherObservationMissing", "WeatherWindowNotCovered"], All([Reading(location: "FICTIONAL quay"), Seen]).Select(c => c.Reason).Order());
        Assert.Contains(All([Reading(to: Start.AddHours(3)), Reading(from: Start.AddHours(3), location: "FICTIONAL quay"), Seen, Seen with { Id = Guid.NewGuid(), Location = "FICTIONAL quay" }]), c => c.Reason == "WeatherWindowNotCovered");
        Assert.Null(Go(All([Reading(location: "fictional  BAY"), Seen])));
    }

    // Second safety QA, M2: a verified gale is not over because the request got a new revision, another area or a sister request.
    [Fact]
    public void Current_adverse_weather_of_another_revision_or_request_is_never_ignored_in_silence()
    {
        var gale = Seen with { Id = Guid.NewGuid(), Source = "FICTIONAL other tug", WindKnots = 60, GustKnots = 70, JobRevision = 3 }; var storm = Reading(source: "FICTIONAL other office") with { WindKnots = 60, GustKnots = 70, JobRevision = 3 };
        TugWeatherReading[] fine = [Reading(), Seen]; Assert.Null(Go(All(fine)));
        foreach (var bad in new[] { gale, storm })
        {
            foreach (var same in new[] { bad, bad with { OtherJob = true, JobRevision = 4 }, bad with { Area = null }, bad with { Area = "FICTIONAL anchorage" }, bad with { Location = "FICTIONAL quay" }, bad with { OtherJob = true, Location = "FICTIONAL quay" } })
                Assert.Contains(All([.. fine, same]), c => c is { Result: "FAIL", Reason: "WeatherAboveLimit:Wind" } && c.SourceId == bad.Id);
            // Not verified: a question. At another place in another area: a question for this request, and no matter of another request of the tug.
            Assert.Equal(("UNKNOWN", "WeatherRecordAwaitingVerification"), Only(All([.. fine, bad with { State = TugWeatherPolicy.Draft }])));
            var away = bad with { Location = "FICTIONAL quay", Area = "FICTIONAL anchorage" }; Assert.Equal(("UNKNOWN", "WeatherAdverseForOtherRequest"), Only(All([.. fine, away]))); Assert.Null(Go(All([.. fine, away with { OtherJob = true }])));
            // A withdrawn one is gone, and one within the limits changes nothing.
            Assert.Null(Go(All([.. fine, bad with { State = TugWeatherPolicy.Withdrawn }]))); Assert.Null(Go(All([.. fine, bad with { WindKnots = 10, GustKnots = 15 }])));
        }
        // The same source has said something newer about the same place, and a second person verified it.
        Assert.Null(Go(All([.. fine, gale with { Source = Seen.Source, ValidTo = Seen.ValidTo.AddMinutes(-1) }]))); Assert.Null(Go(All([.. fine, storm with { Source = "FICTIONAL office", IssuedAt = Now.AddHours(-2) }])));
        Assert.NotNull(Go(All([.. fine, gale with { Source = Seen.Source, ValidTo = Seen.ValidTo.AddMinutes(1) }])));
        static (string, string) Only(TugReadinessCheck[] c) { var one = Assert.Single(c); return (one.Result, one.Reason); }
    }

    // Second safety QA, B1: what stands until a second person has settled it.
    [Fact]
    public void One_person_takes_no_statement_away()
    {
        (long Revision, string Action)[] S(params string[] actions) => TugWeatherPolicy.Standing(actions.Select((a, i) => ((long)i + 1, a)), x => x);
        Assert.Equal([1L], S("CREATE").Select(x => x.Revision)); Assert.Equal([2L, 3L], S("CREATE", "VERIFY", "CORRECT").Select(x => x.Revision)); Assert.Equal([2L, 3L, 5L], S("CREATE", "VERIFY", "CORRECT", "RETURN", "CORRECT").Select(x => x.Revision));
        Assert.Equal([4L], S("CREATE", "VERIFY", "CORRECT", "VERIFY", "REQUEST_WITHDRAWAL").Select(x => x.Revision)); Assert.Equal([1L, 2L], S("CREATE", "CORRECT", "REQUEST_WITHDRAWAL", "REFUSE_WITHDRAWAL").Select(x => x.Revision));
        // The corrected record is moved out of the window; its verified statement still asks.
        Assert.Contains(All([Reading(), Seen, Reading(End, End.AddHours(1)) with { State = TugWeatherPolicy.Draft }, Reading(source: "FICTIONAL other office") with { Superseded = true, WindKnots = 60, GustKnots = 70 }]), c => c.Reason == "WeatherRecordAwaitingVerification");
        Guid asked = Guid.NewGuid(), author = Guid.NewGuid(), other = Guid.NewGuid(); const string request = TugWeatherPolicy.RequestWithdrawal;
        Assert.Null(TugWeatherPolicy.Withdrawal(request, asked, "CONFIRM", other, [author])); foreach (var who in new[] { asked, author, Guid.Empty }) Assert.Equal("separation_of_duties", TugWeatherPolicy.Withdrawal(request, asked, "CONFIRM", who, [author]));
        Assert.Null(TugWeatherPolicy.Withdrawal(request, asked, "REFUSE", asked, [asked])); Assert.Equal("invalid_state", TugWeatherPolicy.Withdrawal("VERIFY", asked, "CONFIRM", other, [author])); Assert.Equal("invalid_request", TugWeatherPolicy.Withdrawal(request, asked, "WITHDRAW", other, [author]));
        foreach (var state in new[] { "DRAFT", "VERIFIED", "RETURNED" }) { Assert.Equal(state, TugWeatherPolicy.After(request, state)); Assert.Equal(state, TugWeatherPolicy.After("REFUSE_WITHDRAWAL", state)); Assert.Equal("WITHDRAWN", TugWeatherPolicy.After("WITHDRAW", state)); }
        var limits = Rule.Limits["Harbour Towage"]; var x = new TugWeatherInputs(TugWeatherPolicy.Forecast, "FICTIONAL", Now, Start, End, "FICTIONAL", 10, 15, 0.5m, 5, 1, null);
        Assert.False(TugWeatherPolicy.Adverse(x, limits)); Assert.True(TugWeatherPolicy.Adverse(x, null)); Assert.True(TugWeatherPolicy.Adverse(x with { WaveMetres = null }, limits)); Assert.True(TugWeatherPolicy.Adverse(x with { VisibilityMiles = 0.5m }, limits));
    }
}
