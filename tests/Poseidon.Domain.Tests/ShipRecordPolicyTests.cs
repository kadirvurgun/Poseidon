using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SHIP-RECORD-BOOKS: 62.02 §4-5 (environmental and ballast books), 62.01 §13-14 (ISPS, load line), 60.01 (operation plan,
// navigation), 59.03 (welfare, DMLC). AUTHORED; execution DEFERRED until the bundle gate.
public sealed class ShipRecordPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static ShipFact K(string value) => new("Known", value, null);
    private static ShipFact U(string? reason = "FICTIONAL not read") => new("Unknown", null, reason);
    private static string Pin(string source = "equipment") => new DailyReferencePin(source, Guid.NewGuid(), 1).Token;
    private static ShipRecordContent Oil(Dictionary<string, ShipFact>? extra = null, params ShipAmount[] amounts)
    {
        var fields = new Dictionary<string, ShipFact>
        {
            ["operation"] = K("OIL_TRANSFER"), ["start_time"] = K("2026-12-04T08:00Z"), ["end_time"] = K("2026-12-04T09:00Z"), ["position"] = K("FICTIONAL berth 1"),
            ["method"] = K("FICTIONAL pump"), ["officer"] = K(Pin("crew-assignment"))
        };
        foreach (var (k, v) in extra ?? []) fields[k] = v;
        return new(fields, amounts);
    }
    private static ShipAmount Tank(string? quantity, string quality = ShipRecordPolicy.Measured, string unit = "m3") => new(Pin(), null, quantity, quantity == null && quality == ShipRecordPolicy.Missing ? unit : unit, quality);

    [Fact]
    public void Every_kind_has_a_schema_and_books_carry_amounts_only()
    {
        Assert.All(ShipRecordPolicy.Kinds, k => Assert.NotEmpty(ShipRecordPolicy.Schema(k)));
        Assert.All(ShipRecordPolicy.Kinds, k => Assert.Equal(ShipRecordPolicy.IsBook(k), ShipRecordPolicy.HasAmounts(k)));
        Assert.Contains(ShipRecordPolicy.TankField, ShipRecordPolicy.ReferenceFields(ShipRecordPolicy.Garbage));
        Assert.DoesNotContain(ShipRecordPolicy.TankField, ShipRecordPolicy.ReferenceFields(ShipRecordPolicy.Security));
        Assert.Empty(ShipRecordPolicy.Schema("NOT_A_KIND"));
        Assert.True(ShipRecordPolicy.IsWelfare(ShipRecordPolicy.Dmlc)); Assert.False(ShipRecordPolicy.IsWelfare(ShipRecordPolicy.Security));
        // 62.02 paragraph:182: the ballast operations as the source lists them.
        Assert.Equal(["UPTAKE", "CIRCULATION_TREATMENT", "DISCHARGE_TO_SEA", "DISCHARGE_TO_RECEPTION_FACILITY", "EXCEPTIONAL_ACCIDENTAL"],
            ShipRecordPolicy.Schema(ShipRecordPolicy.Ballast).Single(f => f.Key == "operation").Options);
    }

    [Theory]
    [InlineData(ShipRecordPolicy.Draft, ShipRecordPolicy.Submit, false, ShipRecordPolicy.Submitted)]
    [InlineData(ShipRecordPolicy.Returned, ShipRecordPolicy.Submit, false, ShipRecordPolicy.Submitted)]
    [InlineData(ShipRecordPolicy.Submitted, ShipRecordPolicy.Recall, false, ShipRecordPolicy.Draft)]
    [InlineData(ShipRecordPolicy.Submitted, ShipRecordPolicy.Verify, false, ShipRecordPolicy.Verified)]
    [InlineData(ShipRecordPolicy.Submitted, ShipRecordPolicy.MarkInconclusive, false, ShipRecordPolicy.Inconclusive)]
    [InlineData(ShipRecordPolicy.Submitted, ShipRecordPolicy.Return, false, ShipRecordPolicy.Returned)]
    [InlineData(ShipRecordPolicy.Verified, ShipRecordPolicy.Correct, true, ShipRecordPolicy.Draft)]
    [InlineData(ShipRecordPolicy.Draft, ShipRecordPolicy.Withdraw, true, ShipRecordPolicy.Verified)]
    [InlineData(ShipRecordPolicy.Draft, ShipRecordPolicy.Withdraw, false, ShipRecordPolicy.Withdrawn)]
    [InlineData(ShipRecordPolicy.Verified, ShipRecordPolicy.Retract, true, ShipRecordPolicy.RetractionRequested)]
    [InlineData(ShipRecordPolicy.RetractionRequested, ShipRecordPolicy.Recall, true, ShipRecordPolicy.Verified)]
    [InlineData(ShipRecordPolicy.RetractionRequested, ShipRecordPolicy.AcceptRetraction, true, ShipRecordPolicy.Retracted)]
    [InlineData(ShipRecordPolicy.RetractionRequested, ShipRecordPolicy.RejectRetraction, true, ShipRecordPolicy.Verified)]
    public void Steps_follow_the_record_states(string state, string action, bool accepted, string next) => Assert.Equal(next, ShipRecordPolicy.Next(state, accepted, action));

    [Fact]
    public void Ended_records_have_no_step_and_every_open_state_keeps_a_way_out()
    {
        Assert.All(ShipRecordPolicy.Steps, a => { Assert.Null(ShipRecordPolicy.Next(ShipRecordPolicy.Retracted, true, a)); Assert.Null(ShipRecordPolicy.Next(ShipRecordPolicy.Withdrawn, false, a)); });
        Assert.Null(ShipRecordPolicy.Next(ShipRecordPolicy.Verified, true, ShipRecordPolicy.Verify));
        Assert.Null(ShipRecordPolicy.Next(ShipRecordPolicy.Draft, false, ShipRecordPolicy.Verify));
        // A step that checks no link (recall, return, withdraw or a retraction decision) exists in every open state.
        string[] free = [ShipRecordPolicy.Recall, ShipRecordPolicy.Return, ShipRecordPolicy.Withdraw, ShipRecordPolicy.Correct, ShipRecordPolicy.RejectRetraction];
        foreach (var state in new[] { ShipRecordPolicy.Draft, ShipRecordPolicy.Submitted, ShipRecordPolicy.Returned, ShipRecordPolicy.Verified, ShipRecordPolicy.Inconclusive, ShipRecordPolicy.RetractionRequested })
            Assert.Contains(free, a => ShipRecordPolicy.Next(state, true, a) != null);
        Assert.True(ShipRecordPolicy.NeedsReason(ShipRecordPolicy.Return)); Assert.False(ShipRecordPolicy.NeedsReason(ShipRecordPolicy.Verify));
        Assert.Empty(ShipRecordPolicy.AuthorActions.Intersect(ShipRecordPolicy.DecisionActions));
    }

    [Fact]
    public void A_draft_may_have_gaps_but_must_not_contradict_itself()
    {
        Assert.Empty(ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, ShipRecordContent.Empty, Now));
        Assert.Equal(["content"], ShipRecordPolicy.Invalid("NOT_A_KIND", ShipRecordContent.Empty, Now));
        Assert.Equal(["content"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, new(new() { ["invented"] = K("x") }, []), Now));
        Assert.Equal(["operation"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, new(new() { ["operation"] = K("UPTAKE") }, []), Now));
        Assert.Equal(["end_time"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, Oil(new() { ["end_time"] = K("2026-12-04T07:00Z") }), Now));
        Assert.Equal(["start_time"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, Oil(new() { ["start_time"] = K("2026-12-05T08:00Z"), ["end_time"] = U() }), Now));
        Assert.Equal(["position_lon"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, Oil(new() { ["position_lat"] = K("41.5") }), Now));
        // A known value carries no reason and an unknown one no value.
        Assert.Equal(["method"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, Oil(new() { ["method"] = new("Unknown", "x", null) }), Now));
        // operation_text belongs to OTHER_REPORTED only.
        Assert.Equal(["operation_text"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, Oil(new() { ["operation_text"] = K("FICTIONAL") }), Now));
        // Ballast water is counted in cubic metres with three decimals at most; a missing quantity has no number.
        Assert.Equal(["amounts"], ShipRecordPolicy.Invalid(ShipRecordPolicy.Ballast, new(new(), [Tank("10.1234")]), Now));
        Assert.Equal(["amounts"], ShipRecordPolicy.Invalid(ShipRecordPolicy.Ballast, new(new(), [Tank("10", unit: "t")]), Now));
        Assert.Equal(["amounts"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, new(new(), [Tank("0", ShipRecordPolicy.Missing)]), Now));
        Assert.Equal(["amounts"], ShipRecordPolicy.Invalid(ShipRecordPolicy.Security, new(new(), [Tank("1")]), Now));
        var same = Pin();
        Assert.Equal(["amounts"], ShipRecordPolicy.Invalid(ShipRecordPolicy.OilOne, new(new(), [new(same, null, "1", "m3", ShipRecordPolicy.Measured), new(same, null, "2", "m3", ShipRecordPolicy.Measured)]), Now));
    }

    [Fact]
    public void Submission_needs_every_required_value_and_unknown_never_becomes_ready()
    {
        Assert.Contains("operation", ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, ShipRecordContent.Empty));
        Assert.Contains("amounts", ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, ShipRecordContent.Empty));
        var complete = Oil(null, Tank("12.5"));
        Assert.Empty(ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, complete));
        Assert.Empty(ShipRecordPolicy.Unknowns(ShipRecordPolicy.OilOne, complete));
        // An explained field may be submitted as unknown with its reason, but the book entry cannot be verified with it.
        var explained = Oil(new() { ["end_time"] = U() }, Tank("12.5"));
        Assert.Empty(ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, explained));
        Assert.Equal(["end_time"], ShipRecordPolicy.Unknowns(ShipRecordPolicy.OilOne, explained));
        Assert.Contains("end_time", ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, Oil(new() { ["end_time"] = U(null) }, Tank("1"))));
        var missing = Oil(null, Tank(null, ShipRecordPolicy.Missing));
        Assert.Empty(ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, missing));
        Assert.Equal(["amounts"], ShipRecordPolicy.Unknowns(ShipRecordPolicy.OilOne, missing));
        // Records that are not books state what is known; their unknowns do not block a verification.
        Assert.Empty(ShipRecordPolicy.Unknowns(ShipRecordPolicy.Security, new(new() { ["security_level"] = U() }, [])));
        Assert.Contains("master_not_called_reason", ShipRecordPolicy.Open(ShipRecordPolicy.Navigation, new(new() { ["master_called"] = K("NO") }, [])));
    }

    [Fact]
    public void A_total_with_an_unknown_part_is_unknown()
    {
        Assert.Equal(("12.75", "m3"), ShipRecordPolicy.Total(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank("2.25"))));
        Assert.Null(ShipRecordPolicy.Total(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank(null, ShipRecordPolicy.Missing))));
        Assert.Null(ShipRecordPolicy.Total(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank("1", ShipRecordPolicy.Disputed))));
        Assert.Null(ShipRecordPolicy.Total(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank("1", unit: "t"))));
        Assert.Null(ShipRecordPolicy.Total(ShipRecordPolicy.OilOne, Oil(null)));
        Assert.Null(ShipRecordPolicy.Total(ShipRecordPolicy.Ballast, new(new() { ["operation"] = K(ShipRecordPolicy.Circulation) }, [Tank("5")])));
        Assert.Null(ShipRecordPolicy.Total(ShipRecordPolicy.Security, new(new(), [])));
    }

    [Fact]
    public void The_load_line_result_is_ready_only_when_every_fact_is_known()
    {
        var c = new Dictionary<string, ShipFact>
        {
            ["marks_visible"] = K("YES"), ["closures"] = K("EFFECTIVE_REPORTED"), ["freeing_ports"] = K("CLEAR"), ["summer_freeboard"] = K("2100"), ["summer_draft"] = K("9.5"),
            ["draft_forward"] = K("8.1"), ["draft_aft"] = K("8.4"), ["zone"] = K("FICTIONAL summer zone"), ["seasonal_mark"] = K("S")
        };
        Assert.Equal("READY", ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.LoadLine, new(c, [])));
        Assert.Equal("UNKNOWN", ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.LoadLine, new(new(c) { ["zone"] = U() }, [])));
        Assert.Equal("UNKNOWN", ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.LoadLine, new(new(c) { ["defect_ref"] = U() }, [])));
        Assert.Equal("NO_GO", ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.LoadLine, new(new(c) { ["freeing_ports"] = K("BLOCKED") }, [])));
        Assert.Equal("UNKNOWN", ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.LoadLine, ShipRecordContent.Empty));
        Assert.Null(ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.Security, new(c, [])));
    }

    [Fact]
    public void Times_categories_and_link_values_come_from_the_record()
    {
        var c = Oil(null, Tank("1"));
        Assert.Equal("OIL_TRANSFER", ShipRecordPolicy.Category(ShipRecordPolicy.OilOne, c));
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero), ShipRecordPolicy.OccurredAt(ShipRecordPolicy.OilOne, c));
        var values = ShipRecordPolicy.Values(ShipRecordPolicy.OilOne, c, Now);
        Assert.Equal("2026-12-04", values["log_date"].Value); Assert.True(values.ContainsKey("officer")); Assert.False(values.ContainsKey("method"));
        var welfare = new ShipRecordContent(new() { ["category"] = K("SEA"), ["inspected_at"] = U() }, []);
        Assert.Equal("SEA", ShipRecordPolicy.Category(ShipRecordPolicy.Welfare, welfare)); Assert.Null(ShipRecordPolicy.OccurredAt(ShipRecordPolicy.Welfare, welfare));
        Assert.Equal(new DateOnly(2027, 1, 31), ShipRecordPolicy.Until(new(new() { ["valid_to"] = K("2027-01-31") }, [])));
    }

    [Fact]
    public void Entries_are_chained_and_the_content_round_trips()
    {
        var record = Guid.NewGuid();
        var first = ShipRecordPolicy.EntryHash(null, ShipRecordPolicy.Garbage, 1, ShipRecordPolicy.Original, record, 2, "abc");
        var second = ShipRecordPolicy.EntryHash(first, ShipRecordPolicy.Garbage, 2, ShipRecordPolicy.Correction, record, 4, "def");
        Assert.Matches("^[0-9a-f]{64}$", first); Assert.NotEqual(first, second);
        Assert.NotEqual(second, ShipRecordPolicy.EntryHash(first, ShipRecordPolicy.Garbage, 2, ShipRecordPolicy.Correction, record, 4, "deg"));
        var c = Oil(null, Tank("3.5"));
        Assert.Equal(ShipRecordPolicy.Write(c), ShipRecordPolicy.Write(ShipRecordPolicy.Read(ShipRecordPolicy.Write(c))));
        Assert.ThrowsAny<Exception>(() => ShipRecordPolicy.Read("{\"fields\":{},\"amounts\":[],\"extra\":1}"));
    }
}
