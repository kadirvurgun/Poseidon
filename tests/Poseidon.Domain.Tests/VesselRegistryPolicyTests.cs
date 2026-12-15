using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-01 vessel registry: status change validation and particulars read without inference.
public sealed class VesselRegistryPolicyTests
{
    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Retiring_requires_a_reason_and_reactivation_does_not()
    {
        Assert.Equal(["reason_required"], VesselRegistryPolicy.ValidateStatusChange("Retired", null, 3)["reason"]);
        Assert.Equal(["reason_required"], VesselRegistryPolicy.ValidateStatusChange("Retired", "  ", 3)["reason"]);
        Assert.Empty(VesselRegistryPolicy.ValidateStatusChange("Retired", "Sold to a FICTIONAL buyer", 3));
        Assert.Empty(VesselRegistryPolicy.ValidateStatusChange("Active", null, 3));
        Assert.Empty(VesselRegistryPolicy.ValidateStatusChange("Active", "Back in service", 3));
    }

    [Theory]
    [Trait("Requirement", "MD-01")]
    [InlineData(null, "status", "required")]
    [InlineData("", "status", "required")]
    [InlineData("Deleted", "status", "unknown_status")]
    [InlineData("active", "status", "unknown_status")]
    [InlineData("NotApplicable", "status", "unknown_status")]
    public void Status_is_a_closed_exact_value(string? status, string field, string code) =>
        Assert.Equal([code], VesselRegistryPolicy.ValidateStatusChange(status, "reason", 1)[field]);

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Version_is_required_and_reason_is_bounded_without_control_characters()
    {
        Assert.Equal(["required_version"], VesselRegistryPolicy.ValidateStatusChange("Active", null, null)["expectedVersion"]);
        Assert.Equal(["required_version"], VesselRegistryPolicy.ValidateStatusChange("Active", null, 0)["expectedVersion"]);
        Assert.Empty(VesselRegistryPolicy.ValidateStatusChange("Retired", new string('r', 500), 1));
        Assert.Equal(["invalid_length_or_control"], VesselRegistryPolicy.ValidateStatusChange("Retired", new string('r', 501), 1)["reason"]);
        Assert.Equal(["invalid_length_or_control"], VesselRegistryPolicy.ValidateStatusChange("Retired", "line\nbreak", 1)["reason"]);
        Assert.Equal("trimmed", VesselRegistryPolicy.NormalizeReason("  trimmed "));
        Assert.Null(VesselRegistryPolicy.NormalizeReason(" "));
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Only_an_active_vessel_accepts_new_operational_records()
    {
        // B1: a retired vessel keeps its history but takes no new record; anything unknown fails closed.
        Assert.True(VesselRegistryPolicy.AcceptsNewRecords(VesselRegistryPolicy.Active));
        Assert.False(VesselRegistryPolicy.AcceptsNewRecords(VesselRegistryPolicy.Retired));
        Assert.False(VesselRegistryPolicy.AcceptsNewRecords(null));
        Assert.False(VesselRegistryPolicy.AcceptsNewRecords("active"));
        Assert.Equal("vessel_retired", VesselRegistryPolicy.RetiredRefusal);
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Search_and_sort_keys_are_bounded()
    {
        Assert.True(VesselRegistryPolicy.IsSearch(null));
        Assert.True(VesselRegistryPolicy.IsSearch(new string('q', 100)));
        Assert.False(VesselRegistryPolicy.IsSearch(new string('q', 101)));
        Assert.False(VesselRegistryPolicy.IsSearch("a\tb"));
        Assert.Equal(["code", "name", "kind", "company", "status", "imo", "flag", "shipType", "gt", "fleetGroup", "vesselType",
            "imoNumber", "mmsi", "callSign"], VesselRegistryPolicy.SortKeys);
        Assert.True(VesselRegistryPolicy.IsParticularSort("gt"));
        Assert.False(VesselRegistryPolicy.IsParticularSort("code"));
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Only_known_particulars_are_shown_and_unknown_never_becomes_a_value()
    {
        Assert.Equal(VesselParticulars.None, VesselRegistryPolicy.Particulars(null));
        Assert.Equal(VesselParticulars.None, VesselRegistryPolicy.Particulars(new RegulatoryDraftContent()));
        var content = new RegulatoryDraftContent
        {
            Imo = new("Known", "9000001"), Flag = new("Unknown"), ShipType = new("Known", "FICTIONAL tanker"),
            ClassSociety = new("Missing"), Gt = new("Known", "1234.50")
        };
        var particulars = VesselRegistryPolicy.Particulars(content);
        Assert.Equal(new VesselParticulars("9000001", null, "FICTIONAL tanker", null, 1234.50m), particulars);
        Assert.Null(VesselRegistryPolicy.Particulars(content with { Gt = new("Unknown") }).GrossTonnage);
        Assert.Null(VesselRegistryPolicy.Particulars(content with { Gt = new("Known", "not-a-number") }).GrossTonnage);
    }

    // QA B5: Turkish dotted/dotless i match in both directions; the fold is culture-independent.
    [Theory]
    [InlineData("İstanbul Römorkör", "istanbul")]
    [InlineData("ISTANBUL", "İstanbul")]
    [InlineData("Kızıl Irmak", "kizil")]
    [InlineData("Sentetik Ege", "ege")]
    public void Search_fold_matches_Turkish_case_forms(string text, string search) =>
        Assert.True(VesselRegistryPolicy.SearchMatches(text, VesselRegistryPolicy.SearchFold(search)));

    [Fact]
    public void Search_fold_does_not_widen_unrelated_text()
    {
        Assert.False(VesselRegistryPolicy.SearchMatches("Sentetik Ege", VesselRegistryPolicy.SearchFold("izmir")));
        Assert.False(VesselRegistryPolicy.SearchMatches(null, VesselRegistryPolicy.SearchFold("a")));
    }
}
