using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

public sealed class TechnicalDetailsTests
{
    private static string Pin(string source = "equipment") => new DailyReferencePin(source, Guid.NewGuid(), 2).Token;
    private static readonly MaintenanceJobDetails Complete = new("SERVICE", "PREVENTIVE", "HYBRID", 6, "MONTH", "2000", "HOUR", 90, false, true, false);

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public void A_job_draft_may_be_empty_and_publication_names_every_open_answer()
    {
        Assert.True(MaintenanceJobDetails.Valid(new()));
        Assert.Equal(["job_type", "maintenance_strategy", "trigger_type", "estimated_duration", "permit_required", "risk_assessment_required", "critical_job"], MaintenanceJobDetails.Missing(new()));
        Assert.Empty(MaintenanceJobDetails.Missing(Complete));
        // A hybrid trigger needs both intervals; a condition trigger needs none.
        Assert.Equal(["calendar_interval", "meter_interval"], MaintenanceJobDetails.Missing(Complete with { CalendarUnit = null, MeterInterval = null }));
        Assert.Empty(MaintenanceJobDetails.Missing(Complete with { TriggerType = "CONDITION", CalendarInterval = null, CalendarUnit = null, MeterInterval = null, MeterUnit = null }));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public void A_job_accepts_the_closed_lists_and_exact_pins_only()
    {
        Assert.True(MaintenanceJobDetails.Valid(Complete with { EquipmentScope = [Pin(), Pin()], RequiredTools = ["FICTIONAL wrench"], ChecklistRef = Pin("evidence") })); var same = Pin();
        foreach (var bad in new[] { Complete with { JobType = "OVERHAUL" }, Complete with { TriggerType = "Calendar" }, Complete with { CalendarInterval = 0 }, Complete with { CalendarInterval = 1201 }, Complete with { MeterInterval = "0" },
            Complete with { MeterInterval = "12.50" }, Complete with { MeterUnit = "MILE" }, Complete with { EstimatedMinutes = 0 }, Complete with { EquipmentScope = [Guid.NewGuid().ToString("D")] }, Complete with { EquipmentScope = [same, same] }, Complete with { RequiredTools = [" "] } })
            Assert.False(MaintenanceJobDetails.Valid(bad));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<MaintenanceJobDetails>("{\"approved\":true}", JsonSerializerOptions.Web));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public void Equipment_facts_are_optional_and_closed()
    {
        Assert.True(AssetDetails.Valid(null)); Assert.True(AssetDetails.Valid(new())); Assert.True(AssetDetails.Valid(new("ACTIVE", "FIC-1", ["SAFETY", "COST"], "FULL", "CONDITION", new(2030, 1, 1), "FIC-GROUP", Pin("evidence"))));
        foreach (var bad in new AssetDetails[] { new(Status: "READY"), new(FailureConsequences: []), new(FailureConsequences: ["SAFETY", "SAFETY"]), new(Redundancy: "YES"), new(ManualRef: "manual.pdf"), new(PartNumber: new('x', 121)) }) Assert.False(AssetDetails.Valid(bad));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public void Work_order_links_are_pins_and_codes_come_from_the_source_lists()
    {
        var fields = new Dictionary<string, WorkOrderFact> { ["equipment_id"] = new("Known", Pin()), ["assigned_to"] = new("Known", Pin("crew-assignment")), ["work_order_type"] = new("Known", "CORRECTIVE"), ["priority"] = new("Known", "P1"), ["criticality"] = new("Known", "IMPORTANT") };
        Assert.True(WorkOrderPolicy.TryNormalize(fields, out var known, out _)); Assert.Equal("P1", known["priority"].Value);
        Assert.DoesNotContain(WorkOrderPolicy.Blockers(known), b => b is "REQUIRED_EQUIPMENT_ID" or "SOURCE_UNAVAILABLE_EQUIPMENT_ID" or "SOURCE_UNAVAILABLE_ASSIGNED_TO");
        // The persons who did and verified the work come from the execution record, never from a form.
        Assert.False(WorkOrderPolicy.TryNormalize(new Dictionary<string, WorkOrderFact> { ["executed_by"] = new("Known", Pin("crew-assignment")) }, out _, out _));
    }

    [Fact]
    [Trait("Requirement", "FIELDS-WORK")]
    public void Spare_catalogue_facts_keep_the_order_of_limits_and_old_rows_stay_readable()
    {
        var old = JsonSerializer.Deserialize<CriticalSpareContent>("{\"definition\":{\"partNumber\":\"FIC\",\"name\":\"Seal\",\"unit\":\"pcs\",\"criticality\":\"UNKNOWN\",\"minQuantity\":\"2\",\"maxQuantity\":\"8\"},\"count\":{\"quantity\":\"1\",\"countedAt\":\"2026-01-01T00:00:00+00:00\"}}", JsonSerializerOptions.Web)!;
        var d = old.Definition; Assert.True(CriticalSparePolicy.ValidDefinition(d)); Assert.Null(d.Manufacturer); var stock = CriticalSparePolicy.Project(old, []); Assert.Equal("1", stock.Shortage); Assert.Null(stock.Variance);
        Assert.True(CriticalSparePolicy.ValidDefinition(d with { ReorderPoint = "3", HazardState = "UNASSESSED", ShelfLifeDays = 0, Manufacturer = "FICTIONAL Maker", Compatibility = [Guid.NewGuid()], Status = "ACTIVE" }));
        foreach (var bad in new[] { d with { ReorderPoint = "1" }, d with { ReorderPoint = "9" }, d with { HazardState = "NO" }, d with { ShelfLifeDays = 36501 }, d with { Compatibility = [Guid.Empty] }, d with { PreferredSupplier = "FICTIONAL supplier" }, d with { Status = "READY" } })
            Assert.False(CriticalSparePolicy.ValidDefinition(bad));
        // A new count is compared with the stock that was expected before it; an unchanged count keeps its variance.
        var at = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero); var counted = CriticalSparePolicy.Counted(new("3", at, "FIC-LOT", new(2027, 1, 1), "99"), old, [])!; Assert.Equal("1", counted.Expected);
        Assert.Equal("2", CriticalSparePolicy.Project(new(d, counted), []).Variance); Assert.Equal("1", CriticalSparePolicy.Counted(counted with { Expected = null }, new(d, counted), [])!.Expected);
        Assert.Null(CriticalSparePolicy.Counted(new("3", at, Expected: "99"), null, [])!.Expected);
    }
}
