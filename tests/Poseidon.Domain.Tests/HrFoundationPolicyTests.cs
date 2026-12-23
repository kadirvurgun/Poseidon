using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// PLAN-1511-5201 / 52.01 Rev6 paragraph:49 (half-open periods), :52 (no default reference), :93 (masked registration),
// :277/:327 (employment activation), :404-:408 (plan vs actual), :557/:561/:563 (actual intake), 59.01 paragraph:273-286 (role cardinality).
[Trait("Requirement", "PLAN-1511-5201")]
public sealed class HrFoundationPolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
    private static HrPeriod P(int fromDays, int? toDays) => new(T0.AddDays(fromDays), toDays is { } d ? T0.AddDays(d) : null);

    [Fact]
    public void Periods_are_half_open_and_open_ended_periods_cover_the_future()
    {
        Assert.False(P(0, 10).Overlaps(P(10, 20)));            // end is exclusive
        Assert.True(P(0, 11).Overlaps(P(10, 20)));
        Assert.True(P(0, null).Overlaps(P(500, 501)));
        Assert.True(P(0, null).Covers(P(5, 10)));
        Assert.False(P(0, 10).Covers(P(5, null)));            // a bounded parent never covers an open child
        Assert.False(P(1, 10).Covers(P(0, 5)));
        Assert.False(new HrPeriod(T0, T0).IsValid);
    }

    [Fact]
    public void Legal_entity_drafts_may_be_incomplete_but_activation_lists_every_missing_field_without_defaults()
    {
        Assert.Empty(HrLegalEntityPolicy.Validate(null, null, null, null, null, null));
        Assert.Equal(["legalName", "countryCode", "hrTimeZone", "baseLocale", "effectiveFrom"],
            HrLegalEntityPolicy.MissingForActivation(null, null, null, null, null));
        Assert.Empty(HrLegalEntityPolicy.MissingForActivation("Synthetic Denizcilik AS", "TR", "Europe/Istanbul", "tr-TR", T0));
        var errors = HrLegalEntityPolicy.Validate(" ", "tr", "Turkey Standard Time", "de-DE", T0, T0);
        Assert.Equal(["baseLocale", "countryCode", "effectiveTo", "hrTimeZone", "legalName"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.True(HrLegalEntityPolicy.ValidTimeZone("UTC"));
        Assert.True(HrLegalEntityPolicy.ValidTimeZone("Europe/Istanbul"));
        Assert.False(HrLegalEntityPolicy.ValidTimeZone("Mars/Olympus"));
    }

    [Theory]
    [InlineData("Draft", "Active", true)]
    [InlineData("Active", "Inactive", true)]
    [InlineData("Inactive", "Active", true)]
    [InlineData("Draft", "Inactive", false)]
    [InlineData("Active", "Draft", false)]
    public void Legal_entity_status_transitions_are_closed(string from, string to, bool allowed) =>
        Assert.Equal(allowed, HrLegalEntityPolicy.CanTransition(from, to));

    [Fact]
    public void Registration_identifiers_are_typed_normalized_and_masked_in_lists()
    {
        Assert.Empty(HrIdentifierPolicy.Validate("TradeRegistry", "tr-istanbul-ticaret-sicili", "123 456"));
        Assert.Equal("123456", HrIdentifierPolicy.Normalize(" 123 456 "));
        Assert.Equal("TR-ISTANBUL", HrIdentifierPolicy.NormalizeIssuer(" tr-istanbul "));
        Assert.Contains("value", HrIdentifierPolicy.Validate("ImoCompanyNumber", "IMO", "12345").Keys);
        Assert.Empty(HrIdentifierPolicy.Validate("ImoCompanyNumber", "IMO", "1234567"));
        Assert.Contains("value", HrIdentifierPolicy.Validate("Lei", "GLEIF", "SHORT").Keys);
        Assert.Contains("type", HrIdentifierPolicy.Validate("Passport", "X", "1").Keys);
        Assert.Equal("******3456", HrIdentifierPolicy.Mask("SYN0123456"));
        Assert.Equal("***", HrIdentifierPolicy.Mask("ABC"));
    }

    [Fact]
    public void Role_cardinality_follows_source_ownership_and_operator_rules()
    {
        var vessel = Guid.NewGuid(); var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var current = new[] {
            new HrRolePolicy.Existing(Guid.NewGuid(), a, "Operator", vessel, P(0, 100)),
            new HrRolePolicy.Existing(Guid.NewGuid(), a, "RegisteredOwner", vessel, P(0, null)),
            new HrRolePolicy.Existing(Guid.NewGuid(), a, "Employer", null, P(0, null))
        };
        // At most one operator per vessel and period; a different company may follow after the end.
        Assert.NotNull(HrRolePolicy.Conflict(current, b, "Operator", vessel, P(50, 150)));
        Assert.Null(HrRolePolicy.Conflict(current, b, "Operator", vessel, P(100, 150)));
        // Co-ownership is possible, but the same owner cannot overlap itself.
        Assert.Null(HrRolePolicy.Conflict(current, b, "RegisteredOwner", vessel, P(10, 20)));
        Assert.NotNull(HrRolePolicy.Conflict(current, a, "RegisteredOwner", vessel, P(10, 20)));
        Assert.NotNull(HrRolePolicy.Conflict(current, a, "Employer", null, P(10, 20)));
        Assert.Null(HrRolePolicy.Conflict(current, b, "Employer", null, P(10, 20)));
        Assert.Contains("vesselId", HrRolePolicy.Validate("Operator", null, T0, null).Keys);
        Assert.Contains("vesselId", HrRolePolicy.Validate("Employer", vessel, T0, null).Keys);
        Assert.Contains("role", HrRolePolicy.Validate("Payroll", null, T0, null).Keys);
    }

    [Fact]
    public void Person_verification_is_independent_and_unknown_type_is_never_converted()
    {
        Assert.Equal("Unknown", HrPersonPolicy.Types[0]);
        Assert.Equal("hr_reference_incomplete", HrPersonPolicy.VerifyRejection("Draft", "Unknown", "a", "b"));
        Assert.Equal("separation_of_duties", HrPersonPolicy.VerifyRejection("Draft", "Seafarer", "a", "a"));
        Assert.Equal("separation_of_duties", HrPersonPolicy.VerifyRejection("Draft", "Seafarer", null, "a"));
        Assert.Equal("invalid_transition", HrPersonPolicy.VerifyRejection("Verified", "Seafarer", "a", "b"));
        Assert.Null(HrPersonPolicy.VerifyRejection("Draft", "Seafarer", "a", "b"));
    }

    [Fact]
    public void Employment_activation_requires_verified_person_active_employer_and_independent_approval()
    {
        var employment = P(10, 200); var entity = P(0, null); var employer = new[] { P(0, null) };
        Assert.Null(HrEmploymentPolicy.ActivationRejection("Verified", "Active", entity, employer, employment, "creator", "approver"));
        Assert.Equal("separation_of_duties", HrEmploymentPolicy.ActivationRejection("Verified", "Active", entity, employer, employment, "same", "same"));
        Assert.Equal("hr_person_not_verified", HrEmploymentPolicy.ActivationRejection("Draft", "Active", entity, employer, employment, "c", "a"));
        Assert.Equal("hr_legal_entity_inactive", HrEmploymentPolicy.ActivationRejection("Verified", "Draft", entity, employer, employment, "c", "a"));
        Assert.Equal("hr_legal_entity_inactive", HrEmploymentPolicy.ActivationRejection("Verified", "Active", P(20, null), employer, employment, "c", "a"));
        Assert.Equal("hr_employer_role_missing", HrEmploymentPolicy.ActivationRejection("Verified", "Active", entity, [P(0, 50)], employment, "c", "a"));
        Assert.Contains("employmentType", HrEmploymentPolicy.Validate("E1", "Payroll", T0, null).Keys);
        Assert.Contains("endAt", HrEmploymentPolicy.Validate("E1", "Employee", T0, T0).Keys);
        Assert.False(HrEmploymentPolicy.CanTransition("Ended", "Active"));
        Assert.False(HrEmploymentPolicy.CanTransition("Draft", "Ended"));
    }

    [Fact]
    public void Approved_occupancy_never_overlaps_and_plan_must_sit_inside_employment_with_operator_path()
    {
        var employment = P(0, 365); var plan = P(30, 120);
        Assert.Null(HrAssignmentPolicy.ApprovalRejection("Active", employment, plan, true, [P(0, null)], [P(0, 30), P(120, 200)], "planner", "approver"));
        Assert.Equal("separation_of_duties", HrAssignmentPolicy.ApprovalRejection("Active", employment, plan, true, [P(0, null)], [], "x", "x"));
        Assert.Equal("hr_employment_not_active", HrAssignmentPolicy.ApprovalRejection("Draft", employment, plan, true, [P(0, null)], [], "p", "a"));
        Assert.Equal("hr_period_outside_employment", HrAssignmentPolicy.ApprovalRejection("Active", P(40, 365), plan, true, [P(0, null)], [], "p", "a"));
        Assert.Equal("hr_operator_path_missing", HrAssignmentPolicy.ApprovalRejection("Active", employment, plan, true, [P(0, 60)], [], "p", "a"));
        Assert.Null(HrAssignmentPolicy.ApprovalRejection("Active", employment, plan, false, [], [], "p", "a"));
        Assert.Equal("hr_assignment_overlap", HrAssignmentPolicy.ApprovalRejection("Active", employment, plan, true, [P(0, null)], [P(100, 130)], "p", "a"));
        Assert.Contains("plannedTo", HrAssignmentPolicy.Validate("Vessel", Guid.NewGuid(), null, T0, null, "UTC").Keys);
        Assert.Contains("vesselId", HrAssignmentPolicy.Validate("Shore", Guid.NewGuid(), null, T0, T0.AddDays(1), "UTC").Keys);
        Assert.Contains("plannedZoneId", HrAssignmentPolicy.Validate("Shore", null, null, T0, T0.AddDays(1), null).Keys);
    }

    [Fact]
    public void Actual_facts_are_separate_from_the_plan_and_doubtful_facts_are_retained_for_reconciliation()
    {
        var now = T0.AddDays(10);
        Assert.Equal(("Valid", "PendingReconciliation"), HrActualTimeline.Classify([], "CheckIn", T0, planApproved: false, now));
        Assert.Equal(("Suspect", "PendingReconciliation"), HrActualTimeline.Classify([], "CheckIn", now.AddHours(1), true, now));
        Assert.Equal(("Valid", "Accepted"), HrActualTimeline.Classify([], "CheckIn", T0, true, now));
        var checkedIn = new[] { new HrActualTimeline.Fact(Guid.NewGuid(), "CheckIn", T0, "Valid", "Accepted") };
        // A second check-in while open is kept, never adds a duplicate session.
        Assert.Equal(("Valid", "PendingReconciliation"), HrActualTimeline.Classify(checkedIn, "CheckIn", T0.AddHours(2), true, now));
        Assert.Equal(("Valid", "PendingReconciliation"), HrActualTimeline.Classify(checkedIn, "CheckOut", T0.AddHours(-1), true, now));
        Assert.Equal(("Valid", "Accepted"), HrActualTimeline.Classify(checkedIn, "CheckOut", T0.AddDays(3), true, now));
        Assert.Equal(("Valid", "PendingReconciliation"), HrActualTimeline.Classify([], "CheckOut", T0, true, now));

        var none = HrActualTimeline.Derive([]);
        Assert.Equal("NotStarted", none.Status); Assert.Null(none.ActualFrom); Assert.Null(none.ActualTo);
        var open = HrActualTimeline.Derive([.. checkedIn, new(Guid.NewGuid(), "CheckIn", T0.AddHours(2), "Valid", "PendingReconciliation")]);
        Assert.Equal("InProgress", open.Status); Assert.Equal(T0, open.ActualFrom); Assert.Null(open.ActualTo); Assert.Equal(1, open.PendingReconciliation);
        var closed = HrActualTimeline.Derive([.. checkedIn, new(Guid.NewGuid(), "CheckOut", T0.AddDays(3), "Valid", "Accepted")]);
        Assert.Equal("Completed", closed.Status); Assert.Equal(T0.AddDays(3), closed.ActualTo); Assert.Single(closed.Sessions);
    }

    // QA follow-up (52.01 paragraph:50/51): correction reasons, period coverage on date edits and cancellable mistaken roles.
    [Fact]
    public void Corrections_need_a_reason_but_first_declarations_of_unknown_values_do_not()
    {
        Assert.False(HrSourcePolicy.IsCorrection(null, "Synthetic Denizcilik AS"));
        Assert.False(HrSourcePolicy.IsCorrection("TR", "TR"));
        Assert.True(HrSourcePolicy.IsCorrection("TR", "GR"));
        Assert.True(HrSourcePolicy.IsCorrection("TR", null));
        Assert.True(HrSourcePolicy.ValidReason(new string('r', HrSourcePolicy.ReasonMaxLength), true));
        Assert.False(HrSourcePolicy.ValidReason(new string('r', HrSourcePolicy.ReasonMaxLength + 1), true));
        Assert.False(HrSourcePolicy.ValidReason("line\nbreak", true));
        Assert.True(HrSourcePolicy.ValidReason(null, false));
    }

    [Fact]
    public void Legal_entity_period_changes_must_keep_every_active_employment_covered()
    {
        Assert.True(HrLegalEntityPolicy.CoversAll(P(0, null), [P(10, 20), P(30, null)]));
        Assert.False(HrLegalEntityPolicy.CoversAll(P(15, null), [P(10, 20)]));
        Assert.False(HrLegalEntityPolicy.CoversAll(P(0, 100), [P(30, null)]));   // a bounded entity never covers an open employment
        Assert.False(HrLegalEntityPolicy.CoversAll(null, [P(0, 1)]));            // removing the period leaves employment uncovered
        Assert.True(HrLegalEntityPolicy.CoversAll(null, []));
    }

    [Fact]
    public void Only_recorded_roles_can_be_cancelled_and_never_by_their_creator()
    {
        Assert.Equal(["Recorded", "Cancelled"], HrRolePolicy.States);
        Assert.Null(HrRolePolicy.CancelRejection("Recorded", "author", "reviewer"));
        Assert.Equal("separation_of_duties", HrRolePolicy.CancelRejection("Recorded", "author", "author"));
        Assert.Equal("invalid_transition", HrRolePolicy.CancelRejection("Cancelled", "author", "reviewer"));
        Assert.Contains("Cancelled", HrStateChangePolicy.States);
        Assert.Contains("LegalEntityRole", HrStateChangePolicy.SubjectKinds);
    }

    // SCREENS-HR / 52.01 paragraph:28-30, 124-129, 1005-1025.
    [Fact]
    public void Department_tree_refuses_itself_its_descendants_and_broken_chains()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        HrDepartmentPolicy.Node[] tree = [new(a, null), new(b, a), new(c, b)];
        Assert.False(HrDepartmentPolicy.CreatesCycle(c, a, tree));
        Assert.False(HrDepartmentPolicy.CreatesCycle(a, null, tree));
        Assert.True(HrDepartmentPolicy.CreatesCycle(a, a, tree));
        Assert.True(HrDepartmentPolicy.CreatesCycle(a, c, tree));
        Assert.True(HrDepartmentPolicy.CreatesCycle(Guid.NewGuid(), b, [new(b, c), new(c, b)]));
    }

    [Fact]
    public void Department_activation_needs_an_independent_approver_and_valid_references()
    {
        string? Reject(DateTimeOffset? from, string entity = "Active", bool parent = false, string? parentState = null, DateTimeOffset? parentFrom = null, string approver = "approver") =>
            HrDepartmentPolicy.ActivationRejection(from, entity, P(0, 100), parent, parentState, parentFrom, ["creator", "earlier-editor", "editor"], approver, T0.AddDays(50));
        Assert.Null(Reject(T0.AddDays(10)));
        Assert.Equal("separation_of_duties", Reject(T0.AddDays(10), approver: "creator"));
        Assert.Equal("separation_of_duties", Reject(T0.AddDays(10), approver: "editor"));
        Assert.Equal("separation_of_duties", Reject(T0.AddDays(10), approver: "earlier-editor"));
        Assert.Equal("hr_reference_incomplete", Reject(null));
        Assert.Equal("hr_effective_in_future", Reject(T0.AddDays(60)));
        Assert.Equal("hr_legal_entity_inactive", Reject(T0.AddDays(10), "Draft"));
        Assert.Equal("hr_legal_entity_inactive", Reject(T0.AddDays(-1)));
        Assert.Equal("hr_department_parent_inactive", Reject(T0.AddDays(10), parent: true, parentState: "Draft"));
        Assert.Equal("hr_department_parent_inactive", Reject(T0.AddDays(10), parent: true, parentState: "Active", parentFrom: T0.AddDays(11)));
        Assert.Null(Reject(T0.AddDays(10), parent: true, parentState: "Active", parentFrom: T0.AddDays(10)));
    }

    // F2: A creates, B edits, A saves again. B stays an author; only a third person decides.
    [Fact]
    public void Every_author_of_a_draft_stays_excluded_after_somebody_else_saves_it()
    {
        string[] authors = HrAuthorship.Add(HrAuthorship.Add(HrAuthorship.Add([], "a"), "b"), "a");
        Assert.Equal(["a", "b"], authors);
        Assert.False(HrAuthorship.Independent(authors, "a")); Assert.False(HrAuthorship.Independent(authors, "b")); Assert.True(HrAuthorship.Independent(authors, "c"));
        Assert.False(HrAuthorship.Independent(authors, "c", submitter: "c"));
        Assert.False(HrAuthorship.Independent([], "c")); // a damaged record is free for nobody
        Assert.True(HrAuthorship.Kept(["a"], authors)); Assert.False(HrAuthorship.Kept(authors, ["a"]));
    }

    [Theory]
    [InlineData("ops", true)]
    [InlineData("OPS-1.A_B", true)]
    [InlineData("", false)]
    [InlineData("-OPS", false)]
    [InlineData("OPS 1", false)]
    public void Department_codes_are_a_closed_format(string code, bool valid) =>
        Assert.Equal(!valid, HrDepartmentPolicy.Validate(code, true, "FICTIONAL unit", null).ContainsKey("code"));
}
