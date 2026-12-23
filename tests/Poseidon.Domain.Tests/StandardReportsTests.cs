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
        // NP-10: every template with an owning dataset is active; STD-03 has none (docs/phases/NP-10.md).
        Assert.Equal(["STD-01", "STD-02", "STD-04", "STD-05", "STD-06", "STD-07", "STD-08", "STD-09", "STD-10"], StandardReports.All.Where(r => r.DatasetState == StandardReports.Active).Select(r => r.Id));
        Assert.Equal(StandardReports.NotActive, StandardReports.Find("STD-03")!.DatasetState);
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

    // NP-10: no person name, number or free text column in the new datasets; every column has a TR/EN header.
    [Theory]
    [InlineData("STD-04")]
    [InlineData("STD-06")]
    [InlineData("STD-07")]
    [InlineData("STD-08")]
    [InlineData("STD-09")]
    [InlineData("STD-10")]
    public void New_datasets_name_no_person_and_every_column_has_a_header(string id)
    {
        var report = StandardReports.Find(id)!;
        Assert.DoesNotContain(report.Columns, c => c.Contains("person", StringComparison.OrdinalIgnoreCase) || c.Contains("owner", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("certificateNumber", StringComparison.Ordinal) || c.Contains("title", StringComparison.OrdinalIgnoreCase));
        Assert.All(report.Columns, c => Assert.Contains(c, ReportColumnLabels.Known));
        // The company dataset has no vessel filter; every vessel dataset has one.
        Assert.Equal(id != StandardReports.ManagementReview, report.Filters.Contains("vesselId"));
    }

    [Theory]
    [InlineData(null, "REVIEW_REQUIRED")]
    [InlineData(-1, "EXPIRED")]
    [InlineData(0, "DUE")]
    [InlineData(30, "DUE")]
    [InlineData(31, "VALID")]
    public void A_date_band_never_reads_valid_without_a_date(int? days, string expected)
    {
        var today = new DateOnly(2026, 12, 23);
        Assert.Equal(expected, StandardReports.DateBand(days is { } d ? today.AddDays(d) : null, today));
    }

    [Theory]
    [InlineData("NotVerified", "NOT_VERIFIED")]
    [InlineData("Technical Failure", "TECHNICAL_FAILURE")]
    [InlineData("IN_PROGRESS", "IN_PROGRESS")]
    [InlineData("DueSoon", "DUE_SOON")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void Module_words_become_codes_and_an_empty_value_stays_unknown(string? value, string? expected) => Assert.Equal(expected, StandardReports.Code(value));

    [Fact]
    public void An_open_or_inverted_interval_has_no_duration_and_an_unknown_date_is_never_dropped_by_the_period()
    {
        var start = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        Assert.Equal(90L, StandardReports.Minutes(start, start.AddMinutes(90).AddSeconds(30)));
        Assert.Null(StandardReports.Minutes(start, null));
        Assert.Null(StandardReports.Minutes(start, start.AddMinutes(-1)));
        Assert.Equal(0L, StandardReports.Minutes(start, start));
        DateOnly from = new(2026, 12, 1), to = new(2026, 12, 31);
        Assert.True(StandardReports.InPeriod(null, from, to));
        Assert.True(StandardReports.InPeriod(from, from, to));
        Assert.False(StandardReports.InPeriod(to.AddDays(1), from, to));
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
