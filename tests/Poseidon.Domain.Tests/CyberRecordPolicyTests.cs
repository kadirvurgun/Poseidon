using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-CYBER pure rules (63.06 CYP-002..012).
public sealed class CyberRecordPolicyTests
{
    private static CyberControlContent Control(string implementation = "NOT_IMPLEMENTED", string impact = "POTENTIAL", string restriction = "MONITOR", Guid[]? evidence = null) => new("FICTIONAL-C1", "FICTIONAL control", "scope", "role", null,
        "UNKNOWN", "MALWARE", "statement", "UNKNOWN", "UNKNOWN", impact, "consequence", restriction, implementation, "observation", DateTimeOffset.UnixEpoch, null, [Guid.NewGuid()], evidence ?? []);

    [Theory]
    [InlineData("password: hunter2", CyberTextPolicy.Secret)]
    [InlineData("Parola = deniz123", CyberTextPolicy.Secret)]
    [InlineData("kullanıcı şifresi: deniz123", CyberTextPolicy.Secret)]
    [InlineData("API key: abcdef", CyberTextPolicy.Secret)]
    [InlineData("https://user:pass@example.invalid", CyberTextPolicy.Secret)]
    [InlineData("-----BEGIN RSA " + "PRIVATE KEY-----", CyberTextPolicy.Secret)]
    [InlineData("server 192.168.1.10", CyberTextPolicy.Network)]
    [InlineData("segment 10.0.0.0/8.", CyberTextPolicy.Network)]
    [InlineData("fe80::1 answers", CyberTextPolicy.Network)]
    [InlineData("2001:db8:0:1:1:1:1:1", CyberTextPolicy.Network)]
    [InlineData("00-1A-2B-3C-4D-5E", CyberTextPolicy.Network)]
    [InlineData("00:1a:2b:3c:4d:5e", CyberTextPolicy.Network)]
    [InlineData("open tcp/502", CyberTextPolicy.Network)]
    [InlineData("published at exploit-db.com", CyberTextPolicy.Exploit)]
    [InlineData("payload: 90 90", CyberTextPolicy.Exploit)]
    public void Secrets_addresses_and_exploit_text_are_refused(string text, string code) => Assert.Equal(code, CyberTextPolicy.Refusal(null, "", text));

    [Theory]
    [InlineData("The password was changed by the master at 12:30:45")]
    [InlineData("Parola politikası gözden geçirildi; şifreler değiştirildi")]
    [InlineData("Software version 4.12.7, position 41.015 N, port side console 3")]
    [InlineData("Olay 04.12.2026 08:15 saatinde köprüüstünde fark edildi")]
    [InlineData("A vulnerability was reported by the maker; details are kept by the maker")]
    public void Ordinary_text_is_accepted(string text) => Assert.Null(CyberTextPolicy.Refusal(text));

    [Fact]
    public void Control_content_is_only_reviewed_by_steps_and_reviewed_content_is_revised_not_edited()
    {
        var allowed = (from s in CyberControlPolicy.States from a in CyberControlPolicy.Actions.Concat(CyberControlPolicy.Decisions) where CyberControlPolicy.Next(s, a) != null select s + ">" + a + ">" + CyberControlPolicy.Next(s, a)).ToArray();
        Assert.Equal(["DRAFT>SUBMIT>IN_REVIEW", "DRAFT>RETIRE>RETIRED", "IN_REVIEW>APPROVE>APPROVED", "IN_REVIEW>RETURN>RETURNED", "IN_REVIEW>REJECT>REJECTED", "RETURNED>SUBMIT>IN_REVIEW", "RETURNED>RETIRE>RETIRED",
            "APPROVED>REVISE>DRAFT", "APPROVED>RETIRE>RETIRED", "REJECTED>REVISE>DRAFT", "REJECTED>RETIRE>RETIRED"], allowed);
        Assert.All(CyberControlPolicy.States, s => Assert.Equal(s is "DRAFT" or "RETURNED", CyberControlPolicy.Editable(s)));
        Assert.All(CyberControlPolicy.Decisions, a => Assert.True(CyberControlPolicy.NeedsReason(a)));
    }

