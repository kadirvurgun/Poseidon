using System.IO.Compression;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// v6 system-lookups, dynamic-fields, report-builder/saved/scheduled reports and system-branding. FICTIONAL content only.
[Trait("Requirement", "CONFIG-REPORTS")]
public sealed class ConfigReportsPolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static TenantDefinitionContent List(params LookupItem[] items) => new("FICTIONAL list", items, []);
    private static DynamicFieldDefinition Field(string key, string type = TenantDefinitionPolicy.Text, bool required = false, string? list = null, bool active = true) =>
        new(key, "FICTIONAL " + key, type, required, list, 10, active, null);

    [Fact]
    public void ListCodes_are_upper_case_and_never_take_the_product_prefix()
    {
        Assert.True(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.LookupList, "CHANGE_PRIORITY"));
        Assert.False(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.LookupList, "change"));
        Assert.False(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.LookupList, "SYS_MOC_TYPES"));
        Assert.True(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc));
        Assert.False(TenantDefinitionPolicy.ValidCode(TenantDefinitionPolicy.FieldSet, "PTW"));
    }

    [Fact]
    public void Draft_errors_name_the_field_path()
    {
        var errors = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.LookupList, List(new LookupItem("ok", "", true, 1), new LookupItem("A", "A", true, 1), new LookupItem("A", "B", true, 2)));
        Assert.Equal(["invalid_code"], errors["items[0].code"]);
        Assert.Equal(["invalid_text"], errors["items[0].label"]);
        Assert.Equal(["duplicate_code"], errors["items"]);
        var fields = TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.FieldSet, new(null, [], [Field("x1", TenantDefinitionPolicy.Lookup), Field("cost", TenantDefinitionPolicy.Number, list: "LIST")]));
        Assert.Equal(["required"], fields["fields[0].listCode"]);
        Assert.Equal(["not_allowed"], fields["fields[1].listCode"]);
        // An incomplete draft is allowed (POL-DEFAULT-01); publication names what is missing.
        Assert.Empty(TenantDefinitionPolicy.DraftErrors(TenantDefinitionPolicy.LookupList, new(null, [], [])));
        Assert.Equal(["name", "items"], TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.LookupList, new(null, [new("A", "A", false, 1)], [])));
    }

    [Fact]
    [Trait("Requirement", "UXF-07")]
    public void Only_a_list_published_before_may_be_made_passive_as_a_whole()
    {
        var passive = List(new LookupItem("LOW", "Low", false, 1), new LookupItem("HIGH", "High", false, 2));
        Assert.True(TenantDefinitionPolicy.Deactivated(passive));
        Assert.False(TenantDefinitionPolicy.Deactivated(List()));
        Assert.False(TenantDefinitionPolicy.Deactivated(List(new LookupItem("LOW", "Low", true, 1), new LookupItem("HIGH", "High", false, 2))));
        // Never published: still needs an active value. Published before: the passive revision may be published (by another person).
        Assert.Equal(["items"], TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.LookupList, passive, publishedBefore: false));
        Assert.Empty(TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.LookupList, passive, publishedBefore: true));
        // An empty list is never a passive list, and the name stays required.
        Assert.Equal(["name", "items"], TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.LookupList, new(null, [], []), publishedBefore: true));
        Assert.Equal(["name"], TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.LookupList, passive with { Name = null }, publishedBefore: true));
        // A field set is not affected.
        Assert.Equal(["fields"], TenantDefinitionPolicy.Missing(TenantDefinitionPolicy.FieldSet, new(null, [], []), publishedBefore: true));
    }

    [Fact]
    public void A_used_code_or_field_cannot_be_removed_and_a_published_field_keeps_its_type()
    {
        var published = List(new LookupItem("LOW", "Low", true, 1), new LookupItem("HIGH", "High", true, 2));
        var dropped = List(new LookupItem("LOW", "Low", true, 1));
        Assert.Equal(["value_in_use"], TenantDefinitionPolicy.ChangeErrors(TenantDefinitionPolicy.LookupList, dropped, published, c => c == "HIGH")["items.HIGH"]);
        Assert.Empty(TenantDefinitionPolicy.ChangeErrors(TenantDefinitionPolicy.LookupList, dropped, published, _ => false));
        // Making the used code inactive is the allowed way.
        Assert.Empty(TenantDefinitionPolicy.ChangeErrors(TenantDefinitionPolicy.LookupList, List(new LookupItem("LOW", "Low", true, 1), new LookupItem("HIGH", "High", false, 2)), published, _ => true));
        var fields = new TenantDefinitionContent(null, [], [Field("cost", TenantDefinitionPolicy.Number)]);
        Assert.Equal(["field_type_immutable"], TenantDefinitionPolicy.ChangeErrors(TenantDefinitionPolicy.FieldSet, new(null, [], [Field("cost")]), fields, _ => false)["fields.cost"]);
        Assert.Equal(["field_in_use"], TenantDefinitionPolicy.ChangeErrors(TenantDefinitionPolicy.FieldSet, new(null, [], []), fields, _ => true)["fields.cost"]);
    }

    [Fact]
    public void Publication_needs_another_person_and_complete_content()
    {
        var author = Guid.NewGuid(); var other = Guid.NewGuid();
        Assert.Equal("separation_of_duties", TenantDefinitionPolicy.Decide("DRAFT", "PUBLISH", Why, author, [author], [], null, Now));
        Assert.Equal("definition_incomplete", TenantDefinitionPolicy.Decide("DRAFT", "PUBLISH", Why, other, [author], ["items"], null, Now));
        Assert.Null(TenantDefinitionPolicy.Decide("DRAFT", "PUBLISH", Why, other, [author], [], Now.AddDays(3), Now));
        Assert.Equal("invalid_request", TenantDefinitionPolicy.Decide("DRAFT", "PUBLISH", Why, other, [author], [], Now.AddDays(-1), Now));
        Assert.Equal("invalid_state", TenantDefinitionPolicy.Decide("PUBLISHED", "PUBLISH", Why, other, [author], [], null, Now));
        Assert.Equal("invalid_request", TenantDefinitionPolicy.Decide("DRAFT", "PUBLISH", "short", other, [author], [], null, Now));
    }

    [Fact]
    public void A_revision_is_in_force_between_its_start_and_its_successor()
    {
        Assert.True(TenantDefinitionPolicy.InForce("SUPERSEDED", Now.AddDays(-2), Now.AddHours(1), Now));
        Assert.False(TenantDefinitionPolicy.InForce("SUPERSEDED", Now.AddDays(-2), Now, Now));
        Assert.False(TenantDefinitionPolicy.InForce("PUBLISHED", Now.AddDays(1), null, Now));
        Assert.False(TenantDefinitionPolicy.InForce("DRAFT", Now.AddDays(-1), null, Now));
    }

    [Fact]
    public void Values_are_checked_by_type_and_a_missing_required_value_blocks_only_the_submission()
    {
        Assert.Null(TenantDefinitionPolicy.ValueError(Field("n", TenantDefinitionPolicy.Number), "-12.5", null, null));
        Assert.Equal("invalid_number", TenantDefinitionPolicy.ValueError(Field("n", TenantDefinitionPolicy.Number), "12,5", null, null));
        Assert.Equal("invalid_date", TenantDefinitionPolicy.ValueError(Field("d", TenantDefinitionPolicy.Date), "05.12.2026", null, null));
        Assert.Equal("invalid_value", TenantDefinitionPolicy.ValueError(Field("b", TenantDefinitionPolicy.YesNo), "yes", null, null));
        var lookup = Field("p", TenantDefinitionPolicy.Lookup, list: "PRIORITY");
        Assert.Equal("unknown_code", TenantDefinitionPolicy.ValueError(lookup, "OLD", ["LOW"], null));
        // An inactive code stays valid on the record that already holds it.
        Assert.Null(TenantDefinitionPolicy.ValueError(lookup, "OLD", ["LOW"], ["OLD"]));
        var fields = new[] { Field("a", required: true), Field("b", required: true, active: false), Field("c") };
        Assert.Equal(["extra_field:a"], TenantDefinitionPolicy.MissingValues(fields, new Dictionary<string, string?>()));
        Assert.Empty(TenantDefinitionPolicy.MissingValues(fields, new Dictionary<string, string?> { ["a"] = "x" }));
    }

    [Fact]
    public void A_saved_report_uses_only_columns_of_its_active_source_and_known_roles()
    {
        var source = StandardReports.Find(StandardReports.CertificateDates)!;
        Assert.Empty(ReportDesignPolicy.Errors("FICTIONAL", new(["vesselCode", "expiryDate"], null, 30, "vesselCode"), source, ["master"], MembershipRoleBundles.Codes));
        var errors = ReportDesignPolicy.Errors(" ", new(["vesselCode", "nope"], Guid.Empty, 999, "expiryDate"), source, ["nobody"], MembershipRoleBundles.Codes);
        Assert.Equal(["name", "design.columns", "design.groupBy", "design.periodDays", "design.vesselId", "sharedRoles"], errors.Keys.ToArray());
        Assert.Equal(["unknown_code"], ReportDesignPolicy.Errors("x", new(["vesselCode"], null, null, null), StandardReports.Find("STD-03"), [], MembershipRoleBundles.Codes)["sourceReportId"]);
        // The fleet inventory has no period column.
        Assert.Equal(["out_of_range"], ReportDesignPolicy.Errors("x", new(["vesselCode"], null, 7, null), StandardReports.Find(StandardReports.FleetInventory), [], MembershipRoleBundles.Codes)["design.periodDays"]);
    }

    [Fact]
    public void Schedules_name_their_next_occurrence_in_UTC()
    {
        Assert.Equal(["required"], ReportDesignPolicy.ScheduleErrors("WEEKLY", 450, null, null)["weekday"]);
        Assert.Equal(["required"], ReportDesignPolicy.ScheduleErrors("MONTHLY", 450, null, 31)["monthDay"]);
        Assert.Equal(["not_allowed"], ReportDesignPolicy.ScheduleErrors("DAILY", 450, 1, null)["weekday"]);
        // 2026-12-05 is a Saturday.
        Assert.Equal(new DateTimeOffset(2026, 12, 6, 7, 30, 0, TimeSpan.Zero), ReportDesignPolicy.Next("DAILY", 450, null, null, Now));
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 7, 30, 0, TimeSpan.Zero), ReportDesignPolicy.Next("WEEKLY", 450, 1, null, Now));
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 8, 0, 0, TimeSpan.Zero), ReportDesignPolicy.Next("MONTHLY", 480, null, 1, Now));
        Assert.Equal(new DateTimeOffset(2026, 12, 5, 13, 0, 0, TimeSpan.Zero), ReportDesignPolicy.Next("DAILY", 780, null, null, Now));
    }

    [Fact]
    public void Grouping_keeps_unknown_as_its_own_group()
    {
        var groups = ReportDesignPolicy.Group([["A"], [null], ["A"], ["B"]], 0);
        Assert.Equal([("A", 2), ("B", 1), (null, 1)], groups.Select(g => (g.Group[0], g.Count)).ToArray());
    }

    [Fact]
    public void Branding_accepts_only_closed_palettes_and_a_short_text_mark()
    {
        Assert.Empty(TenantBrandingPolicy.Errors("FICTIONAL Denizcilik", "FD", "harbor", "system"));
        var errors = TenantBrandingPolicy.Errors("", "<svg>", "#ff0000", "neon");
        Assert.Equal(["displayName", "shortName", "palette", "mode"], errors.Keys.ToArray());
    }

    [Fact]
    public void Workbook_export_writes_inline_strings_and_never_a_formula()
    {
        var bytes = ImportWorkbook.Workbook(["vesselCode", "expiryDate"], [["=1+1", null], ["MV-1", "2027-01-01"]]);
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var sheet = reader.ReadToEnd();
        Assert.DoesNotContain("<f>", sheet);
        Assert.Contains("UNKNOWN", sheet);
        // The writer's output reads back through the bounded import reader.
        var table = ImportWorkbook.Parse(bytes);
        Assert.Equal(["vesselCode", "expiryDate"], table.Headers);
        Assert.Equal("MV-1", table.Rows[1][0]);
    }

    [Fact]
    [Trait("Requirement", "NP-10")]
    public void A_company_dataset_takes_no_vessel_and_a_delivery_is_retried_at_most_three_times()
    {
        var reviews = StandardReports.Find(StandardReports.ManagementReview)!;
        Assert.Equal(["not_allowed"], ReportDesignPolicy.Errors("FICTIONAL", new(["reviewNo"], Guid.NewGuid(), null, null), reviews, [], [])["design.vesselId"]);
        Assert.Empty(ReportDesignPolicy.Errors("FICTIONAL", new(["reviewNo", "state"], null, 30, "state"), reviews, [], []));
        Assert.Empty(ReportDesignPolicy.Errors("FICTIONAL", new(["vesselCode"], Guid.NewGuid(), null, null), StandardReports.Find(StandardReports.TugUtilization)!, [], []));
        Assert.Equal(3, ReportDesignPolicy.MaxDeliveryAttempts);
        Assert.True(ReportDesignPolicy.RetryAfter(1) < ReportDesignPolicy.RetryAfter(2));
        Assert.Equal(["PENDING", "SENT", "FAILED", "NOT_CONFIGURED"], ReportDesignPolicy.DeliveryStates);
    }

    [Fact]
    [Trait("Requirement", "NP-10")]
    public void A_failing_schedule_waits_longer_each_time_and_pauses_at_the_company_limit()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), ReportDesignPolicy.Backoff(1));
        Assert.Equal(TimeSpan.FromMinutes(10), ReportDesignPolicy.Backoff(2));
        Assert.Equal(TimeSpan.FromHours(24), ReportDesignPolicy.Backoff(30));
        Assert.Equal(TimeSpan.FromMinutes(5), ReportDesignPolicy.Backoff(-4));
        Assert.Equal(5, ReportDesignPolicy.FailuresBeforePause(null));
        Assert.Equal(5, ReportDesignPolicy.FailuresBeforePause(0));
        Assert.Equal(5, ReportDesignPolicy.FailuresBeforePause(21));
        Assert.Equal(3, ReportDesignPolicy.FailuresBeforePause(3));
        Assert.Equal((1, Now.AddMinutes(5), false), ReportDesignPolicy.AfterFailure(0, 3, Now));
        Assert.Equal((3, Now.AddMinutes(20), true), ReportDesignPolicy.AfterFailure(2, 3, Now));
        Assert.Equal(4, ReportDesignPolicy.PauseReasons.Length);
        Assert.Equal(CompanyRulePolicy.ApprovePermission, ReportDesignPolicy.ResumePermission);
        // The company rule kind: draft without a limit, submission needs 1..20.
        var rule = CompanyRuleContent.Empty with { Title = "FICTIONAL pause rule", Basis = Why };
        Assert.Contains(CompanyRulePolicy.ReportSchedule, CompanyRulePolicy.Kinds);
        Assert.Contains("minimum_present", CompanyRulePolicy.Missing(CompanyRulePolicy.ReportSchedule, rule));
        Assert.DoesNotContain("minimum_present", CompanyRulePolicy.Missing(CompanyRulePolicy.ReportSchedule, rule with { MinimumPresent = 5 }));
        Assert.True(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.ReportSchedule, rule with { MinimumPresent = 20 }));
        Assert.False(CompanyRulePolicy.ValidDraft(CompanyRulePolicy.ReportSchedule, rule with { MinimumPresent = 21 }));
    }
}
