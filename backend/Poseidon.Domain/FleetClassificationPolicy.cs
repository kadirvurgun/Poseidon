using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// MD-02 "Tanımlamalar › Filo grupları / Gemi tipleri": the tenant's own classification catalogs. Structural rules only.
// A fleet group or a vessel type is a company grouping for lists and filters; it is not a class, flag, survey or safety
// decision. The regulatory profile's ShipType (RegulatoryDraftContent.ShipType, a declared free-text particular) stays the
// regulatory source; the catalog type never overwrites, copies or infers it, and the profile never fills the catalog.
// A definition that a vessel uses is retired, never deleted (history and references stay intact).
public static partial class FleetClassificationPolicy
{
    public const int CodeLimit = 40;
    public const int NameLimit = 120;
    public const int DescriptionLimit = 500;
    public static readonly string[] Kinds = ["Ship", "Tug"];
    public static readonly string[] GroupSortKeys = ["code", "name", "status", "vessels"];
    public static readonly string[] TypeSortKeys = ["code", "name", "kind", "status", "vessels"];

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9_.\-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    // Codes are compared and stored upper-case so "bulk" and "BULK" cannot become two definitions.
    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
    public static string? NormalizeText(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    public static bool IsKind(string? kind) => kind is "Ship" or "Tug";

    public static Dictionary<string, string[]> ValidateGroup(string? code, string? name, string? description, uint? expectedVersion, bool update)
    {
        var errors = Common(code, name, expectedVersion, update);
        // A description is a multi-line note: line breaks and tabs are allowed, other control characters are not.
        if (description != null && (description.Length > DescriptionLimit || description.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))))
            errors["description"] = ["invalid_length_or_control"];
        return errors;
    }

    // The kind of a type is fixed when it is created; a wrong kind is corrected by deleting an unused type or retiring it.
    public static Dictionary<string, string[]> ValidateType(string? code, string? name, string? kind, uint? expectedVersion, bool update)
    {
        var errors = Common(code, name, expectedVersion, update);
        if (!update && !IsKind(kind)) errors["kind"] = ["explicit_ship_or_tug_required"];
        return errors;
    }

    public static Dictionary<string, string[]> ValidateVersion(uint? expectedVersion)
    {
        var errors = new Dictionary<string, string[]>();
        if (expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;
    }

    private static Dictionary<string, string[]> Common(string? code, string? name, uint? expectedVersion, bool update)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(code)) errors["code"] = ["required"];
        else if (code.Any(char.IsControl) || !CodePattern().IsMatch(NormalizeCode(code))) errors["code"] = ["invalid_code"];
        if (string.IsNullOrWhiteSpace(name)) errors["name"] = ["required"];
        else if (name.Trim().Length > NameLimit || name.Any(char.IsControl)) errors["name"] = ["invalid_length_or_control"];
        if (update && expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        return errors;
    }

    // A definition referenced by a vessel is kept: delete is offered only for an unused one; otherwise retire.
    public static bool CanDelete(bool referenced) => !referenced;

    // Assigning a vessel. Null clears an assignment. A newly chosen definition must exist and be Active; a retired one the
    // vessel already carries may stay (so the other assignment can still be changed). A type's kind must equal the vessel kind.
    public static Dictionary<string, string[]> ValidateClassification(string vesselKind, ClassificationChoice? group, ClassificationChoice? type, uint? expectedVersion)
    {
        var errors = ValidateVersion(expectedVersion);
        Check("fleetGroupId", group);
        Check("vesselTypeId", type);
        if (type is { Found: true, Kind: { } kind } && kind != vesselKind) errors["vesselTypeId"] = ["kind_mismatch"];
        return errors;

        void Check(string field, ClassificationChoice? choice)
        {
            if (choice == null) return;
            if (!choice.Found) errors[field] = ["unknown_reference"];
            else if (!choice.Current && choice.Status != VesselRegistryPolicy.Active) errors[field] = ["retired"];
        }
    }
}

// The chosen definition as read under the tenant scope: Found=false for an id that is not the tenant's.
// Current=true when the vessel already carries this definition.
public sealed record ClassificationChoice(bool Found, string? Status, string? Kind, bool Current);
