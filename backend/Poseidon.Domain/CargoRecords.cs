using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// SCREENS-CARGO (62.03; 61.02 §17). The declaration file of one shipment on one ship: what a person read on a paper, word for word.
// The product holds no IMDG, IMSBC, Grain, IBC or IGC content, no segregation table and no manifest service, and checks no value against a limit.
// A confirmed, passed, not applicable or ready result needs the approved cargo rule set of the company and a person the rule names for the step.

// Values are decimal text so that the number of the paper is kept as written. An empty value is unknown, never zero.
public sealed record CargoTemperature(string Kind, string? Value, string Unit, string Quality);
public sealed record CargoAmount(string Basis, string? Value, string Unit);
public sealed record CargoPackage(string Type, int? Count);
public sealed record CargoUnit(string IdentifierKind, string Identifier, string? Seal, string? Position);
// One paper or test result. Lot, method, sampling time and measure belong to bulk evidence only. DocumentId: the same paper in the controlled documents.
// NoExpiry: the paper itself says that it has no end date. Without it an empty ValidUntil is an unknown end date, never an endless one.
public sealed record CargoDocument(string Purpose, string Reference, string? Edition, string? Issuer, DateOnly? IssuedOn, DateOnly? ValidUntil, Guid? DocumentId,
    string? Lot, string? Method, DateTimeOffset? SampledAt, string? Measure, string? MeasureUnit, bool? NoExpiry = null);
public sealed record CargoDetails(string? UnNumber, string? ProperShippingName, string? ClassCode, string[] SubsidiaryRisks, string PackingGroup, string MarinePollutant, string? HazardCategory, string? PollutionCategory,
    string? BulkSchedule, string? GrainProfile, string? ResponsibleRole, string? Remarks, CargoTemperature[] Temperatures, CargoAmount[] Amounts, CargoPackage[] Packages, CargoDocument[] Documents);
public sealed record CargoLogistics(Guid? VoyageId, string? ReportedStowage, CargoUnit[] Units);
public sealed record CargoContent(string Code, string CargoName, string Form, string DeclaredBy, DateTimeOffset? DeclaredAt, CargoDetails Details, CargoLogistics Logistics);

public static partial class CargoCasePolicy
{
    public const string ReadPermission = "cargo.case.read", DetailPermission = "cargo.detail.read", LogisticsPermission = "cargo.logistics.read", WritePermission = "cargo.case.write",
        RetractionPermission = "cargo.retraction.verify", ResponsePermission = "emergency.dangerous_goods_response.read";
    public const string Unknown = "UNKNOWN";
    public const string Packaged = "PACKAGED", SolidBulk = "SOLID_BULK";
    public static readonly string[] Forms = [Unknown, Packaged, SolidBulk, "LIQUID_BULK", "GAS_BULK", "OTHER"];
    public static readonly string[] PackingGroups = [Unknown, "I", "II", "III", "NOT_ASSIGNED"], Choices = [Unknown, "YES", "NO"];
    public static readonly string[] TemperatureKinds = ["FLASH_POINT", "CONTROL", "EMERGENCY", "OTHER_SOURCE"], TemperatureUnits = ["CELSIUS", "KELVIN"], Qualities = ["DECLARED", "MEASURED", "MISSING", "DISPUTED"];
    public static readonly string[] Bases = ["GROSS", "NET", "OTHER"], IdentifierKinds = [Unknown, Iso6346, "OTHER"];
    public const string Iso6346 = "ISO6346", Declaration = "DECLARATION", Ems = "EMS", Mfag = "MFAG";
    public static readonly string[] BulkPurposes = ["SHIPPER_DECLARATION", "SCHEDULE", "SAMPLING", "LAB_RESULT", "MOISTURE_SOURCE", "TML_SOURCE", "GRAIN_AUTHORISATION", "APPROVED_STABILITY_RESULT", "LOADING_PLAN"];
    public static readonly string[] ResponsePurposes = [Ems, Mfag, "SDS", "RESPONSE_PLAN"];
    public static readonly string[] Purposes = [Declaration, "PACKING_CERTIFICATE", "MANIFEST", "STOWAGE_PLAN", "CLASSIFICATION", "COMPATIBILITY", .. ResponsePurposes, .. BulkPurposes, "OTHER_SOURCE"];

    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Closed = "CLOSED", RetractionRequested = "RETRACTION_REQUESTED", Retracted = "RETRACTED";
    public static readonly string[] States = [Draft, Submitted, Closed, RetractionRequested, Retracted];
    public const string Save = "SAVE", Submit = "SUBMIT", Correct = "CORRECT", Close = "CLOSE", Reopen = "REOPEN", RequestRetraction = "REQUEST_RETRACTION", AcceptRetraction = "ACCEPT_RETRACTION", RejectRetraction = "REJECT_RETRACTION",
        Review = "REVIEW_CLASSIFICATION", Observe = "OBSERVE", ReviewObservation = "REVIEW_OBSERVATION";
    public static readonly string[] Actions = [Submit, Correct, Close, Reopen, RequestRetraction], RetractionDecisions = [AcceptRetraction, RejectRetraction];
    public static readonly string[] RevisionActions = [Save, .. Actions, .. RetractionDecisions, Review, Observe, ReviewObservation];
    // Writing, submitting, correcting and asking for a retraction make an account an author of the file for good.
    public static readonly string[] AuthorActions = [Save, Submit, Correct, RequestRetraction];
    public static readonly string[] Causes = ["DUPLICATE", "WRONG_VESSEL", "NOT_OCCURRED", "ERRONEOUS_SOURCE"];

