using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT4-FIELDS-SEVERITY-XLSX-20261207: B (tenant severity policy) and C (localized XLSX headers). FICTIONAL content only.
public sealed class SeverityPolicyAndReportLabelTests
{
    private static SeverityRule[] Complete(string low = SafetyEventSeverityPolicy.NotBlocking) =>
        [new("LOW", low), new("MEDIUM", SafetyEventSeverityPolicy.Review), new("HIGH", SafetyEventSeverityPolicy.Blocking), new("CRITICAL", SafetyEventSeverityPolicy.Blocking)];
    private static Dictionary<string, string[]> Errors(SeverityRule[]? rules) =>
        TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.SeverityPolicy, new("FICTIONAL", [], [], rules), SafetyEventSeverityPolicy.Code);

    [Fact]
    [Trait("Requirement", "UAT4-SEVERITY-POLICY")]
    public void A_severity_policy_is_a_tenant_definition_with_a_closed_code_and_shape()
    {
        Assert.Contains(TenantDefinitionPolicy.SeverityPolicy, TenantDefinitionPolicy.Kinds);
        Assert.True(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.SeverityPolicy, "SAFETY_EVENT"));
        Assert.False(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.SeverityPolicy, "MOC"));
        Assert.True(TenantDefinitionPolicy.SeverityPolicy.Length <= 16); // TenantDefinitions.Kind column
        Assert.Empty(Errors(Complete()));
        // An incomplete draft is storable; publication lists what is missing (POL-DEFAULT-01).
        Assert.Empty(Errors([new("HIGH", SafetyEventSeverityPolicy.Blocking)]));
        Assert.Equal(["severity:LOW", "severity:MEDIUM", "severity:CRITICAL"],
            TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.SeverityPolicy, new(null, [], [], [new("HIGH", SafetyEventSeverityPolicy.Blocking)])));
        Assert.Empty(TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.SeverityPolicy, new(null, [], [], Complete())));
        // UNASSESSED is not configurable, outcomes are closed, duplicates and a weaker outcome for a higher severity are refused.
        Assert.Equal(["unknown_code"], Errors([new("UNASSESSED", SafetyEventSeverityPolicy.NotBlocking)])["severities[0].severity"]);
        Assert.Equal(["unknown_code"], Errors([new("LOW", "IGNORE")])["severities[0].outcome"]);
        Assert.Equal(["duplicate_code"], Errors([new("LOW", SafetyEventSeverityPolicy.Review), new("LOW", SafetyEventSeverityPolicy.Blocking)])["severities"]);
        Assert.Equal(["not_monotonic"], Errors([new("HIGH", SafetyEventSeverityPolicy.NotBlocking), new("MEDIUM", SafetyEventSeverityPolicy.Review)])["severities"]);
        // Other kinds carry no severity rules; a severity policy carries no items or fields.
        Assert.Equal(["not_allowed"], TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.LookupList, new(null, [], [], Complete()))["severities"]);
        Assert.Equal(["not_allowed"], TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.SeverityPolicy, new(null, [new("A", "A", true, 1)], [], Complete()))["items"]);
    }

    [Theory]
    [Trait("Requirement", "UAT4-SEVERITY-POLICY")]
    [InlineData("LOW", null)]
    [InlineData("MEDIUM", "SEVERITY_POLICY_REVIEW")]
    [InlineData("HIGH", "SEVERITY_POLICY_BLOCKING")]
    [InlineData("UNASSESSED", "SEVERITY_UNASSESSED")]
    [InlineData(null, "SEVERITY_UNASSESSED")]
    public void The_published_policy_decides_the_blocker_reason(string? severity, string? reason)
    {
        var policy = SafetyEventSeverityPolicy.Map(Complete());
        Assert.NotNull(policy);
        Assert.Equal(reason, SafetyEventPolicy.BlockerReason(SafetyEventPolicy.Triaged, severity, policy));
        Assert.Equal("UNTRIAGED_EVENT", SafetyEventPolicy.BlockerReason(SafetyEventPolicy.Submitted, severity, policy));
        Assert.Null(SafetyEventPolicy.BlockerReason(SafetyEventPolicy.Closed, severity, policy));
    }

    [Fact]
    [Trait("Requirement", "UAT4-SEVERITY-POLICY")]
    public void No_or_incomplete_policy_never_defaults_to_low()
    {
        Assert.Null(SafetyEventSeverityPolicy.Map(null));
        Assert.Null(SafetyEventSeverityPolicy.Map([new("HIGH", SafetyEventSeverityPolicy.Blocking)]));
        foreach (var s in new[] { "LOW", "MEDIUM" }) Assert.Equal("SEVERITY_POLICY_UNCONFIGURED", SafetyEventPolicy.BlockerReason(SafetyEventPolicy.ActionTracking, s));
        foreach (var s in new[] { "HIGH", "CRITICAL" }) Assert.Equal("HIGH_SEVERITY_OPEN", SafetyEventPolicy.BlockerReason(SafetyEventPolicy.ActionTracking, s));
        Assert.True(SafetyEventPolicy.Blocking("SEVERITY_POLICY_BLOCKING"));
        Assert.False(SafetyEventPolicy.Blocking("SEVERITY_POLICY_REVIEW")); Assert.False(SafetyEventPolicy.Blocking("SEVERITY_POLICY_UNCONFIGURED"));
    }

    [Fact]
    [Trait("Requirement", "UAT4-XLSX-HEADERS")]
    public void Report_column_labels_follow_the_request_language()
    {
        Assert.Equal("Gemi kodu", ReportColumnLabels.Label("vesselCode", ReportColumnLabels.Language("tr", [])));
        Assert.Equal("Vessel code", ReportColumnLabels.Label("vesselCode", ReportColumnLabels.Language("de", [("tr", 1)])));
        Assert.Equal("tr", ReportColumnLabels.Language(null, [("en", 0.5), ("tr-TR", 0.9)]));
        Assert.Equal("en", ReportColumnLabels.Language(null, []));
        Assert.Equal("unknownColumn", ReportColumnLabels.Label("unknownColumn", "tr"));
        // Every column of every active standard report has a label.
        Assert.All(StandardReports.All.SelectMany(r => r.Columns).Distinct(), c => Assert.Contains(c, ReportColumnLabels.Known));
        // A header or value that a spreadsheet would evaluate is neutralised.
        Assert.Equal("'=SUM(A1)", ImportWorkbook.SafeCell("=SUM(A1)"));
        Assert.Equal("Gemi kodu", ImportWorkbook.SafeCell("Gemi kodu"));
        Assert.Null(ImportWorkbook.SafeCell(null));
    }

    // The server labels are the client's copy (frontend/src/i18n/messages/{en,tr}.json), so screen, CSV and XLSX show the same names.
    [Theory]
    [Trait("Requirement", "UAT4-XLSX-HEADERS")]
    [InlineData("en")]
    [InlineData("tr")]
    public void Report_column_labels_equal_the_client_copy(string language)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "Poseidon.slnx"))) root = root.Parent;
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, "frontend", "src", "i18n", "messages", language + ".json")));
        var copies = doc.RootElement.GetProperty("copies");
        foreach (var column in ReportColumnLabels.Known)
        {
            var expected = column == "count" ? copies.GetProperty("ConfigReports_tsx_copy").GetProperty("rowCount").GetString()
                : copies.GetProperty("Analytics_tsx_copy").GetProperty("col_" + column).GetString();
            Assert.Equal((column, expected), (column, ReportColumnLabels.Label(column, language)));
        }
    }
}
