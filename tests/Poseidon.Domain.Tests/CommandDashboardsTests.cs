using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// SCREENS-COMMAND: 13.05 screens 5-14, 68 and 126; 61.03 §14-27. SCREENS-READONLY-A: 17 vessel and operation screens.
// SCREENS-READONLY-B: 9 document, evidence, integration, decision, offline, review, pilot and cyber screens.
// SCREENS-COMPLIANCE-2: 12 certificate, survey, audit and environmental screens. AUTHORED; execution DEFERRED.
public sealed class CommandDashboardsTests
{
    private static CommandRow Row(string section, DateOnly? due = null, DateTimeOffset? at = null, string? severity = null) =>
        new(section, "FictionalRow", Guid.NewGuid(), null, null, null, "OPEN", severity, due, at, [], null);

    [Fact]
    public void Registry_names_only_known_sections_metrics_and_screens()
    {
        Assert.Equal(64, CommandDashboards.Screens.Select(s => s.Id).Distinct().Count());
        Assert.Equal(CommandDashboards.Sections.Length, CommandDashboards.Sections.Select(s => s.Key).Distinct().Count());
        Assert.All(CommandDashboards.Screens, screen => {
            Assert.Equal(screen.Sections.Length, screen.Sections.Distinct().Count());
            Assert.All(screen.Sections, key => CommandDashboards.Section(key));
            // A screen opens only through a real, shown list; a source that does not exist never opens one.
            Assert.All(screen.Anchors, key => { Assert.Contains(key, screen.Sections); Assert.True(CommandDashboards.Section(key).Configured); });
            Assert.All(screen.Metrics, id => Assert.Contains(id, MetricRegistry.Operational));
        });
        Assert.Null(CommandDashboards.Find("Master-Dashboard"));
        Assert.Null(CommandDashboards.Find(null));
    }

    [Fact]
    public void Role_screens_differ_by_their_work_lists_and_the_crew_screen_holds_own_records_only()
    {
        Assert.Equal(CommandDashboards.Screens.Length, CommandDashboards.Screens.Select(s => s.VesselType + ':' + string.Join(',', s.Sections.Order())).Distinct().Count());
        Assert.All(CommandDashboards.Find("crew-dashboard")!.Sections, key => Assert.Equal("OWN", CommandDashboards.Section(key).Group));
        Assert.All(CommandDashboards.Find("admin-dashboard")!.Sections, key => Assert.Equal("ADMINISTRATION", CommandDashboards.Section(key).Group));
        Assert.All(CommandDashboards.Find("mobile-operations")!.Sections, key => Assert.Equal("OWN", CommandDashboards.Section(key).Group));
        Assert.All(CommandDashboards.Find("mobile-task-center")!.Sections, key => Assert.Equal("OWN", CommandDashboards.Section(key).Group));
        Assert.DoesNotContain(CommandDashboards.Screens.Where(s => s.Scope != CommandDashboards.Self).SelectMany(s => s.Sections), key => CommandDashboards.Section(key).Group == "OWN");
    }

    // SCREENS-READONLY-A: the ship, arrival, COLREG and type screens state what is missing and never own a verdict.
    [Fact]
    public void Vessel_and_operation_screens_cover_one_kind_and_name_their_missing_sources()
    {
        string[] missing(string id) => CommandDashboards.Find(id)!.Sections.Where(k => !CommandDashboards.Section(k).Configured).ToArray();
        Assert.Equal(["vessel_position"], missing("voyage-live"));
        Assert.Empty(missing("arrival-readiness"));
        Assert.Equal(["navigation_observation", "vessel_position"], missing("colreg-navigation"));
        Assert.Empty(missing("watch-handover"));
        Assert.Equal(["environmental_record_book"], missing("environmental-ops"));
        Assert.Equal(["operation_plan"], missing("ship-operations"));
        Assert.Equal(CommandDashboards.TugMode, CommandDashboards.Find("tug-workspace")!.Mode);
        Assert.Null(CommandDashboards.Find("my-vessel")!.Mode); Assert.Null(CommandDashboards.Find("vessel-type-hub")!.Mode);
        var types = CommandDashboards.Screens.Where(s => s.VesselType != null).ToArray();
        Assert.Equal(6, types.Select(s => s.VesselType).Distinct().Count());
        Assert.All(types, s => { Assert.Equal(CommandDashboards.ShipMode, s.Mode); Assert.Contains("vessel_types_missing", s.Sections); Assert.Contains("type_profile", s.Sections); });
        Assert.All(CommandDashboards.Screens, s => Assert.All(s.Facts, f => Assert.Contains(f, VesselProfileFieldPolicy.Paths)));
    }

