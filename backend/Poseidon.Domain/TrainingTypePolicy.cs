using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// MD-03 "Tanımlamalar › Eğitim tipleri": the tenant's own typed catalog of training types (not vessel scoped). Structural rules only.
// A training type says what a training is called and how the company groups it; it is not an approved STCW catalog, a course
// approval, a completion record or a statement that anybody is competent or fit for duty. The category is the company's own
// grouping, never a regulatory verification. Validity is optional: an unknown validity stays null and is never defaulted.
// A type that is used is deactivated, never deleted.
public static partial class TrainingTypePolicy
{
    public const string Active = "Active";
    public const string Inactive = "Inactive";
    public const string Stcw = "Stcw", Company = "Company", Familiarization = "Familiarization", Other = "Other";
    public const int CodeLimit = 40;
    public const int NameLimit = 200;
    public const int NotesLimit = 1000;
    public const int ValidityMonthsMaximum = 240;
    public const int ReasonMinimum = 3;
    public const int ReasonLimit = 500;
    public static readonly string[] Statuses = [Active, Inactive];
    public static readonly string[] Categories = [Stcw, Company, Familiarization, Other];
    public static readonly string[] SortKeys = ["code", "name", "category", "validityMonths", "status"];

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9_.\-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    public static bool IsStatus(string? value) => value is Active or Inactive;
    public static bool IsCategory(string? value) => value is Stcw or Company or Familiarization or Other;
    // Codes are compared and stored upper-case so "bst-01" and "BST-01" cannot become two types.
    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
    public static string? NormalizeText(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static Dictionary<string, string[]> Validate(string? code, string? name, string? category, int? validityMonths, string? notes,
        uint? expectedVersion, bool update)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(code)) errors["code"] = ["required"];
        else if (code.Any(char.IsControl) || !CodePattern().IsMatch(NormalizeCode(code))) errors["code"] = ["invalid_code"];
        if (string.IsNullOrWhiteSpace(name)) errors["name"] = ["required"];
        else if (name.Trim().Length > NameLimit || name.Any(char.IsControl)) errors["name"] = ["invalid_length_or_control"];
        if (string.IsNullOrEmpty(category)) errors["category"] = ["required"];
        else if (!IsCategory(category)) errors["category"] = ["unknown_category"];
        // Null means "not recorded"; zero or a negative value is no validity and is refused rather than read as "never expires".
        if (validityMonths is < 1 or > ValidityMonthsMaximum) errors["validityMonths"] = ["out_of_range"];
        // Notes are multi-line: line breaks and tabs are allowed, other control characters are not.
        if (notes != null && (notes.Length > NotesLimit || notes.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))))
            errors["notes"] = ["invalid_length_or_control"];
        if (update && expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;
    }

    public static Dictionary<string, string[]> ValidateVersion(uint? expectedVersion)
    {
        var errors = new Dictionary<string, string[]>();
        if (expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;
    }

    // Deactivation carries a reason of 3..500 characters (the record says why it left use); reactivation may carry one.
    // The reason box is multi-line (QA 13.12.2026): line breaks and tabs are allowed like Notes.
    public static Dictionary<string, string[]> ValidateStatusChange(string? status, string? reason, uint? expectedVersion)
    {
        var errors = ValidateVersion(expectedVersion);
        if (string.IsNullOrEmpty(status)) errors["status"] = ["required"];
        else if (!IsStatus(status)) errors["status"] = ["unknown_status"];
        var text = NormalizeText(reason);
        if (reason != null && (reason.Length > ReasonLimit || reason.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))) errors["reason"] = ["invalid_length_or_control"];
        else if (status == Inactive && (text == null || text.Length < ReasonMinimum)) errors["reason"] = ["reason_required"];
        return errors;
    }

    // Delete is offered only for a type nothing references; otherwise it is deactivated.
    public static bool CanDelete(bool referenced) => !referenced;
    // Matrix requirements and plan items refer to a training type by its code: a referenced type keeps its code.
    public static bool CanChangeCode(bool referenced, string currentCode, string newCode) => !referenced || currentCode == newCode;

    // ---- MD-03 remainder: choosing a catalog type on a competence matrix requirement or an HR training plan item ----
    public const string InactiveSelection = "training_type_inactive";
    public const string UnknownReference = "unknown_reference";
    public const string CodeMismatch = "training_type_code_mismatch";
    // Link state shown with a matrix requirement or a plan item: Linked to a catalog type; ReviewRequired when it names a training
    // by free text only (a person must choose the catalog type, nothing is invented); None when no training type applies.
    public const string Linked = "Linked", ReviewRequired = "ReviewRequired", NotApplicable = "None";

    // Only training and familiarization requirements of the matrix name a training type.
    public static bool AppliesTo(string? requirementType) => requirementType is CrewRequirementTypes.Training or CrewRequirementTypes.Familiarization;

    // A new selection must be a type of the caller's tenant (Found) that is Active. The type a record already carries (Current) stays
    // valid after it was deactivated, so an existing row keeps it; it is never offered for a new selection.
    public static string? SelectionRejection(TrainingTypeChoice choice) =>
        !choice.Found ? UnknownReference : !choice.Current && choice.Status != Active ? InactiveSelection : null;

    // With a chosen type the stored code text is the type's code; a different text sent with it is refused rather than overwritten.
    public static bool CodeMatches(string? text, string typeCode) =>
        string.IsNullOrWhiteSpace(text) || string.Equals(text.Trim(), typeCode, StringComparison.OrdinalIgnoreCase);

    // QA MD-03 #5: an edit that sends no type (an older cached client) keeps the type the record already carries when the code text it
    // sends is still exactly that type's code (case-insensitive, non-blank). A different or blank text is a deliberate change to free text
    // and drops the link (shown as ReviewRequired). A type sent explicitly always wins; there is nothing to keep on a new record.
    public static Guid? RetainedLink(Guid? sent, Guid? current, string? currentCode, string? text) =>
        sent ?? (current is { } kept && currentCode != null && !string.IsNullOrWhiteSpace(text) &&
            string.Equals(text.Trim(), currentCode, StringComparison.OrdinalIgnoreCase) ? kept : null);

    // Backfill of rows written before the link existed: an exact (ordinal, untransformed) code of a catalog type of the same tenant.
    // Anything else stays unlinked and is shown as ReviewRequired; a catalog entry is never created for it.
    // A plan item made from a matrix gap carries the requirement TYPE word ("TRAINING", ...) as its code; that is never a type code.
    public static Guid? BackfillMatch(string? text, IReadOnlyDictionary<string, Guid> tenantCodes) =>
        text == null || CrewRequirementTypes.All.Contains(text) ? null : tenantCodes.TryGetValue(text, out var id) ? id : null;

    public static string MatrixLinkState(string requirementType, Guid? trainingTypeId) =>
        trainingTypeId != null ? Linked : AppliesTo(requirementType) ? ReviewRequired : NotApplicable;
    // QA MD-03 #1: a plan item made from a matrix gap of a certificate, medical, endorsement or competence requirement names no training
    // type (its code is e.g. a certificate reference): NotApplicable, never ReviewRequired, and no type may be chosen for it.
    public static string PlanLinkState(string? requirementCode, Guid? trainingTypeId, string? requirementType = null) =>
        trainingTypeId != null ? Linked : requirementType != null && !AppliesTo(requirementType) ? NotApplicable
            : requirementCode != null && !CrewRequirementTypes.All.Contains(requirementCode.Trim().ToUpperInvariant()) ? ReviewRequired : NotApplicable;
    public const string NotTrainingRequirement = "not_training_requirement";
}

// The chosen training type as read under the tenant scope: Found=false for an id that is not the tenant's.
// Current=true when the record already carries this type.
public sealed record TrainingTypeChoice(bool Found, string? Status, bool Current);
