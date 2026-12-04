using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-REPORTS: 55.01 paragraph:990 (formula injection), 997 (row bound) and 1184-1185 (standard report set).
public sealed class StandardReportsTests
{
    [Theory]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData("+90", "\"'+90\"")]
    [InlineData("-5", "\"'-5\"")]
    [InlineData("@cmd", "\"'@cmd\"")]
    [InlineData("\tx", "\"'\tx\"")]
    [InlineData("a \"b\", c", "\"a \"\"b\"\", c\"")]
    [InlineData("", "\"\"")]
    [InlineData(null, "\"UNKNOWN\"")]
    public void Csv_cells_are_quoted_neutralised_and_unknown_is_explicit(string? value, string expected) => Assert.Equal(expected, StandardReports.CsvCell(value));

    [Fact]
    public void Csv_has_one_header_and_one_line_per_row() =>
        Assert.Equal("\"a\",\"b\"\r\n\"1\",\"UNKNOWN\"\r\n", StandardReports.Csv(["a", "b"], [new string?[] { "1", null }]));

    [Fact]
    public void Library_holds_the_ten_source_templates_and_inactive_ones_expose_no_columns()
    {
        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"STD-{i:00}"), StandardReports.All.Select(r => r.Id));
        Assert.Equal(["STD-01", "STD-02", "STD-05"], StandardReports.All.Where(r => r.DatasetState == StandardReports.Active).Select(r => r.Id));
        Assert.All(StandardReports.All, r => {
            Assert.Contains("directory.read", r.RequiredPermissions);
            Assert.Equal(r.DatasetState == StandardReports.Active, r.Columns.Length > 0);
            Assert.True(r.PeriodField == null ? !r.Filters.Contains("from") : r.Columns.Contains(r.PeriodField));
        });
        Assert.False(StandardReports.Permits(StandardReports.Find("STD-02")!, ["directory.read"]));
        Assert.Null(StandardReports.Find("std-02"));
        // 55.01: no person comparison in the open action report.
        Assert.DoesNotContain(StandardReports.Find("STD-05")!.Columns, c => c.Contains("owner", StringComparison.OrdinalIgnoreCase) || c.Contains("person", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Operational_metrics_are_registered_counts_without_small_group_rules_or_targets()
    {
        Assert.Equal(8, MetricRegistry.Operational.Distinct(StringComparer.Ordinal).Count());
        Assert.All(MetricRegistry.Operational, id => {
            var d = MetricRegistry.Find(id)!;
            Assert.Equal(("COUNT", 1), (d.Aggregation, d.MinCohort));
            Assert.False(MetricRegistry.Permits(d, ["directory.read"]));
            Assert.Contains(MetricRegistry.ScopeVessel, d.Scopes);
            var missing = MetricScalarPolicy.Evaluate(d, new(1, 0, null, 0, NotCollectedSources: 1));
            Assert.Equal((MetricStates.Unknown, (long?)null), (missing.State, missing.Value));
        });
    }
}
