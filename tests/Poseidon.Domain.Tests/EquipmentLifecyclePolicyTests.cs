using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-04 equipment lifecycle: Draft → Active (identity present) and Active ⇄ Inactive (reason 3..500); never from/to unknown.
public sealed class EquipmentLifecyclePolicyTests
{
    private const string Reason = "FICTIONAL unit removed for overhaul";

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Draft_activates_only_with_code_and_name()
    {
        Assert.Equal(EquipmentTransition.Allowed, EquipmentLifecyclePolicy.Evaluate("Draft", "Active", null, "ME-01", "Main engine"));
        var missing = EquipmentLifecyclePolicy.Evaluate("Draft", "Active", null, " ", null);
        Assert.Equal(EquipmentTransitionOutcome.MissingFields, missing.Outcome);
        Assert.Equal(["code", "name"], missing.MissingFields);
        Assert.Equal(["name"], EquipmentLifecyclePolicy.Evaluate("Draft", "Active", null, "ME-01", "").MissingFields);
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Active_and_inactive_switch_only_with_a_bounded_reason()
    {
        Assert.Equal(EquipmentTransitionOutcome.Allowed, EquipmentLifecyclePolicy.Evaluate("Active", "Inactive", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.Allowed, EquipmentLifecyclePolicy.Evaluate("Inactive", "Active", "abc", "C", "N").Outcome);
        foreach (var reason in new string?[] { null, " ", "ab", "  ab  ", new('r', 501) })
            Assert.Equal(EquipmentTransitionOutcome.ReasonRequired, EquipmentLifecyclePolicy.Evaluate("Active", "Inactive", reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.Allowed, EquipmentLifecyclePolicy.Evaluate("Active", "Inactive", new string('r', 500), "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.ReasonRequired, EquipmentLifecyclePolicy.Evaluate("Inactive", "Active", null, "C", "N").Outcome);
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Nothing_returns_to_draft_skips_a_step_or_moves_from_an_unknown_state()
    {
        Assert.Equal(EquipmentTransitionOutcome.NotAllowed, EquipmentLifecyclePolicy.Evaluate("Active", "Draft", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.NotAllowed, EquipmentLifecyclePolicy.Evaluate("Inactive", "Draft", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.NotAllowed, EquipmentLifecyclePolicy.Evaluate("Draft", "Inactive", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.NotAllowed, EquipmentLifecyclePolicy.Evaluate("Retired", "Active", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.NotAllowed, EquipmentLifecyclePolicy.Evaluate(null, "Active", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.NotAllowed, EquipmentLifecyclePolicy.Evaluate("Active", "Unknown", Reason, "C", "N").Outcome);
        Assert.Equal(EquipmentTransitionOutcome.Unchanged, EquipmentLifecyclePolicy.Evaluate("Active", "Active", Reason, "C", "N").Outcome);
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Command_shape_requires_a_known_target_a_version_and_a_clean_reason()
    {
        Assert.Empty(EquipmentLifecyclePolicy.ValidateCommand("Active", null, 7));
        Assert.Equal(["required"], EquipmentLifecyclePolicy.ValidateCommand(null, null, 7)["targetStatus"]);
        Assert.Equal(["unknown_status"], EquipmentLifecyclePolicy.ValidateCommand("Retired", null, 7)["targetStatus"]);
        Assert.Equal(["required_version"], EquipmentLifecyclePolicy.ValidateCommand("Active", null, 0)["expectedVersion"]);
        Assert.Equal(["required_version"], EquipmentLifecyclePolicy.ValidateCommand("Active", null, null)["expectedVersion"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentLifecyclePolicy.ValidateCommand("Inactive", "bell\u0007", 7)["reason"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentLifecyclePolicy.ValidateCommand("Inactive", new string('r', 501), 7)["reason"]);
        Assert.Null(EquipmentLifecyclePolicy.NormalizeReason("  "));
        Assert.Equal("kept", EquipmentLifecyclePolicy.NormalizeReason(" kept "));
    }
}
