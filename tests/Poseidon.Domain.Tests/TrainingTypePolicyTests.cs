using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-03 tenant training type catalog: structural master-data rules. No STCW content is asserted.
public sealed class TrainingTypePolicyTests
{
    private static Dictionary<string, string[]> Valid(string? code = "trn-01", string? name = "FICTIONAL training", string? category = "Company",
        int? validity = null, string? notes = null, uint? version = null, bool update = false) =>
        TrainingTypePolicy.Validate(code, name, category, validity, notes, version, update);

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Code_name_and_category_are_required_and_bounded()
    {
        Assert.Empty(Valid());
        Assert.Equal("TRN-01", TrainingTypePolicy.NormalizeCode("  trn-01 "));
        Assert.Equal(["required"], Valid(code: " ")["code"]);
        Assert.Equal(["invalid_code"], Valid(code: "has space")["code"]);
        Assert.Equal(["invalid_code"], Valid(code: new string('A', 41))["code"]);
        Assert.Equal(["required"], Valid(name: null)["name"]);
        Assert.Equal(["invalid_length_or_control"], Valid(name: new string('n', 201))["name"]);
        Assert.Equal(["required"], Valid(category: null)["category"]);
        Assert.Equal(["unknown_category"], Valid(category: "STCW")["category"]);
        foreach (var category in TrainingTypePolicy.Categories) Assert.Empty(Valid(category: category));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Validity_is_optional_and_never_defaulted_and_notes_may_span_lines()
    {
        // Unknown validity stays null: it is accepted as "not recorded", not turned into a number.
        Assert.Empty(Valid(validity: null));
        Assert.Empty(Valid(validity: 1));
        Assert.Empty(Valid(validity: TrainingTypePolicy.ValidityMonthsMaximum));
        Assert.Equal(["out_of_range"], Valid(validity: 0)["validityMonths"]);
        Assert.Equal(["out_of_range"], Valid(validity: -12)["validityMonths"]);
        Assert.Equal(["out_of_range"], Valid(validity: TrainingTypePolicy.ValidityMonthsMaximum + 1)["validityMonths"]);
        Assert.Empty(Valid(notes: "line one\r\nline two\tend"));
        Assert.Equal(["invalid_length_or_control"], Valid(notes: new string('n', 1001))["notes"]);
        Assert.Equal(["invalid_length_or_control"], Valid(notes: "bell\u0007")["notes"]);
        Assert.Equal(["required_version"], Valid(update: true)["expectedVersion"]);
        Assert.Empty(Valid(update: true, version: 3));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Deactivation_needs_a_reason_and_a_used_type_keeps_its_code_and_is_not_deleted()
    {
        Assert.Empty(TrainingTypePolicy.ValidateStatusChange("Inactive", "FICTIONAL superseded", 2));
        Assert.Empty(TrainingTypePolicy.ValidateStatusChange("Active", null, 2));
        Assert.Equal(["reason_required"], TrainingTypePolicy.ValidateStatusChange("Inactive", "ab", 2)["reason"]);
        // QA 13.12.2026: the reason box is multi-line; line breaks and tabs pass, other control characters do not.
        Assert.Empty(TrainingTypePolicy.ValidateStatusChange("Inactive", "FICTIONAL superseded\nby the new course", 2));
        Assert.Equal(["invalid_length_or_control"], TrainingTypePolicy.ValidateStatusChange("Inactive", "FICTIONAL\u0007bell", 2)["reason"]);
        Assert.Equal(["reason_required"], TrainingTypePolicy.ValidateStatusChange("Inactive", "   ", 2)["reason"]);
        Assert.Equal(["invalid_length_or_control"], TrainingTypePolicy.ValidateStatusChange("Inactive", new string('r', 501), 2)["reason"]);
        Assert.Equal(["unknown_status"], TrainingTypePolicy.ValidateStatusChange("Retired", "FICTIONAL", 2)["status"]);
        Assert.Equal(["required"], TrainingTypePolicy.ValidateStatusChange(null, null, 2)["status"]);
        Assert.Equal(["required_version"], TrainingTypePolicy.ValidateStatusChange("Active", null, 0)["expectedVersion"]);
        Assert.True(TrainingTypePolicy.CanDelete(false)); Assert.False(TrainingTypePolicy.CanDelete(true));
        Assert.True(TrainingTypePolicy.CanChangeCode(false, "A", "B"));
        Assert.True(TrainingTypePolicy.CanChangeCode(true, "A", "A"));
        Assert.False(TrainingTypePolicy.CanChangeCode(true, "A", "B"));
    }
}
