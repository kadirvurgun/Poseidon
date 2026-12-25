using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// Rules the source documents leave to the company: which questions an assessment asks, who may approve, when a record may close.
// A rule is entered by one person and approved by another one. It says "defined by the company"; it is no expert approval and no legal text.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RuleItem([property: JsonRequired] string Key, string? Text, string? Area, bool? Required, bool? AllowNotApplicable,
    // Required evidence only: the title of the control the evidence belongs to.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Control = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? IntervalDays = null,
    // UXF-08: company lists only (ports, suppliers, permit work types, certificates...): the optional English wording of Text. Omitted when null,
    // so stored content without it reads and writes exactly as before.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TextEn = null)
{ public override string ToString() => nameof(RuleItem); }
// Exactly one of Role (a role bundle code, or PERMISSION_HOLDER for everybody with the approval permission) and PersonId.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RuleMandate(string? Role, Guid? PersonId, [property: JsonRequired] string[] Approvals);
// One shape for every kind; a field that the kind does not use stays empty.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CompanyRuleContent(string? Title, string? Basis, [property: JsonRequired] RuleItem[] Items, [property: JsonRequired] string[] AcceptableAreas, int? ValidityMinutes, bool? RequireDeparture,
    int? MinimumPresent, [property: JsonRequired] string[] RequiredInputs, [property: JsonRequired] RuleMandate[] Mandates, bool? ChairMayApproveMinutes, bool? ParticipantMayDecide, bool? VerifierMayEvaluate, int? PeriodMonths = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? RecoveryMinutes = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DataLossMinutes = null,
    // COPILOT_USE_RULE only: the model of the answer service; null is the server default. Whether it is in the catalogue of the server is checked by the API.
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Model = null)
{
    public static readonly CompanyRuleContent Empty = new(null, null, [], [], null, null, null, [], [], null, null, null);
    public override string ToString() => nameof(CompanyRuleContent);
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RuleAnswer([property: JsonRequired] string Key, [property: JsonRequired] string Answer, string? Note)
{ public override string ToString() => nameof(RuleAnswer); }

public static class CompanyRulePolicy
{
    public const string MocImpact = "MOC_IMPACT_METHOD", Arrival = "ARRIVAL_CHECKLIST", VoyageClosure = "VOYAGE_CLOSURE_RULE",
        Review = "GOVERNANCE_REVIEW_POLICY", Mandate = "GOVERNANCE_MANDATE_POLICY", Independence = "GOVERNANCE_INDEPENDENCE_POLICY",
        Cargo = "CARGO_RULE_SET", Culture = "SAFETY_CULTURE_METHOD", Value = "CUSTOMER_VALUE_METHOD", Copilot = "COPILOT_USE_RULE", Reporting = "CONFIDENTIAL_REPORTING_RULE",
        Ports = "PORT_LIST", Suppliers = "SUPPLIER_LIST",
        CyberSeverity = "CYBER_SEVERITY_SCALE", CyberResponse = "CYBER_RESPONSE_METHOD", CyberClosure = "CYBER_CLOSURE_RULE", CyberControls = "CYBER_REQUIRED_CONTROLS",
        CrewHandover = "CREW_HANDOVER_RULE", Certificates = "REQUIRED_CERTIFICATES", Evidence = "REQUIRED_EVIDENCE", Drills = "DRILL_INTERVAL_RULE", TugClosure = "TUG_JOB_CLOSURE_RULE",
        RecordCodes = "RECORD_BOOK_CODES", LoadLineMethods = "LOADLINE_METHODS",
        // PTW (50.01 Rev3 paragraph 152, N20, N31, PF02): the work types and the gas thresholds/retest interval are the company's, never a product default.
        PtwWorkTypes = "PTW_WORK_TYPES", PtwGasLimits = "PTW_GAS_LIMITS",
        // v6 IDEA-01..07 and RISK-06/07: the sources name no scoring criteria, anonymity rule or review interval; the company writes them.
        IdeaMethod = "IDEA_EVALUATION_METHOD", RiskReview = "RISK_REVIEW_INTERVAL",
        // QA RAD-005 m1/m2: the source names no age for the last check of a digital system and no exception for dotted firmware versions; the company sets both.
        CyberInventory = "CYBER_INVENTORY_RULE",
        // NP-11: ISM Code 5.1.5 asks for a periodic review by the Master and names no interval; the company sets one.
        SmsReview = "SMS_REVIEW_INTERVAL",
        // NP-02 (60.02 paragraph 172-181): the weather limits per type of towage work and the greatest age of a record. The source names none, so the company sets them.
        TugWeather = "TUG_WEATHER_LIMITS",
        // QA NP-01/02 finding 5: the hours of rest the company works with, never looser than MLC A2.3 and STCW A-VIII/1 (CrewRestRulePolicy).
        CrewRest = "CREW_REST_RULE",
        // NP-10 (55.01 paragraph:1178): how many failed scheduled runs in a row pause a report schedule (MinimumPresent, 1..20). Without an approved rule the product uses 5.
        ReportSchedule = "REPORT_SCHEDULE_RULE";
    public static readonly string[] Kinds = [MocImpact, Arrival, VoyageClosure, Review, Mandate, Independence, Cargo, Culture, Value, Copilot, Reporting, Ports, Suppliers,
        CyberSeverity, CyberResponse, CyberClosure, CyberControls, CrewHandover, Certificates, Evidence, Drills, TugClosure, RecordCodes, LoadLineMethods, PtwWorkTypes, PtwGasLimits, IdeaMethod, RiskReview, CyberInventory, SmsReview, TugWeather, CrewRest, ReportSchedule];
    // Lists of the company: a code and a name per entry, no question and no answer.
    // 62.01 paragraph:340 and 2461-2467: a draft is compared only under an approved method; the source names its shape but no approved method, so the company lists the ones it approved.
    public static bool IsList(string kind) => kind is Ports or Suppliers or CyberControls or Certificates or Evidence or RecordCodes or LoadLineMethods or PtwWorkTypes;
    public const string Draft = "DRAFT", Approved = "APPROVED", Superseded = "SUPERSEDED", Withdrawn = "WITHDRAWN";
    public static readonly string[] States = [Draft, Approved, Superseded, Withdrawn];
    public const string ReadPermission = "config.read", DraftPermission = "config.draft", ApprovePermission = "config.approve";
    public const string PermissionHolder = "PERMISSION_HOLDER";
    public const int MaxItems = 100, MaxListItems = 500, MaxMandates = 200, MaxValidityMinutes = 7 * 24 * 60, MaxCargoValidityMinutes = 90 * 24 * 60, MaxIntervalDays = 1830;

    // 50.01 §14 (180): the effects a change is assessed for.
    public static readonly string[] MocAreas = ["PERMITS", "OPERATIONS", "BARRIERS", "ISOLATIONS", "PEOPLE", "EQUIPMENT", "TRAINING", "REGULATORY"];
    // 60.01 paragraph 238-245: the points an arrival needs and for which this product has no record of its own.
    public static readonly string[] ArrivalAreas = ["safety", "emergency", "duty", "port", "pilotage", "cargo", "weather"];
    public static readonly string[] ArrivalComponents = ["crew", "technical", "statutory", .. ArrivalAreas];
    public static readonly string[] Approvals = ["PLAN", "MINUTES", .. ManagementReviewPolicy.DecisionKinds, "COMPLETION", "CLOSE"];
    public static readonly string[] CheckAnswers = ["YES", "NO", "UNKNOWN", "NOT_APPLICABLE"], ImpactAnswers = ["AFFECTED", "NOT_AFFECTED", "UNKNOWN"];

    // 62.03 §6-7: the questions of an independent person about the declared classification and about every kind of check on board.
    public const string CargoClassification = "CLASSIFICATION";
    public static readonly string[] CargoAreas = [CargoClassification, .. CargoObservationPolicy.Kinds], CargoForms = [.. CargoCasePolicy.Forms.Where(f => f != CargoCasePolicy.Unknown)];
    public const string ConfirmClassification = "CARGO_CLASSIFICATION", AcceptPass = "CARGO_PASS", AcceptNotApplicable = "CARGO_NOT_APPLICABLE";
    public static readonly string[] CargoApprovals = [ConfirmClassification, AcceptPass, AcceptNotApplicable];
    // 61.01 §41: the two texts of the protected channel.
    public const string PrivacyNotice = "PRIVACY_NOTICE", ReportingProcedure = "REPORTING_PROCEDURE";
    public static readonly string[] ReportingAreas = [PrivacyNotice, ReportingProcedure];
    public static readonly int[] Periods = [1, 3, 6, 12];
    // 63.06 CYP-010..012: the levels of a case, the questions before a containment or before none, and the questions before a case closes.
    public static readonly string[] SeverityAreas = ["LOW", "MEDIUM", "HIGH", "CRITICAL"];
    public const string Containment = "CONTAINMENT", OtAuthorisation = "OT_AUTHORISATION", NoContainment = "NO_CONTAINMENT";
    public static readonly string[] ResponseAreas = [Containment, OtAuthorisation, NoContainment];
    public static readonly string[] RestorationAreas = ["IMPACT", "RESTORATION"], ClosingAreas = ["MONITORING", "PERSONAL_DATA", "RETENTION"], ClosureAreas = [.. RestorationAreas, .. ClosingAreas];
    public const string ApproveContainment = "CYBER_CONTAINMENT", AuthoriseOt = "CYBER_OT_AUTHORISATION", ApproveNoContainment = "CYBER_NO_CONTAINMENT", ApproveRestoration = "CYBER_RESTORATION", ApproveClosure = "CYBER_CLOSURE";
    public static readonly string[] ResponseApprovals = [ApproveContainment, AuthoriseOt, ApproveNoContainment], ClosureApprovals = [ApproveRestoration, ApproveClosure];
    // CYP-008: a control, or the regular check of who has access. Both are codes of control records of the vessel.
    public const string ControlArea = "CONTROL", AccessReview = "ACCESS_REVIEW";
    public static readonly string[] ControlAreas = [ControlArea, AccessReview];
    // 52.01 §67: sources an approver may accept as unknown, with a written reason. An unknown source stays shown as unknown.
    public const string Suitability = "SUITABILITY", Travel = "TRAVEL";
    public static readonly string[] CrewSources = [Suitability, Travel];
    // Which vessels of the company need a certificate.
    public const string AllVessels = "ALL_VESSELS", Ships = "SHIPS", Tugs = "TUGS";
    public static readonly string[] CertificateAreas = [AllVessels, Ships, Tugs];
    public const int MaxObjectiveMinutes = 365 * 24 * 60;
    // CYBER_INVENTORY_RULE: at most one item, the largest age in days of the last check of a digital system; and, as an allowed case, four-part dotted
    // software versions ("2.1.0.4") in the software version field only. No item: no age limit. Nothing listed: dotted versions stay refused.
    public const string VerificationMaxAge = "VERIFICATION_MAX_AGE", DottedVersions = "DOTTED_SOFTWARE_VERSION";
    public static readonly string[] InventoryAreas = [VerificationMaxAge], InventoryAllowed = [DottedVersions];

    // The areas an item of this kind may name. Null: the kind has no areas.
    public static string[]? Areas(string kind) => kind switch { MocImpact => MocAreas, Arrival => ArrivalComponents, Cargo => CargoAreas, Culture => SafetyCulturePolicy.Measures, Value => CustomerValuePolicy.Measures, Reporting => ReportingAreas,
        CyberSeverity => SeverityAreas, CyberResponse => ResponseAreas, CyberClosure => ClosureAreas, CyberControls => ControlAreas, Certificates => CertificateAreas, Drills => SafetyRecordPolicy.Scenarios,
        // The source names no codes of the record books (62.02 paragraph:286-306): the company writes the ones of its books.
        RecordCodes => ShipRecordPolicy.Books, PtwGasLimits => PermitToWorkPolicy.GasLimitAreas, RiskReview => RiskPolicy.WorkTypes, CyberInventory => InventoryAreas, TugWeather => TugWeatherPolicy.Areas, CrewRest => CrewRestRulePolicy.Areas, _ => null };
    // What may be listed as covered: components a Master may accept, forms of cargo, counted kinds of reports, or record groups the assistant may use.
    public static string[] Covered(string kind) => kind switch { Arrival => ArrivalComponents, Cargo => CargoForms, Culture => SafetyCulturePolicy.Categories, Copilot => CopilotPolicy.Groups,
        // Systems of these levels need a restore test; sources an approver may accept as unknown.
        CyberControls => SeverityAreas, CrewHandover => CrewSources,
        // Whether an idea may be sent without the name of its submitter being shown.
        IdeaMethod => IdeaPolicy.Covered, CyberInventory => InventoryAllowed, _ => [] };
    // Inputs of a review, papers a ready cargo needs, or the answer services the company allows.
    public static string[] Inputs(string kind) => kind switch { Review => ManagementReviewPolicy.InputKinds, Cargo => CargoCasePolicy.Purposes, Copilot => CopilotPolicy.Providers, _ => [] };
    public static string[] ApprovalsOf(string kind) => kind switch { Mandate => Approvals, Cargo => CargoApprovals, CyberResponse => ResponseApprovals, CyberClosure => ClosureApprovals, _ => [] };
    private static bool HasItems(string kind) => kind is MocImpact or Arrival or VoyageClosure or Review or Cargo or Culture or Value or Reporting or CyberSeverity or CyberResponse or CyberClosure or CrewHandover or Drills or TugClosure or PtwGasLimits or IdeaMethod or RiskReview or SmsReview or TugWeather or CrewRest || IsList(kind);
    private static bool Measured(string kind) => kind is Culture or Value;
    // Texts, definitions and list entries are no questions: nobody answers them, so none of them is required.
    private static bool Asked(string kind) => kind != Review && kind != Reporting && kind != CyberSeverity && kind != Drills && kind != PtwGasLimits && kind != IdeaMethod && kind != RiskReview && kind != CyberInventory && kind != SmsReview && kind != TugWeather && kind != CrewRest && !Measured(kind) && !IsList(kind);
    private static bool MayNotApply(string kind) => kind is Arrival or VoyageClosure or Cargo or CyberResponse or CyberClosure or CrewHandover or TugClosure;
    private static bool Minimum(string kind, int value) => kind switch { Review or Value => value is >= 1 and <= ManagementReviewPolicy.MaxPeople, Culture => value is >= SafetyCulturePolicy.MinimumGroup and <= ManagementReviewPolicy.MaxPeople,
        ReportSchedule => value is >= 1 and <= ReportDesignPolicy.MaxFailuresBeforePause, _ => false };
    private static bool Validity(string kind, int value) => value >= 5 && value <= (kind switch { Arrival or TugWeather => MaxValidityMinutes, Cargo or CyberResponse or CyberClosure or CrewHandover => MaxCargoValidityMinutes, _ => 0 });
    private static bool Aged(string kind) => Measured(kind) || kind == CyberControls;
    private static bool Objective(string kind, int? value) => value == null || kind == CyberControls && value is >= 1 and <= MaxObjectiveMinutes;
    // Named by the rule: the person, a role of the person, or everybody who holds the permission of the step.
    public static bool Mandated(CompanyRuleContent c, string approval, Guid actor, IReadOnlyCollection<string> roles) => c.Mandates.Any(m => m.Approvals.Contains(approval) &&
        (m.PersonId == actor || m.Role == PermissionHolder || m.Role != null && roles.Contains(m.Role)));
    private static bool Unique<T>(IEnumerable<T> values) { var all = values.ToArray(); return all.Distinct().Count() == all.Length; }

    public static bool ValidDraft(string kind, CompanyRuleContent? c) => Kinds.Contains(kind) && c is { Items: not null, AcceptableAreas: not null, RequiredInputs: not null, Mandates: not null } &&
        (c.Title == null || RiskPolicy.TextShort(c.Title)) && (c.Basis == null || RiskPolicy.TextLong(c.Basis)) &&
        c.Items.Length <= (IsList(kind) ? MaxListItems : kind == SmsReview ? 1 : HasItems(kind) ? MaxItems : kind == CyberInventory ? 1 : 0) && c.Items.All(i => i != null && ManagementReviewPolicy.Key(i.Key) && (i.Text == null || RiskPolicy.TextShort(i.Text)) &&
            (i.Area == null || Areas(kind)?.Contains(i.Area) == true) && (i.AllowNotApplicable == null || MayNotApply(kind)) && (i.Required == null || Asked(kind)) && (i.Control == null || kind == Evidence && RiskPolicy.TextShort(i.Control)) &&
            (i.IntervalDays == null || kind is Drills or RiskReview or CyberInventory or SmsReview && i.IntervalDays is >= 1 and <= MaxIntervalDays) &&
            (kind != PtwGasLimits || i.Text == null || PermitToWorkPolicy.Decimal(i.Text, out _)) && (kind != TugWeather || i.Text == null || TugWeatherPolicy.Limit(i.Area, i.Text, out _)) && (kind != CrewRest || i.Text == null || i.Area == null || CrewRestRulePolicy.Valid(i.Area, i.Text)) &&
            (i.TextEn == null || IsList(kind) && RiskPolicy.TextShort(i.TextEn))) && Unique(c.Items.Select(i => i.Key)) &&
        c.AcceptableAreas.Length <= Covered(kind).Length && c.AcceptableAreas.All(Covered(kind).Contains) && Unique(c.AcceptableAreas) &&
        (c.ValidityMinutes == null || Validity(kind, c.ValidityMinutes.Value)) && (c.RequireDeparture == null || kind == VoyageClosure) &&
        (c.MinimumPresent == null || Minimum(kind, c.MinimumPresent.Value)) && (c.PeriodMonths == null || Aged(kind) && Periods.Contains(c.PeriodMonths.Value)) && Objective(kind, c.RecoveryMinutes) && Objective(kind, c.DataLossMinutes) &&
        (c.Model == null || kind == Copilot && CopilotPolicy.ValidModel(c.Model)) &&
        c.RequiredInputs.Length <= Inputs(kind).Length && c.RequiredInputs.All(Inputs(kind).Contains) && Unique(c.RequiredInputs) &&
        c.Mandates.Length <= (ApprovalsOf(kind).Length > 0 ? MaxMandates : 0) && c.Mandates.All(m => m is { Approvals: not null } && m.PersonId != Guid.Empty && (m.Role == null || m.PersonId == null) &&
            (m.Role == null || m.Role == PermissionHolder || MembershipRoleBundles.Codes.Contains(m.Role)) && m.Approvals.Length <= ApprovalsOf(kind).Length && m.Approvals.All(ApprovalsOf(kind).Contains) && Unique(m.Approvals)) &&
        Unique(c.Mandates.Where(m => m.Role != null || m.PersonId != null).Select(m => (m.Role, m.PersonId))) &&
        (kind == Independence || c.ChairMayApproveMinutes == null && c.ParticipantMayDecide == null && c.VerifierMayEvaluate == null);

    // What an approval still needs. An unanswered question stays unanswered; nothing has a default.
    public static string[] Missing(string kind, CompanyRuleContent c)
    {
        var missing = new List<string>();
        if (c.Title == null) missing.Add("title");
        if (c.Basis == null) missing.Add("basis");
        if (HasItems(kind) && c.Items.Length == 0) missing.Add("items");
        if (c.Items.Any(i => i.Text == null || kind == Evidence && i.Control == null || Areas(kind) != null && i.Area == null || Asked(kind) && i.Required == null || MayNotApply(kind) && i.AllowNotApplicable == null || kind is Drills or RiskReview or CyberInventory or SmsReview && i.IntervalDays == null)) missing.Add("item_incomplete");
        if (Asked(kind) && c.Items.Length > 0 && c.Items.All(i => i.Required != true)) missing.Add("required_item");
        if (kind == MocImpact && MocAreas.Any(a => c.Items.All(i => i.Area != a))) missing.Add("areas");
        if (kind == Arrival && ArrivalAreas.Any(a => c.Items.All(i => i.Area != a))) missing.Add("areas");
        if (kind == Reporting && ReportingAreas.Any(a => c.Items.All(i => i.Area != a))) missing.Add("areas");
        // Every kind of check has to be answered by the company; a check that nobody asked for is never "not needed".
        if (kind == Cargo && (CargoAreas.Any(a => c.Items.All(i => i.Area != a)) || c.Items.All(i => i.Area != CargoClassification || i.Required != true))) missing.Add("areas");
        if (kind is CyberSeverity or CyberControls && Areas(kind)!.Any(a => c.Items.All(i => i.Area != a))) missing.Add("areas");
        // A step without a required question would open by itself.
        if (kind is CyberResponse or CyberClosure && Areas(kind)!.Any(a => c.Items.All(i => i.Area != a || i.Required != true))) missing.Add("areas");
        // One interval per scenario; a scenario without one has no due date (61.02 §10).
        // One review interval per work type; a work type without one has no review date and is shown as unknown.
        if (kind == RiskReview && c.Items.Where(i => i.Area != null).GroupBy(i => i.Area).Any(g => g.Count() > 1)) missing.Add("work_types");
        if (kind == IdeaMethod && c.Items.Length > IdeaPolicy.MaxCriteria) missing.Add("criteria");
        if (kind == Drills && c.Items.Where(i => i.Area != null).GroupBy(i => i.Area).Any(g => g.Count() > 1)) missing.Add("scenarios");
        // One definition per measure; safety culture needs its three fixed measures (61.01 §43).
        if ((Measured(kind) || kind == CyberSeverity) && c.Items.Where(i => i.Area != null).GroupBy(i => i.Area).Any(g => g.Count() > 1) || kind == Culture && SafetyCulturePolicy.Measures.Any(a => c.Items.All(i => i.Area != a))) missing.Add("measures");
        // One value per threshold; together they must be a usable profile (O2 lower below upper, a whole retest interval of at most a day).
        if (kind == PtwGasLimits && (PermitToWorkPolicy.GasLimitAreas.Any(a => c.Items.Count(i => i.Area == a) != 1) || PermitToWorkPolicy.Limits(c.Items.Select(i => (i.Area, i.Text))) == null)) missing.Add("limits");
        // Either all five limits of a type of work or none of it; a type without limits stays unknown.
        if (kind == TugWeather && (TugWeatherPolicy.Limits(c.Items.Select(i => (i.Area, i.Text))) == null || TugWeatherPolicy.Times(c.Items.Select(i => (i.Area, i.Text))) == null) ||
            kind == CrewRest && CrewRestRulePolicy.Rule(Guid.Empty, 0, c.Items.Select(i => (i.Area, i.Text)).Where(i => i.Area is not (CrewRestRulePolicy.CountMethod or CrewRestRulePolicy.CountReference or CrewRestRulePolicy.Shortest))
                .Append((CrewRestRulePolicy.CountMethod, CrewRestRulePolicy.AnyMoment)).Append((CrewRestRulePolicy.CountReference, "-")).Append((CrewRestRulePolicy.Shortest, "1"))) == null) missing.Add("limits");
        // How the 24 hours are counted is chosen by the company, with the guidance it follows; nothing is chosen for it.
        if (kind == CrewRest && !CrewRestRulePolicy.HasMethod(c.Items.Select(i => (i.Area, i.Text)))) missing.Add("count_method");
        if (kind == CrewRest && !CrewRestRulePolicy.HasShortest(c.Items.Select(i => (i.Area, i.Text)))) missing.Add("shortest_period");
        if (kind is Cargo or Culture or Copilot or CyberControls && c.AcceptableAreas.Length == 0) missing.Add("covered");
        if (kind == Copilot && c.RequiredInputs.Length == 0) missing.Add("answer_service");
        if (Aged(kind) && c.PeriodMonths == null) missing.Add("period");
        if (kind is Arrival or Cargo or CyberResponse or CyberClosure or CrewHandover or TugWeather && c.ValidityMinutes == null) missing.Add("validity");
        if (kind == CyberControls && (c.RecoveryMinutes == null || c.DataLossMinutes == null)) missing.Add("objectives");
        if (kind == VoyageClosure && c.RequireDeparture == null) missing.Add("require_departure");
        if ((kind == Review || Measured(kind) || kind == ReportSchedule) && c.MinimumPresent == null) missing.Add("minimum_present");
        if (ApprovalsOf(kind).Length > 0 && (c.Mandates.Length == 0 || c.Mandates.Any(m => m.Role == null && m.PersonId == null || m.Approvals.Length == 0))) missing.Add("mandates");
        if (ApprovalsOf(kind).Any(a => c.Mandates.All(m => !m.Approvals.Contains(a)))) missing.Add("mandate_coverage");
        if (kind == Independence && (c.ChairMayApproveMinutes == null || c.ParticipantMayDecide == null || c.VerifierMayEvaluate == null)) missing.Add("independence_answers");
        return [.. missing];
    }

    // The person who approves never wrote the draft. A withdrawn rule closes its step again; records keep the version they used.
    // selfApproval (SYSADMIN-02, SystemAdministratorSelfApproval): the tenant's system administrator may approve its own rule.
    // The rules a departure or a GO rests on are always approved by a second person, also where the company lets its administrator approve the own rules: one person could otherwise loosen a limit and then
    // decide below it. Such a rule that one person approved earlier judges nothing.
    public static bool SecondPersonOnly(string kind) => kind is TugWeather or CrewRest or Drills or Certificates;
    public static string? Decide(string state, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, string[] missing, bool selfApproval = false) =>
        decision is not ("APPROVE" or "WITHDRAW") || !RiskPolicy.Reason(reason) ? "invalid_request" : decision == "WITHDRAW" ? state is Draft or Approved ? null : "invalid_state" :
        state != Draft ? "invalid_state" : actor == Guid.Empty || authors.Contains(actor) && !selfApproval ? "separation_of_duties" : missing.Length > 0 ? "rule_incomplete" : null;

    // UXF-04: a draft that nobody wants is discarded by a person who may enter rules. It is never erased (the guard keeps every revision and its
    // writers for separation of duties): it ends as WITHDRAWN with this reason code. An approved or ended revision is never discarded.
    public const string DiscardedReason = "DRAFT_DISCARDED";
    // QA PR #82: only the person who saved the draft last, or a holder of the approval right (config.approve), discards it; anyone else is refused.
    public static string? Discard(string state, Guid actor, Guid draftAuthor, bool approver) => actor == Guid.Empty ? "separation_of_duties" : state != Draft ? "invalid_state" :
        actor == draftAuthor || approver ? null : "permission_denied";

    // Exactly one answer for every item. A "no", an effect and "not applicable" are explained; "not applicable" only where the rule allows it.
    public static bool ValidAnswers(RuleItem[] items, RuleAnswer[]? answers, string[] allowed) => answers != null && answers.Length == items.Length && answers.All(a => a != null && allowed.Contains(a.Answer) &&
        (a.Note == null || RiskPolicy.TextLong(a.Note)) && (a.Note != null || a.Answer is "YES" or "NOT_AFFECTED" or "UNKNOWN") && items.Any(i => i.Key == a.Key && (a.Answer != "NOT_APPLICABLE" || i.AllowNotApplicable == true))) &&
        Unique(answers.Select(a => a.Key));
    // Required items that still stop the step: unknown for an effect, anything but yes or an allowed "not applicable" for a check.
    public static string[] Open(RuleItem[] items, RuleAnswer[] answers) => [.. items.Where(i => i.Required == true && answers.Single(a => a.Key == i.Key).Answer is "NO" or "UNKNOWN").Select(i => i.Key)];
}
