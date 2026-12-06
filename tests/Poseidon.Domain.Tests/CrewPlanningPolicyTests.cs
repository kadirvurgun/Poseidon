using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-CREW (53.02, 58.04, 61.02, 52.01, 53.01). AUTHORED; execution DEFERRED.
public sealed class CrewPlanningPolicyTests
{
    private static readonly DateTimeOffset Day = new(2026, 11, 10, 0, 0, 0, TimeSpan.Zero);
    private static DutySegment Work(double from, double to) => new(Day.AddHours(from), Day.AddHours(to), CrewWorkRestPolicy.Work, "WATCH");
    private static DutySegment Rest(double from, double to) => new(Day.AddHours(from), Day.AddHours(to), CrewWorkRestPolicy.Rest);
    // Nine recorded days: 14 hours of work and 10 hours of rest each day is exactly the stated daily minimum.
    private static DutySegment[] Pattern(double workHours) => Enumerable.Range(-8, 9).SelectMany(d => new[] { Work(d * 24, d * 24 + workHours), Rest(d * 24 + workHours, d * 24 + 24) }).ToArray();

    [Fact]
    public void No_record_is_never_rest_and_never_a_met_minimum()
    {
        var result = CrewWorkRestPolicy.Evaluate([], Day, Day.AddDays(1));
        Assert.Equal(CrewWorkRestPolicy.NoRecord, result.State);
        Assert.Equal(86400, result.UnknownSeconds); Assert.Equal(0, result.RestSeconds);
        Assert.All(result.Measurements, m => { Assert.Equal(CrewWorkRestPolicy.Unknown, m.State); Assert.Null(m.LowestRestSeconds); });
    }

    [Fact]
    public void One_missing_second_makes_the_record_incomplete()
    {
        var full = Pattern(12); var gap = full.Select(s => s == full[^1] ? s with { EndUtc = s.EndUtc.AddSeconds(-1) } : s);
        Assert.Equal(CrewWorkRestPolicy.Met, CrewWorkRestPolicy.Evaluate(full, Day, Day.AddDays(1)).State);
        var result = CrewWorkRestPolicy.Evaluate(gap, Day, Day.AddDays(1));
        Assert.Equal(CrewWorkRestPolicy.Incomplete, result.State); Assert.Equal(1, result.UnknownSeconds);
        Assert.All(result.Measurements, m => Assert.False(m.CompleteCoverage));
    }

    [Fact]
    public void Stated_minimum_boundary_is_exact()
    {
        // 10 h per day gives 70 h in 7 days: the daily minimum is met, the weekly one (77 h) is not.
        var ten = CrewWorkRestPolicy.Evaluate(Pattern(14), Day, Day.AddDays(1));
        Assert.Equal(36000, ten.Measurements[0].LowestRestSeconds); Assert.Equal(CrewWorkRestPolicy.Met, ten.Measurements[0].State);
        Assert.Equal(252000, ten.Measurements[1].LowestRestSeconds); Assert.Equal(CrewWorkRestPolicy.Below, ten.Measurements[1].State);
        Assert.Equal(CrewWorkRestPolicy.Below, ten.State);
        // 11 h per day is exactly 77 h.
        var eleven = CrewWorkRestPolicy.Evaluate(Pattern(13), Day, Day.AddDays(1));
        Assert.Equal(277200, eleven.Measurements[1].LowestRestSeconds); Assert.Equal(CrewWorkRestPolicy.Met, eleven.State);
    }

    [Fact]
    public void Rolling_window_finds_a_shortage_that_calendar_days_hide()
    {
        // Each calendar day has 12 h of rest, but the rest of the first day comes early and that of the second day late.
        DutySegment[] rows = [Rest(0, 12), Work(12, 24), Work(24, 36), Rest(36, 48)];
        var result = CrewWorkRestPolicy.Evaluate(rows, Day.AddDays(1), Day.AddDays(2));
        Assert.Equal(0, result.Measurements[0].LowestRestSeconds);
        Assert.Equal(Day.AddHours(36), result.Measurements[0].LowestWindowEndUtc);
        // The seven-day window is incomplete, and the recorded shortage still stays visible.
        Assert.Equal(CrewWorkRestPolicy.Unknown, result.Measurements[1].State); Assert.Equal(CrewWorkRestPolicy.Below, result.State);
    }