    // prior: the state in which the retraction was asked for; a refused request returns to it.
    public static string? Next(string state, string action, string? prior = null) => (state, action) switch {
        (Draft, Submit) => Submitted,
        (Submitted, Correct) => Draft,
        (Submitted, Close) => Closed,
        (Closed, Reopen) => Submitted,
        (Draft or Submitted, RequestRetraction) => RetractionRequested,
        (RetractionRequested, AcceptRetraction) => Retracted,
        (RetractionRequested, RejectRetraction) => prior is Draft or Submitted ? prior : null,
        _ => null
    };
    public static bool NeedsReason(string action) => action != Submit;
    public static bool Open(string state) => state is Draft or Submitted or RetractionRequested;

    [GeneratedRegex(@"^-?(0|[1-9][0-9]{0,11})(\.[0-9]{1,6})?\z", RegexOptions.CultureInvariant)] private static partial Regex Decimal();
    [GeneratedRegex(@"^[0-9]{4}\z", RegexOptions.CultureInvariant)] private static partial Regex FourDigits();
    [GeneratedRegex(@"^[A-Z]{3}[UJZ][0-9]{7}\z", RegexOptions.CultureInvariant)] private static partial Regex Container();
    public static bool IsDecimal(string? value, bool signed) => value == null || Decimal().IsMatch(value) && (signed || value[0] != '-');
    // The shape of a UN number only. Four digits prove neither that the number exists nor that it fits the cargo.
    public static bool UnShape(string? value) => value == null || FourDigits().IsMatch(value);

    // ISO 6346: letters count 10 to 38 without the multiples of 11, every position weighs twice the one before, modulo 11, ten counts as zero.
    public static bool ContainerNumber(string value)
    {
        if (!Container().IsMatch(value)) return false;
        var sum = 0;
        for (var i = 0; i < 10; i++) {
            var c = value[i]; var worth = c - '0';
            if (c >= 'A') { worth = 10 + c - 'A'; worth += (worth - 1) / 10; }
            sum += worth << i;
        }
        return sum % 11 % 10 == value[10] - '0';
    }

