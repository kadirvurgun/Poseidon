using System.Text.Json;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-COMPLIANCE-1: 13.05 compliance, code library and change screens. SCREENS-COMPLIANCE-2: reason, control, step and rule screens. AUTHORED; execution DEFERRED.
public sealed class RegulatoryScreensTests
{
    private static TextInput Known(string value) => new("Known", value);

    [Fact]
    public void Registry_names_27_distinct_screens_with_known_families_and_sections()
    {
        Assert.Equal(27, RegulatoryScreens.Screens.Select(s => s.Id).Distinct().Count());
        Assert.All(RegulatoryScreens.Screens, s => {
            Assert.NotEmpty(s.Sections); Assert.Equal(s.Sections.Length, s.Sections.Distinct().Count());
            Assert.True(s.Family == null || RegulatoryScreens.Families.Contains(s.Family));
        });
        Assert.Equal(RegulatoryScreens.Families.Order(), RegulatoryScreens.Screens.Where(s => s.Family != null).Select(s => s.Family!).Distinct().Order());
        Assert.Null(RegulatoryScreens.Find("Regulatory-Library"));
        Assert.Equal(21, RegulatoryScreens.SchemaFields.Select(f => f.Key).Distinct().Count());
    }

    [Fact]
    public void Work_plan_keeps_unique_source_bound_rows()
    {
        Assert.Equal(18, RegulatoryPlan.Sources.Select(s => s.Code).Distinct().Count());
        Assert.Equal(57, RegulatoryPlan.Items.Select(i => i.Id).Distinct().Count());
        Assert.Equal(57, RegulatoryPlan.Items.Select(i => i.Locator).Distinct().Count());
        Assert.All(RegulatoryPlan.Items, i => {
            Assert.Contains(RegulatoryPlan.Sources, s => s.Code == i.SourceCode);
            Assert.True(i.Family == null ? i.Clause == null : i.SourceCode == "SRC-" + i.Family);
        });
    }

    [Theory]
    [InlineData("ISM Code 7.1", "ISM", "7")]
    [InlineData("ISM Code §12", "ISM", "12")]
    [InlineData("ISM Code 14", "ISM", "13-16")]
    [InlineData("SOLAS Chapter II-2/10", "SOLAS", "II-2")]
    [InlineData("SOLAS 1974 as amended, Chapter XI-2", "SOLAS", "XI-2")]
    [InlineData("SOLAS Chapter II", "SOLAS", null)]
    [InlineData("SOLAS 1974 as amended", "SOLAS", null)]
    [InlineData("STCW Code A-VIII/1", "STCW", "VIII")]
    [InlineData("MLC 2006 Regulation 2.3", "MLC", "2.3")]
    [InlineData("MLC, 2006 Standard A2.3", "MLC", "2.3")]
    [InlineData("MLC 2006 Regulation 3.1", "MLC", null)]
    [InlineData("MARPOL 73/78 Annex VI", "MARPOL", "VI")]
    [InlineData("marpol annex i", "MARPOL", "I")]
    [InlineData("Prism handbook 7", "OTHER", null)]
    [InlineData("ISMX 7", "OTHER", null)]
    public void Family_and_clause_are_read_only_from_the_declared_wording(string instrument, string family, string? clause)
    {
        Assert.Equal(family, RegulatoryScreens.Family(Known(instrument)));
        Assert.Equal(clause, RegulatoryScreens.Clause(Known(instrument), family));
    }

    [Fact]
    public void Missing_and_unknown_instruments_are_never_guessed()
    {
        Assert.Equal(RegulatoryScreens.Undeclared, RegulatoryScreens.Family(new()));
        Assert.Equal(RegulatoryScreens.Undeclared, RegulatoryScreens.Family(new("Unknown"), new("Unknown")));
        // A pinned source title names the library, never the clause.
        Assert.Equal("ISM", RegulatoryScreens.Family(new(), Known("ISM Code 7")));
        Assert.Null(RegulatoryScreens.Clause(new(), "ISM"));
    }

    [Fact]
    public void Applicability_needs_a_current_evaluation_with_only_recorded_results()
    {
        Assert.Equal("NOT_ASSESSED", RegulatoryScreens.Applicability(true, []));
        Assert.Equal("REVIEW_REQUIRED", RegulatoryScreens.Applicability(false, ["APPLICABLE"]));
        Assert.Equal("REVIEW_REQUIRED", RegulatoryScreens.Applicability(true, ["NOT_APPLICABLE", "REVIEW_REQUIRED"]));
        Assert.Equal("REVIEW_REQUIRED", RegulatoryScreens.Applicability(true, ["UNKNOWN"]));
        Assert.Equal("APPLICABLE", RegulatoryScreens.Applicability(true, ["NOT_APPLICABLE", "APPLICABLE"]));
        Assert.Equal("NOT_APPLICABLE", RegulatoryScreens.Applicability(true, ["NOT_APPLICABLE"]));
    }