    // SCREENS-READONLY-B: each screen names the source it does not have, and a company screen holds company records only.
    [Fact]
    public void Document_decision_and_pilot_screens_name_their_missing_sources_and_keep_decisions_out_of_the_queue()
    {
        string[] missing(string id) => CommandDashboards.Find(id)!.Sections.Where(k => !CommandDashboards.Section(k).Configured).ToArray();
        Assert.Equal(["knowledge_review"], missing("controlled-knowledge"));
        Assert.Equal(["evidence_set"], missing("evidence-quality"));
        Assert.Equal(["connector_events"], missing("integration-hub")); Assert.Equal(["connector_events"], missing("integration-events"));
        // Definitions are maintained on their own screens; the hub and the exchange list hold records only and no definition list as a queue.
        Assert.False(CommandDashboards.Find("integration-events")!.Queue);
        Assert.All(new[] { "import_batches", "reconciliations", "assurance_imports", "offline_receipts", "invitation_deliveries" }, key => Assert.Equal(CommandDashboards.Record, CommandDashboards.Section(key).Kind));
        Assert.Equal(["workflow_tasks", "ai_suggestions"], missing("decision-center"));
        Assert.Equal(["device_queue", "equipment_labels"], missing("mobile-operations"));
        Assert.Equal(["release_records"], missing("production-readiness"));
        Assert.Empty(missing("cyber-incident"));
        // SCREENS-CYBER: the records exist, the set of required controls and the recovery sources do not.
        Assert.All(new[] { "cyber-control", "cyber-readiness", "cyber-readiness-dashboard" }, id => Assert.Equal(["cyber_requirements"], missing(id)));
        Assert.All(new[] { "pilot-mode", "production-readiness" }, id => Assert.All(CommandDashboards.Find(id)!.Sections, key => Assert.Equal("ADMINISTRATION", CommandDashboards.Section(key).Group)));
        Assert.All(CommandDashboards.Sections.Where(s => s.Key.EndsWith("_decisions", StringComparison.Ordinal)), s => Assert.Equal(CommandDashboards.Record, s.Kind));
        // Screens whose record does not exist in the product are not offered under another name.
        Assert.All(new[] { "connector-catalog", "integration-mapping", "recommendation-inbox", "recognition-review", "future-regulation-sandbox", "seven-minute-demo", "qr-asset-scan", "workflow-engine", "commercial-packages" },
            id => Assert.Null(CommandDashboards.Find(id)));
    }

    // SCREENS-COMPLIANCE-2: a certificate screen names the records it does not have; none of them can look complete or ready.
    [Fact]
    public void Certificate_and_audit_screens_name_their_missing_sources()
    {
        string[] missing(string id) => CommandDashboards.Find(id)!.Sections.Where(k => !CommandDashboards.Section(k).Configured).ToArray();
        Assert.Equal(["required_certificates", "authority_inspections"], missing("psc-readiness-2026"));
        Assert.Equal(["required_certificates"], missing("statutory-readiness"));
        Assert.Equal(["required_certificates"], missing("cert-document-register"));
        Assert.Equal(["authority_inspections", "approved_lessons"], missing("inspection-memory"));
        Assert.Equal(["audit_programme"], missing("assurance-review"));
        Assert.Equal(["auditor_assignment"], missing("auditor-mode"));
        Assert.Equal(["ism_company_records"], missing("ism-certification"));
        Assert.Equal(["dmlc_records"], missing("mlc-certification"));
        Assert.Equal(["security_records"], missing("isps-security"));
        Assert.Equal(["ballast_records"], missing("bwm-compliance"));
        Assert.Equal(["loadline_measurement"], missing("loadline-control"));
        Assert.Equal(["environmental_record_book"], missing("environmental-records"));
        // Security plans are no source of any screen.
        Assert.DoesNotContain(CommandDashboards.Find("isps-security")!.Sections, k => k.StartsWith("documents_", StringComparison.Ordinal));
    }

