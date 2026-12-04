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
    private static readonly CyberReadinessPolicy.List Required = new([new("FICTIONAL-C1", CompanyRulePolicy.ControlArea), new("FICTIONAL-A1", CompanyRulePolicy.AccessReview)], ["HIGH", "CRITICAL"], Targets);
    private static CyberControlContent Done(DateTimeOffset? observed = null) => Control("IMPLEMENTED", "NONE_IDENTIFIED", evidence: [Guid.NewGuid()]) with { ObservedAt = observed ?? Now.AddDays(-10) };
    private static CyberReadinessPolicy.Control[] Good => [new("FICTIONAL-C1", Done(), false, true), new("FICTIONAL-A1", Done(), false, true)];
    private static CyberRestoreContent Restore(int minutes = 120, int? loss = 30, string integrity = "PASS", string coverage = "COMPLETE", int daysAgo = 3) => new("FICTIONAL restore", Now.AddDays(-daysAgo).AddMinutes(-600), Now.AddDays(-daysAgo).AddMinutes(-minutes),
        Now.AddDays(-daysAgo).AddMinutes(-minutes), Now.AddDays(-daysAgo), loss is { } m ? Now.AddDays(-daysAgo).AddMinutes(-minutes - m) : null, loss == null ? "FICTIONAL log was lost" : null, integrity, coverage);

    [Fact]
    public void Readiness_passes_only_with_the_list_and_a_current_answer_for_every_point()
    {
        CyberReadinessPolicy.Asset system = new(Guid.NewGuid(), "OT", "HIGH"); CyberReadinessPolicy.Asset[] assets = [system]; CyberReadinessPolicy.Test tested = new(system.Id, "VERIFIED", Restore());
        CyberReadinessPolicy.Outcome assess(CyberReadinessPolicy.Control[]? controls = null, CyberReadinessPolicy.Incident[]? incidents = null, CyberReadinessPolicy.Test[]? tests = null, CyberReadinessPolicy.List? list = null, CyberReadinessPolicy.Asset[]? systems = null) =>
            CyberReadinessPolicy.Assess(systems ?? assets, controls ?? Good, incidents ?? [], tests ?? [tested], list ?? Required, Now);
        void open(string code, CyberReadinessPolicy.Outcome o) { Assert.Equal("UNKNOWN", o.Result); Assert.Contains(code, o.Reasons); }
        Assert.Equal(("PASS", 0), (assess().Result, assess().Reasons.Length)); Assert.Equal("PASS", assess(incidents: [new("CLOSED", "ACTUAL")]).Result);
        // Without the approved list even the best records stay unknown.
        var unlisted = CyberReadinessPolicy.Assess(assets, Good, [], [tested], null, Now); Assert.Equal("UNKNOWN", unlisted.Result); Assert.Equal(CyberReadinessPolicy.ListMissing, unlisted.Reasons);
        var empty = CyberReadinessPolicy.Assess([], [], [], [], Required, Now); Assert.Equal("UNKNOWN", empty.Result); Assert.Contains("NO_ASSETS_RECORDED", empty.Reasons); Assert.Contains("REQUIRED_CONTROL_MISSING", empty.Reasons); Assert.Contains("ACCESS_REVIEW_MISSING", empty.Reasons);
        var hidden = CyberReadinessPolicy.Assess(null, null, null, null, Required, Now); Assert.Equal("UNKNOWN", hidden.Result); Assert.Equal(["ASSETS_WITHHELD", "CONTROLS_WITHHELD", "INCIDENTS_WITHHELD", "RESTORE_TESTS_WITHHELD"], hidden.Reasons);
        CyberReadinessPolicy.Control[] with(CyberReadinessPolicy.Control c) => [c, Good[1]];
        open("EVIDENCE_NOT_VERIFIED", assess(with(Good[0] with { EvidenceVerified = false }))); open("EVIDENCE_WITHHELD", assess(with(Good[0] with { EvidenceVerified = null }))); open("CONTROL_REVIEW_OPEN", assess(with(Good[0] with { NewerVersionOpen = true })));
        open("CONTROL_REVIEW_OPEN", assess(with(Good[0] with { Reviewed = null }))); open("CONTROL_OBSERVATION_OLD", assess(with(Good[0] with { Reviewed = Done(Now.AddMonths(-7)) }))); open("REQUIRED_EVIDENCE_MISSING", assess(with(Good[0] with { Reviewed = Done() with { EvidenceIds = [] } })));
        open("ACCESS_REVIEW_OLD", assess([Good[0], Good[1] with { Reviewed = Done(Now.AddMonths(-7)) }])); open("ASSET_NOT_CLASSIFIED", assess(systems: [system, new(Guid.NewGuid(), null, "LOW")])); open("INCIDENT_OPEN", assess(incidents: [new("REPORTED", "UNKNOWN")]));
        open("RESTORE_TEST_MISSING", assess(tests: [])); open("RESTORE_TEST_MISSING", assess(tests: [tested with { State = "RETURNED" }])); open("RESTORE_TEST_NOT_CONFIRMED", assess(tests: [tested with { State = "RECORDED" }])); open("RESTORE_TEST_NOT_CONFIRMED", assess(tests: [tested with { Content = Restore(daysAgo: 250) }]));
        // Only the systems of the named criticalities need a test.
        Assert.Equal("PASS", assess(systems: [system, new(Guid.NewGuid(), "IT", "LOW")]).Result);
        // The newest test counts; a known failure is not hidden by unknown or withheld sources.
        Assert.Equal("FAIL", assess(tests: [tested, tested with { Content = Restore(minutes: 300, daysAgo: 1) }]).Result); Assert.Equal("PASS", assess(tests: [tested, tested with { Content = Restore(minutes: 300, daysAgo: 9) }]).Result);
        Assert.Equal("FAIL", CyberReadinessPolicy.Assess(null, [Good[0], new("FICTIONAL-X", Control(), false, true)], null, null, null, Now).Result); Assert.Equal("FAIL", assess(incidents: [new("MONITORING", "ACTUAL")]).Result);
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
        CyberIncidentPolicy.Facts facts(string state, CyberIncidentPolicy.Step[] steps, params CyberIncidentPolicy.Proposal[] proposals) => new(state, "HIGH", severity, "POTENTIAL", [step(1, "SAVE"), step(2, "TRIAGE", severity), .. steps], proposals);
        string? refusal(string action, CyberIncidentPolicy.Facts f, CyberIncidentPolicy.Rules? r = null) => CyberIncidentPolicy.Refusal(action, f, r ?? rules, Now);
        var none = new CyberIncidentPolicy.Rules(null, null, null, null); var triaged = facts("TRIAGED", []);
        Assert.Equal("containment_runbook_missing", refusal("NO_CONTAINMENT", triaged, none)); foreach (var a in new[] { "RECORD_RESTORATION", "ACCEPT_RESTORATION", "REQUEST_CLOSURE", "CLOSE" }) Assert.Equal("closure_sources_missing", refusal(a, triaged, none));
        Assert.Null(refusal("TRIAGE", triaged, none)); Assert.Null(refusal("NO_CONTAINMENT", triaged)); Assert.Equal("safety_impact_unknown", refusal("NO_CONTAINMENT", triaged with { SafetyImpact = "UNKNOWN" })); Assert.Equal("containment_missing", refusal("RECORD_RESTORATION", triaged));
        var contained = facts("CONTAINMENT_COORDINATION", [step(3, "PROPOSE_CONTAINMENT")], new CyberIncidentPolicy.Proposal("VERIFIED", 3)); Assert.Null(refusal("RECORD_RESTORATION", contained));
        Assert.Equal("severity_not_assessed", refusal("RECORD_RESTORATION", contained with { Severity = "UNASSESSED" })); Assert.Equal("severity_rule_changed", refusal("RECORD_RESTORATION", contained, rules with { Severity = Guid.NewGuid() }));
        Assert.Equal("containment_open", refusal("RECORD_RESTORATION", contained with { Proposals = [new("VERIFIED", 3), new("AUTHORIZED", 4)] })); Assert.Equal("containment_missing", refusal("RECORD_RESTORATION", contained with { Proposals = [new("NOT_EFFECTIVE", 3)] }));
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
    public void A_containment_needs_the_method_the_person_on_board_and_another_person_for_each_fact()
    {
        Guid author = Guid.NewGuid(), master = Guid.NewGuid(), other = Guid.NewGuid(), method = Guid.NewGuid(); CyberContainmentPolicy.Facts it = new("SUBMITTED", "NOT_OBSERVED", false, 3, 1, author, null, null, null), ot = it with { NeedsOt = true };
        string? refusal(string action, CyberContainmentPolicy.Facts p, Guid actor, Guid? rule) => CyberContainmentPolicy.Refusal(action, p, rule, actor);
        foreach (var itOt in new[] { "OT", "INTEGRATED", null }) Assert.True(CyberContainmentPolicy.NeedsOt("ACCOUNT_REQUEST", itOt)); Assert.False(CyberContainmentPolicy.NeedsOt("ACCOUNT_REQUEST", "IT")); Assert.True(CyberContainmentPolicy.NeedsOt("MANUAL_OT_TASK", "IT"));
        Assert.Equal("containment_runbook_missing", refusal("AUTHORIZE", it, other, null)); Assert.Equal("operational_authorization_missing", refusal("AUTHORIZE", ot, other, null)); Assert.Equal("operational_authorization_missing", refusal("AUTHORIZE", ot, other, method));
        Assert.Null(refusal("AUTHORIZE", it, other, method)); Assert.Equal("separation_of_duties", refusal("AUTHORIZE", it, author, method)); Assert.Equal("containment_case_corrected", refusal("AUTHORIZE", it with { CaseSince = 4 }, other, method));
        Assert.Null(refusal("AUTHORIZE_OT", ot, master, method)); Assert.Equal("separation_of_duties", refusal("AUTHORIZE_OT", ot, author, method)); Assert.Equal("invalid_transition", refusal("AUTHORIZE_OT", it, master, method));
        var agreed = ot with { OtBy = master, OtRuleId = method }; Assert.Null(refusal("AUTHORIZE", agreed, other, method)); Assert.Equal("separation_of_duties", refusal("AUTHORIZE", agreed, master, method)); Assert.Equal("rule_changed", refusal("AUTHORIZE", agreed, other, Guid.NewGuid()));
        Assert.Null(refusal("CARRY_OUT", it with { State = "AUTHORIZED" }, author, null)); Assert.Equal("operational_authorization_missing", refusal("CARRY_OUT", ot with { State = "AUTHORIZED" }, author, method));
        var done = it with { State = "CARRIED_OUT", EffectState = "OBSERVED", PerformedBy = master }; Assert.Null(refusal("CONFIRM_EFFECT", done, other, null)); foreach (var a in new[] { author, master }) Assert.Equal("separation_of_duties", refusal("CONFIRM_EFFECT", done, a, null));
        foreach (var seen in new[] { "UNKNOWN", "NOT_OBSERVED" }) { Assert.Equal("containment_effect_not_observed", refusal("CONFIRM_EFFECT", done with { EffectState = seen }, other, null)); Assert.Null(refusal("DENY_EFFECT", done with { EffectState = seen }, other, null)); }
        bool inTime(int performed, int? ended = null) => CyberContainmentPolicy.InTime(Now.AddMinutes(performed), Now.AddMinutes(-60), Now.AddMinutes(-10), ended is { } e ? Now.AddMinutes(e) : null, Now);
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
}
