using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// PO UAT 05.12.2026 U-14: validation refusals name the field and say what is wrong. The per-field rules must agree with
// the boolean/one-code rules the endpoints used before (no accepted input becomes refused or the other way round).
public sealed class FieldValidationErrorTests
{
    private static readonly Guid PointId = Guid.Parse("40000000-0000-0000-0000-000000000004");
    private static MeasurementPointDefinition Temp => new("ME-EXH-T1", PmsMeasurementPolicy.Temperature, "CEL", PmsMeasurementPolicy.Manual, 1, "-50", "700", null);
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static CriticalSpareDefinition Spare(string? min = "4", string? max = "8") => new("FICTIONAL-MAN-90910", "FICTIONAL injector nozzle", "pcs", "CRITICAL_DECLARED", null, min, max);

    [Fact]
    public void Measurement_lower_limit_above_upper_limit_marks_both_range_fields_with_a_range_code()
    {
        var errors = PmsMeasurementPolicy.DefinitionErrors(Temp with { RangeMin = "600", RangeMax = "200" }, PointId);
        Assert.Equal(["rangeMax", "rangeMin"], errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["range_min_not_below_max"], errors["rangeMax"]);
        Assert.Equal("measurement_definition_invalid", PmsMeasurementPolicy.ValidateDefinition(Temp with { RangeMin = "600", RangeMax = "200" }, PointId));
    }

    [Fact]
    public void Measurement_definition_errors_name_the_field()
    {
        Assert.Empty(PmsMeasurementPolicy.DefinitionErrors(Temp, PointId));
        Assert.Equal(["unit_not_valid_for_kind"], PmsMeasurementPolicy.DefinitionErrors(Temp with { Unit = "BAR" }, PointId)["unit"]);
        Assert.Equal(["unknown_code"], PmsMeasurementPolicy.DefinitionErrors(Temp with { Kind = "FLOW" }, PointId)["kind"]);
        Assert.Equal(["out_of_range"], PmsMeasurementPolicy.DefinitionErrors(Temp with { Precision = 7 }, PointId)["precision"]);
        Assert.Equal(["invalid_number_or_precision"], PmsMeasurementPolicy.DefinitionErrors(Temp with { RangeMin = "1e3" }, PointId)["rangeMin"]);
        var hours = new MeasurementPointDefinition("ME-RH", PmsMeasurementPolicy.RunningHours, "HOUR", PmsMeasurementPolicy.Manual, 1, "-1", null, null);
        Assert.Equal(["negative_not_allowed"], PmsMeasurementPolicy.DefinitionErrors(hours, PointId)["rangeMin"]);
        Assert.Equal(["invalid_parent"], PmsMeasurementPolicy.DefinitionErrors(Temp with { ParentPointId = Guid.NewGuid() }, PointId)["parentPointId"]);
    }

    [Fact]
    public void Critical_spare_negative_count_and_inverted_limits_are_field_errors()
    {
        Assert.Empty(CriticalSparePolicy.FieldErrors(Spare(), new("2", Now.AddHours(-1)), Now));
        Assert.Equal(["negative_not_allowed"], CriticalSparePolicy.FieldErrors(Spare(), new("-3", Now.AddHours(-1)), Now)["count.quantity"]);
        Assert.Equal(["below_minimum"], CriticalSparePolicy.FieldErrors(Spare("600", "200"), null, Now)["definition.maxQuantity"]);
        Assert.Equal(["negative_not_allowed"], CriticalSparePolicy.FieldErrors(Spare("-1", "8"), null, Now)["definition.minQuantity"]);
        Assert.Equal(["in_future"], CriticalSparePolicy.FieldErrors(Spare(), new("2", Now.AddHours(1)), Now)["count.countedAt"]);
        Assert.Equal(["required_text"], CriticalSparePolicy.FieldErrors(Spare() with { PartNumber = " " }, null, Now)["definition.partNumber"]);
        // Agreement with the boolean rules the endpoint still enforces.
        Assert.False(CriticalSparePolicy.ValidDefinition(Spare("600", "200")));
        Assert.False(CriticalSparePolicy.ValidCount(new("-3", Now.AddHours(-1)), Now));
    }

    [Fact]
    public void Tug_request_end_before_start_marks_the_end_field()
    {
        var start = new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero);
        var errors = TugRequestPolicy.FieldErrors(new(RequestedStart: start, RequestedEnd: start.AddHours(-2)));
        Assert.Equal(["end_before_start"], errors["inputs.requestedEnd"]);
        Assert.Empty(TugRequestPolicy.FieldErrors(new(AssistedVessel: "FICTIONAL", AssistedVesselImo: "9876543", RequiredBollardPull: "45", RequiredTugCount: 2,
            RequestedStart: start, RequestedEnd: start.AddHours(2))));
        Assert.Equal(["out_of_range"], TugRequestPolicy.FieldErrors(new(RequiredTugCount: 0))["inputs.requiredTugCount"]);
        Assert.Equal(["unknown_code"], TugRequestPolicy.FieldErrors(new(JobType: "NOT_A_TYPE"))["inputs.jobType"]);
    }
}
