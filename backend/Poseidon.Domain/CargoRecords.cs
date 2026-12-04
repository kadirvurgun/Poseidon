using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// SCREENS-CARGO (62.03; 61.02 §17). The declaration file of one shipment on one ship: what a person read on a paper, word for word.
// The product holds no IMDG, IMSBC, Grain, IBC or IGC content, no segregation table, no manifest service and no approved rule set.
// No value here is checked against a limit and no function returns a ready, compliant or not-applicable result.

// Values are decimal text so that the number of the paper is kept as written. An empty value is unknown, never zero.
public sealed record CargoTemperature(string Kind, string? Value, string Unit, string Quality);
public sealed record CargoAmount(string Basis, string? Value, string Unit);
public sealed record CargoPackage(string Type, int? Count);
public sealed record CargoUnit(string IdentifierKind, string Identifier, string? Seal, string? Position);
// One paper or test result. Lot, method, sampling time and measure belong to bulk evidence only. DocumentId: the same paper in the controlled documents.
public sealed record CargoDocument(string Purpose, string Reference, string? Edition, string? Issuer, DateOnly? IssuedOn, DateOnly? ValidUntil, Guid? DocumentId,
    string? Lot, string? Method, DateTimeOffset? SampledAt, string? Measure, string? MeasureUnit);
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

// The independent look at the declared classification. A confirmation needs an approved classification source; the product has none.
public static class CargoClassificationPolicy
{
    public const string VerifyPermission = "cargo.classification.verify";
    public const string Verified = "VERIFIED", Rejected = "REJECTED", Inconclusive = "INCONCLUSIVE";
    public static readonly string[] Results = [Verified, Rejected, Inconclusive], Storable = [Rejected, Inconclusive];
}

// What somebody saw on board, and an independent look at it. An outcome reported as good stays a report: a passed or not-applicable
// review needs an approved rule, which the product does not hold, so neither can be stored.
public static class CargoObservationPolicy
{
    public const string RecordPermission = "cargo.observation.record", ReviewPermission = "cargo.observation.review";
    public const string Unknown = "UNKNOWN", Pass = "PASS", Fail = "FAIL", NotApplicable = "NOT_APPLICABLE";
    public static readonly string[] Kinds = ["SEGREGATION", "MARKING", "COMPATIBILITY", "EVIDENCE_COMPLETENESS", "CREW_COMPETENCE", "EQUIPMENT", "BULK_CONDITION", "GRAIN_PLAN"];
    public static string[] Outcomes(string kind) => kind switch {
        "SEGREGATION" => [Unknown, "ATTENTION", Fail, Pass],
        "MARKING" => [Unknown, "ATTENTION", "INCORRECT", "CORRECT"],
        "COMPATIBILITY" => [Unknown, "REVIEW", Fail, Pass],
        _ => [Unknown]
    };
    public static readonly string[] AllOutcomes = [.. Kinds.SelectMany(Outcomes).Distinct()];
    public static readonly string[] Reviews = [Unknown, Fail, Pass, NotApplicable], Storable = [Unknown, Fail];
}

public static class CargoReadinessPolicy
{
    // READY and NOT_APPLICABLE are not values of this product: both need an approved rule set (62.03).
    public const string NotReady = "NOT_READY", Unknown = "UNKNOWN", Unresolved = "UNRESOLVED";
    // What no account can complete, because the product does not hold the source.
    public static readonly string[] MissingSources = ["CARGO_RULE_SET_MISSING", "CLASSIFICATION_SOURCE_MISSING", "MANIFEST_SERVICE_MISSING", "SEGREGATION_SOURCE_MISSING", "CREW_AND_EQUIPMENT_RULES_MISSING"];
    public static readonly string[] ResponseMissingSources = ["EMS_CONTENT_MISSING", "MFAG_CONTENT_MISSING", "APPROVED_RESPONSE_PLAN_MISSING"];
    public sealed record Observation(Guid Id, Guid? Supersedes, long Version, string? Review);

    // A failed check counts until a correction of it was reviewed as well, so nobody can write a failure away.
    public static bool Failed(IReadOnlyCollection<Observation> all, long version) => all.Any(o => o.Version == version && o.Review == CargoObservationPolicy.Fail && !Reviewed(all, o.Id));
    private static bool Reviewed(IReadOnlyCollection<Observation> all, Guid id)
    {
        for (var next = all.FirstOrDefault(o => o.Supersedes == id); next != null; next = all.FirstOrDefault(o => o.Supersedes == next.Id)) if (next.Review != null) return true;
        return false;
    }
    // classification and observations belong to the submitted version only; a correction leaves them behind.
    public static (string Result, string[] Reasons) Assess(string state, bool gaps, string? classification, bool failed)
    {
        var reasons = new List<string>();
        if (state != CargoCasePolicy.Draft && failed) reasons.Add("CONTROL_FAILED");
        if (state != CargoCasePolicy.Draft && classification == CargoClassificationPolicy.Rejected) reasons.Add("CLASSIFICATION_REJECTED");
        var bad = reasons.Count > 0;
        if (state == CargoCasePolicy.Draft) reasons.Add("DECLARATION_NOT_SUBMITTED");
        if (state == CargoCasePolicy.RetractionRequested) reasons.Add("RETRACTION_OPEN");
        if (gaps) reasons.Add("DECLARATION_INCOMPLETE");
        if (classification is null or CargoClassificationPolicy.Inconclusive || state == CargoCasePolicy.Draft) reasons.Add("CLASSIFICATION_NOT_CONFIRMED");
        reasons.Add("CARGO_RULE_SET_MISSING");
        return (bad ? NotReady : Unknown, reasons.ToArray());
    }
}