    [Fact]
    public void Conflicting_sources_make_the_time_unknown_and_duplicates_count_once()
    {
        var conflict = CrewWorkRestPolicy.Evaluate([Rest(0, 24), Work(10, 12)], Day, Day.AddDays(1));
        Assert.Equal(2 * 3600, conflict.UnknownSeconds); Assert.Equal(22 * 3600, conflict.RestSeconds); Assert.Equal(0, conflict.WorkSeconds);
        var duplicate = CrewWorkRestPolicy.Evaluate([Rest(0, 24), Rest(0, 24)], Day, Day.AddDays(1));
        Assert.Equal(86400, duplicate.RestSeconds);
        var declared = CrewWorkRestPolicy.Evaluate([Rest(0, 24), new(Day, Day.AddHours(1), CrewWorkRestPolicy.Unknown)], Day, Day.AddDays(1));
        Assert.Equal(3600, declared.UnknownSeconds);
    }

    [Fact]
    public void Ledger_accepts_only_ordered_whole_second_utc_segments_of_a_finished_period()
    {
        var now = Day.AddDays(1);
        Assert.True(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Work(0, 4), Rest(4, 24)], now));
        Assert.True(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [], now));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Work(0, 4), Rest(3, 24)], now));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Work(0, 25)], now));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Work(0, 4)], now.AddSeconds(-1)));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(32), [], Day.AddDays(40)));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Rest(0, 4) with { WorkCategory = "WATCH" }], now));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Work(0, 4) with { Classification = "ON_CALL" }], now));
        Assert.False(CrewWorkRestPolicy.Valid(Day, Day.AddDays(1), [Work(0, 4) with { EndUtc = Day.AddHours(4).AddMilliseconds(1) }], now));
        Assert.False(CrewWorkRestPolicy.Valid(Day.ToOffset(TimeSpan.FromHours(3)), Day.AddDays(1), [], now));
    }

    [Fact]
    public void State_machines_only_offer_the_sourced_steps()
    {
        Assert.Equal("IN_REVIEW", CompetenceDefinitionPolicy.Next("DRAFT", "SUBMIT")); Assert.Null(CompetenceDefinitionPolicy.Next("DRAFT", "PUBLISH"));
        Assert.Equal("DRAFT", CompetenceDefinitionPolicy.Next("PUBLISHED", "REVISE")); Assert.Null(CompetenceDefinitionPolicy.Next("RETIRED", "REVISE"));
        Assert.Equal("VERIFIED", CrewWorkRestPolicy.Next("SUBMITTED", "VERIFY")); Assert.Null(CrewWorkRestPolicy.Next("DRAFT", "VERIFY")); Assert.Null(CrewWorkRestPolicy.Next("VERIFIED", "WITHDRAW"));
        Assert.Equal(["SUBMITTED"], CrewRotationPolicy.States.Where(s => CrewRotationPolicy.Next(s, "APPROVE") != null)); Assert.Equal(["APPROVED"], CrewRotationPolicy.States.Where(s => CrewRotationPolicy.Next(s, "APPLY") != null));
        Assert.Equal("DRAFT", CrewRotationPolicy.Next("APPROVED", "REVISE")); Assert.Equal("CANCELLED", CrewRotationPolicy.Next("APPROVED", "CANCEL")); Assert.Null(CrewRotationPolicy.Next("APPLIED", "REVISE"));
    }

    [Fact]
    public void A_rotation_is_approved_only_with_the_rule_and_every_source_known_or_accepted_by_the_rule()
    {
        CrewRotationPolicy.Source suitability(string state) => new(CompanyRulePolicy.Suitability, state, []); var rule = CompanyRuleContent.Empty with { AcceptableAreas = [CompanyRulePolicy.Travel] }; CrewRotationPolicy.Source[] good = [suitability("SUITABLE"), CrewRotationPolicy.TravelUnknown];
        string? refusal(CrewRotationPolicy.Source[] sources, CompanyRuleContent? r, bool author = false, string state = "SUBMITTED", params string[] missing) => CrewRotationPolicy.ApprovalRefusal(state, author, missing, false, r, sources);
        Assert.Null(refusal(good, rule)); Assert.Equal("separation_of_duties", refusal(good, rule, true)); Assert.Equal("handover_rule_missing", refusal(good, null)); Assert.Equal("invalid_transition", refusal(good, rule, state: "DRAFT")); Assert.Equal("required_fields_missing", refusal(good, rule, missing: "positionId"));
        Assert.Equal("rotation_source_unknown", refusal(good, rule with { AcceptableAreas = [] })); Assert.Equal("rotation_source_unknown", refusal([suitability("UNKNOWN"), CrewRotationPolicy.TravelUnknown], rule));
        // A known gap or a hidden source is never accepted, whatever the rule says.
        var all = rule with { AcceptableAreas = [CompanyRulePolicy.Suitability, CompanyRulePolicy.Travel] }; Assert.Null(refusal([suitability("UNKNOWN"), CrewRotationPolicy.TravelUnknown], all));
        Assert.Equal("rotation_not_suitable", refusal([suitability("NOT_SUITABLE"), CrewRotationPolicy.TravelUnknown], all)); Assert.Equal("rotation_source_withheld", refusal([suitability("WITHHELD"), CrewRotationPolicy.TravelUnknown], all));
        // The check covers 366 days. A longer period was not checked, and an acceptable "unknown" does not help it.
        DateOnly from = new(2027, 1, 1); Assert.False(CrewRotationPolicy.TooLong(from, from.AddDays(366))); Assert.True(CrewRotationPolicy.TooLong(from, from.AddDays(367))); Assert.False(CrewRotationPolicy.TooLong(from, null));
        Assert.Equal("rotation_period_too_long", CrewRotationPolicy.ApprovalRefusal("SUBMITTED", false, [], true, all, [suitability("UNKNOWN"), CrewRotationPolicy.TravelUnknown])); Assert.Equal(["PERIOD_TOO_LONG"], CrewRotationPolicy.Suitability(null, true).Reasons);
        // A known breach of the rest hours is a known failure, also when every requirement is met.
        CrewEligibilityResult result(params CrewEligibilityReason[] reasons) => new(Guid.NewGuid(), Guid.NewGuid(), "NOT_ELIGIBLE", reasons, [new(Guid.NewGuid(), "COMPETENCE", true, CrewGapStates.Satisfied, "", null)], []);
        Assert.Equal("SUITABLE", CrewRotationPolicy.Suitability(result()).State); var tired = CrewRotationPolicy.Suitability(result(new CrewEligibilityReason("WORK_REST_NON_COMPLIANT", "WORK_REST", "NOT_ELIGIBLE"))); Assert.Equal("NOT_SUITABLE", tired.State); Assert.Equal(["WORK_REST_NON_COMPLIANT"], tired.Reasons);
        Assert.Equal("UNKNOWN", CrewRotationPolicy.Suitability(null).State); Assert.Equal("UNKNOWN", CrewRotationPolicy.TravelUnknown.State);
    }

    [Fact]
    public void An_approval_is_used_once_in_time_and_only_with_unchanged_sources()
    {
        var now = DateTimeOffset.UnixEpoch.AddYears(56); string? refusal(string state = "APPROVED", int minutes = 5, bool rule = true, bool sources = true, bool overlap = false) => CrewRotationPolicy.ApplyRefusal(state, now.AddMinutes(minutes), now, rule, sources, overlap);
        Assert.Null(refusal()); Assert.Equal("invalid_transition", refusal("APPLIED")); Assert.Equal("rotation_approval_expired", refusal(minutes: 0)); Assert.Equal("rule_changed", refusal(rule: false)); Assert.Equal("evidence_changed", refusal(sources: false)); Assert.Equal("rotation_period_overlap", refusal(overlap: true));
        Assert.Equal("rotation_approval_expired", CrewRotationPolicy.ApplyRefusal("APPROVED", null, now, true, true, false));
    }

    [Theory]
    [InlineData("ECDIS-01", true)] [InlineData("ecdis", false)] [InlineData("1ECDIS", false)] [InlineData("EC", false)] [InlineData("EC DIS", false)] [InlineData("ÇELIK", false)]
    public void Competence_code_follows_the_source_pattern(string code, bool valid) => Assert.Equal(valid, CompetenceDefinitionPolicy.Code(code));

    [Fact]
    public void Criticality_is_chosen_consciously_and_drafts_list_their_gaps()
    {
        Assert.Contains("critical", CompetenceDefinitionPolicy.Missing("Seyir", new string('x', 20), null, "ALL", "ORAL", "53.02", "1-4"));
        Assert.Empty(CompetenceDefinitionPolicy.Missing("Seyir", new string('x', 20), false, "ALL", "ORAL", "53.02", "1-4"));
    }

    [Fact]
    public void Emergency_duty_is_a_known_failure_or_unknown_but_never_ready()
    {
        Assert.Equal("UNKNOWN", EmergencyRolePolicy.Presence("X", "PlannedDeclaration").State); Assert.Equal("FAIL", EmergencyRolePolicy.Presence("X", "OutsidePeriod").State);
        Assert.Equal("UNKNOWN", EmergencyRolePolicy.Requirement("X", null).State); Assert.Equal("UNKNOWN", EmergencyRolePolicy.Requirement("X", CrewGapStates.ReviewRequired).State);
        Assert.Equal("UNKNOWN", EmergencyRolePolicy.Result([new("A", "PASS"), new("B", "PASS")]));
        Assert.Equal("FAIL", EmergencyRolePolicy.Result([new("A", "PASS"), new("B", "FAIL")]));
    }

    [Fact]
    public void Rotation_draft_names_what_is_missing_for_its_reason()
    {
        Assert.Equal(["positionId", "plannedReliefOn", "proposedFrom", "proposedTo", "currentAssignmentId", "outgoingAssignmentId"], CrewRotationPolicy.Missing("RELIEF", null, null, null, null, null, null));
        Assert.DoesNotContain("currentAssignmentId", CrewRotationPolicy.Missing("INITIAL_JOIN", null, null, null, null, null, null));
        Assert.False(CrewRotationPolicy.Period(new(2026, 2, 1), new(2026, 2, 1)));
    }

    [Fact]
    public void Declared_service_days_merge_overlaps_and_stay_unknown_without_a_start()
    {
        var asOf = new DateOnly(2026, 3, 1);
        Assert.Null(DeclaredServicePolicy.Days([], asOf)); Assert.Null(DeclaredServicePolicy.Days([(null, null)], asOf));
        Assert.Equal(59, DeclaredServicePolicy.Days([(new(2026, 1, 1), new(2026, 2, 1)), (new(2026, 1, 15), null)], asOf));
        Assert.Equal(0, DeclaredServicePolicy.Days([(new(2026, 4, 1), null)], asOf));
    }

    // A records, B verifies, C reopens and submits. A and C stay excluded for good; B never wrote anything.
    [Fact]
    public void A_reopened_work_rest_record_is_never_verified_by_anybody_who_wrote_it()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        (Guid, string)[] steps = [(a, "SAVE"), (a, "SUBMIT"), (b, "VERIFY"), (c, "REOPEN"), (c, "SUBMIT")];
        Assert.False(CrewWorkRestPolicy.Independent(steps, a)); Assert.False(CrewWorkRestPolicy.Independent(steps, c)); Assert.True(CrewWorkRestPolicy.Independent(steps, b));
        foreach (var action in new[] { "SAVE", "SUBMIT", "REOPEN" }) Assert.False(CrewWorkRestPolicy.Independent([(a, action), (b, "VERIFY")], a));
        foreach (var action in new[] { "RETURN", "VERIFY" }) Assert.True(CrewWorkRestPolicy.Independent([(b, action)], b));
    }
}