    // What the file does not say yet. A gap is shown, it never means "not dangerous" or "not needed" and it does not stop a submission.
    public static string[] Missing(CargoContent c, bool details, bool logistics)
    {
        var missing = new List<string>(); var d = c.Details;
        void Need(bool present, string field) { if (!present) missing.Add(field); }
        void Paper(string purpose) => Need(d.Documents.Any(x => x.Purpose == purpose), "DOCUMENT_" + purpose);
        Need(c.Form != Unknown, "form"); Need(c.DeclaredAt != null, "declaredAt");
        if (details) {
            Need(d.Amounts.Any(a => a.Value != null), "amounts"); Need(d.ResponsibleRole != null, "responsibleRole"); Need(d.HazardCategory != null || d.ClassCode != null, "hazardCategory"); Paper(Declaration);
            if (c.Form is Packaged or Unknown) {
                Need(d.UnNumber != null, "unNumber"); Need(d.ProperShippingName != null, "properShippingName"); Need(d.ClassCode != null, "classCode"); Need(d.PackingGroup != Unknown, "packingGroup");
                Need(d.MarinePollutant != Unknown, "marinePollutant"); Need(d.Packages.Any(p => p.Count != null), "packages");
                foreach (var purpose in new[] { "PACKING_CERTIFICATE", "MANIFEST", "STOWAGE_PLAN", Ems, Mfag }) Paper(purpose);
            }
            if (c.Form is SolidBulk or Unknown) {
                Need(d.BulkSchedule != null || d.GrainProfile != null, "bulkSchedule");
                foreach (var purpose in new[] { "SHIPPER_DECLARATION", "MOISTURE_SOURCE", "TML_SOURCE", "LOADING_PLAN" }) Paper(purpose);
            }
        }
        if (logistics) { Need(c.Logistics.VoyageId != null, "voyageId"); Need(c.Logistics.ReportedStowage != null, "reportedStowage"); if (c.Form is Packaged or Unknown) Need(c.Logistics.Units.Length > 0, "units"); }
        return missing.ToArray();
    }
}

// The independent look at the declared classification. A confirmation answers the questions of the approved cargo rule set of the company.
public static class CargoClassificationPolicy
{
    public const string VerifyPermission = "cargo.classification.verify";
    public const string Verified = "VERIFIED", Rejected = "REJECTED", Inconclusive = "INCONCLUSIVE";
    public static readonly string[] Results = [Verified, Rejected, Inconclusive];
}

// What somebody saw on board, and an independent look at it. An outcome reported as good stays a report until a second person accepted it
// against the approved rule set; an unknown or bad report is never accepted as passed.
public static class CargoObservationPolicy
{
    public const string RecordPermission = "cargo.observation.record", ReviewPermission = "cargo.observation.review";
    public const string Unknown = "UNKNOWN", Pass = "PASS", Fail = "FAIL", NotApplicable = "NOT_APPLICABLE", Attention = "ATTENTION", Correct = "CORRECT";
    public static readonly string[] Kinds = ["SEGREGATION", "MARKING", "COMPATIBILITY", "EVIDENCE_COMPLETENESS", "CREW_COMPETENCE", "EQUIPMENT", "BULK_CONDITION", "GRAIN_PLAN"];
    public static string[] Outcomes(string kind) => kind switch {
        "MARKING" => [Unknown, Attention, "INCORRECT", Correct, NotApplicable],
        "COMPATIBILITY" => [Unknown, "REVIEW", Fail, Pass, NotApplicable],
        _ => [Unknown, Attention, Fail, Pass, NotApplicable]
    };
    // 62.03 §7: three checks can always be reported. The others, and "not applicable", need the rule set of the company.
    private static readonly string[] Always = ["SEGREGATION", "MARKING", "COMPATIBILITY"];
    public static string[] Offered(string kind, CompanyRuleContent? rule) => rule == null ? Always.Contains(kind) ? [.. Outcomes(kind).Where(o => o != NotApplicable)] : [Unknown]
        : [.. Outcomes(kind).Where(o => o != NotApplicable || MayNotApply(rule, kind))];
    private static bool MayNotApply(CompanyRuleContent rule, string kind) => rule.Items.Any(i => i.Area == kind) && rule.Items.Where(i => i.Area == kind).All(i => i.AllowNotApplicable == true);
    public static readonly string[] AllOutcomes = [.. Kinds.SelectMany(Outcomes).Distinct()];
    public static readonly string[] Reviews = [Unknown, Fail, Pass, NotApplicable];
    public static bool Positive(string result) => result is Pass or NotApplicable or CargoClassificationPolicy.Verified;
    // Only a good report can be accepted as passed, and only a declared "not applicable" as not applicable.
    public static bool Supports(string outcome, string review) => review switch { Pass => outcome is Pass or Correct, NotApplicable => outcome == NotApplicable, _ => true };
}

