using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// UAT 29.12.2026 functional findings QA-004, QA-005 and QA-021. FICTIONAL values only.
public sealed class UatQaRecordIdentityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Requirement", "QA-004")]
    public void A_deck_or_engine_log_date_is_a_calendar_date_and_never_free_text()
    {
        foreach (var kind in new[] { "Deck", "Engine" })
        {
            Assert.Equal("Date", DailyOperationsPolicy.Schema(kind).Single(f => f.Key == "log_date").Type);
            Assert.False(DailyOperationsPolicy.TryNormalize(kind, new Dictionary<string, DailyValue> { ["log_date"] = new("Known", "UAT-TEST Kayıt tarihi") }, out _, out _));
            Assert.False(DailyOperationsPolicy.TryNormalize(kind, new Dictionary<string, DailyValue> { ["log_date"] = new("Known", "28.12.2026") }, out _, out _));
            Assert.True(DailyOperationsPolicy.TryNormalize(kind, new Dictionary<string, DailyValue> { ["log_date"] = new("Known", "2026-12-28") }, out _, out _));
            // Unknown stays a declared state; it is not turned into a date.
            Assert.True(DailyOperationsPolicy.TryNormalize(kind, new Dictionary<string, DailyValue> { ["log_date"] = new("Unknown", null) }, out var kept, out _));
            Assert.Equal("Unknown", kept["log_date"].State);
        }
    }

    [Theory]
    [Trait("Requirement", "QA-021")]
    [InlineData("08:00", true)]
    [InlineData("23:59:30", true)]
    [InlineData("8 am", false)]
    [InlineData("2026-12-28T08:00:00Z", false)]
    [InlineData("24:00", false)]
    public void A_noon_report_time_is_a_time_of_day(string text, bool accepted) =>
        Assert.Equal(accepted, DailyOperationsPolicy.TryNormalize("Noon", new Dictionary<string, DailyValue> { ["report_time_utc"] = new("Known", text) }, out _, out _));

    [Fact]
    [Trait("Requirement", "QA-005")]
    public void An_empty_draft_states_nothing_and_one_identifying_fact_is_enough()
    {
        Assert.Equal("record_identity_missing", RecordIdentity.Missing);
        Assert.False(RecordIdentity.Text("  ")); Assert.True(RecordIdentity.Text("FICTIONAL"));

        Assert.True(ShipOperationsPolicy.TryNormalize("Port", new Dictionary<string, ShipOpsFact>(), out var none, out _));
        Assert.False(ShipOperationsPolicy.Identifies(none));
        Assert.True(ShipOperationsPolicy.TryNormalize("Port", new Dictionary<string, ShipOpsFact> { ["remarks"] = new("Unknown", null) }, out var unknown, out _));
        Assert.False(ShipOperationsPolicy.Identifies(unknown));
        Assert.True(ShipOperationsPolicy.TryNormalize("Port", new Dictionary<string, ShipOpsFact> { ["event_start"] = new("Known", "2026-12-28T08:00:00Z") }, out var dated, out _));
        Assert.True(ShipOperationsPolicy.Identifies(dated));

        Assert.False(ShipRecordPolicy.Identifies(ShipRecordContent.Empty));
        Assert.False(EmissionReportContent.Empty.Identifies());
        Assert.True((EmissionReportContent.Empty with { StartAt = Now }).Identifies());
        Assert.True((EmissionReportContent.Empty with { FromPort = "FICTIONAL A" }).Identifies());

        var dock = new DrydockContent(null, null, null, null, new(null, null, null, null), [], []);
        Assert.False(dock.Identifies());
        Assert.True((dock with { Yard = "FICTIONAL yard" }).Identifies());
        Assert.True((dock with { PlannedStart = new DateOnly(2027, 3, 1) }).Identifies());
    }
}