    [Fact]
    public void Verified_repeats_the_human_verification_of_every_linked_control()
    {
        string Status(string applicability, bool bound, params string[] verifications) => RegulatoryScreens.Status(true, true, applicability, bound, verifications);
        Assert.Equal("VESSEL_NOT_SELECTED", RegulatoryScreens.Status(false, true, "APPLICABLE", true, ["VERIFIED"]));
        Assert.Equal("WITHHELD", RegulatoryScreens.Status(true, false, "APPLICABLE", true, ["VERIFIED"]));
        foreach (var undecided in new[] { "NOT_ASSESSED", "REVIEW_REQUIRED", "NOT_APPLICABLE" }) Assert.Equal(undecided, Status(undecided, true, "VERIFIED"));
        Assert.Equal("UNBOUND", Status("APPLICABLE", false, "VERIFIED"));
        Assert.Equal("UNBOUND", Status("APPLICABLE", true));
        Assert.Equal("NOT_VERIFIED", Status("APPLICABLE", true, "VERIFIED", "REVIEW_REQUIRED"));
        Assert.Equal("NOT_VERIFIED", Status("APPLICABLE", true, "UNVERIFIED"));
        Assert.Equal("VERIFIED", Status("APPLICABLE", true, "VERIFIED", "VERIFIED"));
    }

    [Fact]
    public void Open_steps_keep_every_missing_record_visible_and_grant_nothing()
    {
        Assert.Equal(["APPLICABILITY_NOT_DECIDED", "CONTROL_NOT_LINKED"], RegulatoryScreens.OpenSteps("NOT_ASSESSED", false, null, 0, null));
        // Unknown applicability never closes the first step, whatever the control says.
        Assert.Equal(["APPLICABILITY_NOT_DECIDED"], RegulatoryScreens.OpenSteps("REVIEW_REQUIRED", true, "PUBLISHED", 1, "VERIFIED"));
        Assert.Equal(["CONTROL_NOT_PUBLISHED", "EVIDENCE_NOT_LINKED", "VERIFICATION_NOT_RECORDED"], RegulatoryScreens.OpenSteps("APPLICABLE", true, "APPROVED", 0, "REVIEW_REQUIRED"));
        Assert.Empty(RegulatoryScreens.OpenSteps("APPLICABLE", true, "PUBLISHED", 2, "VERIFIED"));
    }

    [Fact]
    public void Criteria_and_scope_repeat_the_saved_rule_in_reading_order()
    {
        JsonElement Json(string value) => JsonDocument.Parse(value).RootElement;
        Assert.Equal([new RegulatoryCriterion("", "vessel.flag", "EXISTS", null)], RegulatoryScreens.Criteria(Json("{\"field\":\"vessel.flag\",\"operator\":\"EXISTS\"}")));
        Assert.Equal([new RegulatoryCriterion("all.0", "vessel.gt", "GTE", "500"), new RegulatoryCriterion("all.1.any.0.not", "vessel.flag", "IN", "AA, BB")],
            RegulatoryScreens.Criteria(Json("{\"all\":[{\"field\":\"vessel.gt\",\"operator\":\"GTE\",\"value\":500},{\"any\":[{\"not\":{\"field\":\"vessel.flag\",\"operator\":\"IN\",\"value\":[\"AA\",\"BB\"]}}]}]}")));
        Assert.Equal([new RegulatoryCriterion("", "shipTypes", "IN", "FICTIONAL")], RegulatoryScreens.Scope(Json("{\"shipTypes\":[\"FICTIONAL\"]}")));
        Assert.Empty(RegulatoryScreens.Scope(Json("{}")));
    }

    [Fact]
    public void Gaps_name_every_undeclared_trace_value()
    {
        Assert.Equal(["INSTRUMENT_MISSING", "EDITION_MISSING", "EFFECTIVE_DATE_MISSING", "SOURCE_NOT_PINNED", "QUALIFICATION_NOT_RECORDED"],
            RegulatoryScreens.Gaps(new(), RegulatoryScreens.Undeclared, null, null, null, RequirementLifecyclePolicy.BasisNone));
        var full = new RegisterContent { Instrument = Known("ISM Code 7"), Amendment = Known("FICTIONAL"), EffectiveDate = Known("2026-01-01") };
        Assert.Empty(RegulatoryScreens.Gaps(full, "ISM", "7", 2, 2, RequirementLifecyclePolicy.BasisRecorded));
        Assert.Equal(["SOURCE_REVISION_SUPERSEDED"], RegulatoryScreens.Gaps(full, "ISM", "7", 1, 2, RequirementLifecyclePolicy.BasisRecorded));
        Assert.Equal(["CLAUSE_NOT_RECOGNISED"], RegulatoryScreens.Gaps(full, "ISM", null, 2, 2, RequirementLifecyclePolicy.BasisRecorded));
        Assert.All(RegulatoryScreens.Gaps(new(), RegulatoryScreens.Undeclared, null, null, null, RequirementLifecyclePolicy.BasisNone), g => Assert.Contains(g, RegulatoryScreens.GapCodes));
    }
}
