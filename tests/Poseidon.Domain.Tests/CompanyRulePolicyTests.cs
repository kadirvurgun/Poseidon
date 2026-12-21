using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// Company rules that open the steps of 50.01 §14-15, 60.01 paragraph 239-302 and 63.04 §9-14. FICTIONAL content only.
[Trait("Requirement", "OPEN-GOVERNANCE")]
public sealed class CompanyRulePolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static CompanyRuleContent Basic => CompanyRuleContent.Empty with { Title = "FICTIONAL rule", Basis = "FICTIONAL procedure 1" };
    private static RuleItem Item(string key, string? area = null, bool required = true, bool notApplicable = false) => new(key, "FICTIONAL question", area, required, notApplicable);
    private static readonly CompanyRuleContent Closure = Basic with { Items = [Item("LOG"), Item("PAPERS", required: false, notApplicable: true)], RequireDeparture = true };
    private static readonly CompanyRuleContent Arrival = Basic with { Items = [.. CompanyRulePolicy.ArrivalAreas.Select(a => Item(a.ToUpperInvariant(), a, true, a == "pilotage"))], ValidityMinutes = 60, AcceptableAreas = ["weather"] };
    private static readonly CompanyRuleContent Review = Basic with { Items = [new("A-1", "FICTIONAL agenda", null, null, null)], MinimumPresent = 1, RequiredInputs = ["RISK"] };
    private static readonly CompanyRuleContent Mandate = Basic with { Mandates = [new(CompanyRulePolicy.PermissionHolder, null, CompanyRulePolicy.Approvals)] };
    private static readonly CompanyRuleContent Independence = Basic with { ChairMayApproveMinutes = false, ParticipantMayDecide = false, VerifierMayEvaluate = false };

    [Fact]
    public void An_empty_draft_is_storable_and_every_open_answer_is_named()
    {
        foreach (var kind in CompanyRulePolicy.Kinds) { Assert.True(CompanyRulePolicy.ValidDraft(kind, CompanyRuleContent.Empty)); Assert.Contains("title", CompanyRulePolicy.Missing(kind, CompanyRuleContent.Empty)); }
        Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.VoyageClosure, Closure)); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Arrival, Arrival)); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Review, Review));
        Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Mandate, Mandate)); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Independence, Independence));
        // An unanswered question has no default.
        Assert.Equal(["require_departure"], CompanyRulePolicy.Missing(CompanyRulePolicy.VoyageClosure, Closure with { RequireDeparture = null }));
        Assert.Equal(["areas"], CompanyRulePolicy.Missing(CompanyRulePolicy.Arrival, Arrival with { Items = [.. Arrival.Items.Skip(1)] }));
        Assert.Equal(["mandate_coverage"], CompanyRulePolicy.Missing(CompanyRulePolicy.Mandate, Mandate with { Mandates = [new(null, Guid.NewGuid(), ["PLAN"])] }));
        Assert.Equal(["independence_answers"], CompanyRulePolicy.Missing(CompanyRulePolicy.Independence, Independence with { VerifierMayEvaluate = null }));
    }

    [Fact]
    public void A_field_of_another_kind_or_an_unknown_code_is_refused()
    {
        Assert.False(CompanyRulePolicy.ValidDraft("INVENTED", Basic)); Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.VoyageClosure, Closure with { ValidityMinutes = 60 }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Arrival, Arrival with { AcceptableAreas = ["checklist"] })); Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.VoyageClosure, Closure with { Items = [Item("LOG"), Item("LOG")] }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Mandate, Mandate with { Mandates = [new("NoSuchBundle", null, ["PLAN"])] })); Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Mandate, Mandate with { Mandates = [new(null, Guid.Empty, ["PLAN"])] }));
    }

    // UAT5-COPILOT-MODEL: only the assistant rule names a model; null is the server default and nothing is missing without it. The catalogue is checked by the API.
    [Fact]
    [Trait("Requirement", "UAT5-COPILOT-MODEL")]
    public void Only_the_assistant_rule_may_name_a_model_and_it_stays_optional()
    {
        var copilot = Basic with { AcceptableAreas = [CopilotPolicy.Learning], RequiredInputs = [CopilotPolicy.Anthropic] };
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Copilot, copilot)); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Copilot, copilot));
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Copilot, copilot with { Model = "claude-sonnet-5-5" })); Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.Copilot, copilot with { Model = "claude-sonnet-5-5" }));
        foreach (var bad in new[] { "", "a b", new string('m', 129) }) Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Copilot, copilot with { Model = bad }), bad);
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Arrival, Arrival with { Model = "claude-opus-5-5" }));
        // Without a model the stored text is the one of before, so the hash of an approved rule does not change.
        var json = System.Text.Json.JsonSerializer.Serialize(copilot, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.DoesNotContain("\"model\"", json); Assert.Contains("\"model\":\"claude-sonnet-5-5\"", System.Text.Json.JsonSerializer.Serialize(copilot with { Model = "claude-sonnet-5-5" }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
    }

    [Fact]
    public void A_company_list_has_only_codes_and_names_and_every_entry_keeps_its_id()
    {
        foreach (var list in new[] { CompanyRulePolicy.Ports, CompanyRulePolicy.Suppliers })
        {
            var ports = Basic with { Items = [new("FIC-NORTH", "FICTIONAL North", null, null, null), new("FIC-SOUTH", "FICTIONAL South", null, null, null)] };
            Assert.True(CompanyRulePolicy.ValidDraft(list, ports)); Assert.Empty(CompanyRulePolicy.Missing(list, ports)); Assert.Contains("item_incomplete", CompanyRulePolicy.Missing(list, ports with { Items = [new("FIC-NORTH", null, null, null, null)] }));
            Assert.False(CompanyRulePolicy.ValidDraft(list, ports with { Items = [new("FIC-NORTH", "FICTIONAL North", null, true, null)] })); Assert.False(CompanyRulePolicy.ValidDraft(list, ports with { Items = [.. ports.Items, ports.Items[0]] }));
            Assert.True(CompanyRulePolicy.ValidDraft(list, Basic with { Items = [.. Enumerable.Range(0, CompanyRulePolicy.MaxListItems).Select(i => new RuleItem("P-" + i, "FICTIONAL", null, null, null))] }));
            Assert.False(CompanyRulePolicy.ValidDraft(list, Basic with { Items = [.. Enumerable.Range(0, CompanyRulePolicy.MaxListItems + 1).Select(i => new RuleItem("P-" + i, "FICTIONAL", null, null, null))] }));
        }
        Assert.Equal(RecordReferences.ListItemId(CompanyRulePolicy.Ports, "FIC-NORTH"), RecordReferences.ListItemId(CompanyRulePolicy.Ports, "FIC-NORTH"));
        Assert.NotEqual(RecordReferences.ListItemId(CompanyRulePolicy.Ports, "FIC-NORTH"), RecordReferences.ListItemId(CompanyRulePolicy.Suppliers, "FIC-NORTH"));
        Assert.Contains("watch_engineer", RecordReferences.Fields("Engine")); Assert.DoesNotContain("vessel_id", RecordReferences.Fields("Downtime")); Assert.Empty(RecordReferences.Fields("Invented"));
    }

    [Fact]
    public void The_cyber_crew_and_coverage_rules_need_every_part_they_decide_about()
    {
        RuleItem entry(string key, string? area = null, string? control = null) => new(key, "FICTIONAL entry", area, null, null, control);
        RuleMandate[] everyone(params string[] approvals) => [new(CompanyRulePolicy.PermissionHolder, null, approvals)];
        var scale = Basic with { Items = [.. new[] { "LOW", "MEDIUM", "HIGH", "CRITICAL" }.Select(a => entry(a, a))] };
        var response = Basic with { Items = [Item("C", "CONTAINMENT"), Item("O", "OT_AUTHORISATION"), Item("N", "NO_CONTAINMENT")], ValidityMinutes = 60, Mandates = everyone("CYBER_CONTAINMENT", "CYBER_OT_AUTHORISATION", "CYBER_NO_CONTAINMENT") };
        var closing = Basic with { Items = [.. new[] { "IMPACT", "RESTORATION", "MONITORING", "PERSONAL_DATA", "RETENTION" }.Select(a => Item(a, a))], ValidityMinutes = 60, Mandates = everyone("CYBER_RESTORATION", "CYBER_CLOSURE") };
        var controls = Basic with { Items = [entry("C1", "CONTROL"), entry("A1", "ACCESS_REVIEW")], AcceptableAreas = ["HIGH"], PeriodMonths = 6, RecoveryMinutes = 240, DataLossMinutes = 60 };
        var handover = Basic with { Items = [Item("H")], ValidityMinutes = 60, AcceptableAreas = ["TRAVEL"] };
        var certificates = Basic with { Items = [entry("CERT", "SHIPS")] }; var evidence = Basic with { Items = [entry("EV", control: "FICTIONAL control")] };
        foreach (var (kind, c) in new[] { (CompanyRulePolicy.CyberSeverity, scale), (CompanyRulePolicy.CyberResponse, response), (CompanyRulePolicy.CyberClosure, closing), (CompanyRulePolicy.CyberControls, controls), (CompanyRulePolicy.CrewHandover, handover),
            (CompanyRulePolicy.Certificates, certificates), (CompanyRulePolicy.Evidence, evidence) }) { Assert.True(CompanyRulePolicy.ValidDraft(kind, c), kind); Assert.Empty(CompanyRulePolicy.Missing(kind, c)); Assert.Contains("items", CompanyRulePolicy.Missing(kind, c with { Items = [] })); }
        Assert.Equal(["areas"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberSeverity, scale with { Items = [.. scale.Items.Skip(1)] })); Assert.Equal(["measures"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberSeverity, scale with { Items = [.. scale.Items, entry("LOW2", "LOW")] }));
        Assert.Equal(["areas"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberResponse, response with { Items = [response.Items[0], response.Items[2], Item("O", "OT_AUTHORISATION", false)] })); Assert.Equal(["mandate_coverage"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberClosure, closing with { Mandates = everyone("CYBER_CLOSURE") }));
        Assert.Equal(["objectives"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberControls, controls with { DataLossMinutes = null })); Assert.Equal(["period"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberControls, controls with { PeriodMonths = null })); Assert.Equal(["covered"], CompanyRulePolicy.Missing(CompanyRulePolicy.CyberControls, controls with { AcceptableAreas = [] }));
        Assert.Equal(["validity"], CompanyRulePolicy.Missing(CompanyRulePolicy.CrewHandover, handover with { ValidityMinutes = null })); Assert.Equal(["item_incomplete"], CompanyRulePolicy.Missing(CompanyRulePolicy.Evidence, evidence with { Items = [entry("EV")] })); Assert.Equal(["item_incomplete"], CompanyRulePolicy.Missing(CompanyRulePolicy.Certificates, certificates with { Items = [entry("CERT")] }));
        // A field of one kind is not accepted in another one.
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Certificates, evidence)); Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.Evidence, certificates)); Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.CrewHandover, handover with { RecoveryMinutes = 5 }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.CyberControls, controls with { RecoveryMinutes = 0 })); Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.CrewHandover, handover with { AcceptableAreas = ["HIGH"] }));
    }

    [Fact]
    public void Nobody_approves_a_draft_they_wrote_and_an_incomplete_one_is_not_approved()
    {
        Guid author = Guid.NewGuid(), other = Guid.NewGuid(); string? decide(string state, string decision, Guid actor, params string[] missing) => CompanyRulePolicy.Decide(state, decision, Why, actor, [author], missing);
        Assert.Equal("separation_of_duties", decide("DRAFT", "APPROVE", author)); Assert.Equal("separation_of_duties", decide("DRAFT", "APPROVE", Guid.Empty)); Assert.Equal("rule_incomplete", decide("DRAFT", "APPROVE", other, "title"));
        Assert.Null(decide("DRAFT", "APPROVE", other)); Assert.Equal("invalid_state", decide("APPROVED", "APPROVE", other)); Assert.Null(decide("APPROVED", "WITHDRAW", author)); Assert.Equal("invalid_state", decide("SUPERSEDED", "WITHDRAW", other));
        Assert.Equal("invalid_request", CompanyRulePolicy.Decide("DRAFT", "APPROVE", "short", other, [], []));
    }

    [Fact]
    public void Every_item_is_answered_once_and_not_applicable_only_where_the_rule_allows_it()
    {
        bool valid(params RuleAnswer[] answers) => CompanyRulePolicy.ValidAnswers(Closure.Items, answers, CompanyRulePolicy.CheckAnswers);
        Assert.True(valid(new("LOG", "YES", null), new("PAPERS", "NOT_APPLICABLE", "FICTIONAL note"))); Assert.False(valid(new RuleAnswer("LOG", "YES", null))); Assert.False(valid(new("LOG", "YES", null), new("LOG", "YES", null)));
        Assert.False(valid(new("LOG", "NOT_APPLICABLE", "FICTIONAL note"), new("PAPERS", "YES", null))); Assert.False(valid(new("LOG", "NO", null), new("PAPERS", "YES", null))); Assert.False(valid(new("LOG", "AFFECTED", "x"), new("PAPERS", "YES", null)));
        // Unknown stays open; a known effect is an answer.
        Assert.Equal(["LOG"], CompanyRulePolicy.Open(Closure.Items, [new("LOG", "UNKNOWN", null), new("PAPERS", "NO", "FICTIONAL note")])); Assert.Empty(CompanyRulePolicy.Open(Closure.Items, [new("LOG", "AFFECTED", "x"), new("PAPERS", "UNKNOWN", null)]));
    }

    // ---- Voyage closing ----------------------------------------------------------------
    [Fact]
    public void A_voyage_is_closed_after_its_arrival_by_a_person_who_wrote_none_of_it()
    {
        Guid writer = Guid.NewGuid(), other = Guid.NewGuid(); RuleAnswer[] yes = [new("LOG", "YES", null), new("PAPERS", "YES", null)]; var dep = Now.AddDays(-2); var arr = Now.AddHours(-2);
        string? close(string state = "PLANNED", bool changed = false, DateTimeOffset? d = null, DateTimeOffset? a = null, RuleAnswer[]? answers = null, Guid? actor = null) =>
            VoyagePolicy.CloseRefusal(state, changed, d, a, Closure, answers ?? yes, actor ?? other, [writer]);
        Assert.Null(close(d: dep, a: arr)); Assert.Equal("separation_of_duties", close(d: dep, a: arr, actor: writer)); Assert.Equal("voyage_not_arrived", close(d: dep)); Assert.Equal("voyage_not_arrived", close(a: arr));
        Assert.Equal("voyage_closure_open_points", close(d: dep, a: arr, answers: [new("LOG", "UNKNOWN", null), new("PAPERS", "YES", null)])); Assert.Equal("invalid_transition", close("CLOSED", d: dep, a: arr)); Assert.Equal("invalid_transition", close("DRAFT", d: dep, a: arr));
        // A time changed after the closing contradicts it; the voyage can then be closed again.
        Assert.Equal("CONFLICT", VoyagePolicy.Phase("CLOSED", dep, arr, true)); Assert.Equal("ARRIVED", VoyagePolicy.Phase("CLOSED", dep, arr)); Assert.Null(close("CLOSED", true, dep, arr));
    }

    // ---- Arrival -----------------------------------------------------------------------
    private static RuleAnswer[] Answers(string weather = "YES") => [.. Arrival.Items.Select(i => new RuleAnswer(i.Key, i.Key == "WEATHER" ? weather : "YES", weather == "YES" ? null : "FICTIONAL note"))];
    private static readonly DepartureCheck[] Sources = [new("crew", "PASS", "SAFE_MANNING_ELIGIBLE"), new("technical", "PASS", "X_1"), new("statutory", "PASS", "X_2")];

    [Fact]
    public void An_arrival_is_ready_only_with_a_checklist_and_without_any_open_point()
    {
        var ready = ArrivalAssessmentPolicy.Evaluate(Sources, Guid.Empty, 1, "CURRENT", Arrival, Answers()); Assert.Equal("READY", ready.State); Assert.DoesNotContain(ready.Items, i => i.Component == "checklist");
        Assert.Equal("REVIEW_REQUIRED", ArrivalAssessmentPolicy.Evaluate(Sources, Guid.Empty, 1, "CURRENT").State);
        var unknown = ArrivalAssessmentPolicy.Evaluate(Sources, Guid.Empty, 1, "CURRENT", Arrival, Answers("UNKNOWN")); Assert.Equal("REVIEW_REQUIRED", unknown.State); Assert.Equal(["weather"], ArrivalAssessmentPolicy.Conditions(unknown.Items));
        Assert.Equal("BLOCKED", ArrivalAssessmentPolicy.Evaluate(Sources, Guid.Empty, 1, "CURRENT", Arrival, Answers("NO")).State); Assert.NotEqual(ready.Hash, unknown.Hash);
        // A failure of a source stays a failure whatever the checklist says.
        Assert.Equal("BLOCKED", ArrivalAssessmentPolicy.Evaluate([.. Sources, new("safety", "FAIL", "X_3")], Guid.Empty, 1, "CURRENT", Arrival, Answers()).State);
    }

    [Fact]
    public void A_release_needs_another_person_a_current_assessment_and_a_safeguard_for_every_accepted_point()
    {
        Guid assessor = Guid.NewGuid(), master = Guid.NewGuid(); var open = ArrivalAssessmentPolicy.Evaluate(Sources, Guid.Empty, 1, "CURRENT", Arrival, Answers("UNKNOWN")); var until = Now.AddMinutes(30);
        Dictionary<string, string> safeguards = new() { ["weather"] = "FICTIONAL safeguard" };
        string? refuse(string state = "REVIEW_REQUIRED", string mode = "CURRENT", DateTimeOffset? at = null, CompanyRuleContent? rule = null, Dictionary<string, string>? given = null, Guid? actor = null) =>
            ArrivalAssessmentPolicy.ReleaseRefusal(state, mode, at ?? until, rule ?? Arrival, open.Items, given ?? safeguards, actor ?? master, [assessor], Now);
        Assert.Null(refuse()); Assert.Equal("separation_of_duties", refuse(actor: assessor)); Assert.Equal("arrival_blocked", refuse("BLOCKED")); Assert.Equal("arrival_not_current", refuse(mode: "FORECAST")); Assert.Equal("assessment_stale", refuse(at: Now));
        Assert.Equal("arrival_conditions_open", refuse(given: [])); Assert.Equal("arrival_conditions_open", refuse(rule: Arrival with { AcceptableAreas = [] })); Assert.Equal("arrival_conditions_open", refuse(given: new(safeguards) { ["crew"] = "x" }));
        Assert.Equal("arrival_release_closed", ArrivalAssessmentPolicy.ReleaseRefusal("REVIEW_REQUIRED", "CURRENT", null, null, open.Items, safeguards, master, [], Now));
    }

    [Fact]
    public void A_source_that_opened_after_the_assessment_and_a_reading_that_did_not_take_place_make_it_stale()
    {
        var stored = ArrivalAssessmentPolicy.Evaluate([Sources[0], new("technical", "UNKNOWN", "X_OPEN"), Sources[2]], Guid.Empty, 1, "CURRENT", Arrival, Answers("UNKNOWN"));
        bool outdated(params DepartureCheck[] again) => ArrivalAssessmentPolicy.Outdated(stored.Items, again, Guid.Empty, 1, "CURRENT", Arrival, Answers("UNKNOWN"));
        Assert.False(outdated(Sources[0], new("technical", "UNKNOWN", "X_OPEN"), Sources[2])); Assert.False(outdated(Sources)); // the same open point, and one that was settled meanwhile
        Assert.True(outdated(new("crew", "UNKNOWN", "X_CREW"), new("technical", "UNKNOWN", "X_OPEN"), Sources[2])); // open now, and the assessment does not know it
        Assert.True(outdated(Sources[0], new("technical", "UNKNOWN", "X_OTHER"), Sources[2])); Assert.True(outdated(Sources[0], new("technical", "FAIL", "X_OPEN"), Sources[2]));
        Assert.True(outdated(Sources[0], new("technical", "UNKNOWN", "X_OPEN"), new("technical", "UNKNOWN", "X_OPEN"), Sources[2])); // a second point of the same kind
        Assert.True(ArrivalAssessmentPolicy.Outdated(stored.Items, null, Guid.Empty, 1, "CURRENT", Arrival, Answers("UNKNOWN")));
    }

    // ---- Change steps ------------------------------------------------------------------
    private static readonly Guid Author = Guid.NewGuid(), Worker = Guid.NewGuid(), Checker = Guid.NewGuid();
    private static readonly MocContent Change = new("EQUIPMENT", "FICTIONAL pump change", "FICTIONAL description", "FICTIONAL justification", "Chief Engineer", [Guid.NewGuid()], [], ["FICTIONAL-SRC-1"], Now.AddDays(-1), Now.AddDays(1), false, null,
        ["BASE-1"], ["T-1"], Guid.NewGuid(), "FICTIONAL rollback", ["FICTIONAL flow test"], "FICTIONAL toolbox talk", ["FICTIONAL course"]);
    private static MocTransition Step(string state, string action, MocStepDetail detail, Guid actor, MocStepRecord[]? steps = null, bool risk = true, MocImpact rollback = MocImpact.Unknown, string? from = null, DateTimeOffset? now = null) =>
        MocPolicy.Step(state, from, Change, action, detail, Why, actor, [Author], Author, steps ?? [], risk, rollback, now ?? Now);

    [Fact]
    public void An_approved_change_is_applied_verified_and_closed_by_different_people()
    {
        var d = MocStepDetail.Empty; var done = new List<MocStepRecord>(); long revision = 10;
        string take(string state, string action, MocStepDetail detail, Guid actor) { var t = Step(state, action, detail, actor, [.. done]); Assert.Null(t.Failure); done.Add(new(++revision, action, detail, actor)); return t.ToState!; }
        Assert.Equal(["plan_ref"], Step("APPROVED", "APPLY", d, Worker).Missing); var plan = d with { PlanRef = "FICTIONAL-WO-1" };
        Assert.Equal("risk_assessment_changed", Step("APPROVED", "APPLY", plan, Worker, risk: false).Failure); Assert.Equal("change_window_closed", Step("APPROVED", "APPLY", plan, Worker, now: Now.AddDays(3)).Failure);
        var state = take("APPROVED", "APPLY", plan, Worker); Assert.Equal("IMPLEMENTING", state);
        state = take(state, "FACT", d with { ObservedAt = Now.AddMinutes(-5), Targets = ["T-1"], EvidenceRefs = ["FICTIONAL-PHOTO"] }, Worker);
        Assert.Equal(["criteria"], Step(state, "SUBMIT_VERIFICATION", d, Worker, [.. done]).Missing);
        var submitted = take(state, "SUBMIT_VERIFICATION", d with { Criteria = [new("C1", "YES", null)] }, Worker); Assert.Equal("VERIFYING", submitted);
        Assert.Equal("separation_of_duties", Step(submitted, "VERIFY_PASS", d, Worker, [.. done]).Failure); Assert.Equal("separation_of_duties", Step(submitted, "VERIFY_PASS", d, Author, [.. done]).Failure);
        state = take(submitted, "VERIFY_PASS", d, Checker); Assert.Equal("VERIFIED", state);
        Assert.Equal(["communication", "training"], Step(state, "CLOSE", d, Checker, [.. done]).Missing); Assert.Equal("CLOSED", take(state, "CLOSE", d with { Communication = "FICTIONAL talk held", TrainingDone = ["FICTIONAL course"] }, Checker));
    }

    [Fact]
    public void A_criterion_that_is_not_met_is_never_verified_and_a_rollback_needs_its_own_impact()
    {
        var d = MocStepDetail.Empty; MocStepRecord[] unknown = [new(5, "SUBMIT_VERIFICATION", d with { Criteria = [new("C1", "UNKNOWN", null)] }, Worker)];
        Assert.Equal(["criteria_not_met", "recorded_fact"], Step("VERIFYING", "VERIFY_PASS", d, Checker, unknown).Missing); Assert.Equal("IMPLEMENTING", Step("VERIFYING", "VERIFY_FAIL", d, Checker, unknown).ToState);
        Assert.Equal("ROLLBACK_PENDING", Step("IMPLEMENTING", "ROLLBACK_REQUEST", d, Worker).ToState); Assert.Equal(["rollback_impact"], Step("ROLLBACK_PENDING", "ROLLBACK_APPROVE", d, Checker, from: "IMPLEMENTING").Missing);
        Assert.Equal("ROLLBACK_AUTHORIZED", Step("ROLLBACK_PENDING", "ROLLBACK_APPROVE", d, Checker, rollback: MocImpact.Complete, from: "IMPLEMENTING").ToState); Assert.Equal("IMPLEMENTING", Step("ROLLBACK_PENDING", "ROLLBACK_REJECT", d, Checker, from: "IMPLEMENTING").ToState);
        Assert.Equal("REVIEW_REQUIRED", MocPolicy.CurrentUse("IMPLEMENTING", Change, true, Now, true)); Assert.Equal("APPLIED_NOT_VERIFIED", MocPolicy.CurrentUse("IMPLEMENTING", Change, true, Now)); Assert.Equal("ROLLED_BACK", MocPolicy.CurrentUse("ROLLED_BACK", Change, true, Now));
        Assert.Equal("PREPARE_CHANGE", MocPolicy.NextStep("DRAFT", ["impact_snapshot"], true, MocImpact.Unknown, true)); Assert.Equal("AWAIT_IMPACT", MocPolicy.NextStep("DRAFT", ["impact_snapshot"], true, MocImpact.Unknown));
    }

    [Fact]
    public void A_change_without_a_recorded_fact_with_an_outdated_risk_or_an_expired_period_is_neither_verified_nor_closed()
    {
        var d = MocStepDetail.Empty; var closing = d with { Communication = "FICTIONAL talk held", TrainingDone = ["FICTIONAL course"] };
        MocStepRecord[] bare = [new(5, "APPLY", d with { PlanRef = "FICTIONAL-WO-1" }, Worker), new(7, "SUBMIT_VERIFICATION", d with { Criteria = [new("C1", "YES", null)] }, Worker)], full = [bare[0], new(6, "FACT", d with { Targets = ["T-1"] }, Worker), bare[1]];
        Assert.Equal(["recorded_fact"], Step("VERIFYING", "VERIFY_PASS", d, Checker, bare).Missing); Assert.Equal("VERIFIED", Step("VERIFYING", "VERIFY_PASS", d, Checker, full).ToState);
        Assert.Equal("risk_assessment_changed", Step("VERIFYING", "VERIFY_PASS", d, Checker, full, risk: false).Failure); Assert.Equal("risk_assessment_changed", Step("VERIFIED", "CLOSE", closing, Checker, full, risk: false).Failure);
        MocTransition temporary(string state, string action, MocStepDetail detail, DateTimeOffset expiry) =>
            MocPolicy.Step(state, null, Change with { Temporary = true, ExpiryAt = expiry }, action, detail, Why, Checker, [Author], Author, full, true, MocImpact.Unknown, Now);
        var ended = closing with { TemporaryResolution = "FICTIONAL restored" };
        Assert.Equal("temporary_change_expired", temporary("VERIFYING", "VERIFY_PASS", d, Now).Failure); Assert.Equal("temporary_change_expired", temporary("VERIFIED", "CLOSE", ended, Now).Failure);
        Assert.Equal("VERIFIED", temporary("VERIFYING", "VERIFY_PASS", d, Now.AddHours(1)).ToState); Assert.Equal("CLOSED", temporary("VERIFIED", "CLOSE", ended, Now.AddHours(1)).ToState);
        // The way out stays open: the change is rolled back.
        Assert.Equal("ROLLBACK_PENDING", Step("VERIFIED", "ROLLBACK_REQUEST", d, Worker, full, risk: false).ToState);
    }

    // ---- Governance steps --------------------------------------------------------------
    private sealed class Book
    {
        internal readonly Dictionary<(string, string, long), object> Texts = []; internal readonly List<ReviewItemHead> Items = []; internal readonly List<ReviewStepRecord> Steps = []; internal ReviewFact[] Facts = [];
        internal Guid[] Recorders = []; internal string State = "DRAFT"; internal int Cycle = 1; internal ReviewRules? Rules = new(Review, Mandate, Independence); internal DateOnly Today = new(2026, 12, 4);
        internal void Text(string kind, string key, object content, Guid author) { var r = Items.Count(i => i.Kind == kind && i.Key == key) + 1; Items.Add(new(kind, key, r, "h" + Items.Count, author)); Texts[(kind, key, r)] = content; }
        internal ReviewStanding For(Guid actor, bool write = true, bool approve = true) => new(State, Cycle, Items, i => Texts[(i.Kind, i.Key, i.Revision)], Steps, Facts, Rules, ["RISK"], actor, [], write, approve, Today) { AttendanceRecorders = Recorders };
        internal ReviewStep Try(Guid actor, string target, string action, string? outcome = null, string key = "", string commitment = "", bool approve = true) =>
            ManagementReviewPolicy.Take(For(actor, approve: approve), new(target, key, commitment, action, outcome, action == "COMPLETE" ? "FICTIONAL evidence" : null, Why));
        internal void Do(Guid actor, string target, string action, string? outcome = null, string key = "", string commitment = "")
        {
            var t = Try(actor, target, action, outcome, key, commitment); Assert.Null(t.Failure); var revision = target is "PLAN" or "MINUTES" or "DECISION" ? ManagementReviewPolicy.Newest(For(actor), target, key)!.Revision : target == "COMMITMENT" ? ManagementReviewPolicy.Commitments(For(actor)).Single(c => c.Spec.Key == commitment).DecisionRevision : 0;
            Steps.Add(new(Steps.Count + 1, target, key, revision, commitment, action, outcome, Cycle, actor)); State = ManagementReviewPolicy.Follow(For(actor), t.ToState!);
        }
    }

    [Fact]
    public void A_review_goes_from_the_plan_to_the_closing_with_independent_people()
    {
        Guid writer = Guid.NewGuid(), approver = Guid.NewGuid(), chair = Guid.NewGuid(), owner = Guid.NewGuid(), evaluator = Guid.NewGuid(), session = Guid.NewGuid(); var b = new Book();
        b.Text("PLAN", "", new ReviewPlanContent(Now, Now.AddHours(2), chair, [chair], [new("A-1", "FICTIONAL item", chair, "FICTIONAL output", [new("RISK", Guid.NewGuid())])]), writer);
        Assert.Equal("invalid_state", b.Try(approver, "PLAN", "REVIEW", "APPROVED").Failure); b.Do(writer, "PLAN", "SUBMIT"); Assert.Equal("separation_of_duties", b.Try(writer, "PLAN", "REVIEW", "APPROVED").Failure);
        Assert.Equal("permission_denied", b.Try(approver, "PLAN", "REVIEW", "APPROVED", approve: false).Failure); b.Do(approver, "PLAN", "REVIEW", "APPROVED"); Assert.Equal("PLANNED", b.State);
        b.State = "IN_PROGRESS"; b.Facts = [new(Guid.NewGuid(), session, "SESSION_START", Now.AddHours(-3), null, null, null), new(Guid.NewGuid(), session, "ATTENDANCE", Now.AddHours(-2), chair, "PRESENT_REPORTED", null), new(Guid.NewGuid(), session, "SESSION_FINISH", Now.AddHours(-1), null, "COMPLETED_REPORTED", null)];
        var commitment = new ReviewCommitmentSpec("C-1", "RESOURCE_REVIEW", "FICTIONAL deliverable", owner, new(2026, 12, 20), "FICTIONAL criterion", evaluator, new(2026, 12, 21), new(2026, 12, 31));
        b.Text("DECISION", "D-1", new ReviewDecisionContent("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL decision", [commitment]), writer); b.Do(writer, "DECISION", "SUBMIT", key: "D-1");
        // The owner of the work and a person who was in the meeting do not approve the decision.
        Assert.Equal("separation_of_duties", b.Try(owner, "DECISION", "REVIEW", "APPROVED", "D-1").Failure); Assert.Equal("separation_of_duties", b.Try(chair, "DECISION", "REVIEW", "APPROVED", "D-1").Failure); b.Do(approver, "DECISION", "REVIEW", "APPROVED", "D-1");
        b.Text("MINUTES", "", new ReviewMinutesContent("GAPS_IDENTIFIED", "FICTIONAL summary", null, null), writer); b.Do(writer, "MINUTES", "SUBMIT"); Assert.Equal("RECORD_REVIEW", b.State);
        Assert.Equal("separation_of_duties", b.Try(chair, "MINUTES", "REVIEW", "APPROVED").Failure); b.Do(approver, "MINUTES", "REVIEW", "APPROVED"); Assert.Equal("FOLLOW_UP", b.State);
        ReviewStep commit(Guid actor, string action, string? outcome = null) => b.Try(actor, "COMMITMENT", action, outcome, "D-1", "C-1"); void act(Guid actor, string action, string? outcome = null) => b.Do(actor, "COMMITMENT", action, outcome, "D-1", "C-1");
        Assert.Equal("permission_denied", commit(approver, "ACCEPT").Failure); act(owner, "ACCEPT"); act(owner, "COMPLETE"); Assert.Equal("separation_of_duties", commit(owner, "VERIFY", "VALID").Failure); act(approver, "VERIFY", "VALID");
        Assert.Equal(["open_commitments"], b.Try(approver, "REVIEW", "CLOSE").Missing); Assert.Equal(["observation_period"], commit(evaluator, "EVALUATE", "EFFECTIVE").Missing); b.Today = new(2027, 1, 1);
        Assert.Equal("permission_denied", commit(approver, "EVALUATE", "EFFECTIVE").Failure); act(evaluator, "EVALUATE", "EFFECTIVE"); act(approver, "CLOSE"); Assert.Equal("APPROVED", b.State);
        Assert.Equal("separation_of_duties", b.Try(writer, "REVIEW", "CLOSE").Failure); b.Do(approver, "REVIEW", "CLOSE"); Assert.Equal("CLOSED", b.State);
        Assert.Equal("IN_PROGRESS", b.Try(approver, "REVIEW", "REOPEN", "NEW_EVIDENCE").ToState);
    }

    [Fact]
    public void Nobody_cancels_own_work_closes_a_review_they_sent_or_approves_minutes_of_an_attendance_they_recorded()
    {
        Guid writer = Guid.NewGuid(), sender = Guid.NewGuid(), approver = Guid.NewGuid(), owner = Guid.NewGuid(), session = Guid.NewGuid(); var b = new Book { State = "IN_PROGRESS", Today = new(2027, 1, 1) };
        b.Facts = [new(Guid.NewGuid(), session, "SESSION_START", Now.AddHours(-3), null, null, null), new(Guid.NewGuid(), session, "ATTENDANCE", Now.AddHours(-2), Guid.NewGuid(), "PRESENT_REPORTED", null), new(Guid.NewGuid(), session, "SESSION_FINISH", Now.AddHours(-1), null, "COMPLETED_REPORTED", null)];
        b.Text("PLAN", "", new ReviewPlanContent(Now, Now.AddHours(2), Guid.NewGuid(), [Guid.NewGuid()], [new("A-1", "FICTIONAL item", owner, "FICTIONAL output", [new("RISK", Guid.NewGuid())])]), writer); b.Steps.Add(new(1, "PLAN", "", 1, "", "SUBMIT", null, 1, writer)); b.Steps.Add(new(2, "PLAN", "", 1, "", "REVIEW", "APPROVED", 1, approver));
        b.Text("DECISION", "D-1", new ReviewDecisionContent("GOVERNANCE_DIRECTIVE", "A-1", "FICTIONAL decision", [new("C-1", "RESOURCE_REVIEW", "FICTIONAL deliverable", owner, new(2026, 12, 20), "FICTIONAL criterion", Guid.NewGuid(), new(2026, 12, 21), new(2026, 12, 31))]), writer);
        b.Do(sender, "DECISION", "SUBMIT", key: "D-1"); b.Do(approver, "DECISION", "REVIEW", "APPROVED", "D-1");
        b.Text("MINUTES", "", new ReviewMinutesContent("GAPS_IDENTIFIED", "FICTIONAL summary", null, null), writer); b.Do(sender, "MINUTES", "SUBMIT");
        b.Recorders = [approver]; Assert.Equal("separation_of_duties", b.Try(approver, "MINUTES", "REVIEW", "APPROVED").Failure); b.Recorders = [writer]; b.Do(approver, "MINUTES", "REVIEW", "APPROVED"); Assert.Equal("FOLLOW_UP", b.State);
        // The owner cannot make the open work disappear and then close the review.
        Assert.Equal("separation_of_duties", b.Try(owner, "COMMITMENT", "CANCEL", key: "D-1", commitment: "C-1").Failure); b.Do(approver, "COMMITMENT", "CANCEL", key: "D-1", commitment: "C-1");
        Assert.Equal("separation_of_duties", b.Try(sender, "REVIEW", "CLOSE").Failure); Assert.Equal("CLOSED", b.Try(approver, "REVIEW", "CLOSE").ToState);
    }

    [Fact]
    public void Without_the_three_rules_no_governance_step_is_possible()
    {
        var b = new Book { Rules = null }; b.Text("PLAN", "", new ReviewPlanContent(null, null, null, [], []), Guid.NewGuid());
        var refused = b.Try(Guid.NewGuid(), "PLAN", "SUBMIT"); Assert.Equal("management_review_incomplete", refused.Failure); Assert.Equal([ManagementReviewPolicy.PolicyMissing], refused.Missing);
        b.Rules = new(Review, Mandate, Independence); Assert.Contains("required_agenda", b.Try(Guid.NewGuid(), "PLAN", "SUBMIT").Missing);
    }

    // QA PR #82 (finding 9): a draft is discarded by the person who saved it or by a holder of the approval right; any other writer is refused.
    [Fact]
    public void Only_the_draft_author_or_an_approver_discards_a_draft()
    {
        Guid author = Guid.NewGuid(), other = Guid.NewGuid();
        Assert.Null(CompanyRulePolicy.Discard(CompanyRulePolicy.Draft, author, author, false));
        Assert.Null(CompanyRulePolicy.Discard(CompanyRulePolicy.Draft, other, author, true));
        Assert.Equal("permission_denied", CompanyRulePolicy.Discard(CompanyRulePolicy.Draft, other, author, false));
        Assert.Equal("invalid_state", CompanyRulePolicy.Discard(CompanyRulePolicy.Approved, author, author, false));
        Assert.Equal("separation_of_duties", CompanyRulePolicy.Discard(CompanyRulePolicy.Draft, Guid.Empty, author, true));
    }
}