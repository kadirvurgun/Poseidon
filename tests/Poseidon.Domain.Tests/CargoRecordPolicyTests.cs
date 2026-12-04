using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

[Trait("Requirement", "SCREENS-CARGO")]
public sealed class CargoRecordPolicyTests
{
    private static CargoContent Content(string form = CargoCasePolicy.Unknown) => new("FICTIONAL-1", "FICTIONAL cargo", form, "FICTIONAL shipper", null,
        new(null, null, null, [], CargoCasePolicy.Unknown, CargoCasePolicy.Unknown, null, null, null, null, null, null, [], [], [], []), new(null, null, []));

    [Fact]
    public void State_follows_the_allowed_steps_only()
    {
        Assert.Equal("SUBMITTED", CargoCasePolicy.Next("DRAFT", "SUBMIT")); Assert.Equal("DRAFT", CargoCasePolicy.Next("SUBMITTED", "CORRECT"));
        Assert.Equal("CLOSED", CargoCasePolicy.Next("SUBMITTED", "CLOSE")); Assert.Equal("SUBMITTED", CargoCasePolicy.Next("CLOSED", "REOPEN"));
        Assert.Equal("RETRACTED", CargoCasePolicy.Next("RETRACTION_REQUESTED", "ACCEPT_RETRACTION", "DRAFT"));
        Assert.Equal("DRAFT", CargoCasePolicy.Next("RETRACTION_REQUESTED", "REJECT_RETRACTION", "DRAFT")); Assert.Null(CargoCasePolicy.Next("RETRACTION_REQUESTED", "REJECT_RETRACTION"));
        Assert.Null(CargoCasePolicy.Next("DRAFT", "CLOSE")); Assert.Null(CargoCasePolicy.Next("CLOSED", "CORRECT"));
        Assert.All(CargoCasePolicy.RevisionActions, a => Assert.Null(CargoCasePolicy.Next("RETRACTED", a, "SUBMITTED")));
    }

    // The check digit of the published ISO 6346 example, not a real unit of a customer.
    [Theory]
    [InlineData("CSQU3054383", true)]
    [InlineData("CSQU3054384", false)]
    [InlineData("csqu3054383", false)]
    [InlineData("CSQX3054383", false)]
    [InlineData("CSQU305438", false)]
    [InlineData("CSQU3054383\n", false)]
    public void Container_number_needs_the_right_check_digit(string value, bool valid) => Assert.Equal(valid, CargoCasePolicy.ContainerNumber(value));

    [Theory]
    [InlineData("0", false, true)]
    [InlineData("12.500000", false, true)]
    [InlineData("-18.5", true, true)]
    [InlineData("-18.5", false, false)]
    [InlineData("1,5", true, false)]
    [InlineData("012", true, false)]
    [InlineData("1e3", true, false)]
    [InlineData("", true, false)]
    [InlineData(null, false, true)]
    public void Numbers_are_kept_as_decimal_text(string? value, bool signed, bool valid) => Assert.Equal(valid, CargoCasePolicy.IsDecimal(value, signed));

    [Theory]
    [InlineData("0001", true)]
    [InlineData("UN0001", false)]
    [InlineData("001", false)]
    [InlineData(null, true)]
    public void Un_number_is_checked_for_its_shape_only(string? value, bool valid) => Assert.Equal(valid, CargoCasePolicy.UnShape(value));

    [Fact]
    public void Gaps_stay_visible_and_follow_the_rights_of_the_reader()
    {
        var packaged = CargoCasePolicy.Missing(Content(CargoCasePolicy.Packaged), true, true);
        Assert.Contains("unNumber", packaged); Assert.Contains("marinePollutant", packaged); Assert.Contains("DOCUMENT_PACKING_CERTIFICATE", packaged); Assert.Contains("units", packaged); Assert.DoesNotContain("bulkSchedule", packaged);
        Assert.Contains("DOCUMENT_TML_SOURCE", CargoCasePolicy.Missing(Content(CargoCasePolicy.SolidBulk), true, true));
        Assert.Equal(["form", "declaredAt"], CargoCasePolicy.Missing(Content(), false, false));
        // A declaration is not a packing certificate: one paper never fills the place of another.
        var paper = Content(CargoCasePolicy.Packaged); paper = paper with { Details = paper.Details with { Documents = [new("DECLARATION", "FICTIONAL-DGD", null, null, null, null, null, null, null, null, null, null)] } };
        var missing = CargoCasePolicy.Missing(paper, true, true); Assert.DoesNotContain("DOCUMENT_DECLARATION", missing); Assert.Contains("DOCUMENT_PACKING_CERTIFICATE", missing);
    }

    [Fact]
    public void Result_is_never_ready()
    {
        foreach (var state in CargoCasePolicy.States) foreach (var gaps in new[] { true, false }) foreach (var classification in new[] { null, "VERIFIED", "REJECTED", "INCONCLUSIVE" }) foreach (var failed in new[] { true, false }) {
            var (result, reasons) = CargoReadinessPolicy.Assess(state, gaps, classification, failed);
            Assert.Equal(state != "DRAFT" && (failed || classification == "REJECTED") ? "NOT_READY" : "UNKNOWN", result); Assert.Contains("CARGO_RULE_SET_MISSING", reasons);
        }
        Assert.DoesNotContain("VERIFIED", CargoClassificationPolicy.Storable); Assert.DoesNotContain("PASS", CargoObservationPolicy.Storable); Assert.DoesNotContain("NOT_APPLICABLE", CargoObservationPolicy.Storable);
    }

    [Fact]
    public void Failed_check_counts_until_its_correction_was_reviewed()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        CargoReadinessPolicy.Observation failed = new(a, null, 1, "FAIL"), correction = new(b, a, 1, null);
        Assert.True(CargoReadinessPolicy.Failed([failed], 1)); Assert.True(CargoReadinessPolicy.Failed([failed, correction], 1));
        Assert.False(CargoReadinessPolicy.Failed([failed, correction with { Review = "UNKNOWN" }], 1)); Assert.True(CargoReadinessPolicy.Failed([failed, correction with { Review = "FAIL" }], 1));
        Assert.False(CargoReadinessPolicy.Failed([failed], 2)); Assert.False(CargoReadinessPolicy.Failed([failed with { Review = null }], 1));
    }

    [Fact]
    public void Only_three_checks_have_a_reported_outcome()
    {
        Assert.Equal(["UNKNOWN", "ATTENTION", "INCORRECT", "CORRECT"], CargoObservationPolicy.Outcomes("MARKING"));
        Assert.All(CargoObservationPolicy.Kinds.Except(["SEGREGATION", "MARKING", "COMPATIBILITY"]), k => Assert.Equal(["UNKNOWN"], CargoObservationPolicy.Outcomes(k)));
    }
}