public static class CargoReadinessPolicy
{
    // READY says that the declared papers and checks meet the rule set of the company. It releases no cargo operation and no ship.
    public const string NotReady = "NOT_READY", Unknown = "UNKNOWN", Ready = "READY", Unresolved = "UNRESOLVED", Applicable = "APPLICABLE";
    public const string RuleMissing = "CARGO_RULE_SET_MISSING";
    // What no account can complete, because the product does not hold the source. People check these in their own publications.
    public static readonly string[] MissingSources = ["CLASSIFICATION_SOURCE_MISSING", "MANIFEST_SERVICE_MISSING", "SEGREGATION_SOURCE_MISSING"];
    public static readonly string[] ResponseMissingSources = ["EMS_CONTENT_MISSING", "MFAG_CONTENT_MISSING", "APPROVED_RESPONSE_PLAN_MISSING"];
    public sealed record Observation(Guid Id, Guid? Supersedes, long Version, string Kind, string? Review, DateTimeOffset ObservedAt, Guid? RuleId);
    public sealed record Classification(long Version, string Result, DateTimeOffset At, Guid? RuleId);
    public sealed record Rule(Guid Id, CompanyRuleContent Content);
    // VoyageCurrent: the linked voyage is open and the reader can see it; otherwise the operation stays unconfirmed.
    // CurrentDocuments: the linked controlled documents that are in force and that the reader can see. A paper linked to any other document does not count.
    public sealed record Facts(string State, long Version, string Form, bool Gaps, CargoDocument[] Documents, bool VoyageCurrent, IReadOnlyCollection<Classification> Classifications, IReadOnlyCollection<Observation> Observations,
        IReadOnlyCollection<Guid> CurrentDocuments);
    public sealed record Assessment(string Result, string[] Reasons, string Applicability, DateTimeOffset? ValidUntil);

    private static bool Positive(Observation o) => o.Review != null && CargoObservationPolicy.Positive(o.Review);
    private static bool PassedLater(IReadOnlyCollection<Observation> all, Observation o, long version) => all.Any(n => n.Version > o.Version && n.Version <= version && n.Kind == o.Kind && Positive(n));
    // A failed check counts until a positive review of its correction or of the same check in a later submitted version. An unknown review clears nothing.
    public static bool Failed(IReadOnlyCollection<Observation> all, long version) => all.Any(o => o.Version <= version && o.Review == CargoObservationPolicy.Fail && !CorrectedWell(all, o.Id) && !PassedLater(all, o, version));
    private static bool CorrectedWell(IReadOnlyCollection<Observation> all, Guid id)
    {
        for (var next = all.FirstOrDefault(o => o.Supersedes == id); next != null; next = all.FirstOrDefault(o => o.Supersedes == next.Id)) if (Positive(next)) return true;
        return false;
    }
    // Every recorded check that nobody corrected and nobody accepted, whether the rule requires its kind or not. A new version does not drop it.
    private static bool Open(IReadOnlyCollection<Observation> all, string kind, long version) => all.Any(o => o.Version <= version && o.Kind == kind && !Positive(o) && all.All(n => n.Supersedes != o.Id) && !PassedLater(all, o, version));
    // An observation is reviewed once. A reviewer can later only take an acceptance back.
    public static bool MayReviewObservation(string? last, string result) => last == null || CargoObservationPolicy.Positive(last) && !CargoObservationPolicy.Positive(result);
    // The last decision about the classification. A rejection of an earlier version counts until the new version was reviewed.
    public static Classification? Latest(IReadOnlyCollection<Classification> all, long version) => all.Where(c => c.Version <= version).OrderByDescending(c => c.Version).ThenByDescending(c => c.At).FirstOrDefault();
    // Confirmed again when the rule set changed or the time is over; a confirmation can always be followed by a rejection.
    public static bool MayReview(Classification? latest, long version, string result, Rule? rule, DateTimeOffset now) => latest == null || latest.Version != version ||
        latest.Result == CargoClassificationPolicy.Verified && (result == CargoClassificationPolicy.Rejected || latest.RuleId != rule?.Id || latest.At + Validity(rule!) <= now);
    private static TimeSpan Validity(Rule rule) => TimeSpan.FromMinutes(rule.Content.ValidityMinutes!.Value);

    // Null: the answers support the positive result. Every question of the area has one answer; a required "no" or "unknown" never passes.
    public static string? Refusal(CompanyRuleContent rule, string area, string result, RuleAnswer[]? answers)
    {
        RuleItem[] items = [.. rule.Items.Where(i => i.Area == area)];
        if (items.Length == 0 || !CompanyRulePolicy.ValidAnswers(items, answers, CompanyRulePolicy.CheckAnswers)) return "invalid_request";
        return (result == CargoObservationPolicy.NotApplicable ? answers!.All(a => a.Answer == "NOT_APPLICABLE") : CompanyRulePolicy.Open(items, answers!).Length == 0 && answers!.Any(a => a.Answer == "YES")) ? null : "cargo_questions_open";
    }

