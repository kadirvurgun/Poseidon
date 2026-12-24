using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UXF-10 custom role retire (54.02 Rev4 paragraphs 70, 167-169, 187-220; 52.02 Rev3 paragraphs 148-151): a role still bound is never retired
// implicitly; system bundles and synthetic fixture roles are never retired; a retired role is not retired twice.
[Trait("Requirement", "UXF-10")]
public sealed class TenantRoleRetirePolicyTests
{
    [Fact]
    public void An_unbound_operator_role_without_a_draft_may_be_retired() =>
        Assert.Null(TenantRolePolicy.RetireRefusal(systemRole: false, operatorRole: true, retired: false, draftOpen: false, activeAssignments: 0, groupLinks: 0));

    [Theory]
    [InlineData(true, true, false, false, 0, 0, TenantRolePolicy.RoleSystem)]
    [InlineData(false, true, true, false, 0, 0, TenantRolePolicy.RoleRetired)]
    [InlineData(false, false, false, false, 0, 0, TenantRolePolicy.RoleSynthetic)]
    [InlineData(false, true, false, true, 0, 0, TenantRolePolicy.DraftExists)]
    [InlineData(false, true, false, false, 2, 0, TenantRolePolicy.RoleInUse)]
    [InlineData(false, true, false, false, 0, 1, TenantRolePolicy.RoleInUse)]
    // Order: a system or already retired role is named as such even when other facts also refuse.
    [InlineData(true, false, true, true, 3, 3, TenantRolePolicy.RoleSystem)]
    [InlineData(false, false, true, true, 3, 3, TenantRolePolicy.RoleRetired)]
    [InlineData(false, true, false, true, 3, 0, TenantRolePolicy.DraftExists)]
    public void A_bound_system_synthetic_drafted_or_retired_role_is_refused(bool system, bool operatorRole, bool retired, bool draft, int assigned, int groups, string code) =>
        Assert.Equal(code, TenantRolePolicy.RetireRefusal(system, operatorRole, retired, draft, assigned, groups));

    [Fact]
    public void Retire_codes_are_distinct_closed_snake_case_codes()
    {
        string[] codes = [TenantRolePolicy.RoleRetired, TenantRolePolicy.RoleInUse, TenantRolePolicy.RoleSystem, TenantRolePolicy.RoleSynthetic];
        Assert.Equal(codes.Length, codes.Distinct(StringComparer.Ordinal).Count());
        Assert.All(codes, c => Assert.Matches("^[a-z][a-z_]+$", c));
    }
}

// UXF-10 notification escalation rule definitions: complete input only, closed codes, the engine's 30 day window, exactly one target.
[Trait("Requirement", "UXF-10")]
public sealed class NotificationEscalationRulePolicyTests
{
    private static readonly Guid Role = Guid.Parse("4c1b0d8e-0000-4000-8000-000000000001"), Person = Guid.Parse("4c1b0d8e-0000-4000-8000-000000000002");
    private static EscalationRuleInput Valid() => new("Vadesi gelen bakım", NotificationEscalationRulePolicy.MaintenanceDue, NotificationEscalationRulePolicy.Warning, 120,
        NotificationEscalationRulePolicy.RoleTarget, Role, null, true, null);

    [Fact]
    public void A_complete_rule_has_no_errors()
    {
        Assert.Empty(NotificationEscalationRulePolicy.Validate(Valid(), null, update: false));
        Assert.Empty(NotificationEscalationRulePolicy.Validate(Valid() with { TargetKind = NotificationEscalationRulePolicy.PersonTarget, TargetRoleId = null, TargetMembershipId = Person }, 3, update: true));
    }

    [Fact]
    public void Missing_fields_are_reported_as_required_and_never_defaulted()
    {
        var errors = NotificationEscalationRulePolicy.Validate(new EscalationRuleInput(null, null, null, null, null, null, null, null, null), null, update: true);
        foreach (var field in new[] { "name", "sourceKind", "minSeverity", "waitMinutes", "targetKind", "active", "expectedVersion" })
            Assert.Equal(["required"], errors[field]);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(43201)]
    [InlineData(0)]
    [InlineData(-5)]
    public void The_wait_stays_inside_the_engine_window(int minutes) =>
        Assert.Equal(["out_of_range"], NotificationEscalationRulePolicy.Validate(Valid() with { WaitMinutes = minutes }, null, false)["waitMinutes"]);

