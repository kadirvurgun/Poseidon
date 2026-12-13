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
}
