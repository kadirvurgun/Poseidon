using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// PTW (50.01 Rev3 paragraphs 152, 468-628, 660-668, 856, N19-N39, PF01-PF05). Synthetic FICTIONAL data only.
public sealed class PermitToWorkPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Performer = Guid.NewGuid(), Supervisor = Guid.NewGuid(), Approver = Guid.NewGuid(), Author = Guid.NewGuid();
    private static readonly PermitGasLimits Limits = new(19.5m, 23.5m, 1m, 1m, 25m, 120);

    private static PermitContent Complete(string isolation = "YES", string gas = "YES", string confirmation = "YES") => new("HOT_WORK", "FICTIONAL welding", "FICTIONAL engine room", null,
        "FICTIONAL weld a bracket", Now.AddHours(-1), Now.AddHours(6), Guid.NewGuid(), [new(Performer, "PERFORMER"), new(Supervisor, "SUPERVISOR")], isolation, gas,
        [new(Guid.NewGuid(), "FICTIONAL fire", null, [new(Guid.NewGuid(), "FICTIONAL fire watch", true, confirmation)])]);
    private static PermitGasValues Reading(decimal? o2 = 20.9m, decimal? lel = 0m, decimal? h2s = 0m, decimal? co = 0m, int minutesAgo = 10, int calibrationDays = 30) =>
        new(o2, lel, h2s, co, DateOnly.FromDateTime(Now.UtcDateTime).AddDays(calibrationDays), Now.AddMinutes(-minutesAgo));
    private static PermitIsolationState[] Verified => [new(Guid.NewGuid(), PermitToWorkPolicy.Verified, Performer)];
    private static PermitCheck[] Gate(PermitContent c, PermitIsolationState[]? points = null, PermitGasLimits? limits = null, PermitGasValues? reading = null, bool? listed = true,
        string? risk = "APPROVED_CURRENT", Guid? decider = null, PermitSimops? simops = null) =>
        PermitToWorkPolicy.Gate(c, listed, risk, points ?? Verified, limits ?? Limits, reading ?? Reading(), Now, decider ?? Approver, [Author], simops ?? PermitSimops.None);

    [Fact]
    public void A_complete_permit_with_current_evidence_opens_the_gate()
    {
        var gate = Gate(Complete());
        Assert.True(PermitToWorkPolicy.Open(gate), string.Join(",", PermitToWorkPolicy.Blockers(gate)));
        Assert.Contains(gate, g => g.Key == "independence" && g.State == "OK");
    }

    [Fact]
    public void Drafts_are_free_but_submission_names_every_missing_field()
    {
        Assert.True(PermitToWorkPolicy.ValidDraft(PermitContent.Empty));
        var missing = PermitToWorkPolicy.SubmitMissing(PermitContent.Empty);
        foreach (var field in new[] { "work_type", "title", "location", "work_scope", "planned_from", "planned_to", "risk_assessment", "team_performer", "team_supervisor", "hazards", "isolation_required", "gas_test_required" })
            Assert.Contains(field, missing);
        var t = PermitToWorkPolicy.Next(PermitToWorkPolicy.Draft, PermitToWorkPolicy.Submit, false, PermitContent.Empty, Now);
        Assert.Equal("required_fields_missing", t.Failure);
        Assert.Equal(PermitToWorkPolicy.Submitted, PermitToWorkPolicy.Next(PermitToWorkPolicy.Draft, PermitToWorkPolicy.Submit, false, Complete("UNKNOWN", "UNKNOWN"), Now).ToState);
    }

    [Fact]
    public void Unknown_answers_never_count_as_not_needed()
    {
        var gate = Gate(Complete("UNKNOWN", "UNKNOWN", "UNKNOWN"));
        Assert.False(PermitToWorkPolicy.Open(gate));
        Assert.Equal("UNKNOWN", gate.Single(g => g.Key == "isolation").State);
        Assert.Equal("UNKNOWN", gate.Single(g => g.Key == "gas").State);
        Assert.Equal("UNKNOWN", gate.Single(g => g.Key == "hazards").State);
        Assert.Equal("BLOCKED", Gate(Complete(confirmation: "NO")).Single(g => g.Key == "hazards").State);
        Assert.Equal("OK", Gate(Complete("NO", "NO"), points: []).Single(g => g.Key == "isolation").State);
    }

    [Fact]
    public void Gas_without_company_limits_is_unknown_and_an_outside_value_blocks()
    {
        var c = Complete();
        Assert.Equal(["gas_limits_rule_missing"], PermitToWorkPolicy.GasCheck(c, null, Reading(), Now).Reasons);
        Assert.Equal("BLOCKED", PermitToWorkPolicy.GasCheck(c, Limits, Reading(o2: 18m), Now).State);
        Assert.Equal("BLOCKED", PermitToWorkPolicy.GasCheck(c, Limits, Reading(h2s: 5m), Now).State);
        Assert.Equal(["gas_value_unknown"], PermitToWorkPolicy.GasCheck(c, Limits, Reading(co: null), Now).Reasons);
        Assert.Equal(["gas_reading_expired"], PermitToWorkPolicy.GasCheck(c, Limits, Reading(minutesAgo: 121), Now).Reasons);
        Assert.Equal(["calibration_expired"], PermitToWorkPolicy.GasCheck(c, Limits, Reading(calibrationDays: -1), Now).Reasons);
        Assert.Equal(["gas_reading"], PermitToWorkPolicy.GasCheck(c, Limits, null, Now).Reasons);
        // An outside value is outside even when another value was not measured.
        Assert.Equal("OUTSIDE", PermitToWorkPolicy.GasResult(Limits, Reading(o2: null, lel: 5m)));
    }

    [Fact]
    public void Gas_limits_come_only_from_a_complete_company_rule()
    {
        (string?, string?)[] items = [("O2_MIN", "19.5"), ("O2_MAX", "23.5"), ("LEL_MAX", "1"), ("H2S_MAX", "1"), ("CO_MAX", "25"), ("RETEST_MINUTES", "120")];
        Assert.Equal(Limits, PermitToWorkPolicy.Limits(items));
        Assert.Null(PermitToWorkPolicy.Limits(items.Take(5)));
        Assert.Null(PermitToWorkPolicy.Limits([.. items.Take(5), ("RETEST_MINUTES", "1.5")]));
        Assert.Null(PermitToWorkPolicy.Limits([("O2_MIN", "24"), .. items.Skip(1)]));
        Assert.False(PermitToWorkPolicy.Decimal("1,5", out _));
        Assert.False(PermitToWorkPolicy.Decimal("-1", out _));
    }

    [Fact]
    public void Isolation_needs_every_live_point_verified_by_another_person()
    {
        var c = Complete();
        Assert.Equal(["isolation_points"], PermitToWorkPolicy.IsolationCheck(c, []).Reasons);
        Assert.Equal(["isolation_not_verified"], PermitToWorkPolicy.IsolationCheck(c, [new(Guid.NewGuid(), PermitToWorkPolicy.Applied, Performer)]).Reasons);
        Assert.Equal("separation_of_duties", PermitToWorkPolicy.IsolationFailure(PermitToWorkPolicy.Submitted, PermitToWorkPolicy.Applied, "VERIFY", Performer, Performer));
        Assert.Null(PermitToWorkPolicy.IsolationFailure(PermitToWorkPolicy.Submitted, PermitToWorkPolicy.Applied, "VERIFY", Supervisor, Performer));
        // Removing a point while the permit relies on it is refused; after the handback it is allowed.
        Assert.Equal("isolation_needed_by_permit", PermitToWorkPolicy.IsolationFailure(PermitToWorkPolicy.Active, PermitToWorkPolicy.Verified, "REMOVE", Performer, Performer));
        Assert.Null(PermitToWorkPolicy.IsolationFailure(PermitToWorkPolicy.HandbackPending, PermitToWorkPolicy.Verified, "REMOVE", Performer, Performer));
        Assert.Equal("invalid_state", PermitToWorkPolicy.IsolationFailure(PermitToWorkPolicy.Issued, null, "ADD", Performer, null));
    }

    [Fact]
    public void The_decider_wrote_nothing_and_works_in_nothing()
    {
        Assert.Equal(["decider_is_author"], Gate(Complete(), decider: Author).Single(g => g.Key == "independence").Reasons);
        Assert.Equal(["decider_in_team"], Gate(Complete(), decider: Performer).Single(g => g.Key == "independence").Reasons);
    }

    [Fact]
    public void Risk_work_type_and_window_are_part_of_the_gate()
    {
        Assert.Equal("BLOCKED", Gate(Complete(), risk: "NOT_APPROVED").Single(g => g.Key == "risk_assessment").State);
        Assert.Equal("BLOCKED", Gate(Complete(), risk: "CHANGED").Single(g => g.Key == "risk_assessment").State);
        Assert.Equal("UNKNOWN", Gate(Complete(), listed: null).Single(g => g.Key == "work_type").State);
        Assert.Equal("BLOCKED", Gate(Complete(), listed: false).Single(g => g.Key == "work_type").State);
        var late = Complete() with { PlannedFrom = Now.AddHours(-8), PlannedTo = Now.AddHours(-1) };
        Assert.Equal(["window_passed"], Gate(late).Single(g => g.Key == "window").Reasons);
    }

    [Fact]
    public void Only_an_active_permit_with_current_prerequisites_is_valid()
    {
        var c = Complete();
        Assert.Equal("VALID", PermitToWorkPolicy.Authorization(PermitToWorkPolicy.Active, c, Now, Gate(c)).State);
        var outside = Gate(c, reading: Reading(o2: 17m));
        var (state, reasons) = PermitToWorkPolicy.Authorization(PermitToWorkPolicy.Active, c, Now, outside);
        Assert.Equal("REVIEW_REQUIRED", state); Assert.Contains("gas_outside_limits", reasons);
        Assert.Equal("UNCONFIRMED", PermitToWorkPolicy.Authorization(PermitToWorkPolicy.Issued, c, Now, Gate(c)).State);
        Assert.Equal("EXPIRED", PermitToWorkPolicy.Authorization(PermitToWorkPolicy.Active, c, c.PlannedTo!.Value, Gate(c)).State);
        Assert.Equal("SUSPENDED", PermitToWorkPolicy.Authorization(PermitToWorkPolicy.Suspended, c, Now, Gate(c)).State);
    }

    [Fact]
    public void Workflow_follows_the_source_lifecycle()
    {
        var c = Complete();
        Assert.Equal(PermitToWorkPolicy.Issued, PermitToWorkPolicy.Next(PermitToWorkPolicy.Submitted, PermitToWorkPolicy.Approve, false, c, Now).ToState);
        Assert.Equal(PermitToWorkPolicy.Active, PermitToWorkPolicy.Next(PermitToWorkPolicy.Issued, PermitToWorkPolicy.Activate, false, c, Now).ToState);
        Assert.Equal("permit_window_not_started", PermitToWorkPolicy.Next(PermitToWorkPolicy.Issued, PermitToWorkPolicy.Activate, false, c with { PlannedFrom = Now.AddHours(1) }, Now).Failure);
        Assert.Equal("permit_window_closed", PermitToWorkPolicy.Next(PermitToWorkPolicy.Issued, PermitToWorkPolicy.Activate, false, c, c.PlannedTo!.Value).Failure);
        Assert.Equal(PermitToWorkPolicy.Issued, PermitToWorkPolicy.Next(PermitToWorkPolicy.Suspended, PermitToWorkPolicy.Resume, false, c, Now).ToState);
        Assert.Equal(PermitToWorkPolicy.Active, PermitToWorkPolicy.Next(PermitToWorkPolicy.Suspended, PermitToWorkPolicy.Resume, true, c, Now).ToState);
        Assert.Equal("invalid_state", PermitToWorkPolicy.Next(PermitToWorkPolicy.Active, PermitToWorkPolicy.Cancel, true, c, Now).Failure);
        Assert.Equal(PermitToWorkPolicy.HandbackPending, PermitToWorkPolicy.Next(PermitToWorkPolicy.Active, PermitToWorkPolicy.Handback, true, c, Now).ToState);
        Assert.Equal(PermitToWorkPolicy.Closed, PermitToWorkPolicy.Next(PermitToWorkPolicy.HandbackPending, PermitToWorkPolicy.Close, true, c, Now).ToState);
        Assert.Equal("invalid_state", PermitToWorkPolicy.Next(PermitToWorkPolicy.Active, PermitToWorkPolicy.Close, true, c, Now).Failure);
    }

    [Fact]
    public void An_unknown_handback_answer_blocks_closure_but_not_the_record()
    {
        var h = new PermitHandback("YES", "UNKNOWN", "NO", null);
        Assert.True(PermitToWorkPolicy.ValidHandback(h));
        Assert.Equal(["tools_removed", "site_restored"], PermitToWorkPolicy.HandbackOpen(h));
        Assert.Empty(PermitToWorkPolicy.HandbackOpen(new("YES", "YES", "YES", null)));
    }

    [Fact]
    public void Register_stage_follows_the_first_open_part()
    {
        var c = Complete();
        var gas = PermitToWorkPolicy.GasCheck(c, Limits, Reading(), Now);
        Assert.Equal("APPLICATION", PermitToWorkPolicy.Stage(PermitToWorkPolicy.Draft, PermitContent.Empty, [], gas));
        Assert.Equal("HAZARDS", PermitToWorkPolicy.Stage(PermitToWorkPolicy.Draft, Complete(confirmation: "UNKNOWN"), Verified, gas));
        Assert.Equal("ISOLATION", PermitToWorkPolicy.Stage(PermitToWorkPolicy.Draft, c, [], gas));
        Assert.Equal("GAS", PermitToWorkPolicy.Stage(PermitToWorkPolicy.Draft, c, Verified, PermitToWorkPolicy.GasCheck(c, Limits, null, Now)));
        Assert.Equal("APPROVAL", PermitToWorkPolicy.Stage(PermitToWorkPolicy.Draft, c, Verified, gas));
        Assert.Equal("HANDBACK", PermitToWorkPolicy.Stage(PermitToWorkPolicy.HandbackPending, c, Verified, gas));
    }

    [Fact]
    public void Gas_limits_are_a_company_rule_kind_with_one_value_per_threshold()
    {
        Assert.Contains(CompanyRulePolicy.PtwGasLimits, CompanyRulePolicy.Kinds);
        Assert.True(CompanyRulePolicy.IsList(CompanyRulePolicy.PtwWorkTypes));
        var draft = CompanyRuleContent.Empty with { Title = "FICTIONAL", Basis = "FICTIONAL basis", Items = [new("O2-MIN", "19.5", "O2_MIN", null, null)] };
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.PtwGasLimits, draft));
        Assert.Contains("limits", CompanyRulePolicy.Missing(CompanyRulePolicy.PtwGasLimits, draft));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.PtwGasLimits, draft with { Items = [new("O2-MIN", "low", "O2_MIN", null, null)] }));
    }

    [Fact]
    public void High_risk_permit_states_rank_suspended_and_expired_as_critical()
    {
        Assert.Equal("CRITICAL", HighRiskWorkPolicy.Level("SUSPENDED"));
        Assert.Equal("CRITICAL", HighRiskWorkPolicy.Level("EXPIRED"));
        Assert.Equal("REVIEW", HighRiskWorkPolicy.Level("UNCONFIRMED"));
        Assert.Equal("OK", HighRiskWorkPolicy.Level("VALID"));
    }

    // ---- B-04 (GAP-DATA-03 / AUD-06): work type only from the approved list ------------------------------------------------------
    [Fact]
    [Trait("Requirement", "UAT3-B-04")]
    public void A_work_type_outside_the_approved_list_is_missing_and_without_a_list_the_row_stays_unknown()
    {
        var c = Complete() with { WorkType = "HOT_WORK_FAKE" };
        Assert.Contains("work_type_invalid", PermitToWorkPolicy.SubmitMissing(c, false));
        Assert.Contains("work_type_invalid", PermitToWorkPolicy.SubmitMissing(c, null));
        Assert.DoesNotContain("work_type_invalid", PermitToWorkPolicy.SubmitMissing(Complete(), true));
        Assert.Equal("MISSING", Gate(c, listed: false).Single(g => g.Key == "application").State);
        Assert.Equal(["work_type_rule_missing"], Gate(Complete() with { WorkType = null }, listed: null).Single(g => g.Key == "work_type").Reasons);
        Assert.Equal("UNKNOWN", Gate(Complete() with { WorkType = null }, listed: null).Single(g => g.Key == "work_type").State);
        Assert.Contains("work_type", PermitToWorkPolicy.SubmitMissing(Complete() with { WorkType = null }, null));
    }

    // ---- B-03 (UAT-PTW-07 / GAP-V6-PTW-01): SIMOPS / overlapping permits --------------------------------------------------------
    private static readonly Guid Self = Guid.NewGuid();
    private static PermitSimopsCandidate Other(string? location = "FICTIONAL engine room", int fromHours = 1, int toHours = 3, string? equipment = null, string[]? points = null,
        string state = PermitToWorkPolicy.Active, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), "FICTIONAL-PTW-OTHER", "ENCLOSED_SPACE", state, Now.AddHours(fromHours), Now.AddHours(toHours), location, equipment, points ?? []);
    private static PermitSimops Simops(PermitContent c, PermitSimopsCandidate[] others, string? reviewed = null, string[]? points = null)
    {
        var conflicts = PermitToWorkPolicy.SimopsConflicts(Self, c, points ?? [], others);
        return new(conflicts, PermitToWorkPolicy.SimopsHash(c, conflicts), reviewed);
    }

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public void An_overlapping_permit_on_the_same_place_keeps_the_gate_closed_until_a_person_reviews_it()
    {
        var c = Complete();
        var s = Simops(c, [Other(location: "  fictional   ENGINE room ")]);
        var conflict = Assert.Single(s.Conflicts);
        Assert.Equal(["SAME_LOCATION"], conflict.Matches);
        var row = Gate(c, simops: s).Single(g => g.Key == "simops");
        Assert.Equal("UNKNOWN", row.State); Assert.Equal(["simops_review_required"], row.Reasons);
        Assert.False(PermitToWorkPolicy.Open(Gate(c, simops: s)));
        // An active permit with an unreviewed overlap is not VALID.
        Assert.Equal("REVIEW_REQUIRED", PermitToWorkPolicy.Authorization(PermitToWorkPolicy.Active, c, Now, Gate(c, simops: s)).State);
        var reviewed = s with { ReviewedHash = s.Hash };
        var ok = Gate(c, simops: reviewed).Single(g => g.Key == "simops");
        Assert.Equal("OK", ok.State); Assert.Equal(["simops_reviewed"], ok.Reasons);
        Assert.True(PermitToWorkPolicy.Open(Gate(c, simops: reviewed)));
    }

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public void A_different_place_is_no_proof_of_separation_and_equipment_and_isolation_points_are_matched()
    {
        var c = Complete() with { Equipment = "FICTIONAL pump 2" };
        var s = Simops(c, [Other(location: "FICTIONAL bridge", equipment: "fictional PUMP 2"), Other(location: "FICTIONAL deck", points: ["FICTIONAL breaker 3"]), Other(location: "FICTIONAL galley"), Other(location: null)],
            points: ["fictional breaker 3"]);
        Assert.Equal(4, s.Conflicts.Length);
        Assert.Contains(s.Conflicts, x => x.Matches.SequenceEqual(["SAME_EQUIPMENT"]));
        Assert.Contains(s.Conflicts, x => x.Matches.SequenceEqual(["SAME_ISOLATION_POINT"]));
        Assert.Contains(s.Conflicts, x => x.Matches.SequenceEqual(["SAME_VESSEL_WINDOW"]));
        Assert.Contains(s.Conflicts, x => x.Matches.SequenceEqual(["LOCATION_UNKNOWN"]));
        Assert.Equal("UNKNOWN", PermitToWorkPolicy.SimopsCheck(c, s).State);
    }

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public void Ended_or_non_overlapping_permits_and_the_permit_itself_are_no_conflict()
    {
        var c = Complete(); // Now-1h .. Now+6h
        var s = Simops(c, [Other(fromHours: 6, toHours: 8), Other(fromHours: -5, toHours: -1), Other(state: PermitToWorkPolicy.Closed), Other(state: PermitToWorkPolicy.Cancelled),
            Other(state: PermitToWorkPolicy.Rejected), Other(id: Self), new(Guid.NewGuid(), "FICTIONAL-PTW-NO-WINDOW", null, PermitToWorkPolicy.Draft, null, null, "FICTIONAL engine room", null, [])]);
        Assert.Empty(s.Conflicts);
        Assert.Equal("OK", PermitToWorkPolicy.SimopsCheck(c, s).State); Assert.Empty(PermitToWorkPolicy.SimopsCheck(c, s).Reasons);
        // Drafts and handed-back permits still count while they are not ended.
        Assert.Single(Simops(c, [Other(state: PermitToWorkPolicy.Draft)]).Conflicts);
        Assert.Single(Simops(c, [Other(state: PermitToWorkPolicy.HandbackPending)]).Conflicts);
    }

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public void A_missing_window_or_place_or_an_incomplete_read_is_unknown_never_ok()
    {
        Assert.Equal(["simops_window_unknown"], PermitToWorkPolicy.SimopsCheck(Complete() with { PlannedTo = null }, PermitSimops.None).Reasons);
        Assert.Equal(["simops_location_unknown"], PermitToWorkPolicy.SimopsCheck(Complete() with { Location = null }, PermitSimops.None).Reasons);
        Assert.Equal(["simops_source_incomplete"], PermitToWorkPolicy.SimopsCheck(Complete(), PermitSimops.None with { Incomplete = true }).Reasons);
        Assert.All(new[] { Complete() with { PlannedFrom = null }, Complete() with { Location = " " } }, c => Assert.Equal("UNKNOWN", PermitToWorkPolicy.SimopsCheck(c, PermitSimops.None).State));
        Assert.Equal("simops_scope_unknown", PermitToWorkPolicy.SimopsReviewFailure(PermitToWorkPolicy.Submitted, Complete() with { Location = null }, PermitSimops.None, ""));
    }

    [Fact]
    [Trait("Requirement", "UAT3-B-03")]
    public void A_review_counts_only_for_the_exact_overlap_set_it_was_given_for()
    {
        var c = Complete(); var other = Other();
        var first = Simops(c, [other]);
        // SIM-01: a new overlapping permit, a moved window or another place changes the set; the earlier review is stale.
        var added = Simops(c, [other, Other(location: "FICTIONAL deck")], reviewed: first.Hash);
        Assert.Equal(["simops_review_stale"], PermitToWorkPolicy.SimopsCheck(c, added).Reasons);
        var moved = Simops(c, [other with { PlannedTo = other.PlannedTo!.Value.AddHours(1) }], reviewed: first.Hash);
        Assert.Equal(["simops_review_stale"], PermitToWorkPolicy.SimopsCheck(c, moved).Reasons);
        var own = c with { Location = "FICTIONAL pump room" };
        Assert.NotEqual(first.Hash, Simops(own, [other]).Hash);
        // The state of the other permit (issued -> active) is no change of the reviewed scope.
        Assert.Equal(first.Hash, Simops(c, [other with { State = PermitToWorkPolicy.Suspended }]).Hash);
        Assert.Equal(64, first.Hash.Length);
        Assert.Equal("simops_changed", PermitToWorkPolicy.SimopsReviewFailure(PermitToWorkPolicy.Submitted, c, added, first.Hash));
        Assert.Null(PermitToWorkPolicy.SimopsReviewFailure(PermitToWorkPolicy.Submitted, c, first, first.Hash));
        Assert.Equal("simops_no_overlap", PermitToWorkPolicy.SimopsReviewFailure(PermitToWorkPolicy.Submitted, c, Simops(c, []), first.Hash));
        Assert.Equal("invalid_state", PermitToWorkPolicy.SimopsReviewFailure(PermitToWorkPolicy.Closed, c, first, first.Hash));
        Assert.True(PermitToWorkPolicy.Overlaps(Now, Now.AddHours(1), Now.AddMinutes(59), Now.AddHours(2)));
        Assert.False(PermitToWorkPolicy.Overlaps(Now, Now.AddHours(1), Now.AddHours(1), Now.AddHours(2)));
    }
    // ---- UAT4: exact equipment register references (N21 paragraph 455) ------------------------------------------------------------
    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-02")]
    public void An_exact_equipment_or_isolation_asset_reference_is_a_stronger_reason_and_still_needs_a_review()
    {
        var pump = Guid.NewGuid(); var breaker = Guid.NewGuid(); var valve = Guid.NewGuid();
        var c = Complete() with { Location = "FICTIONAL engine room", EquipmentIds = [pump] };
        var sameRef = Other(location: "FICTIONAL bridge") with { EquipmentIds = [pump] };
        var isolates = Other(location: "FICTIONAL deck") with { IsolationAssets = [pump] };
        var sharedPoint = Other(location: "FICTIONAL galley") with { IsolationAssets = [breaker] };
        var unrelated = Other(location: "FICTIONAL mess") with { EquipmentIds = [valve] };
        var conflicts = PermitToWorkPolicy.SimopsConflicts(Self, c, [], [sameRef, isolates, sharedPoint, unrelated], [breaker]);
        Assert.Equal(["SAME_EQUIPMENT_REF"], conflicts.Single(x => x.PermitId == sameRef.Id).Matches);
        Assert.Equal(["SAME_ISOLATION_ASSET"], conflicts.Single(x => x.PermitId == isolates.Id).Matches);
        Assert.Equal(["SAME_ISOLATION_ASSET"], conflicts.Single(x => x.PermitId == sharedPoint.Id).Matches);
        // A different reference is no proof of separation either: the overlap stays listed.
        Assert.Equal(["SAME_VESSEL_WINDOW"], conflicts.Single(x => x.PermitId == unrelated.Id).Matches);
        var s = new PermitSimops(conflicts, PermitToWorkPolicy.SimopsHash(c, conflicts), null);
        Assert.Equal(["simops_review_required"], PermitToWorkPolicy.SimopsCheck(c, s).Reasons);
        Assert.All(conflicts.SelectMany(x => x.Matches), m => Assert.Contains(m, PermitToWorkPolicy.SimopsMatches));
        // The references of this permit are part of the reviewed scope.
        Assert.NotEqual(s.Hash, PermitToWorkPolicy.SimopsHash(c with { EquipmentIds = [pump, valve] }, conflicts));
        Assert.Equal(PermitToWorkPolicy.SimopsHash(c with { EquipmentIds = [valve, pump] }, conflicts), PermitToWorkPolicy.SimopsHash(c with { EquipmentIds = [pump, valve] }, conflicts));
    }

    [Fact]
    [Trait("Requirement", "UAT4-SIMOPS-02")]
    public void Equipment_references_are_bounded_distinct_and_never_empty()
    {
        Assert.True(PermitToWorkPolicy.ValidDraft(PermitContent.Empty with { EquipmentIds = [Guid.NewGuid()] }));
        Assert.True(PermitToWorkPolicy.ValidDraft(PermitContent.Empty with { EquipmentIds = null }));
        var one = Guid.NewGuid();
        Assert.False(PermitToWorkPolicy.ValidDraft(PermitContent.Empty with { EquipmentIds = [one, one] }));
        Assert.False(PermitToWorkPolicy.ValidDraft(PermitContent.Empty with { EquipmentIds = [Guid.Empty] }));
        Assert.False(PermitToWorkPolicy.ValidDraft(PermitContent.Empty with { EquipmentIds = [.. Enumerable.Range(0, PermitToWorkPolicy.MaxEquipmentRefs + 1).Select(_ => Guid.NewGuid())] }));
    }
}
