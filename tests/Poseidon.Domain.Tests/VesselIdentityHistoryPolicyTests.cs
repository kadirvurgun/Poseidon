using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// RAD-006 declared vessel identity history: closed attributes, normalization, effective-date range, correction reason and the
// current-value projection (latest effective, not superseded). Synthetic FICTIONAL values only.
public sealed class VesselIdentityHistoryPolicyTests
{
    private static readonly DateOnly Today = new(2026, 12, 13);
    private static VesselIdentityEntryInput Input(string? attribute = VesselIdentityHistoryPolicy.Name, string? value = "KURGUSAL Yıldız",
        DateOnly? from = null, string? source = null, string? note = null, Guid? supersedes = null) =>
        new(attribute, value, from ?? new DateOnly(2020, 5, 1), source, note, supersedes);

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public void A_complete_entry_is_valid_and_every_attribute_is_closed()
    {
        Assert.Empty(VesselIdentityHistoryPolicy.Validate(Input(), Today));
        Assert.Equal(["Name", "Flag", "RegisteredOwner", "Operator", "Mmsi", "CallSign"], VesselIdentityHistoryPolicy.Attributes);
        Assert.Equal(["unknown_attribute"], VesselIdentityHistoryPolicy.Validate(Input(attribute: "ImoNumber"), Today)["attribute"]);
        Assert.Equal(["unknown_attribute"], VesselIdentityHistoryPolicy.Validate(Input(attribute: "name"), Today)["attribute"]);
        Assert.Equal(["unknown_attribute"], VesselIdentityHistoryPolicy.Validate(Input(attribute: null), Today)["attribute"]);
    }

    [Theory]
    [Trait("Requirement", "RAD-006")]
    [InlineData("Flag", "tr", null)]
    [InlineData("Flag", "TUR", "iso_country_code_required")]
    [InlineData("Flag", "T1", "iso_country_code_required")]
    [InlineData("Mmsi", "200000019", null)]
    [InlineData("Mmsi", "20000001", "nine_digits_required")]
    [InlineData("CallSign", "fic 0001", null)]
    [InlineData("CallSign", "0001", "invalid_call_sign")]
    [InlineData("RegisteredOwner", "   ", "required")]
    [InlineData("Operator", "KURGUSAL\u0007Denizcilik", "invalid_length_or_control")]
    public void Values_are_checked_for_their_attribute(string attribute, string value, string? error)
    {
        var errors = VesselIdentityHistoryPolicy.Validate(Input(attribute, value), Today);
        if (error == null) Assert.False(errors.ContainsKey("value"));
        else Assert.Equal([error], errors["value"]);
    }

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public void Values_are_normalized_without_inventing_anything()
    {
        Assert.Equal("TR", VesselIdentityHistoryPolicy.NormalizeValue("Flag", " tr "));
        Assert.Equal("FIC0001", VesselIdentityHistoryPolicy.NormalizeValue("CallSign", "fic 0001"));
        Assert.Equal("KURGUSAL Armatörlük A.Ş.", VesselIdentityHistoryPolicy.NormalizeValue("RegisteredOwner", "  KURGUSAL Armatörlük A.Ş. "));
        Assert.Null(VesselIdentityHistoryPolicy.NormalizeValue("Name", " "));
        Assert.Equal(["invalid_length_or_control"], VesselIdentityHistoryPolicy.Validate(Input(value: new string('x', 201)), Today)["value"]);
    }

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public void The_effective_date_is_required_and_never_in_the_future()
    {
        Assert.Equal(["required"], VesselIdentityHistoryPolicy.Validate(new VesselIdentityEntryInput("Name", "KURGUSAL", null, null, null, null), Today)["effectiveFrom"]);
        Assert.Equal(["out_of_range"], VesselIdentityHistoryPolicy.Validate(Input(from: Today.AddDays(1)), Today)["effectiveFrom"]);
        Assert.Equal(["out_of_range"], VesselIdentityHistoryPolicy.Validate(Input(from: new DateOnly(1849, 12, 31)), Today)["effectiveFrom"]);
        Assert.Empty(VesselIdentityHistoryPolicy.Validate(Input(from: Today), Today));
    }

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public void A_correction_needs_a_reason_and_text_limits_hold()
    {
        Assert.Equal(["correction_reason_required"], VesselIdentityHistoryPolicy.Validate(Input(supersedes: Guid.NewGuid()), Today)["note"]);
        Assert.Equal(["correction_reason_required"], VesselIdentityHistoryPolicy.Validate(Input(note: "  ", supersedes: Guid.NewGuid()), Today)["note"]);
        Assert.Empty(VesselIdentityHistoryPolicy.Validate(Input(note: "Yazım hatası düzeltildi", supersedes: Guid.NewGuid()), Today));
        Assert.Empty(VesselIdentityHistoryPolicy.Validate(Input(note: "satır 1\nsatır 2"), Today));
        Assert.Equal(["invalid_length_or_control"], VesselIdentityHistoryPolicy.Validate(Input(source: new string('s', 301)), Today)["sourceReference"]);
        Assert.Equal(["invalid_length_or_control"], VesselIdentityHistoryPolicy.Validate(Input(note: new string('n', 1001)), Today)["note"]);
    }

    [Fact]
    [Trait("Requirement", "RAD-006")]
    public void The_current_value_is_the_latest_effective_entry_that_no_correction_supersedes()
    {
        var at = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var oldName = new VesselIdentityEntryView(Guid.NewGuid(), "Name", "KURGUSAL A", new DateOnly(2010, 1, 1), at, null);
        var newName = new VesselIdentityEntryView(Guid.NewGuid(), "Name", "KURGUSAL B", new DateOnly(2018, 6, 1), at, null);
        var flag = new VesselIdentityEntryView(Guid.NewGuid(), "Flag", "PA", new DateOnly(2015, 1, 1), at, null);
        var current = VesselIdentityHistoryPolicy.Current([oldName, newName, flag]);
        Assert.Equal(newName.Id, current["Name"].Id); Assert.Equal(flag.Id, current["Flag"].Id);
        Assert.False(current.ContainsKey("Operator"));
        // A correction of the newest name (wrong spelling) supersedes it; the corrected entry becomes current, the old one stays listed.
        var corrected = new VesselIdentityEntryView(Guid.NewGuid(), "Name", "KURGUSAL B2", new DateOnly(2018, 6, 1), at.AddHours(1), newName.Id);
        Assert.Equal(corrected.Id, VesselIdentityHistoryPolicy.Current([oldName, newName, flag, corrected])["Name"].Id);
        // A correction that moves the date back below an older entry leaves the older entry current: effective order wins.
        var backdated = corrected with { Id = Guid.NewGuid(), EffectiveFrom = new DateOnly(2009, 1, 1) };
        Assert.Equal(oldName.Id, VesselIdentityHistoryPolicy.Current([oldName, newName, backdated])["Name"].Id);
        // Same effective date: the later recorded entry is current.
        var sameDay = new VesselIdentityEntryView(Guid.NewGuid(), "Flag", "MT", new DateOnly(2015, 1, 1), at.AddMinutes(5), null);
        Assert.Equal(sameDay.Id, VesselIdentityHistoryPolicy.Current([flag, sameDay])["Flag"].Id);
    }
}
