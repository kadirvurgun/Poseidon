using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// MD-04 "Tanımlamalar › Parça kataloğu": the tenant's own part master data (not vessel scoped). Structural rules only.
// A catalog part says what a part is (maker, maker part number, unit); it is not stock, a requisition, an approval or a
// statement that a part fits or is safe for any equipment. A part that is used is deactivated, never deleted.
public static partial class PartCatalogPolicy
{
    public const string Active = "Active";
    public const string Inactive = "Inactive";
    public const int CodeLimit = 40;
    public const int NameLimit = 200;
    public const int MakerLimit = 120;
    public const int MakerPartNumberLimit = 80;
    public const int UnitLimit = 16;
    // The equipment type text is the linked catalog type's name (EquipmentTypePolicy.NameLimit) or a pre-catalog free text.
    public const int EquipmentTypeLimit = EquipmentTypePolicy.NameLimit;
    public const int NotesLimit = 1000;
    public const int ReasonMinimum = 3;
    public const int ReasonLimit = 500;
    public static readonly string[] Statuses = [Active, Inactive];
    public static readonly string[] SortKeys = ["code", "name", "maker", "makerPartNumber", "unit", "status"];

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9_.\-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    public static bool IsStatus(string? value) => value is Active or Inactive;
    // Codes are compared and stored upper-case so "f-001" and "F-001" cannot become two parts.
    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
    public static string? NormalizeText(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static Dictionary<string, string[]> Validate(string? code, string? name, string? maker, string? makerPartNumber, string? unit,
        string? equipmentType, string? notes, uint? expectedVersion, bool update)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(code)) errors["code"] = ["required"];
        else if (code.Any(char.IsControl) || !CodePattern().IsMatch(NormalizeCode(code))) errors["code"] = ["invalid_code"];
        Required("name", name, NameLimit);
        Required("unit", unit, UnitLimit);
        Optional("maker", maker, MakerLimit);
        Optional("makerPartNumber", makerPartNumber, MakerPartNumberLimit);
        Optional("equipmentType", equipmentType, EquipmentTypeLimit);
        // Notes are multi-line: line breaks and tabs are allowed, other control characters are not.
        if (notes != null && (notes.Length > NotesLimit || notes.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))))
            errors["notes"] = ["invalid_length_or_control"];
        if (update && expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;

        void Required(string field, string? value, int limit)
        {
            if (string.IsNullOrWhiteSpace(value)) errors[field] = ["required"];
            else if (value.Trim().Length > limit || value.Any(char.IsControl)) errors[field] = ["invalid_length_or_control"];
        }
        void Optional(string field, string? value, int limit)
        {
            if (value != null && (value.Trim().Length > limit || value.Any(char.IsControl))) errors[field] = ["invalid_length_or_control"];
        }
    }

    public static Dictionary<string, string[]> ValidateVersion(uint? expectedVersion)
    {
        var errors = new Dictionary<string, string[]>();
        if (expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;
    }

    // Deactivation carries a reason of 3..500 characters (the record says why it left use); reactivation may carry one.
    public static Dictionary<string, string[]> ValidateStatusChange(string? status, string? reason, uint? expectedVersion)
    {
        var errors = ValidateVersion(expectedVersion);
        if (string.IsNullOrEmpty(status)) errors["status"] = ["required"];
        else if (!IsStatus(status)) errors["status"] = ["unknown_status"];
        var text = NormalizeText(reason);
        if (reason != null && (reason.Length > ReasonLimit || reason.Any(char.IsControl))) errors["reason"] = ["invalid_length_or_control"];
        else if (status == Inactive && (text == null || text.Length < ReasonMinimum)) errors["reason"] = ["reason_required"];
        return errors;
    }

    // Delete is offered only for a part nothing references; otherwise it is deactivated.
    public static bool CanDelete(bool referenced) => !referenced;
}