    [Theory]
    [InlineData(5)]
    [InlineData(43200)]
    public void The_window_bounds_are_inclusive(int minutes) =>
        Assert.False(NotificationEscalationRulePolicy.Validate(Valid() with { WaitMinutes = minutes }, null, false).ContainsKey("waitMinutes"));

    [Fact]
    public void Exactly_one_target_matches_the_target_kind()
    {
        var both = NotificationEscalationRulePolicy.Validate(Valid() with { TargetMembershipId = Person }, null, false);
        Assert.Equal(["not_allowed"], both["targetMembershipId"]);
        var personWithoutId = NotificationEscalationRulePolicy.Validate(Valid() with { TargetKind = NotificationEscalationRulePolicy.PersonTarget, TargetRoleId = null }, null, false);
        Assert.Equal(["required"], personWithoutId["targetMembershipId"]);
        var roleEmpty = NotificationEscalationRulePolicy.Validate(Valid() with { TargetRoleId = Guid.Empty }, null, false);
        Assert.Equal(["required"], roleEmpty["targetRoleId"]);
    }

    [Theory]
    [InlineData("SMS")]
    [InlineData("maintenance_due")]
    public void Unknown_codes_are_invalid(string value) =>
        Assert.Equal(["invalid"], NotificationEscalationRulePolicy.Validate(Valid() with { SourceKind = value }, null, false)["sourceKind"]);

    [Fact]
    public void Names_and_notes_are_bounded_text()
    {
        Assert.Equal(["invalid"], NotificationEscalationRulePolicy.Validate(Valid() with { Name = "A" }, null, false)["name"]);
        Assert.Equal(["invalid"], NotificationEscalationRulePolicy.Validate(Valid() with { Name = new string('x', 121) }, null, false)["name"]);
        Assert.Equal(["invalid"], NotificationEscalationRulePolicy.Validate(Valid() with { Name = "Bad" + (char)1 + "name" }, null, false)["name"]);
        Assert.Equal(["invalid"], NotificationEscalationRulePolicy.Validate(Valid() with { Notes = new string('n', 1001) }, null, false)["notes"]);
        Assert.Empty(NotificationEscalationRulePolicy.Validate(Valid() with { Notes = "Line one" + (char)10 + "line two" }, null, false));
    }

    [Fact]
    public void A_rule_covers_its_kind_from_its_minimum_severity_only_while_in_force()
    {
        Assert.True(NotificationEscalationRulePolicy.Covers("MAINTENANCE_DUE", "WARNING", true, "MAINTENANCE_DUE", "CRITICAL"));
        Assert.True(NotificationEscalationRulePolicy.Covers("ANY", "INFO", true, "DRILL", "INFO"));
        Assert.False(NotificationEscalationRulePolicy.Covers("MAINTENANCE_DUE", "WARNING", true, "MAINTENANCE_DUE", "INFO"));
        Assert.False(NotificationEscalationRulePolicy.Covers("MAINTENANCE_DUE", "WARNING", true, "DRILL", "CRITICAL"));
        Assert.False(NotificationEscalationRulePolicy.Covers("MAINTENANCE_DUE", "WARNING", false, "MAINTENANCE_DUE", "CRITICAL"));
        Assert.False(NotificationEscalationRulePolicy.Covers("MAINTENANCE_DUE", "WARNING", true, "MAINTENANCE_DUE", "UNKNOWN"));
    }

    [Fact]
    public void Due_notice_kinds_are_all_selectable()
    {
        Assert.Subset(NotificationEscalationRulePolicy.SourceKinds.ToHashSet(), DueNoticePolicy.Sources.ToHashSet());
        Assert.Equal(NotificationEscalationRulePolicy.SourceKinds.Length, NotificationEscalationRulePolicy.SourceKinds.Distinct().Count());
    }
}
