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

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void A_new_selection_must_be_an_active_type_of_the_tenant_and_a_record_keeps_its_deactivated_type()
    {
        Assert.Null(TrainingTypePolicy.SelectionRejection(new(true, "Active", false)));
        Assert.Equal("training_type_inactive", TrainingTypePolicy.SelectionRejection(new(true, "Inactive", false)));
        // The type the record already carries stays valid after deactivation (an existing row is never broken).
        Assert.Null(TrainingTypePolicy.SelectionRejection(new(true, "Inactive", true)));
        // Another tenant's type is not found under the tenant filter: unknown, never "inactive" (no existence leak).
        Assert.Equal("unknown_reference", TrainingTypePolicy.SelectionRejection(new(false, null, false)));
        Assert.True(TrainingTypePolicy.AppliesTo("TRAINING")); Assert.True(TrainingTypePolicy.AppliesTo("FAMILIARIZATION"));
        Assert.False(TrainingTypePolicy.AppliesTo("CERTIFICATE")); Assert.False(TrainingTypePolicy.AppliesTo("COMPETENCE")); Assert.False(TrainingTypePolicy.AppliesTo(null));
        Assert.True(TrainingTypePolicy.CodeMatches(null, "FIC-BST")); Assert.True(TrainingTypePolicy.CodeMatches(" fic-bst ", "FIC-BST"));
        Assert.False(TrainingTypePolicy.CodeMatches("FIC-OTHER", "FIC-BST"));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Backfill_links_only_an_exact_code_of_the_same_tenant_and_never_a_requirement_type_word()
    {
        var bst = Guid.NewGuid(); var training = Guid.NewGuid();
        var tenantCodes = new Dictionary<string, Guid>(StringComparer.Ordinal) { ["FIC-BST"] = bst, ["TRAINING"] = training };
        Assert.Equal(bst, TrainingTypePolicy.BackfillMatch("FIC-BST", tenantCodes));
        // Exact: a different case or surrounding space is left for a person to review, never guessed.
        Assert.Null(TrainingTypePolicy.BackfillMatch("fic-bst", tenantCodes));
        Assert.Null(TrainingTypePolicy.BackfillMatch(" FIC-BST", tenantCodes));
        Assert.Null(TrainingTypePolicy.BackfillMatch("FIC-UNKNOWN", tenantCodes));
        Assert.Null(TrainingTypePolicy.BackfillMatch(null, tenantCodes));
        // A gap plan item carries the requirement type word as its code; it never links a catalog type of that code.
        Assert.Null(TrainingTypePolicy.BackfillMatch("TRAINING", tenantCodes));
        Assert.Null(TrainingTypePolicy.BackfillMatch("FIC-BST", new Dictionary<string, Guid>()));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Unlinked_training_text_is_review_required_and_never_shown_as_linked()
    {
        var id = Guid.NewGuid();
        Assert.Equal("Linked", TrainingTypePolicy.MatrixLinkState("TRAINING", id));
        Assert.Equal("ReviewRequired", TrainingTypePolicy.MatrixLinkState("FAMILIARIZATION", null));
        Assert.Equal("None", TrainingTypePolicy.MatrixLinkState("CERTIFICATE", null));
        Assert.Equal("Linked", TrainingTypePolicy.PlanLinkState("FIC-BST", id));
        Assert.Equal("ReviewRequired", TrainingTypePolicy.PlanLinkState("FIC-BST", null));
        Assert.Equal("None", TrainingTypePolicy.PlanLinkState(null, null));
        Assert.Equal("None", TrainingTypePolicy.PlanLinkState("training", null));
        // QA #1: a gap item of a certificate (or medical, endorsement, competence) requirement is not a training: None, never ReviewRequired.
        Assert.Equal("None", TrainingTypePolicy.PlanLinkState("STCW-II/1", null, "CERTIFICATE"));
        Assert.Equal("ReviewRequired", TrainingTypePolicy.PlanLinkState("FIC-BST", null, "TRAINING"));
        Assert.Equal("Linked", TrainingTypePolicy.PlanLinkState("FIC-BST", id, "CERTIFICATE"));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void An_edit_without_a_type_keeps_the_current_type_only_while_the_text_is_its_code()
    {
        Guid current = Guid.Parse("7a000000-0000-0000-0000-000000000001"), sent = Guid.Parse("7a000000-0000-0000-0000-000000000002");
        // An older cached client resends the code it read: the link is kept (case and surrounding space do not matter).
        Assert.Equal(current, TrainingTypePolicy.RetainedLink(null, current, "FIC-BST", "FIC-BST"));
        Assert.Equal(current, TrainingTypePolicy.RetainedLink(null, current, "FIC-BST", " fic-bst "));
        // A changed or blank text is a deliberate change to free text: the link is dropped (ReviewRequired), never guessed.
        Assert.Null(TrainingTypePolicy.RetainedLink(null, current, "FIC-BST", "FIC-BST-2"));
        Assert.Null(TrainingTypePolicy.RetainedLink(null, current, "FIC-BST", "  "));
        Assert.Null(TrainingTypePolicy.RetainedLink(null, current, "FIC-BST", null));
        // The current type is gone or there is none: nothing to keep. An explicit choice always wins.
        Assert.Null(TrainingTypePolicy.RetainedLink(null, current, null, "FIC-BST"));
        Assert.Null(TrainingTypePolicy.RetainedLink(null, null, null, "FIC-BST"));
        Assert.Equal(sent, TrainingTypePolicy.RetainedLink(sent, current, "FIC-BST", "OTHER"));
    }
}