    // SCREENS-CARGO: the cargo screens show declared files; the rule set and the emergency content stay named as missing.
    [Fact]
    public void Cargo_screens_name_the_missing_rules_and_emergency_content()
    {
        string[] missing(string id) => CommandDashboards.Find(id)!.Sections.Where(k => !CommandDashboards.Section(k).Configured).ToArray();
        Assert.All(new[] { "cargo-applicability", "imdg-control", "bulk-cargo-readiness" }, id => Assert.Equal(["cargo_rules"], missing(id)));
        Assert.Equal(["cargo_response_content"], missing("dangerous-goods-response"));
        Assert.All(new[] { "cargo-applicability", "imdg-control", "bulk-cargo-readiness", "dangerous-goods-response" }, id => {
            var screen = CommandDashboards.Find(id)!; Assert.Equal((CommandDashboards.VesselRequired, CommandDashboards.ShipMode, false), (screen.Scope, screen.Mode, screen.Queue)); Assert.Empty(screen.Metrics);
        });
        // A file is recorded information: it never enters a work queue or an open task count.
        Assert.All(new[] { "cargo_cases", "cargo_packaged", "cargo_bulk", "cargo_response" }, key => Assert.Equal(CommandDashboards.Record, CommandDashboards.Section(key).Kind));
    }

    // SCREENS-REMAINING-A: agreements, wages, complaints, inspections and medical care have no store, so they are named as missing.
    [Fact]
    public void Task_and_welfare_screens_name_the_records_the_product_does_not_hold()
    {
        string[] missing(string id) => CommandDashboards.Find(id)!.Sections.Where(k => !CommandDashboards.Section(k).Configured).ToArray();
        Assert.Equal(["assigned_work_orders", "crew_training", "device_queue"], missing("mobile-task-center"));
        Assert.Equal(["employment_agreements", "wage_repatriation", "onboard_complaints", "welfare_inspections", "medical_access", "dmlc_records"], missing("seafarer-welfare"));
        var welfare = CommandDashboards.Find("seafarer-welfare")!;
        Assert.Equal(CommandDashboards.ShipMode, welfare.Mode); Assert.Empty(welfare.Metrics);
        // Crew terms and duty records are recorded information: they never enter a work queue or an open task count.
        Assert.All(new[] { "crew_terms", "rest_records" }, key => Assert.Equal(CommandDashboards.Record, CommandDashboards.Section(key).Kind));
        Assert.DoesNotContain(welfare.Sections, key => key.StartsWith("safety_", StringComparison.Ordinal));
    }

    // SCREENS-REMAINING-B: a screen without an approved source says so; none of them holds a score, a prediction, a price or an answer.
    [Fact]
    public void Remaining_screens_name_what_nobody_records_or_approved()
    {
        string[] missing(string id) => CommandDashboards.Find(id)!.Sections.Where(k => !CommandDashboards.Section(k).Configured).ToArray();
        Assert.Equal(["coordination_case", "shore_support", "dpa_receipts", "vessel_position"], missing("safety-digital-twin"));
        Assert.Equal(["ai_use_cases", "ai_models", "ai_suggestions"], missing("regulatory-ai-governance"));
        Assert.Equal(["value_baseline", "value_measurement", "package_catalogue"], missing("customer-value"));
        Assert.Equal(["copilot_answers", "ai_suggestions"], missing("poseidon-copilot"));
        // The three culture metrics are published together or not at all, and no safety event is counted for them.
        var culture = CommandDashboards.Find("safety-culture-pulse")!; Assert.Equal(culture.Sections, missing("safety-culture-pulse")); Assert.Empty(culture.Anchors);
        foreach (var id in new[] { "safety-digital-twin", "regulatory-ai-governance", "safety-culture-pulse", "customer-value", "poseidon-copilot" })
        { var s = CommandDashboards.Find(id)!; Assert.Empty(s.Metrics); Assert.False(s.Queue); }
        Assert.Null(CommandDashboards.Find("safety-digital-twin")!.Mode);
    }

    [Theory]
    [InlineData("ism_certificates", "Safety Management Certificate", true)]
    [InlineData("ism_certificates", "Emniyetli Yönetim Sertifikası", true)]
    [InlineData("ism_certificates", "Document of Compliance", false)]
    [InlineData("ism_certificates", "Prism certificate", false)]
    [InlineData("mlc_certificates", "MLC, 2006", true)]
    [InlineData("mlc_certificates", "Denizcilik Çalışma Sertifikası", true)]
    [InlineData("security_certificates", "International Ship Security Certificate", true)]
    [InlineData("security_certificates", "Social security card", false)]
    [InlineData("ballast_certificates", "Balast Suyu Yönetimi Sertifikası", true)]
    [InlineData("ballast_certificates", "Ballast pump test", false)]
    [InlineData("loadline_certificates", "International Load-Line Certificate", true)]
    [InlineData("loadline_certificates", "YÜKLEME SINIRI SERTİFİKASI", true)]
    [InlineData("marpol_certificates", "IOPP", true)]
    [InlineData("marpol_certificates", "Oil bunker insurance", false)]
    [InlineData("marpol_certificates", " ", false)]
    [InlineData("marpol_certificates", null, false)]
    public void Certificate_family_is_read_only_from_whole_declared_words(string section, string? declared, bool expected)
    {
        Assert.True(CertificateFamilies.Known(section));
        Assert.Equal(expected, CertificateFamilies.Matches(section, null, declared));
        Assert.False(CertificateFamilies.Known("certificate_register"));
    }

