using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-03 tenant equipment type catalog: structural master-data rules and the equipment link. No class or maker content is asserted.
public sealed class EquipmentTypePolicyTests
{
    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Code_and_name_are_required_and_bounded_category_and_description_are_optional()
    {
        Assert.Empty(EquipmentTypePolicy.Validate("pump-01", "FICTIONAL pump", null, null));
        Assert.Equal("PUMP-01", EquipmentTypePolicy.NormalizeCode("  pump-01 "));
        Assert.Equal(["required"], EquipmentTypePolicy.Validate(" ", "FICTIONAL", null, null)["code"]);
        Assert.Equal(["invalid_code"], EquipmentTypePolicy.Validate("has space", "FICTIONAL", null, null)["code"]);
        Assert.Equal(["invalid_code"], EquipmentTypePolicy.Validate(new string('A', 41), "FICTIONAL", null, null)["code"]);
        Assert.Equal(["required"], EquipmentTypePolicy.Validate("P", null, null, null)["name"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.Validate("P", new string('n', 201), null, null)["name"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.Validate("P", "FICTIONAL", new string('c', 101), null)["category"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.Validate("P", "FICTIONAL", "Deck\u0007", null)["category"]);
        // The description is multi-line; other control characters are refused.
        Assert.Empty(EquipmentTypePolicy.Validate("P", "FICTIONAL", "Deck", "line one\r\nline two\tend"));
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.Validate("P", "FICTIONAL", null, "bell\u0007")["description"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.Validate("P", "FICTIONAL", null, new string('d', 1001))["description"]);
        // A blank category stays "not recorded".
        Assert.Null(EquipmentTypePolicy.NormalizeText("   "));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Update_carries_no_code_and_needs_a_version_and_the_grid_query_is_closed()
    {
        Assert.Equal(["required_version"], EquipmentTypePolicy.ValidateUpdate("FICTIONAL", null, null, null)["expectedVersion"]);
        Assert.Equal(["required_version"], EquipmentTypePolicy.ValidateUpdate("FICTIONAL", null, null, 0)["expectedVersion"]);
        Assert.Empty(EquipmentTypePolicy.ValidateUpdate("FICTIONAL", "Deck", null, 3));
        Assert.Equal(["required"], EquipmentTypePolicy.ValidateUpdate("", null, null, 3)["name"]);
        Assert.Equal(["q", "status", "sort", "dir", "offset", "limit"], EquipmentTypePolicy.QueryKeys);
        Assert.DoesNotContain("tenantId", EquipmentTypePolicy.SortKeys);
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Deactivation_needs_a_reason_and_a_used_type_is_not_deleted()
    {
        Assert.Empty(EquipmentTypePolicy.ValidateStatusChange("Inactive", "FICTIONAL superseded", 2));
        Assert.Empty(EquipmentTypePolicy.ValidateStatusChange("Active", null, 2));
        Assert.Empty(EquipmentTypePolicy.ValidateStatusChange("Inactive", "FICTIONAL superseded\nby the new type", 2));
        Assert.Equal(["reason_required"], EquipmentTypePolicy.ValidateStatusChange("Inactive", "ab", 2)["reason"]);
        Assert.Equal(["reason_required"], EquipmentTypePolicy.ValidateStatusChange("Inactive", "   ", 2)["reason"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.ValidateStatusChange("Inactive", "FICTIONAL\u0007bell", 2)["reason"]);
        Assert.Equal(["invalid_length_or_control"], EquipmentTypePolicy.ValidateStatusChange("Inactive", new string('r', 501), 2)["reason"]);
        Assert.Equal(["unknown_status"], EquipmentTypePolicy.ValidateStatusChange("Passive", "FICTIONAL", 2)["status"]);
        Assert.Equal(["required"], EquipmentTypePolicy.ValidateStatusChange(null, null, 2)["status"]);
        Assert.Equal(["required_version"], EquipmentTypePolicy.ValidateStatusChange("Active", null, 0)["expectedVersion"]);
        Assert.True(EquipmentTypePolicy.CanDelete(false)); Assert.False(EquipmentTypePolicy.CanDelete(true));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void A_new_selection_must_be_an_active_type_of_the_tenant_and_a_record_keeps_its_deactivated_type()
    {
        Assert.Null(EquipmentTypePolicy.SelectionRejection(new(true, "Active", false)));
        Assert.Equal("equipment_type_inactive", EquipmentTypePolicy.SelectionRejection(new(true, "Inactive", false)));
        // The type the record already carries stays valid after deactivation (an existing record is never broken).
        Assert.Null(EquipmentTypePolicy.SelectionRejection(new(true, "Inactive", true)));
        // Another tenant's type is not found under the tenant filter: unknown, never "inactive" (no existence leak).
        Assert.Equal("unknown_reference", EquipmentTypePolicy.SelectionRejection(new(false, null, false)));
        // With a type the text may repeat its code or name (any case) or be blank; another text is refused, not overwritten.
        Assert.True(EquipmentTypePolicy.TextMatches(null, "FIC-PUMP", "Pump"));
        Assert.True(EquipmentTypePolicy.TextMatches(" fic-pump ", "FIC-PUMP", "Pump"));
        Assert.True(EquipmentTypePolicy.TextMatches("PUMP", "FIC-PUMP", "Pump"));
        Assert.False(EquipmentTypePolicy.TextMatches("Generator", "FIC-PUMP", "Pump"));
        // A save without a type keeps the link only while the text still names that type.
        Assert.True(EquipmentTypePolicy.KeepsLink("Pump", "FIC-PUMP", "Pump"));
        Assert.False(EquipmentTypePolicy.KeepsLink(null, "FIC-PUMP", "Pump"));
        Assert.False(EquipmentTypePolicy.KeepsLink("Generator", "FIC-PUMP", "Pump"));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Unlinked_free_text_is_review_required_and_never_shown_as_linked_or_not_applicable()
    {
        Assert.Equal("Linked", EquipmentTypePolicy.LinkState(Guid.NewGuid(), null));
        Assert.Equal("ReviewRequired", EquipmentTypePolicy.LinkState(null, "Pump"));
        Assert.Equal("None", EquipmentTypePolicy.LinkState(null, null));
        Assert.Equal("None", EquipmentTypePolicy.LinkState(null, "  "));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void Backfill_links_only_an_exact_unambiguous_code_or_name_of_the_same_tenant()
    {
        var pump = Guid.NewGuid(); var winch = Guid.NewGuid(); var gen1 = Guid.NewGuid(); var gen2 = Guid.NewGuid(); var odd = Guid.NewGuid();
        (Guid, string, string)[] types = [(pump, "FIC-PUMP", "Pump"), (winch, "FIC-TWINCH", "Towing winch"), (gen1, "FIC-GEN-1", "Generator"),
            (gen2, "FIC-GEN-2", "Generator"), (odd, "PUMP", "Odd")];
        Assert.Equal(pump, EquipmentTypePolicy.BackfillMatch("FIC-PUMP", types));
        Assert.Equal(winch, EquipmentTypePolicy.BackfillMatch("Towing winch", types));
        // Exact only: another case or surrounding space is left for a person to review, never guessed.
        Assert.Null(EquipmentTypePolicy.BackfillMatch("towing winch", types));
        Assert.Null(EquipmentTypePolicy.BackfillMatch(" FIC-PUMP", types));
        // Ambiguous: a name two types share, or a text that is the code of one type and the name of another.
        Assert.Null(EquipmentTypePolicy.BackfillMatch("Generator", types));
        Assert.Equal(odd, EquipmentTypePolicy.BackfillMatch("PUMP", types));
        Assert.Null(EquipmentTypePolicy.BackfillMatch("Pump", [(pump, "FIC-PUMP", "Pump"), (odd, "Pump", "Odd")]));
        Assert.Null(EquipmentTypePolicy.BackfillMatch("Unknown thing", types));
        Assert.Null(EquipmentTypePolicy.BackfillMatch(null, types));
        Assert.Null(EquipmentTypePolicy.BackfillMatch("FIC-PUMP", []));
    }

    [Fact]
    [Trait("Requirement", "MD-03")]
    public void The_stored_text_of_a_renamed_linked_type_still_names_it()
    {
        // QA M1: after a rename the record's stored text is the old name; resending it is not a change of type.
        Assert.True(EquipmentTypePolicy.IsStoredText("Main engine", "Main engine"));
        Assert.True(EquipmentTypePolicy.IsStoredText(" main ENGINE ", "Main engine"));
        Assert.False(EquipmentTypePolicy.IsStoredText("Generator", "Main engine"));
        Assert.False(EquipmentTypePolicy.IsStoredText(" ", "Main engine"));
        Assert.False(EquipmentTypePolicy.IsStoredText(null, "Main engine"));
        Assert.False(EquipmentTypePolicy.IsStoredText("Main engine", null));
    }
    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Resolve_link_chooses_an_active_type_keeps_the_current_one_and_never_retypes_by_text()
    {
        var pump = new EquipmentTypeReference(Guid.NewGuid(), "FIC-PUMP", "Pump", "Active");
        var winch = new EquipmentTypeReference(Guid.NewGuid(), "FIC-WINCH", "Winch", "Inactive");
        // A new choice: blank text becomes the name; the code or name (any case) is kept; another text is refused.
        Assert.Equal(new EquipmentTypeLinkResolution(pump.Id, "Pump", null), EquipmentTypePolicy.ResolveLink(pump.Id, pump, null, null, null, null));
        Assert.Equal(new EquipmentTypeLinkResolution(pump.Id, "fic-pump", null), EquipmentTypePolicy.ResolveLink(pump.Id, pump, "fic-pump", null, null, null));
        Assert.Equal(EquipmentTypePolicy.TextMismatch, EquipmentTypePolicy.ResolveLink(pump.Id, pump, "Generator", null, null, null).Rejection);
        // An unknown id (another tenant's) and a deactivated type chosen anew are refused; the record's own deactivated type is kept.
        Assert.Equal(EquipmentTypePolicy.UnknownReference, EquipmentTypePolicy.ResolveLink(Guid.NewGuid(), null, null, null, null, null).Rejection);
        Assert.Equal(EquipmentTypePolicy.InactiveSelection, EquipmentTypePolicy.ResolveLink(winch.Id, winch, null, pump.Id, pump, "Pump").Rejection);
        Assert.Equal(new EquipmentTypeLinkResolution(winch.Id, "Winch", null), EquipmentTypePolicy.ResolveLink(winch.Id, winch, "Winch", winch.Id, winch, "Winch"));
        // After a rename the stored (old) text with the same id is accepted and refreshed to the current name.
        var renamed = pump with { Name = "Bilge pump" };
        Assert.Equal(new EquipmentTypeLinkResolution(pump.Id, "Bilge pump", null), EquipmentTypePolicy.ResolveLink(pump.Id, renamed, "Pump", pump.Id, renamed, "Pump"));
        // No id (older client, import): the link stays while the text still names the type or is the stored text.
        Assert.Equal(new EquipmentTypeLinkResolution(pump.Id, "FIC-PUMP", null), EquipmentTypePolicy.ResolveLink(null, null, "FIC-PUMP", pump.Id, pump, "Pump"));
        Assert.Equal(new EquipmentTypeLinkResolution(pump.Id, "Bilge pump", null), EquipmentTypePolicy.ResolveLink(null, null, "Pump", pump.Id, renamed, "Pump"));
        // A different or blank text drops the link and keeps the text: review required (or nothing recorded), never another type.
        var dropped = EquipmentTypePolicy.ResolveLink(null, null, "Generator", pump.Id, pump, "Pump");
        Assert.Equal(new EquipmentTypeLinkResolution(null, "Generator", null), dropped);
        Assert.Equal(EquipmentTypePolicy.ReviewRequired, EquipmentTypePolicy.LinkState(dropped.Id, dropped.Text));
        Assert.Equal(new EquipmentTypeLinkResolution(null, null, null), EquipmentTypePolicy.ResolveLink(null, null, null, pump.Id, pump, "Pump"));
        // A free text that names a type is not linked by a save without an id: only the backfill links by text.
        Assert.Equal(new EquipmentTypeLinkResolution(null, "FIC-PUMP", null), EquipmentTypePolicy.ResolveLink(null, null, "FIC-PUMP", null, null, null));
    }
}
