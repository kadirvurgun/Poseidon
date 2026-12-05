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
        // L5: the book says why there is no total.
        Assert.Null(ShipRecordPolicy.TotalGap(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"))));
        Assert.Equal("MISSING_PART", ShipRecordPolicy.TotalGap(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank(null, ShipRecordPolicy.Missing))));
        Assert.Equal("DISPUTED_PART", ShipRecordPolicy.TotalGap(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank("1", ShipRecordPolicy.Disputed))));
        Assert.Equal("MIXED_UNITS", ShipRecordPolicy.TotalGap(ShipRecordPolicy.OilOne, Oil(null, Tank("10.5"), Tank("1", unit: "t"))));
        Assert.Equal("NO_AMOUNTS", ShipRecordPolicy.TotalGap(ShipRecordPolicy.OilOne, Oil(null)));
        Assert.Equal("CIRCULATION", ShipRecordPolicy.TotalGap(ShipRecordPolicy.Ballast, new(new() { ["operation"] = K(ShipRecordPolicy.Circulation) }, [Tank("5")])));
        Assert.Equal("OPERATION_UNKNOWN", ShipRecordPolicy.TotalGap(ShipRecordPolicy.OilOne, new(new(), [Tank("5")])));
        Assert.Null(ShipRecordPolicy.TotalGap(ShipRecordPolicy.Security, new(new(), [])));
    }

    // QA M2: a disputed quantity is not known, so the entry is not verified with it.
    [Fact]
    public void A_disputed_quantity_blocks_the_verification()
    {
        var disputed = Oil(null, Tank("12.5", ShipRecordPolicy.Disputed));
        Assert.Empty(ShipRecordPolicy.Open(ShipRecordPolicy.OilOne, disputed));
        Assert.Equal(["amounts"], ShipRecordPolicy.Unknowns(ShipRecordPolicy.OilOne, disputed));
    }

    // QA L6, 62.02 paragraph:689-691: a discharge answers where it took place; unknown special area blocks the verification.
    [Fact]
    public void A_discharge_answers_the_special_area()
    {
        var discharge = new ShipRecordContent(new() { ["operation"] = K("GARBAGE_DISCHARGE"), ["start_time"] = K("2026-12-04T08:00Z"), ["end_time"] = K("2026-12-04T09:00Z"), ["position"] = K("FICTIONAL 41N 29E"),
            ["method"] = K("FICTIONAL by hand"), ["officer"] = K(Pin("crew-assignment")) }, [new(null, "FICTIONAL food waste", "0.2", "m3", ShipRecordPolicy.Measured)]);
        Assert.Equal(["special_area"], ShipRecordPolicy.Open(ShipRecordPolicy.Garbage, discharge));
        var unknown = discharge with { Fields = new(discharge.Fields) { ["special_area"] = U() } };
        Assert.Empty(ShipRecordPolicy.Open(ShipRecordPolicy.Garbage, unknown));
        Assert.Equal(["special_area"], ShipRecordPolicy.Unknowns(ShipRecordPolicy.Garbage, unknown));
        Assert.Empty(ShipRecordPolicy.Unknowns(ShipRecordPolicy.Garbage, discharge with { Fields = new(discharge.Fields) { ["special_area"] = K("FICTIONAL none reported") } }));
        // A handover ashore has no special area to answer.
        var handover = discharge with { Fields = new(discharge.Fields) { ["operation"] = K("GARBAGE_HANDOVER") } };
        Assert.Empty(ShipRecordPolicy.Open(ShipRecordPolicy.Garbage, handover));
    }

    // QA H1, 62.01 paragraph:340-341 and 2462: READY needs a known comparison under an approved method; a draft above the mark's draft stops.
    [Fact]
    public void The_load_line_result_is_ready_only_when_every_fact_is_known()
    {
        var c = new Dictionary<string, ShipFact>
        {
            ["marks_visible"] = K("YES"), ["closures"] = K("EFFECTIVE_REPORTED"), ["freeing_ports"] = K("CLEAR"), ["summer_freeboard"] = K("2100"), ["summer_draft"] = K("9.5"),
            ["draft_forward"] = K("8.1"), ["draft_aft"] = K("8.4"), ["zone"] = K("FICTIONAL summer zone"), ["seasonal_mark"] = K("S"), [ShipRecordPolicy.ComparisonMethod] = K(Pin("loadline-method"))
        };
        string? Result(ShipRecordContent content, bool methodCurrent = true) => ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.LoadLine, content, methodCurrent);
        Assert.Equal("READY", Result(new(c, [])));
        // Without an approved method nothing is compared: unknown, never ready.
        Assert.Equal("UNKNOWN", Result(new(c.Where(f => f.Key != ShipRecordPolicy.ComparisonMethod).ToDictionary(), [])));
        Assert.Equal("UNKNOWN", Result(new(new(c) { [ShipRecordPolicy.ComparisonMethod] = U() }, [])));
        // Re-review 2: a method that is no longer in the valid list (withdrawn, replaced) gives UNKNOWN, while a draft above the mark still stops.
        Assert.Equal("UNKNOWN", Result(new(c, []), methodCurrent: false));
        Assert.Equal("NO_GO", Result(new(new(c) { ["draft_forward"] = K("10.2") }, []), methodCurrent: false));
        // Drafts above the summer draft stop, with or without a method.
        Assert.Equal("NO_GO", Result(new(new(c) { ["draft_forward"] = K("10.2"), ["draft_aft"] = K("10.4") }, [])));
        Assert.Equal("NO_GO", Result(new(new Dictionary<string, ShipFact>(c) { ["draft_aft"] = K("9.51") }.Where(f => f.Key != ShipRecordPolicy.ComparisonMethod).ToDictionary(), [])));
        // Re-review 3: a summer mark compares with the summer draft; a recorded seasonal draft does not raise it.
        Assert.Equal("NO_GO", Result(new(new(c) { ["seasonal_draft"] = K("9.7"), ["draft_aft"] = K("9.6") }, [])));
        Assert.Equal("READY", Result(new(new(c) { ["seasonal_mark"] = K("summer"), ["seasonal_draft"] = K("8.0") }, [])));
        // Any other mark compares with its own seasonal draft; without that draft it is unknown, never ready against the summer draft.
        Assert.Equal("UNKNOWN", Result(new(new(c) { ["seasonal_mark"] = K("W") }, [])));
        Assert.Equal("UNKNOWN", Result(new(new(c) { ["seasonal_mark"] = K("W"), ["seasonal_draft"] = U() }, [])));
        Assert.Equal("NO_GO", Result(new(new(c) { ["seasonal_mark"] = K("W"), ["seasonal_draft"] = K("8.3") }, [])));
        Assert.Equal("READY", Result(new(new(c) { ["seasonal_mark"] = K("W"), ["seasonal_draft"] = K("9.3") }, [])));
        Assert.Equal("READY", Result(new(new(c) { ["seasonal_mark"] = K("T"), ["seasonal_draft"] = K("9.7"), ["draft_aft"] = K("9.6") }, [])));
        // A draft that is not read is no comparison.
        Assert.Equal("UNKNOWN", Result(new(new(c) { ["draft_aft"] = U() }, [])));
        Assert.Equal("UNKNOWN", Result(new(new(c) { ["zone"] = U() }, [])));
        Assert.Equal("UNKNOWN", Result(new(new(c) { ["defect_ref"] = U() }, [])));
        Assert.Equal("NO_GO", Result(new(new(c) { ["freeing_ports"] = K("BLOCKED") }, [])));
        Assert.Equal("UNKNOWN", Result(ShipRecordContent.Empty));
        Assert.Null(ShipRecordPolicy.LoadLineResult(ShipRecordPolicy.Security, new(c, []), true));
    }

    // Re-review 1, 62.02 paragraph:264: an open correction or a requested retraction puts current use on hold; the result in force is UNKNOWN.
    [Fact]
    public void An_open_correction_or_retraction_holds_the_load_line_result()
    {
        var ready = new ShipRecordContent(new()
        {
            ["marks_visible"] = K("YES"), ["closures"] = K("EFFECTIVE_REPORTED"), ["freeing_ports"] = K("CLEAR"), ["summer_freeboard"] = K("2100"), ["summer_draft"] = K("9.5"),
            ["draft_forward"] = K("8.1"), ["draft_aft"] = K("8.4"), ["zone"] = K("FICTIONAL summer zone"), ["seasonal_mark"] = K("S"), [ShipRecordPolicy.ComparisonMethod] = K(Pin("loadline-method"))
        }, []);
        Assert.Equal("READY", ShipRecordPolicy.CurrentLoadLineResult(ShipRecordPolicy.LoadLine, ShipRecordPolicy.Verified, 3, ready, true));
        Assert.Equal("UNKNOWN", ShipRecordPolicy.CurrentLoadLineResult(ShipRecordPolicy.LoadLine, ShipRecordPolicy.Verified, 3, ready, false));
        foreach (var state in new[] { ShipRecordPolicy.Draft, ShipRecordPolicy.Submitted, ShipRecordPolicy.Returned, ShipRecordPolicy.Inconclusive, ShipRecordPolicy.RetractionRequested })
        {
            Assert.True(ShipRecordPolicy.OnHold(state, 3));
            Assert.Equal("UNKNOWN", ShipRecordPolicy.CurrentLoadLineResult(ShipRecordPolicy.LoadLine, state, 3, ready, true));
            Assert.False(ShipRecordPolicy.OnHold(state, null));
            Assert.Null(ShipRecordPolicy.CurrentLoadLineResult(ShipRecordPolicy.LoadLine, state, null, ready, true));
        }
        foreach (var state in new[] { ShipRecordPolicy.Verified, ShipRecordPolicy.Retracted, ShipRecordPolicy.Withdrawn }) Assert.False(ShipRecordPolicy.OnHold(state, 3));
        Assert.Null(ShipRecordPolicy.CurrentLoadLineResult(ShipRecordPolicy.LoadLine, ShipRecordPolicy.Retracted, 3, ready, true));
        Assert.Null(ShipRecordPolicy.CurrentLoadLineResult(ShipRecordPolicy.Navigation, ShipRecordPolicy.Verified, 3, ready, true));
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