    public static Assessment Assess(Facts f, Rule? rule, DateTimeOffset now)
    {
        var reasons = new List<string>(); var latest = Latest(f.Classifications, f.Version); var limits = new List<DateTimeOffset>();
        void Because(string code) { if (!reasons.Contains(code)) reasons.Add(code); }
        if (Failed(f.Observations, f.Version)) Because("CONTROL_FAILED");
        if (latest?.Result == CargoClassificationPolicy.Rejected) Because("CLASSIFICATION_REJECTED");
        var bad = reasons.Count > 0;
        if (f.State == CargoCasePolicy.Draft) Because("DECLARATION_NOT_SUBMITTED");
        if (f.State == CargoCasePolicy.RetractionRequested) Because("RETRACTION_OPEN");
        if (f.State is CargoCasePolicy.Closed or CargoCasePolicy.Retracted) Because("DECLARATION_CLOSED");
        if (f.Gaps) Because("DECLARATION_INCOMPLETE");
        var confirmed = f.State != CargoCasePolicy.Draft && latest?.Version == f.Version && latest.Result == CargoClassificationPolicy.Verified;
        if (!confirmed && latest?.Result != CargoClassificationPolicy.Rejected) Because("CLASSIFICATION_NOT_CONFIRMED");
        if (rule == null) { Because(RuleMissing); return new(bad ? NotReady : Unknown, [.. reasons], Unresolved, null); }
        var c = rule.Content; var covered = c.AcceptableAreas.Contains(f.Form);
        if (!covered) Because("CARGO_FORM_NOT_COVERED");
        if (confirmed) { if (latest!.RuleId == rule.Id) limits.Add(latest.At + Validity(rule)); else Because("CARGO_RULE_CHANGED"); }
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        foreach (var purpose in c.RequiredInputs)
        {
            var listed = f.Documents.Where(d => d.Purpose == purpose).ToArray(); var papers = listed.Where(d => d.DocumentId is not { } id || f.CurrentDocuments.Contains(id)).ToArray();
            if (listed.Length == 0) Because("REQUIRED_PAPER_MISSING");
            else if (papers.Length == 0) Because("REQUIRED_PAPER_NOT_CURRENT");
            // The paper that stays valid longest counts. Only a paper that says it has no end date sets no limit of its own, and that statement
            // does not count beside an expired paper or a linked document out of force for the same purpose: it would only cover the gap.
            else if (papers.Any(d => d.NoExpiry == true) && papers.Length == listed.Length && !papers.Any(d => d.ValidUntil < today)) continue;
            else if (papers.Max(d => d.ValidUntil) is { } last && (last >= today || papers.All(d => d.ValidUntil != null))) limits.Add(new(last.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
            // 62.03 paragraph 154: an unknown end date supports no positive result, also beside an expired paper.
            else Because("REQUIRED_PAPER_DATE_UNKNOWN");
        }
        foreach (var kind in CargoObservationPolicy.Kinds)
        {
            var current = f.Observations.Where(o => o.Version == f.Version && o.Kind == kind && f.Observations.All(n => n.Supersedes != o.Id)).ToArray();
            if (current.Length == 0 && c.Items.Any(i => i.Area == kind && i.Required == true) || Open(f.Observations, kind, f.Version)) Because("CONTROL_NOT_ACCEPTED");
            else if (current.Any(o => o.RuleId != rule.Id)) Because("CARGO_RULE_CHANGED");
            else limits.AddRange(current.Select(o => o.ObservedAt + Validity(rule)));
        }
        if (limits.Any(l => l <= now)) Because("RESULT_EXPIRED");
        if (!f.VoyageCurrent) Because("VOYAGE_NOT_CONFIRMED");
        return new(bad ? NotReady : reasons.Count > 0 ? Unknown : Ready, [.. reasons], covered && confirmed && latest!.RuleId == rule.Id && latest.At + Validity(rule) > now ? Applicable : Unresolved, reasons.Count == 0 ? limits.Min() : null);
    }
}