    [Fact]
    public void A_claim_needs_evidence_and_an_unknown_impact_on_ot_needs_a_restriction()
    {
        Assert.Empty(CyberControlPolicy.Missing(Control(), ["OT"]));
        Assert.Equal(["evidenceIds"], CyberControlPolicy.Missing(Control("IMPLEMENTED"), ["OT"])); Assert.Empty(CyberControlPolicy.Missing(Control("IMPLEMENTED", evidence: [Guid.NewGuid()]), ["OT"]));
        Assert.Equal(["evidenceIds"], CyberControlPolicy.Missing(Control(impact: "NONE_IDENTIFIED"), ["IT"]));
        foreach (var itOt in new[] { "OT", "INTEGRATED", null }) Assert.Equal(["proposedRestriction"], CyberControlPolicy.Missing(Control(impact: "UNKNOWN", restriction: "NONE"), ["IT", itOt]));
        Assert.Empty(CyberControlPolicy.Missing(Control(impact: "UNKNOWN", restriction: "NONE"), ["IT"]));
        Assert.Contains("assetIds", CyberControlPolicy.Missing(Control() with { AssetIds = [] }, []));
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly CyberRestorePolicy.Targets Targets = new(240, 60, 6);
    private static readonly CyberReadinessPolicy.List Required = new([new("FICTIONAL-C1", CompanyRulePolicy.ControlArea), new("FICTIONAL-A1", CompanyRulePolicy.AccessReview)], ["HIGH", "CRITICAL"], Targets, Now.AddMonths(-1));
    private static CyberControlContent Done(DateTimeOffset? observed = null) => Control("IMPLEMENTED", "NONE_IDENTIFIED", evidence: [Guid.NewGuid()]) with { ObservedAt = observed ?? Now.AddDays(-10) };
    private static CyberReadinessPolicy.Control[] Good => [new("FICTIONAL-C1", Done(), false, null), new("FICTIONAL-A1", Done(), false, null)];
    private static CyberRestoreContent Restore(int minutes = 120, int? loss = 30, string integrity = "PASS", string coverage = "COMPLETE", int daysAgo = 3) => new("FICTIONAL restore", Now.AddDays(-daysAgo).AddMinutes(-600), Now.AddDays(-daysAgo).AddMinutes(-minutes),
        Now.AddDays(-daysAgo).AddMinutes(-minutes), Now.AddDays(-daysAgo), loss is { } m ? Now.AddDays(-daysAgo).AddMinutes(-minutes - m) : null, loss == null ? "FICTIONAL log was lost" : null, integrity, coverage);

    [Fact]
    public void Readiness_passes_only_with_the_list_and_a_current_answer_for_every_point()
    {
        CyberReadinessPolicy.Asset system = new(Guid.NewGuid(), "OT", "HIGH"); CyberReadinessPolicy.Asset[] assets = [system]; CyberReadinessPolicy.Test tested = new(system.Id, "VERIFIED", Restore(), Now.AddDays(-2), Guid.NewGuid());
        CyberReadinessPolicy.Outcome assess(CyberReadinessPolicy.Control[]? controls = null, CyberReadinessPolicy.Incident[]? incidents = null, CyberReadinessPolicy.Test[]? tests = null, CyberReadinessPolicy.List? list = null, CyberReadinessPolicy.Asset[]? systems = null) =>
            CyberReadinessPolicy.Assess(systems ?? assets, controls ?? Good, incidents ?? [], tests ?? [tested], list ?? Required, Now);
        void open(string code, CyberReadinessPolicy.Outcome o) { Assert.Equal("UNKNOWN", o.Result); Assert.Contains(code, o.Reasons); }
        Assert.Equal(("PASS", 0), (assess().Result, assess().Reasons.Length)); Assert.Equal("PASS", assess(incidents: [new("CLOSED", "ACTUAL")]).Result);
        // Without the approved list even the best records stay unknown.
        var unlisted = CyberReadinessPolicy.Assess(assets, Good, [], [tested], null, Now); Assert.Equal("UNKNOWN", unlisted.Result); Assert.Equal(CyberReadinessPolicy.ListMissing, unlisted.Reasons);
        var empty = CyberReadinessPolicy.Assess([], [], [], [], Required, Now); Assert.Equal("UNKNOWN", empty.Result); Assert.Contains("NO_ASSETS_RECORDED", empty.Reasons); Assert.Contains("REQUIRED_CONTROL_MISSING", empty.Reasons); Assert.Contains("ACCESS_REVIEW_MISSING", empty.Reasons);
        var hidden = CyberReadinessPolicy.Assess(null, null, null, null, Required, Now); Assert.Equal("UNKNOWN", hidden.Result); Assert.Equal(["ASSETS_WITHHELD", "CONTROLS_WITHHELD", "INCIDENTS_WITHHELD", "RESTORE_TESTS_WITHHELD"], hidden.Reasons);
        CyberReadinessPolicy.Control[] with(CyberReadinessPolicy.Control c) => [c, Good[1]];
        foreach (var code in new[] { "EVIDENCE_NOT_VERIFIED", "EVIDENCE_WITHHELD", "EVIDENCE_NOT_CURRENT" }) open(code, assess(with(Good[0] with { Evidence = code }))); open("CONTROL_REVIEW_OPEN", assess(with(Good[0] with { NewerVersionOpen = true })));
        open("CONTROL_REVIEW_OPEN", assess(with(Good[0] with { Reviewed = null }))); open("CONTROL_OBSERVATION_OLD", assess(with(Good[0] with { Reviewed = Done(Now.AddMonths(-7)) }))); open("REQUIRED_EVIDENCE_MISSING", assess(with(Good[0] with { Reviewed = Done() with { EvidenceIds = [] } })));
        open("ACCESS_REVIEW_OLD", assess([Good[0], Good[1] with { Reviewed = Done(Now.AddMonths(-7)) }])); open("ASSET_NOT_CLASSIFIED", assess(systems: [system, new(Guid.NewGuid(), null, "LOW")])); open("INCIDENT_OPEN", assess(incidents: [new("REPORTED", "UNKNOWN")]));
        open("RESTORE_TEST_MISSING", assess(tests: [])); open("RESTORE_TEST_NOT_CONFIRMED", assess(tests: [tested with { State = "RETURNED" }])); open("RESTORE_TEST_NOT_CONFIRMED", assess(tests: [tested with { State = "RECORDED" }])); open("RESTORE_TEST_NOT_CONFIRMED", assess(tests: [tested with { Content = Restore(daysAgo: 250) }]));
        // Only the systems of the named criticalities need a test.
        Assert.Equal("PASS", assess(systems: [system, new(Guid.NewGuid(), "IT", "LOW")]).Result);
        // The newest test counts; a known failure is not hidden by unknown or withheld sources.
        Assert.Equal("FAIL", assess(tests: [tested, tested with { Content = Restore(minutes: 300, daysAgo: 1) }]).Result); Assert.Equal("PASS", assess(tests: [tested, tested with { Content = Restore(minutes: 300, daysAgo: 9) }]).Result);
        Assert.Equal("FAIL", CyberReadinessPolicy.Assess(null, [Good[0], new("FICTIONAL-X", Control(), false, null)], null, null, null, Now).Result); Assert.Equal("FAIL", assess(incidents: [new("MONITORING", "ACTUAL")]).Result);
    }

    [Fact]
    public void A_returned_newest_test_stays_open_until_it_is_recorded_again_and_equal_times_keep_their_order()
    {
        CyberReadinessPolicy.Test test(string state, int daysAgo, int recordedDaysAgo, byte id = 1) => new(Guid.Empty, state, Restore(daysAgo: daysAgo), Now.AddDays(-recordedDaysAgo), new Guid(id, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]));
        var good = test("VERIFIED", 9, 8); var returned = test("RETURNED", 3, 2); var again = test("VERIFIED", 4, 1);
        Assert.Equal(returned, CyberReadinessPolicy.Newest([good, returned])); Assert.Equal(again, CyberReadinessPolicy.Newest([good, returned, again])); Assert.Null(CyberReadinessPolicy.Newest([]));
        var first = test("VERIFIED", 3, 2); var second = test("RECORDED", 3, 1); Assert.Equal(second, CyberReadinessPolicy.Newest([first, second])); Assert.Equal(second, CyberReadinessPolicy.Newest([second, first]));
        var twin = first with { Id = new Guid(2, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0]) }; Assert.Equal(CyberReadinessPolicy.Newest([first, twin]), CyberReadinessPolicy.Newest([twin, first]));
    }

    [Fact]
    public void A_system_that_was_lowered_or_retired_after_the_list_keeps_the_result_open_until_a_newer_list()
    {
        var id = Guid.NewGuid(); CyberReadinessPolicy.AssetVersion version(long revision, string state, string criticality, int daysAgo) => new(id, revision, state, criticality, Now.AddDays(-daysAgo));
        CyberReadinessPolicy.AssetVersion high = version(1, "DECLARED", "HIGH", 90), low = version(2, "DECLARED", "LOW", 5), retired = version(2, "RETIRED", "HIGH", 5);
        Assert.False(CyberReadinessPolicy.Dropped([high], Required)); Assert.True(CyberReadinessPolicy.Dropped([high, low], Required)); Assert.True(CyberReadinessPolicy.Dropped([high, retired], Required)); Assert.False(CyberReadinessPolicy.Dropped([high, low], null));
        // Lowered and then retired, or raised and lowered after the approval: the same. A change before the approval was seen by the person who approved the list.
        Assert.True(CyberReadinessPolicy.Dropped([high, low, version(3, "RETIRED", "LOW", 1)], Required)); Assert.True(CyberReadinessPolicy.Dropped([low with { Revision = 1 }, version(2, "DECLARED", "CRITICAL", 4), version(3, "DECLARED", "LOW", 3)], Required));
        Assert.False(CyberReadinessPolicy.Dropped([high, low], Required with { ApprovedAt = Now.AddDays(-1) })); Assert.False(CyberReadinessPolicy.Dropped([high, retired, version(3, "DECLARED", "HIGH", 1)], Required));
        var result = CyberReadinessPolicy.Assess([new(id, "OT", "LOW")], Good, [], [], Required, Now, true); Assert.Equal("UNKNOWN", result.Result); Assert.Equal(["SYSTEM_LOWERED_AFTER_LIST"], result.Reasons);
    }

    [Fact]
    public void A_restore_test_meets_the_targets_only_when_checked_complete_recent_and_known()
    {
        string outcome(CyberRestoreContent c, string state = "VERIFIED", CyberRestorePolicy.Targets? targets = null) => CyberRestorePolicy.Outcome(state, c, targets ?? Targets, Now);
        Assert.Equal("PASS", outcome(Restore())); Assert.Equal("PASS", outcome(Restore(240, 60))); Assert.Equal("UNKNOWN", outcome(Restore(), "RECORDED")); Assert.Equal("UNKNOWN", outcome(Restore(), "RETURNED")); Assert.Equal("UNKNOWN", CyberRestorePolicy.Outcome("VERIFIED", Restore(), null, Now));
        foreach (var c in new[] { Restore(loss: null), Restore(integrity: "UNKNOWN"), Restore(coverage: "PARTIAL"), Restore(coverage: "UNKNOWN"), Restore(daysAgo: 250) }) Assert.Equal("UNKNOWN", outcome(c));
        foreach (var c in new[] { Restore(241), Restore(loss: 61), Restore(integrity: "FAIL") }) { Assert.Equal("FAIL", outcome(c)); Assert.Equal("FAIL", outcome(c, "RECORDED")); }
        Assert.True(CyberRestorePolicy.Times(Restore(), Now)); Assert.True(CyberRestorePolicy.Times(Restore(loss: null), Now)); Assert.False(CyberRestorePolicy.Times(Restore(loss: null) with { DataUnknownReason = null }, Now)); Assert.False(CyberRestorePolicy.Times(Restore() with { DataUnknownReason = "FICTIONAL both given" }, Now));
        Assert.False(CyberRestorePolicy.Times(Restore() with { CompletedAt = Now.AddMinutes(1) }, Now)); Assert.False(CyberRestorePolicy.Times(Restore() with { StartedAt = Now }, Now)); Assert.False(CyberRestorePolicy.Times(Restore() with { BackupCapturedAt = Now }, Now));
        Assert.Null(CyberRestorePolicy.Next("VERIFIED", "RETURN")); Assert.Null(CyberRestorePolicy.Next("RETURNED", "VERIFY"));
    }

    [Fact]
    public void A_case_moves_only_with_the_rules_of_today_and_starts_again_after_a_correction()
    {
        Guid severity = Guid.NewGuid(), response = Guid.NewGuid(), closure = Guid.NewGuid(); CyberIncidentPolicy.Rules rules = new(severity, response, closure, 60);
        CyberIncidentPolicy.Step step(long revision, string action, Guid? rule = null, int minutesAgo = 600) => new(revision, action, rule, Now.AddMinutes(-minutesAgo));
        CyberIncidentPolicy.Facts facts(string state, CyberIncidentPolicy.Step[] steps, params CyberIncidentPolicy.Proposal[] proposals) => new(state, "HIGH", severity, "POTENTIAL", [step(1, "SAVE"), step(2, "TRIAGE", severity), .. steps], proposals, []);
        string? refusal(string action, CyberIncidentPolicy.Facts f, CyberIncidentPolicy.Rules? r = null) => CyberIncidentPolicy.Refusal(action, f, r ?? rules, Now);
        var none = new CyberIncidentPolicy.Rules(null, null, null, null); var triaged = facts("TRIAGED", []);
        Assert.Equal("containment_runbook_missing", refusal("NO_CONTAINMENT", triaged, none)); foreach (var a in new[] { "RECORD_RESTORATION", "ACCEPT_RESTORATION", "REQUEST_CLOSURE", "CLOSE" }) Assert.Equal("closure_sources_missing", refusal(a, triaged, none));
        Assert.Null(refusal("TRIAGE", triaged, none)); Assert.Null(refusal("NO_CONTAINMENT", triaged)); Assert.Equal("safety_impact_unknown", refusal("NO_CONTAINMENT", triaged with { SafetyImpact = "UNKNOWN" })); Assert.Equal("containment_missing", refusal("RECORD_RESTORATION", triaged));
        var contained = facts("CONTAINMENT_COORDINATION", [step(3, "PROPOSE_CONTAINMENT")], new CyberIncidentPolicy.Proposal("VERIFIED", 3)); Assert.Null(refusal("RECORD_RESTORATION", contained));
        Assert.Equal("severity_not_assessed", refusal("RECORD_RESTORATION", contained with { Severity = "UNASSESSED" })); Assert.Equal("severity_rule_changed", refusal("RECORD_RESTORATION", contained, rules with { Severity = Guid.NewGuid() }));
        Assert.Equal("containment_open", refusal("RECORD_RESTORATION", contained with { Proposals = [new("VERIFIED", 3), new("AUTHORIZED", 4)] })); Assert.Equal("containment_not_effective", refusal("RECORD_RESTORATION", contained with { Proposals = [new("NOT_EFFECTIVE", 3)] }));
        // A correction makes older containments and decisions worthless; a changed method does the same with "none needed".
        Assert.Equal("containment_missing", refusal("RECORD_RESTORATION", contained with { Steps = [.. contained.Steps, step(4, "CORRECT"), step(5, "TRIAGE", severity)] }));
        var notNeeded = facts("CONTAINMENT_COORDINATION", [step(3, "NO_CONTAINMENT", response)]); Assert.Null(refusal("RECORD_RESTORATION", notNeeded)); Assert.Equal("containment_missing", refusal("RECORD_RESTORATION", notNeeded, rules with { Response = Guid.NewGuid() }));
        Assert.Equal("containment_missing", refusal("RECORD_RESTORATION", notNeeded with { Steps = [.. notNeeded.Steps, step(4, "TRIAGE", severity)] }));
        var review = facts("RECOVERY_REVIEW", [step(4, "RECORD_RESTORATION", closure)]); Assert.Null(refusal("ACCEPT_RESTORATION", review)); Assert.Equal("rule_changed", refusal("ACCEPT_RESTORATION", review, rules with { Closure = Guid.NewGuid() })); Assert.Null(refusal("RETURN", review, none));
        var monitoring = facts("MONITORING", [step(5, "ACCEPT_RESTORATION", closure, 30)]); Assert.Equal("monitoring_period_open", refusal("REQUEST_CLOSURE", monitoring)); Assert.Null(refusal("REQUEST_CLOSURE", monitoring, rules with { MonitoringMinutes = 30 }));
        Assert.Equal("rule_changed", refusal("REQUEST_CLOSURE", monitoring, rules with { Closure = Guid.NewGuid() }));
        var closing = facts("CLOSURE_REVIEW", [step(6, "REQUEST_CLOSURE", closure)]); Assert.Null(refusal("CLOSE", closing)); Assert.Equal("rule_changed", refusal("CLOSE", closing, rules with { Closure = Guid.NewGuid() }));
        Assert.Equal("TRIAGED", CyberIncidentPolicy.Next("CLOSED", "REOPEN")); Assert.Equal("CLOSED", CyberIncidentPolicy.Next("CLOSURE_REVIEW", "CLOSE")); Assert.DoesNotContain("UNKNOWN", CyberIncidentPolicy.PrivacyDecisions); Assert.DoesNotContain("POSSIBLE", CyberIncidentPolicy.PrivacyDecisions);
        // Every open state has a step that does not depend on a rule, so no case can get stuck.
        Assert.All(CyberIncidentPolicy.States, s => Assert.Contains(CyberIncidentPolicy.Steps.Concat(CyberIncidentPolicy.Decisions), a => CyberIncidentPolicy.Next(s, a) != null && CyberIncidentPolicy.RuleKind(a) == null));
        Assert.True(CyberIncidentPolicy.Time("EXACT", Now, null)); Assert.False(CyberIncidentPolicy.Time("EXACT", null, null)); Assert.False(CyberIncidentPolicy.Time("UNKNOWN", null, null)); Assert.True(CyberIncidentPolicy.Time("UNKNOWN", null, "time was not noted"));
    }

    [Fact]
    public void A_measure_without_effect_a_later_proposal_and_a_system_that_is_not_IT_keep_the_restoration_closed()
    {
        Guid severity = Guid.NewGuid(), response = Guid.NewGuid(), closure = Guid.NewGuid(), pump = Guid.NewGuid(), office = Guid.NewGuid(); CyberIncidentPolicy.Rules rules = new(severity, response, closure, 60);
        CyberIncidentPolicy.Step step(long revision, string action, Guid? rule = null) => new(revision, action, rule, Now.AddHours(-9)); CyberIncidentPolicy.Proposal measure(string state, long revision, Guid? asset, string effect = "ISOLATE_MANUALLY") => new(state, revision, asset, effect);
        CyberIncidentPolicy.Facts facts(CyberIncidentPolicy.Step[] steps, CyberIncidentPolicy.Proposal[] measures, params CyberIncidentPolicy.Subject[] systems) => new("CONTAINMENT_COORDINATION", "HIGH", severity, "POTENTIAL", [step(1, "SAVE"), step(2, "TRIAGE", severity), .. steps], measures, systems);
        string? refusal(CyberIncidentPolicy.Facts f, string action = "RECORD_RESTORATION", CyberIncidentPolicy.Rules? r = null) => CyberIncidentPolicy.Refusal(action, f, r ?? rules, Now); var failed = measure("NOT_EFFECTIVE", 3, pump);
        // The measure that worked has to be a later one on the same system; another system, an earlier one or a restoration does not answer for it.
        Assert.Null(refusal(facts([], [failed, measure("VERIFIED", 4, pump)]))); foreach (var other in new[] { measure("VERIFIED", 4, office), measure("VERIFIED", 2, pump), measure("VERIFIED", 4, pump, "RESTORE_MANUALLY") }) Assert.Equal("containment_not_effective", refusal(facts([], [failed, other])));
        Assert.Null(refusal(facts([step(4, "NO_CONTAINMENT", response)], [failed]))); Assert.Equal("containment_not_effective", refusal(facts([step(4, "CORRECT"), step(5, "TRIAGE", severity)], [failed, measure("VERIFIED", 6, office)])));
        // A later proposal ends the decision that none is needed; restoring is no containment and does not end it.
        Assert.Equal("containment_missing", refusal(facts([step(3, "NO_CONTAINMENT", response)], [measure("RETURNED", 4, pump)]))); Assert.Null(refusal(facts([step(3, "NO_CONTAINMENT", response)], [measure("VERIFIED", 4, pump, "RESTORE_MANUALLY")]))); Assert.Equal("containment_missing", refusal(facts([], [measure("VERIFIED", 3, pump, "RESTORE_MANUALLY")])));
        // 63.06 paragraph 232 and 245: a system that is not clearly IT is restored with the authorisation on board, in this round of the case.
        CyberIncidentPolicy.Subject ot = new(pump, true), it = new(office, false), unnamed = new(null, true); CyberIncidentPolicy.Proposal isolated = measure("VERIFIED", 3, pump), restored = measure("VERIFIED", 4, pump, "RESTORE_MANUALLY");
        Assert.Equal("restoration_authorization_missing", refusal(facts([], [isolated], ot, it))); Assert.Null(refusal(facts([], [isolated], it))); Assert.Null(refusal(facts([], [isolated, restored], ot, it))); Assert.Equal("restoration_authorization_missing", refusal(facts([], [isolated], unnamed))); Assert.Equal("restoration_authorization_missing", refusal(facts([], [isolated, restored with { State = "CANCELLED" }], ot)));
        var review = facts([step(5, "RECORD_RESTORATION", closure)], [isolated], ot) with { State = "RECOVERY_REVIEW" }; Assert.Equal("restoration_authorization_missing", refusal(review, "ACCEPT_RESTORATION")); Assert.Null(refusal(review, "RETURN"));
        // The severity scale counts until the case is closed; a new assessment is always possible.
        foreach (var (state, action) in new[] { ("RECOVERY_REVIEW", "ACCEPT_RESTORATION"), ("MONITORING", "REQUEST_CLOSURE"), ("CLOSURE_REVIEW", "CLOSE") }) {
            var late = facts([step(5, "RECORD_RESTORATION", closure), step(6, "ACCEPT_RESTORATION", closure), step(7, "REQUEST_CLOSURE", closure)], [isolated, restored], ot) with { State = state };
            Assert.Null(refusal(late, action)); Assert.Equal("severity_rule_changed", refusal(late, action, rules with { Severity = Guid.NewGuid() })); Assert.Null(refusal(late, "TRIAGE", rules with { Severity = Guid.NewGuid() }));
        }
    }

    [Fact]
    public void A_system_counts_as_IT_only_when_it_was_so_since_the_start_of_the_case()
    {
        (string?, DateTimeOffset) version(string? itOt, int daysAgo) => (itOt, Now.AddDays(-daysAgo)); var start = Now.AddDays(-5);
        Assert.True(CyberAssetPolicy.AlwaysIt([version("IT", 9)], start)); Assert.True(CyberAssetPolicy.AlwaysIt([version("OT", 9), version("IT", 6)], start)); Assert.True(CyberAssetPolicy.AlwaysIt([version("IT", 2)], start));
        foreach (var versions in new[] { new[] { version("OT", 9), version("IT", 2) }, [version("IT", 9), version(null, 3), version("IT", 2)], [version("INTEGRATED", 3), version("IT", 2)], [version("OT", 9)], [] }) Assert.False(CyberAssetPolicy.AlwaysIt(versions, start));
    }

    [Fact]
    public void A_containment_needs_the_method_the_person_on_board_and_another_person_for_each_fact()
    {
        Guid author = Guid.NewGuid(), master = Guid.NewGuid(), other = Guid.NewGuid(), method = Guid.NewGuid(); CyberContainmentPolicy.Facts it = new("SUBMITTED", "NOT_OBSERVED", false, 3, 1, author, null, null, null), ot = it with { NeedsOt = true };
        string? refusal(string action, CyberContainmentPolicy.Facts p, Guid actor, Guid? rule, bool prepared = false) => CyberContainmentPolicy.Refusal(action, p, rule, actor, prepared);
        Assert.False(CyberContainmentPolicy.NeedsOt("ACCOUNT_REQUEST", "REVOKE_ACCESS", true)); Assert.True(CyberContainmentPolicy.NeedsOt("ACCOUNT_REQUEST", "REVOKE_ACCESS", false)); Assert.True(CyberContainmentPolicy.NeedsOt("MANUAL_OT_TASK", "REVOKE_ACCESS", true));
        foreach (var byHand in new[] { "ISOLATE_MANUALLY", "RESTORE_MANUALLY" }) Assert.True(CyberContainmentPolicy.NeedsOt("ACCOUNT_REQUEST", byHand, true));
        // Whoever wrote or prepared the case decides about none of its measures, also when another person proposed it; carrying out and cancelling stay possible.
        foreach (var (action, facts) in new[] { ("AUTHORIZE", it), ("AUTHORIZE_OT", ot), ("RETURN", it), ("CONFIRM_EFFECT", it with { State = "CARRIED_OUT", EffectState = "OBSERVED", PerformedBy = master }), ("DENY_EFFECT", it with { State = "CARRIED_OUT", PerformedBy = master }) }) { Assert.Null(refusal(action, facts, other, method)); Assert.Equal("separation_of_duties", refusal(action, facts, other, method, true)); }
        Assert.Null(refusal("CANCEL", it with { State = "AUTHORIZED" }, other, method, true)); Assert.Null(refusal("CARRY_OUT", it with { State = "AUTHORIZED" }, other, method, true));
        // After a correction of the case an old authorisation is not used any more, only cancelled.
        Assert.Equal("containment_case_corrected", refusal("CARRY_OUT", it with { State = "AUTHORIZED", CaseSince = 4 }, other, method)); Assert.Null(refusal("CANCEL", it with { State = "AUTHORIZED", CaseSince = 4 }, other, method));
        Assert.Equal("containment_runbook_missing", refusal("AUTHORIZE", it, other, null)); Assert.Equal("operational_authorization_missing", refusal("AUTHORIZE", ot, other, null)); Assert.Equal("operational_authorization_missing", refusal("AUTHORIZE", ot, other, method));
        Assert.Null(refusal("AUTHORIZE", it, other, method)); Assert.Equal("separation_of_duties", refusal("AUTHORIZE", it, author, method)); Assert.Equal("containment_case_corrected", refusal("AUTHORIZE", it with { CaseSince = 4 }, other, method));
        Assert.Null(refusal("AUTHORIZE_OT", ot, master, method)); Assert.Equal("separation_of_duties", refusal("AUTHORIZE_OT", ot, author, method)); Assert.Equal("invalid_transition", refusal("AUTHORIZE_OT", it, master, method));
        var agreed = ot with { OtBy = master, OtRuleId = method }; Assert.Null(refusal("AUTHORIZE", agreed, other, method)); Assert.Equal("separation_of_duties", refusal("AUTHORIZE", agreed, master, method)); Assert.Equal("rule_changed", refusal("AUTHORIZE", agreed, other, Guid.NewGuid()));
        Assert.Null(refusal("CARRY_OUT", it with { State = "AUTHORIZED" }, author, null)); Assert.Equal("operational_authorization_missing", refusal("CARRY_OUT", ot with { State = "AUTHORIZED" }, author, method));
        var done = it with { State = "CARRIED_OUT", EffectState = "OBSERVED", PerformedBy = master }; Assert.Null(refusal("CONFIRM_EFFECT", done, other, null)); foreach (var a in new[] { author, master }) Assert.Equal("separation_of_duties", refusal("CONFIRM_EFFECT", done, a, null));
        foreach (var seen in new[] { "UNKNOWN", "NOT_OBSERVED" }) { Assert.Equal("containment_effect_not_observed", refusal("CONFIRM_EFFECT", done with { EffectState = seen }, other, null)); Assert.Null(refusal("DENY_EFFECT", done with { EffectState = seen }, other, null)); }
        bool inTime(int performed, int? ended = null) => CyberContainmentPolicy.InTime(Now.AddMinutes(performed), Now.AddMinutes(-60), Now.AddMinutes(-10), ended is { } e ? Now.AddMinutes(e) : null, Now);
        Assert.True(CyberContainmentPolicy.InTime(Now.AddMinutes(-60), Now.AddMinutes(-60).AddSeconds(59), Now, null, Now)); Assert.False(CyberContainmentPolicy.InTime(Now.AddMinutes(-61), Now.AddMinutes(-60).AddSeconds(59), Now, null, Now));
        Assert.True(inTime(-30)); Assert.False(inTime(-61)); Assert.False(inTime(-5)); Assert.False(inTime(-30, -40)); Assert.True(inTime(-30, -20));
        Assert.Null(CyberContainmentPolicy.Next("RETURNED", "REJECT")); Assert.Equal("CANCELLED", CyberContainmentPolicy.Next("AUTHORIZED", "CANCEL"));
    }

    [Fact]
    public void Coverage_counts_only_a_usable_record_and_never_a_hidden_one()
    {
        Assert.Null(RequirementCoverage.State(["EXPIRED", null], true)); Assert.Equal("EXPIRED", RequirementCoverage.State(["EXPIRED", "CERTIFICATE_NOT_VERIFIED"], false)); Assert.Equal("NOT_RECORDED", RequirementCoverage.State([], false)); Assert.Equal("WITHHELD", RequirementCoverage.State([], true));
        Assert.Null(RequirementCoverage.Evidence("VERIFIED", "CURRENT")); Assert.Equal("EVIDENCE_STALE", RequirementCoverage.Evidence("VERIFIED", "STALE")); Assert.Equal("UNVERIFIED", RequirementCoverage.Evidence("UNVERIFIED", "CURRENT"));
        Assert.True(RequirementCoverage.Same(" FICTIONAL a", "fictional A ")); Assert.False(RequirementCoverage.Same(null, null)); Assert.False(RequirementCoverage.Same(" ", " "));
        Assert.True(RequirementCoverage.Applies("ALL_VESSELS", true)); Assert.True(RequirementCoverage.Applies("TUGS", true)); Assert.False(RequirementCoverage.Applies("TUGS", false)); Assert.False(RequirementCoverage.Applies(null, false));
    }

    // RAD-005 (docs/requirements/po-rad-20261210.md L43-L46): the digital infrastructure fields of a declared system.
    private static CyberAssetContent Device(string? deviceClass = "NETWORK_DEVICE", string? itOt = "IT", string criticality = "HIGH", string? software = "v4.12 build 7", string? connection = "CONNECTED",
        DateOnly? checkedOn = null) => new("FICTIONAL-SW1", "FICTIONAL switch", null, itOt, criticality, null, null, null, null, deviceClass, "FICTIONAL maker", "FICTIONAL model", software, "FICTIONAL TA ref", connection, checkedOn ?? new DateOnly(2026, 12, 1));

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void A_fully_declared_entry_is_declared_complete_and_never_more()
    {
        Assert.Equal(CyberAssetPolicy.DeclaredComplete, CyberAssetPolicy.InventoryReview(Device()));
        Assert.Empty(CyberAssetPolicy.InventoryGaps(Device()));
        // The vocabulary has no word that would claim a secure, compliant or ready system.
        Assert.DoesNotContain(CyberAssetPolicy.Reviews, r => r.Contains("READY") || r.Contains("COMPLIANT") || r.Contains("SECURE") || r.Contains("VERIFIED"));
    }

    [Theory]
    [Trait("Requirement", "RAD-005")]
    [InlineData("deviceClass")]
    [InlineData("itOt")]
    [InlineData("criticality")]
    [InlineData("manufacturer")]
    [InlineData("model")]
    [InlineData("softwareVersion")]
    [InlineData("typeApproval")]
    [InlineData("connectionState")]
    [InlineData("lastVerifiedOn")]
    public void Each_unknown_field_keeps_the_entry_review_required(string field)
    {
        var c = Device();
        c = field switch {
            "deviceClass" => c with { DeviceClass = null }, "itOt" => c with { ItOt = null }, "criticality" => c with { Criticality = CyberAssetPolicy.Unknown },
            "manufacturer" => c with { Manufacturer = null }, "model" => c with { Model = " " }, "typeApproval" => c with { TypeApproval = null },
            "softwareVersion" => c with { SoftwareVersion = " " }, "connectionState" => c with { ConnectionState = null }, _ => c with { LastVerifiedOn = null } };
        Assert.Equal(CyberAssetPolicy.ReviewRequired, CyberAssetPolicy.InventoryReview(c));
        Assert.Equal([field], CyberAssetPolicy.InventoryGaps(c));
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void An_entry_saved_before_the_inventory_fields_reads_them_as_unknown()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<CyberAssetContent>("""{"code":"FICTIONAL-OLD","name":"FICTIONAL","function":null,"itOt":"OT","criticality":"LOW","zoneName":null,"responsibleRole":null,"equipmentId":null,"notes":null}""",
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Equal((null, null, null, (DateOnly?)null), (old.DeviceClass, old.SoftwareVersion, old.ConnectionState, old.LastVerifiedOn));
        Assert.Equal(["deviceClass", "manufacturer", "model", "softwareVersion", "typeApproval", "connectionState", "lastVerifiedOn"], CyberAssetPolicy.InventoryGaps(old));
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void Choices_are_closed_and_a_check_day_is_not_in_the_future()
    {
        var today = new DateOnly(2026, 12, 14);
        Assert.True(CyberAssetPolicy.ValidInventory(Device(), today));
        Assert.True(CyberAssetPolicy.ValidInventory(Device(deviceClass: null, connection: null) with { LastVerifiedOn = null }, today));
        Assert.True(CyberAssetPolicy.ValidInventory(Device(checkedOn: today), today));
        Assert.False(CyberAssetPolicy.ValidInventory(Device(checkedOn: today.AddDays(1)), today));
        Assert.False(CyberAssetPolicy.ValidInventory(Device(checkedOn: new DateOnly(1980, 1, 1)), today));
        Assert.False(CyberAssetPolicy.ValidInventory(Device(deviceClass: "ROUTER"), today));
        Assert.False(CyberAssetPolicy.ValidInventory(Device(connection: "UNKNOWN"), today));
        Assert.Equal(CyberAssetPolicy.DeviceClasses.Length, CyberAssetPolicy.DeviceClasses.Distinct().Count());
    }

    [Theory]
    [Trait("Requirement", "RAD-005")]
    [InlineData("v4.12 build 7", null)]
    [InlineData("R2.1.0", null)]
    [InlineData("10.0.0.1", CyberTextPolicy.Network)]
    public void A_software_version_that_reads_as_a_network_address_is_refused(string version, string? code) => Assert.Equal(code, CyberTextPolicy.Refusal(version));

    // QA RAD-005 m2: the age limit of the last check is a company rule (CYBER_INVENTORY_RULE). Without an approved limit no check is old.
    private static CompanyRuleContent InventoryRule(int? days = null, bool dotted = false) => CompanyRuleContent.Empty with { Title = "FICTIONAL inventory rule", Basis = "FICTIONAL basis",
        Items = days is { } d ? [new("MAX-AGE", "FICTIONAL yearly check", CompanyRulePolicy.VerificationMaxAge, null, null, IntervalDays: d)] : [], AcceptableAreas = dotted ? [CompanyRulePolicy.DottedVersions] : [] };

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void Without_an_age_limit_an_old_check_stays_declared_complete()
    {
        var today = new DateOnly(2026, 12, 14); var old = Device(checkedOn: new DateOnly(2001, 1, 1));
        Assert.Equal(CyberAssetPolicy.DeclaredComplete, CyberAssetPolicy.InventoryReview(old, null, today));
        Assert.Empty(CyberAssetPolicy.InventoryGaps(old, null, today));
        // No approved rule and an approved rule without an item both mean "no limit"; nothing invents a number of days.
        Assert.Equal(new CyberAssetPolicy.InventoryRule(null, false), CyberAssetPolicy.Rule(null));
        Assert.Equal(new CyberAssetPolicy.InventoryRule(null, false), CyberAssetPolicy.Rule(InventoryRule()));
        Assert.Empty(CompanyRulePolicy.Missing(CompanyRulePolicy.CyberInventory, InventoryRule()));
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void With_an_age_limit_an_older_check_is_review_required_with_its_own_reason()
    {
        var today = new DateOnly(2026, 12, 14); var limit = CyberAssetPolicy.Rule(InventoryRule(30)).MaxAgeDays;
        Assert.Equal(30, limit);
        // Exactly 30 days ago is still inside the limit; 31 days ago is old.
        Assert.Equal(CyberAssetPolicy.DeclaredComplete, CyberAssetPolicy.InventoryReview(Device(checkedOn: today.AddDays(-30)), limit, today));
        Assert.Equal(CyberAssetPolicy.DeclaredComplete, CyberAssetPolicy.InventoryReview(Device(checkedOn: today), limit, today));
        var old = Device(checkedOn: today.AddDays(-31));
        Assert.Equal(CyberAssetPolicy.ReviewRequired, CyberAssetPolicy.InventoryReview(old, limit, today));
        Assert.Equal([CyberAssetPolicy.LastVerifiedStale], CyberAssetPolicy.InventoryGaps(old, limit, today));
        Assert.Contains(CyberAssetPolicy.LastVerifiedStale, CyberAssetPolicy.InventoryGapCodes);
        // An unknown check day stays "unknown", not "old".
        Assert.Equal(["lastVerifiedOn"], CyberAssetPolicy.InventoryGaps(Device() with { LastVerifiedOn = null }, limit, today));
    }

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void The_inventory_rule_kind_accepts_one_limit_in_days_and_the_dotted_version_case_only()
    {
        const string kind = CompanyRulePolicy.CyberInventory;
        Assert.Contains(kind, CompanyRulePolicy.Kinds);
        Assert.True(CompanyRulePolicy.ValidDraft(kind, InventoryRule(365, true)));
        Assert.Empty(CompanyRulePolicy.Missing(kind, InventoryRule(365, true)));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, InventoryRule(0)));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, InventoryRule(CompanyRulePolicy.MaxIntervalDays + 1)));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, InventoryRule(30) with { Items = [.. InventoryRule(30).Items, new("MAX-AGE-2", "FICTIONAL", CompanyRulePolicy.VerificationMaxAge, null, null, IntervalDays: 60)] }));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, InventoryRule() with { AcceptableAreas = ["ANONYMOUS_SUBMISSION"] }));
        Assert.False(CompanyRulePolicy.ValidDraft(kind, InventoryRule() with { Items = [new("MAX-AGE", "FICTIONAL", CompanyRulePolicy.VerificationMaxAge, true, null, IntervalDays: 30)] }));
        Assert.Contains("item_incomplete", CompanyRulePolicy.Missing(kind, InventoryRule() with { Items = [new("MAX-AGE", "FICTIONAL", CompanyRulePolicy.VerificationMaxAge, null, null)] }));
        Assert.Contains("item_incomplete", CompanyRulePolicy.Missing(kind, InventoryRule() with { Items = [new("MAX-AGE", "FICTIONAL", null, null, null, IntervalDays: 30)] }));
        Assert.True(CyberAssetPolicy.Rule(InventoryRule(null, true)).DottedVersions);
    }

    // QA RAD-005 m1: a four-part firmware version may be recorded only in the software version field and only while the company allows it.
    [Theory]
    [Trait("Requirement", "RAD-005")]
    [InlineData("2.1.0.4", false, CyberTextPolicy.Network)]
    [InlineData("2.1.0.4", true, null)]
    [InlineData("v10.0.0.1 build 7", true, null)]
    [InlineData("10.0.0.0/24", true, CyberTextPolicy.Network)]
    [InlineData("2.1.0.4 on 192.168.1.10/24", true, CyberTextPolicy.Network)]
    [InlineData("2.1.0.4 fe80::1", true, CyberTextPolicy.Network)]
    [InlineData("2.1.0.4 tcp/502", true, CyberTextPolicy.Network)]
    [InlineData("2.1.0.4 00-1A-2B-3C-4D-5E", true, CyberTextPolicy.Network)]
    [InlineData("2.1.0.4 password: hunter2", true, CyberTextPolicy.Secret)]
    [InlineData("2.1.0.4 metasploit", true, CyberTextPolicy.Network)] // not a whole version: the full check refuses it (network first)
    [InlineData("1.2.3.4.5", true, null)]
    [InlineData("v2.1.0.4", true, null)]
    [InlineData("10.0.0.1:8080", true, CyberTextPolicy.Network)]
    [InlineData("v10.0.0.1:8080", true, CyberTextPolicy.Network)]
    [InlineData("host 192.168.1.10", true, CyberTextPolicy.Network)]
    [InlineData("192.168.1.1, 10.0.0.1", true, CyberTextPolicy.Network)]
    [InlineData("10.0.0.1 mask 255.255.255.0", true, CyberTextPolicy.Network)]
    [InlineData("10.0.0.1\\24", true, CyberTextPolicy.Network)]
    [InlineData("\uFF12.\uFF11.\uFF10.\uFF14", true, CyberTextPolicy.Network)]
    [InlineData(null, true, null)]
    public void A_dotted_version_is_allowed_only_when_the_company_allows_it(string? version, bool allowed, string? code) => Assert.Equal(code, CyberTextPolicy.VersionRefusal(version, allowed));

    [Fact]
    [Trait("Requirement", "RAD-005")]
    public void Other_fields_keep_the_network_check_when_dotted_versions_are_allowed()
    {
        // The allowance is a property of the version field only: the general check knows no exception.
        Assert.Equal(CyberTextPolicy.Network, CyberTextPolicy.Refusal("FICTIONAL switch 2.1.0.4"));
        Assert.Equal(CyberTextPolicy.Network, CyberTextPolicy.Refusal(null, "notes 10.0.0.1", "model"));
        Assert.Null(CyberTextPolicy.VersionRefusal("2.1.0.4", true));
    }
}
