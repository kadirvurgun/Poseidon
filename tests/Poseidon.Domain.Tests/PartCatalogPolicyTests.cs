using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-04 tenant part catalog: structural master-data rules.
public sealed class PartCatalogPolicyTests
{
    private static Dictionary<string, string[]> Valid(string? code = "f-001", string? name = "FICTIONAL filter", string? maker = null, string? number = null,
        string? unit = "pcs", string? type = null, string? notes = null, uint? version = null, bool update = false) =>
        PartCatalogPolicy.Validate(code, name, maker, number, unit, type, notes, version, update);

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Code_name_and_unit_are_required_and_bounded()
    {
        Assert.Empty(Valid());
        Assert.Equal("F-001", PartCatalogPolicy.NormalizeCode("  f-001 "));
        Assert.Equal(["required"], Valid(code: " ")["code"]);
        Assert.Equal(["invalid_code"], Valid(code: "has space")["code"]);
        Assert.Equal(["invalid_code"], Valid(code: new string('A', 41))["code"]);
        Assert.Equal(["required"], Valid(name: null)["name"]);
        Assert.Equal(["invalid_length_or_control"], Valid(name: new string('n', 201))["name"]);
        Assert.Equal(["required"], Valid(unit: "")["unit"]);
        Assert.Equal(["invalid_length_or_control"], Valid(unit: new string('u', 17))["unit"]);
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Optional_texts_are_bounded_and_notes_may_span_lines()
    {
        Assert.Empty(Valid(maker: "FICTIONAL Works", number: "FICT-1", type: "Main engine", notes: "line one\r\nline two\tend"));
        Assert.Equal(["invalid_length_or_control"], Valid(maker: new string('m', 121))["maker"]);
        Assert.Equal(["invalid_length_or_control"], Valid(number: new string('p', 81))["makerPartNumber"]);
        Assert.Equal(["invalid_length_or_control"], Valid(type: "a\u0007b")["equipmentType"]);
        // MD-03/MD-04: a linked part stores its catalog type's name, so the text holds any type name (and no more).
        Assert.Equal(EquipmentTypePolicy.NameLimit, PartCatalogPolicy.EquipmentTypeLimit);
        Assert.Empty(Valid(type: new string('t', EquipmentTypePolicy.NameLimit)));
        Assert.Equal(["invalid_length_or_control"], Valid(type: new string('t', EquipmentTypePolicy.NameLimit + 1))["equipmentType"]);
        Assert.Equal(["invalid_length_or_control"], Valid(notes: new string('n', 1001))["notes"]);
        Assert.Equal(["invalid_length_or_control"], Valid(notes: "bell\u0007")["notes"]);
        Assert.Equal(["required_version"], Valid(update: true)["expectedVersion"]);
        Assert.Empty(Valid(update: true, version: 3));
    }

    [Fact]
    [Trait("Requirement", "MD-04")]
    public void Deactivation_needs_a_reason_and_only_known_states_are_accepted()
    {
        Assert.Empty(PartCatalogPolicy.ValidateStatusChange("Inactive", "FICTIONAL superseded", 2));
        Assert.Empty(PartCatalogPolicy.ValidateStatusChange("Active", null, 2));
        Assert.Equal(["reason_required"], PartCatalogPolicy.ValidateStatusChange("Inactive", "ab", 2)["reason"]);
        Assert.Equal(["reason_required"], PartCatalogPolicy.ValidateStatusChange("Inactive", "   ", 2)["reason"]);
        Assert.Equal(["invalid_length_or_control"], PartCatalogPolicy.ValidateStatusChange("Inactive", new string('r', 501), 2)["reason"]);
        Assert.Equal(["unknown_status"], PartCatalogPolicy.ValidateStatusChange("Retired", "FICTIONAL", 2)["status"]);
        Assert.Equal(["required"], PartCatalogPolicy.ValidateStatusChange(null, null, 2)["status"]);
        Assert.Equal(["required_version"], PartCatalogPolicy.ValidateStatusChange("Active", null, 0)["expectedVersion"]);
        Assert.True(PartCatalogPolicy.CanDelete(false)); Assert.False(PartCatalogPolicy.CanDelete(true));
    }
}
