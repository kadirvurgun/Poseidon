using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-02 tenant classification catalogs: fleet groups and vessel types, and a vessel's assignment to them.
public sealed class FleetClassificationPolicyTests
{
    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Codes_are_upper_case_bounded_and_names_are_required()
    {
        Assert.Empty(FleetClassificationPolicy.ValidateGroup("north-sea", "FICTIONAL North Sea fleet", null, null, false));
        Assert.Equal("NORTH-SEA", FleetClassificationPolicy.NormalizeCode("  north-sea "));
        Assert.Equal(["required"], FleetClassificationPolicy.ValidateGroup(" ", "Name", null, null, false)["code"]);
        Assert.Equal(["invalid_code"], FleetClassificationPolicy.ValidateGroup("with space", "Name", null, null, false)["code"]);
        Assert.Equal(["invalid_code"], FleetClassificationPolicy.ValidateGroup("-LEAD", "Name", null, null, false)["code"]);
        Assert.Equal(["invalid_code"], FleetClassificationPolicy.ValidateGroup(new string('A', 41), "Name", null, null, false)["code"]);
        Assert.Empty(FleetClassificationPolicy.ValidateGroup(new string('A', 40), "Name", null, null, false));
        Assert.Equal(["required"], FleetClassificationPolicy.ValidateGroup("CODE", null, null, null, false)["name"]);
        Assert.Equal(["invalid_length_or_control"], FleetClassificationPolicy.ValidateGroup("CODE", new string('n', 121), null, null, false)["name"]);
        Assert.Equal(["invalid_length_or_control"], FleetClassificationPolicy.ValidateGroup("CODE", "a\u0007b", null, null, false)["name"]);
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void A_description_is_optional_multi_line_and_bounded()
    {
        Assert.Empty(FleetClassificationPolicy.ValidateGroup("CODE", "Name", "line one\r\nline two\tend", null, false));
        Assert.Empty(FleetClassificationPolicy.ValidateGroup("CODE", "Name", new string('d', 500), null, false));
        Assert.Equal(["invalid_length_or_control"], FleetClassificationPolicy.ValidateGroup("CODE", "Name", new string('d', 501), null, false)["description"]);
        Assert.Equal(["invalid_length_or_control"], FleetClassificationPolicy.ValidateGroup("CODE", "Name", "bell\u0007", null, false)["description"]);
        Assert.Null(FleetClassificationPolicy.NormalizeText("   "));
        Assert.Equal("kept", FleetClassificationPolicy.NormalizeText(" kept "));
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Updates_need_a_version_and_a_type_kind_is_explicit_at_creation_only()
    {
        Assert.Equal(["required_version"], FleetClassificationPolicy.ValidateGroup("CODE", "Name", null, null, true)["expectedVersion"]);
        Assert.Equal(["required_version"], FleetClassificationPolicy.ValidateType("CODE", "Name", null, 0, true)["expectedVersion"]);
        Assert.Empty(FleetClassificationPolicy.ValidateType("CODE", "Name", null, 4, true));
        Assert.Empty(FleetClassificationPolicy.ValidateType("ASD-TUG", "ASD tug", "Tug", null, false));
        foreach (var kind in new string?[] { null, "", "ship", "Barge", "Unknown" })
            Assert.Equal(["explicit_ship_or_tug_required"], FleetClassificationPolicy.ValidateType("CODE", "Name", kind, null, false)["kind"]);
        Assert.Equal(["required_version"], FleetClassificationPolicy.ValidateVersion(null)["expectedVersion"]);
        Assert.Empty(FleetClassificationPolicy.ValidateVersion(7));
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Only_an_unused_definition_can_be_deleted()
    {
        Assert.True(FleetClassificationPolicy.CanDelete(referenced: false));
        Assert.False(FleetClassificationPolicy.CanDelete(referenced: true));
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Assignment_needs_an_existing_active_definition_and_a_matching_kind()
    {
        var activeShipType = new ClassificationChoice(true, "Active", "Ship", false);
        var activeGroup = new ClassificationChoice(true, "Active", null, false);
        Assert.Empty(FleetClassificationPolicy.ValidateClassification("Ship", activeGroup, activeShipType, 3));
        Assert.Empty(FleetClassificationPolicy.ValidateClassification("Ship", null, null, 3)); // clearing both
        Assert.Equal(["kind_mismatch"], FleetClassificationPolicy.ValidateClassification("Tug", null, activeShipType, 3)["vesselTypeId"]);
        Assert.Equal(["unknown_reference"], FleetClassificationPolicy.ValidateClassification("Ship", new(false, null, null, false), null, 3)["fleetGroupId"]);
        Assert.Equal(["unknown_reference"], FleetClassificationPolicy.ValidateClassification("Ship", null, new(false, null, null, false), 3)["vesselTypeId"]);
        Assert.Equal(["retired"], FleetClassificationPolicy.ValidateClassification("Ship", new(true, "Retired", null, false), null, 3)["fleetGroupId"]);
        Assert.Equal(["retired"], FleetClassificationPolicy.ValidateClassification("Ship", null, new(true, "Retired", "Ship", false), 3)["vesselTypeId"]);
        Assert.Equal(["required_version"], FleetClassificationPolicy.ValidateClassification("Ship", null, null, null)["expectedVersion"]);
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void A_retired_definition_the_vessel_already_carries_may_stay()
    {
        var keptRetiredGroup = new ClassificationChoice(true, "Retired", null, true);
        var newType = new ClassificationChoice(true, "Active", "Tug", false);
        Assert.Empty(FleetClassificationPolicy.ValidateClassification("Tug", keptRetiredGroup, newType, 9));
        // The kind rule holds even for a kept type: a ship never carries a tug type.
        Assert.Equal(["kind_mismatch"], FleetClassificationPolicy.ValidateClassification("Ship", null, newType with { Current = true }, 9)["vesselTypeId"]);
    }

    [Fact]
    [Trait("Requirement", "MD-02")]
    public void Registry_classification_filter_takes_an_id_or_none()
    {
        Assert.True(VesselRegistryPolicy.IsClassificationFilter(null, out var none) && none == null);
        Assert.True(VesselRegistryPolicy.IsClassificationFilter("none", out var unassigned) && unassigned == null);
        var id = Guid.NewGuid();
        Assert.True(VesselRegistryPolicy.IsClassificationFilter(id.ToString("D"), out var parsed) && parsed == id);
        Assert.False(VesselRegistryPolicy.IsClassificationFilter(Guid.Empty.ToString("D"), out _));
        Assert.False(VesselRegistryPolicy.IsClassificationFilter("NONE", out _));
        Assert.False(VesselRegistryPolicy.IsClassificationFilter("bulk", out _));
        Assert.Equal(["code", "name", "status", "vessels"], FleetClassificationPolicy.GroupSortKeys);
        Assert.Equal(["code", "name", "kind", "status", "vessels"], FleetClassificationPolicy.TypeSortKeys);
    }
}