    [Theory]
    [InlineData("Oil tanker", "TANKER,OIL_TANKER")]
    [InlineData("Crude-oil TANKER", "TANKER,OIL_TANKER")]
    [InlineData("Oil/chemical tanker", "TANKER,OIL_TANKER,CHEMICAL_TANKER")]
    [InlineData("Kimyasal tanker", "TANKER,CHEMICAL_TANKER")]
    [InlineData("petrol tankeri", "TANKER,OIL_TANKER")]
    [InlineData("LNG carrier", "TANKER,GAS_TANKER")]
    [InlineData("gaz tankeri", "TANKER,GAS_TANKER")]
    [InlineData("LPG carrier", "TANKER,GAS_TANKER")]
    [InlineData("Liquefied petroleum gas carrier", "TANKER,GAS_TANKER")]
    [InlineData("Liquefied Petroleum Gas (LPG) tanker", "TANKER,GAS_TANKER")]
    [InlineData("Sıvılaştırılmış petrol gazı tankeri", "TANKER,GAS_TANKER")]
    [InlineData("Petroleum tanker", "TANKER,OIL_TANKER")]
    [InlineData("Oil and petroleum gas carrier", "TANKER,OIL_TANKER,GAS_TANKER")]
    [InlineData("Bulk carrier", "BULK")]
    [InlineData("dökme yük gemisi", "BULK")]
    [InlineData("Container ship", "CONTAINER")]
    [InlineData("KONTEYNER GEMİSİ", "CONTAINER")]
    // Not recognised or uncertain text stays unmatched; nothing is inferred from a similar word.
    [InlineData("General cargo", "")]
    [InlineData("Not a tanker", "")]
    [InlineData("Non-tanker", "")]
    [InlineData("Tankership support", "")]
    [InlineData("Oil", "")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Type_workspace_is_chosen_only_by_the_words_of_the_recorded_type(string? declared, string expected)
    {
        Assert.Equal(expected, string.Join(',', VesselTypeWorkspaces.Match(false, declared)));
        // The recorded vessel kind decides for a tug; its free text never moves it to a ship type.
        Assert.Equal([VesselTypeWorkspaces.Tug], VesselTypeWorkspaces.Match(true, declared));
    }

    [Fact]
    public void Queue_orders_by_due_date_then_age_never_by_severity_and_excludes_recorded_decisions()
    {
        var at = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var late = Row("safety_actions", new(2026, 12, 20), at); var soon = Row("safety_actions", new(2026, 12, 5), at.AddDays(1));
        var old = Row("risk_reviews", at: at.AddDays(-9)); var critical = Row("safety_events_triage", at: at, severity: "CRITICAL");
        var decision = Row("departure_decisions", new(2026, 1, 1), at);
        Assert.Equal([soon.SourceId, late.SourceId, old.SourceId, critical.SourceId], CommandDashboards.Queue([critical, decision, old, late, soon]).Select(r => r.SourceId));
        Assert.Equal(CommandDashboards.MaxRows, CommandDashboards.Queue(Enumerable.Range(0, 40).Select(_ => Row("risk_reviews"))).Length);
    }

    [Fact]
    public void Due_and_decision_reasons_state_facts_and_never_declare_a_current_release()
    {
        var today = new DateOnly(2026, 12, 4);
        Assert.Equal([CommandDashboards.Overdue], CommandDashboards.DueReasons(today.AddDays(-1), today));
        Assert.Empty(CommandDashboards.DueReasons(today, today));
        Assert.Empty(CommandDashboards.DueReasons(null, today));
        Assert.Equal(CommandDashboards.WindowPassed, CommandDashboards.DecisionReason(today.AddDays(-1), today));
        Assert.Equal(CommandDashboards.CurrentUseNotChecked, CommandDashboards.DecisionReason(today, today));
    }

    [Fact]
    public void Vessel_address_rule_covers_vessel_screens_only()
    {
        Assert.Equal(["fleet-dashboard", "crew-dashboard", "admin-dashboard", "mobile-operations", "pilot-mode", "production-readiness", "mobile-task-center", "safety-culture-pulse", "customer-value"], CommandDashboards.Screens.Where(s => !CommandDashboards.VesselHref(s.Id)).Select(s => s.Id));
        Assert.False(CommandDashboards.VesselHref("today"));
    }
}
