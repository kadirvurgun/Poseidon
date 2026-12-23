using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-05. Factor sets, fuel reports and the sludge and waste balance. FICTIONAL values only.
[Trait("Category", "Unit")]
[Trait("Requirement", "NP-05")]
public sealed class EmissionPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private const string Why = "FICTIONAL reason of a tester";

    [Fact]
    public void Proposed_sets_are_readable_cite_a_source_per_row_and_the_fuel_set_still_needs_values()
    {
        foreach (var kind in EmissionFactorPolicy.Kinds)
        {
            var p = EmissionFactorPolicy.Proposal(kind);
            Assert.Empty(EmissionFactorPolicy.Invalid(kind, p));
            Assert.All(p.Sources, s => { Assert.NotNull(s.Document); Assert.NotNull(s.Locator); Assert.StartsWith("https://", s.Url); });
        }
        // QA: the a of LNG carriers below 65,000 DWT is left empty for the approver.
        Assert.Equal(["band_values"], EmissionFactorPolicy.Missing(EmissionFactorPolicy.CiiReference, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReference)));
        Assert.Empty(EmissionFactorPolicy.Missing(EmissionFactorPolicy.Ets, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Ets)));
        Assert.Empty(EmissionFactorPolicy.Missing(EmissionFactorPolicy.FuelEu, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.FuelEu)));
        // LPG, ethane and alcohols have no FuelEU default in the proposal: a person enters them or removes the rows.
        Assert.Equal(["fuel_values"], EmissionFactorPolicy.Missing(EmissionFactorPolicy.Fuel, EmissionFactorPolicy.Proposal(EmissionFactorPolicy.Fuel)));
        Assert.Equal(["title", "source_citation", "years", "parameters"], EmissionFactorPolicy.Missing(EmissionFactorPolicy.Ets, EmissionFactorContent.Empty));
        Assert.Equal(["title", "source_citation", "fuels"], EmissionFactorPolicy.Missing(EmissionFactorPolicy.Fuel, EmissionFactorContent.Empty));
    }

    [Fact]
    public void A_row_without_a_cited_source_overlapping_bands_and_foreign_rows_are_refused()
    {
        var p = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReduction);
        Assert.Equal(["row_source"], EmissionFactorPolicy.Missing(EmissionFactorPolicy.CiiReduction, p with { Years = [.. p.Years, new(2031, 22m, null)] }));
        Assert.Equal(["row_source"], EmissionFactorPolicy.Missing(EmissionFactorPolicy.CiiReduction, p with { Years = [.. p.Years, new(2031, 22m, "NOPE")] }));
        var r = EmissionFactorPolicy.Proposal(EmissionFactorPolicy.CiiReference);
        Assert.Contains("band_overlap", EmissionFactorPolicy.Missing(EmissionFactorPolicy.CiiReference, r with { Bands = [.. r.Bands, r.Bands[0] with { From = 200000 }] }));
        Assert.Contains("band_order", EmissionFactorPolicy.Missing(EmissionFactorPolicy.CiiReference, r with { Bands = [r.Bands[0] with { D2 = 0.5m }] }));
        Assert.Equal(["years"], EmissionFactorPolicy.Invalid(EmissionFactorPolicy.CiiReduction, p with { Years = [new(2026, 101m, "MEPC338")] }));
        Assert.Equal(["fuels"], EmissionFactorPolicy.Invalid(EmissionFactorPolicy.CiiReduction, p with { Fuels = [new("HFO", 3.114m, null, null, null, null, null, null)] }));
        Assert.Equal(["sources"], EmissionFactorPolicy.Invalid(EmissionFactorPolicy.CiiReduction, p with { Sources = [new("X", "doc", "loc", "http://insecure.example", null)] }));
        Assert.Equal(["content"], EmissionFactorPolicy.Invalid("NOT_A_KIND", p));
    }

    [Fact]
    public void A_second_person_approves_a_complete_draft()
    {
        Guid author = Guid.NewGuid(), other = Guid.NewGuid();
        Assert.Equal("separation_of_duties", EmissionFactorPolicy.Decide("DRAFT", "APPROVE", Why, author, [author], []));
        Assert.Null(EmissionFactorPolicy.Decide("DRAFT", "APPROVE", Why, other, [author], []));
        Assert.Equal("emission_factor_incomplete", EmissionFactorPolicy.Decide("DRAFT", "APPROVE", Why, other, [author], ["fuel_values"]));
        Assert.Equal("invalid_request", EmissionFactorPolicy.Decide("DRAFT", "APPROVE", "short", other, [author], []));
        Assert.Equal("invalid_state", EmissionFactorPolicy.Decide("APPROVED", "APPROVE", Why, other, [author], []));
        Assert.Null(EmissionFactorPolicy.Decide("APPROVED", "WITHDRAW", Why, author, [author], []));
        Assert.Equal("invalid_state", EmissionFactorPolicy.Decide("SUPERSEDED", "WITHDRAW", Why, other, [author], []));
    }

    private static EmissionReportContent Full() => new(Now.AddDays(-2), Now.AddDays(-1), EmissionReportPolicy.IntraEu, null, "FICTIONAL A", "FICTIONAL B",
        new("Known", 240m, null), new("Unknown", null, "FICTIONAL cargo papers not received"), [new("HFO", "Known", 12.5m, null), new("MDO_MGO", "Known", 0m, null)], [], null);

    [Fact]
    public void A_fuel_report_may_be_incomplete_as_a_draft_and_a_submission_names_what_is_open()
    {
        Assert.Empty(EmissionReportPolicy.Invalid(EmissionReportContent.Empty, Now)); Assert.Empty(EmissionReportPolicy.Invalid(Full(), Now)); Assert.Empty(EmissionReportPolicy.Missing(Full()));
        Assert.Equal(["startAt", "endAt", "scope", "distance", "cargo", "fuels"], EmissionReportPolicy.Missing(EmissionReportContent.Empty));
        // An unknown value without a reason is not an answer.
        Assert.Equal(["cargo", "fuels"], EmissionReportPolicy.Missing(Full() with { Cargo = new("Unknown", null, null), Fuels = [new("HFO", "Unknown", null, null)] }));
        Assert.Equal(["scope"], EmissionReportPolicy.Missing(Full() with { Scope = "UNKNOWN" }));
        Assert.Empty(EmissionReportPolicy.Missing(Full() with { Scope = "UNKNOWN", ScopeReason = Why }));
        Assert.Equal(["year_boundary"], EmissionReportPolicy.Missing(Full() with { StartAt = new(2025, 12, 31, 20, 0, 0, TimeSpan.Zero), EndAt = new(2026, 1, 1, 4, 0, 0, TimeSpan.Zero) }));
    }

    [Fact]
    public void Unreadable_or_contradicting_reports_are_refused()
    {
        Assert.Equal(["endAt"], EmissionReportPolicy.Invalid(Full() with { EndAt = Now.AddDays(-3) }, Now));
        Assert.Equal(["endAt", "startAt"], EmissionReportPolicy.Invalid(Full() with { StartAt = Now.AddDays(1), EndAt = Now.AddDays(2) }, Now));
        Assert.Equal(["distance"], EmissionReportPolicy.Invalid(Full() with { Distance = new("Known", -1m, null) }, Now));
        Assert.Equal(["distance"], EmissionReportPolicy.Invalid(Full() with { Distance = new("Known", null, null) }, Now));
        Assert.Equal(["cargo"], EmissionReportPolicy.Invalid(Full() with { Cargo = new("Unknown", 5m, Why) }, Now));
        Assert.Equal(["fuels"], EmissionReportPolicy.Invalid(Full() with { Fuels = [new("HFO", "Known", 1m, null), new("HFO", "Known", 2m, null)] }, Now));
        Assert.Equal(["fuels"], EmissionReportPolicy.Invalid(Full() with { Fuels = [new("COAL", "Known", 1m, null)] }, Now));
        Assert.Equal(["scope"], EmissionReportPolicy.Invalid(Full() with { ScopeReason = Why }, Now));
        Assert.Equal(["records"], EmissionReportPolicy.Invalid(Full() with { Records = [Guid.Empty] }, Now));
    }

    [Fact]
    public void Steps_of_a_fuel_report_and_the_coverage_of_a_year()
    {
        Assert.Equal("SUBMITTED", EmissionReportPolicy.Next("DRAFT", "SUBMIT")); Assert.Equal("VERIFIED", EmissionReportPolicy.Next("SUBMITTED", "VERIFY"));
        Assert.Equal("RETURNED", EmissionReportPolicy.Next("VERIFIED", "REOPEN")); Assert.Null(EmissionReportPolicy.Next("VERIFIED", "WITHDRAW")); Assert.Null(EmissionReportPolicy.Next("WITHDRAWN", "SUBMIT"));
        Assert.True(EmissionReportPolicy.NeedsReason("RETURN")); Assert.False(EmissionReportPolicy.NeedsReason("VERIFY")); Assert.True(EmissionReportPolicy.ByVerifier("VERIFY"));
        var jan = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        EmissionLeg L(int fromDay, int toDay) => new(Guid.NewGuid(), true, jan.AddDays(fromDay), jan.AddDays(toDay), null, 1, 1, []);
        var whole = EmissionReportPolicy.Covered(2026, [L(0, 10), L(10, 20)], Now);
        Assert.Empty(whole.Gaps); Assert.Equal(jan.AddDays(20), whole.CoveredUntil); Assert.False(whole.FullYear);
        var gap = EmissionReportPolicy.Covered(2026, [L(1, 10), L(12, 20)], Now);
        Assert.Equal([(jan, jan.AddDays(1)), (jan.AddDays(10), jan.AddDays(12))], gap.Gaps);
        Assert.True(EmissionReportPolicy.Covered(2026, [L(0, 365)], Now).FullYear);
        Assert.Null(EmissionReportPolicy.Covered(2026, [], Now).CoveredUntil);
    }

    private static readonly DateTimeOffset From = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), To = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
    private const string T1 = "tank:11111111-1111-1111-1111-111111111111@1", T2 = "tank:22222222-2222-2222-2222-222222222222@1";
    private static WasteEntry E(string kind, string operation, int day, string? route, params ShipAmount[] amounts) => new(Guid.NewGuid(), kind, operation, route, From.AddDays(day), true, amounts);
    private static ShipAmount A(string tank, string? qty, string quality = "MEASURED") => new(tank, null, qty, "m3", quality);

    [Fact]
    public void Sludge_balance_per_tank_counts_what_left_the_tank_between_two_soundings()
    {
        var oil = ShipRecordPolicy.OilOne;
        var entries = new[] {
            E(oil, "SLUDGE_RETENTION", 0, null, A(T1, "4"), A(T2, "1")), E(oil, "SLUDGE_DISPOSAL", 5, "RECEPTION_FACILITY", A(T1, "6")), E(oil, "SLUDGE_DISPOSAL", 7, "INCINERATOR", A(T1, "1.5")),
            E(oil, "SLUDGE_DISPOSAL", 9, "TANK_TRANSFER", A(T1, "2")), E(oil, "SLUDGE_RETENTION", 30, null, A(T1, "3"), A(T2, "3.5")) };
        var b = WasteBalancePolicy.Balance(entries, From, To, 0);
        var t1 = b.Tanks.Single(t => t.TankId.StartsWith("tank:1111"));
        // Generated in tank 1 = 3 − 4 + 6 + 1.5 + 2 = 8.5; tank 2 = 3.5 − 1 = 2.5 (2 of it came from tank 1): the vessel generated 8.5 + 2.5 − 2 = 9.
        Assert.Equal("8.5", t1.Generated.Quantity); Assert.Equal("m3", t1.Generated.Unit); Assert.Equal("6", t1.Landed.Quantity); Assert.Equal("2", t1.Transferred.Quantity);
        Assert.Equal("2.5", b.Tanks.Single(t => t.TankId.StartsWith("tank:2222")).Generated.Quantity);
        var cell = (string measure) => b.Epi.Single(r => r.Stream == WasteBalancePolicy.OilStream && r.Measure == measure);
        Assert.Equal("9", cell("GENERATED").Quantity.Quantity); Assert.Equal("6", cell("LANDED").Quantity.Quantity); Assert.Equal("1.5", cell("INCINERATED").Quantity.Quantity);
        Assert.Single(cell("LANDED").Records); Assert.True(cell("LANDED").Verified);
        // Nothing was discharged: a known zero, not an unknown.
        Assert.Equal(("KNOWN", "0"), (cell("DISCHARGED").Quantity.State, cell("DISCHARGED").Quantity.Quantity));
    }

    [Fact]
    public void A_missing_quantity_a_missing_sounding_or_an_unknown_route_makes_the_balance_unknown()
    {
        var oil = ShipRecordPolicy.OilOne;
        var noSounding = WasteBalancePolicy.Balance([E(oil, "SLUDGE_DISPOSAL", 5, "RECEPTION_FACILITY", A(T1, "6"))], From, To, 0);
        Assert.Equal(["NO_RETENTION_RECORD"], noSounding.Tanks[0].Generated.Reasons);
        // QA: the view names the tank and which sounding is missing; a tank with both soundings is not listed.
        var gap = Assert.Single(noSounding.SoundingGaps); Assert.Equal(noSounding.Tanks[0].TankId, gap.TankId); Assert.Equal(["OPENING", "CLOSING"], gap.Missing);
        var missing = WasteBalancePolicy.Balance([E(oil, "SLUDGE_RETENTION", 0, null, A(T1, "4")), E(oil, "SLUDGE_DISPOSAL", 5, "RECEPTION_FACILITY", A(T1, null, "MISSING")), E(oil, "SLUDGE_RETENTION", 30, null, A(T1, "1"))], From, To, 2);
        Assert.Equal("UNKNOWN", missing.Tanks[0].Generated.State); Assert.Null(missing.Tanks[0].Generated.Quantity); Assert.Contains("MISSING_PART", missing.Epi.Single(r => r.Measure == "LANDED").Quantity.Reasons);
        Assert.Equal(2, missing.Pending);
        Assert.Empty(missing.SoundingGaps);
        var route = WasteBalancePolicy.Balance([E(oil, "SLUDGE_RETENTION", 0, null, A(T1, "4")), E(oil, "SLUDGE_DISPOSAL", 5, null, A(T1, "1")), E(oil, "SLUDGE_RETENTION", 30, null, A(T1, "3"))], From, To, 0);
        Assert.Contains("ROUTE_UNKNOWN", route.Tanks[0].Generated.Reasons); Assert.Equal("1", route.Epi.Single(r => r.Measure == "UNCLASSIFIED").Quantity.Quantity);
        var mixed = WasteBalancePolicy.Sum([new(null, "A", "1", "m3", "MEASURED"), new(null, "A", "1", "t", "MEASURED")]);
        Assert.Equal(["MIXED_UNITS"], mixed.Reasons);
    }

    [Fact]
    public void Garbage_is_shown_by_category_and_its_generated_quantity_stays_unknown()
    {
        var g = ShipRecordPolicy.Garbage;
        var b = WasteBalancePolicy.Balance([E(g, "GARBAGE_HANDOVER", 3, null, new ShipAmount(null, "A plastics", "0.4", "m3", "MEASURED"), new ShipAmount(null, "B food", "0.2", "m3", "MEASURED")),
            E(g, "INCINERATION", 4, null, new ShipAmount(null, "a PLASTICS", "0.1", "m3", "REPORTED"))], From, To, 0);
        Assert.Equal("0.4", b.Epi.Single(r => r.Stream == "GARBAGE:A PLASTICS" && r.Measure == "LANDED").Quantity.Quantity);
        Assert.Equal("0.1", b.Epi.Single(r => r.Stream == "GARBAGE:A PLASTICS" && r.Measure == "INCINERATED").Quantity.Quantity);
        Assert.Equal(["NO_RETENTION_RECORDS"], b.Epi.Single(r => r.Stream == "GARBAGE:B FOOD" && r.Measure == "GENERATED").Quantity.Reasons);
        // Records outside the period are not counted.
        Assert.DoesNotContain(WasteBalancePolicy.Balance([E(g, "GARBAGE_HANDOVER", 40, null, new ShipAmount(null, "C", "1", "m3", "MEASURED"))], From, To, 0).Epi, r => r.Stream == "GARBAGE:C");
    }

    [Fact]
    public void The_oil_record_book_asks_where_disposed_sludge_went()
    {
        var schema = ShipRecordPolicy.Schema(ShipRecordPolicy.OilOne);
        var route = schema.Single(f => f.Key == "disposal_route");
        Assert.Equal(WasteBalancePolicy.Routes, route.Options); Assert.Equal(["SLUDGE_DISPOSAL"], route.WhenValues!);
        Assert.Contains("SLUDGE_RETENTION", schema.Single(f => f.Key == "operation").Options);
        Assert.DoesNotContain(ShipRecordPolicy.Schema(ShipRecordPolicy.Garbage), f => f.Key == "disposal_route");
    }
}
