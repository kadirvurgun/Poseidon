using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// MD-01 registry particulars: format and range rules only. Every value is optional; nothing unknown becomes 0 or a default.
public sealed class VesselRegistryParticularsPolicyTests
{
    private const int Year = 2026;

    private static VesselRegistryParticularsInput Input(string? imo = null, string? mmsi = null, string? callSign = null, decimal? gt = null, decimal? nt = null,
        decimal? dwt = null, int? buildYear = null, string? port = null, decimal? bollardPull = null, uint? version = 3) =>
        new(imo, mmsi, callSign, gt, nt, dwt, buildYear, port, bollardPull, version);

    [Theory]
    [Trait("Requirement", "MD-01")]
    [InlineData("9074729")] // 9*7+0*6+7*5+4*4+7*3+2*2 = 139 -> 9
    [InlineData("1000019")]
    [InlineData("1000021")]
    [InlineData("9176187")]
    [InlineData("0000000")]
    public void Imo_number_with_a_matching_check_digit_is_valid(string imo) => Assert.True(VesselRegistryParticularsPolicy.IsImoNumber(imo));

    [Theory]
    [Trait("Requirement", "MD-01")]
    [InlineData("9074728")]
    [InlineData("1000018")]
    [InlineData("907472")]
    [InlineData("90747290")]
    [InlineData("90747A9")]
    [InlineData("９０７４７２９")] // full-width digits are not ASCII digits
    [InlineData(null)]
    [InlineData("")]
    public void Imo_number_with_a_wrong_check_digit_or_shape_is_invalid(string? imo) => Assert.False(VesselRegistryParticularsPolicy.IsImoNumber(imo));

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Imo_number_errors_tell_shape_from_check_digit_and_the_printed_prefix_is_accepted()
    {
        Assert.Equal(["invalid_check_digit"], VesselRegistryParticularsPolicy.Validate(Input(imo: "9074728"), false, Year)["imoNumber"]);
        Assert.Equal(["seven_digits_required"], VesselRegistryParticularsPolicy.Validate(Input(imo: "12345"), false, Year)["imoNumber"]);
        Assert.Equal(["seven_digits_required"], VesselRegistryParticularsPolicy.Validate(Input(imo: "IMO 90747-29"), false, Year)["imoNumber"]);
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(imo: " IMO 9074729 "), false, Year));
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(imo: "imo9074729"), false, Year));
        Assert.Equal("9074729", VesselRegistryParticularsPolicy.Normalize(Input(imo: "IMO 9074729")).ImoNumber);
    }

    [Theory]
    [Trait("Requirement", "MD-01")]
    [InlineData("200000019", true)]
    [InlineData("271000000", true)]
    [InlineData("27100000", false)]
    [InlineData("2710000000", false)]
    [InlineData("27100000A", false)]
    [InlineData("271 00000", false)]
    public void Mmsi_is_exactly_nine_digits(string mmsi, bool valid)
    {
        Assert.Equal(valid, VesselRegistryParticularsPolicy.IsMmsi(mmsi));
        var errors = VesselRegistryParticularsPolicy.Validate(Input(mmsi: mmsi), false, Year);
        if (valid) Assert.Empty(errors); else Assert.Equal(["nine_digits_required"], errors["mmsi"]);
    }

    [Theory]
    [Trait("Requirement", "MD-01")]
    [InlineData("TCAB2", true)]
    [InlineData("fic 0001", true)] // normalized to FIC0001
    [InlineData("9HA", true)]
    [InlineData("A", false)]
    [InlineData("1234", false)] // no letter
    [InlineData("TC-AB2", false)]
    [InlineData("ABCDEFGHIJKLM", false)]
    public void Call_sign_is_upper_case_alphanumeric_after_normalization(string callSign, bool valid)
    {
        var errors = VesselRegistryParticularsPolicy.Validate(Input(callSign: callSign), false, Year);
        if (valid) Assert.Empty(errors); else Assert.Equal(["invalid_call_sign"], errors["callSign"]);
        if (valid) Assert.True(VesselRegistryParticularsPolicy.IsCallSign(VesselRegistryParticularsPolicy.Normalize(Input(callSign: callSign)).CallSign));
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Tonnages_are_positive_bounded_two_decimal_values_and_net_never_exceeds_gross()
    {
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(gt: 12000m, nt: 6400m, dwt: 17500.25m), false, Year));
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(gt: 0m), false, Year)["grossTonnage"]);
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(nt: -1m), false, Year)["netTonnage"]);
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(dwt: 1_000_000.01m), false, Year)["deadweight"]);
        Assert.Equal(["too_many_decimals"], VesselRegistryParticularsPolicy.Validate(Input(gt: 1.234m), false, Year)["grossTonnage"]);
        Assert.Equal(["exceeds_gross_tonnage"], VesselRegistryParticularsPolicy.Validate(Input(gt: 100m, nt: 100.01m), false, Year)["netTonnage"]);
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(gt: 100m, nt: 100m), false, Year));
        // Only one of the pair known: no cross check (an unknown gross tonnage is not assumed).
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(nt: 50000m), false, Year));
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Build_year_is_bounded_and_may_lie_a_few_years_ahead_for_a_newbuilding()
    {
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(buildYear: 1850), false, Year));
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(buildYear: Year + 5), false, Year));
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(buildYear: 1849), false, Year)["buildYear"]);
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(buildYear: Year + 6), false, Year)["buildYear"]);
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Bollard_pull_belongs_to_a_tug_only_and_is_bounded()
    {
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(bollardPull: 65.5m), true, Year));
        Assert.Equal(["tug_only"], VesselRegistryParticularsPolicy.Validate(Input(bollardPull: 65m), false, Year)["bollardPullTonnes"]);
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(bollardPull: 0m), true, Year)["bollardPullTonnes"]);
        Assert.Equal(["out_of_range"], VesselRegistryParticularsPolicy.Validate(Input(bollardPull: 1000.5m), true, Year)["bollardPullTonnes"]);
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void Port_of_registry_is_trimmed_bounded_and_whitespace_clears_it()
    {
        Assert.Equal("Valletta", VesselRegistryParticularsPolicy.Normalize(Input(port: "  Valletta ")).PortOfRegistry);
        Assert.Null(VesselRegistryParticularsPolicy.Normalize(Input(port: "   ")).PortOfRegistry);
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(port: new string('p', 100)), false, Year));
        Assert.Equal(["invalid_length_or_control"], VesselRegistryParticularsPolicy.Validate(Input(port: new string('p', 101)), false, Year)["portOfRegistry"]);
        Assert.Equal(["invalid_length_or_control"], VesselRegistryParticularsPolicy.Validate(Input(port: "line\nbreak"), false, Year)["portOfRegistry"]);
    }

    [Fact]
    [Trait("Requirement", "MD-01")]
    public void An_empty_record_is_a_valid_incomplete_draft_and_stays_unknown_not_zero()
    {
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(), false, Year));
        Assert.Empty(VesselRegistryParticularsPolicy.Validate(Input(imo: " ", mmsi: "", callSign: "  ", port: " "), true, Year));
        var normalized = VesselRegistryParticularsPolicy.Normalize(Input(imo: " ", mmsi: "", callSign: "  ", port: " "));
        Assert.Equal(Input(), normalized);
        Assert.Equal(["required_version"], VesselRegistryParticularsPolicy.Validate(Input(version: null), false, Year)["expectedVersion"]);
        Assert.Equal(["required_version"], VesselRegistryParticularsPolicy.Validate(Input(version: 0), false, Year)["expectedVersion"]);
    }

    // QA 13.12.2026: a pasted trailing newline/tab is trimmed (whitespace clears the port); an inner control character is refused.
    [Theory]
    [InlineData("Valletta\n", true)]
    [InlineData("\t\n", true)]
    [InlineData("Val\nletta", false)]
    public void Port_of_registry_control_characters_are_checked_after_trimming(string port, bool valid) =>
        Assert.Equal(valid, !VesselRegistryParticularsPolicy.Validate(Input(port: port), false, Year).ContainsKey("portOfRegistry"));

    [Fact]
    public void A_non_ascii_call_sign_is_refused_not_folded() =>
        Assert.Equal(["invalid_call_sign"], VesselRegistryParticularsPolicy.Validate(Input(callSign: "aß1"), false, Year)["callSign"]);
}
