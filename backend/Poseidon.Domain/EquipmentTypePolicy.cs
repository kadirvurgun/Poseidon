using System.Text.RegularExpressions;

namespace Poseidon.Domain;

// MD-03 "Tanımlamalar › Ekipman tipleri": the tenant's own typed catalog of equipment types (not vessel scoped). Structural rules only.
// An equipment type says what a piece of equipment is called in the company's vocabulary (main engine, generator, pump, ...) and how
// the company groups it; it is not a class-approved equipment list, a maker catalog, a criticality decision or a statement that any
// equipment is fit for service. The code is fixed once created (records and imports name the type by it). A type that is used by an
// equipment record is deactivated, never deleted.
public static partial class EquipmentTypePolicy
{
    public const string Active = "Active";
    public const string Inactive = "Inactive";
    public const int CodeLimit = 40;
    public const int NameLimit = 200;
    public const int CategoryLimit = 100;
    public const int DescriptionLimit = 1000;
    public const int ReasonMinimum = 3;
    public const int ReasonLimit = 500;
    public static readonly string[] Statuses = [Active, Inactive];
    public static readonly string[] SortKeys = ["code", "name", "category", "status"];
    // The grid's closed query vocabulary: any other key is refused (400 invalid_query), never ignored.
    public static readonly string[] QueryKeys = ["q", "status", "sort", "dir", "offset", "limit"];

    [GeneratedRegex(@"\A[A-Z0-9][A-Z0-9_.\-]{0,39}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    public static bool IsStatus(string? value) => value is Active or Inactive;
    // Codes are compared and stored upper-case so "pump-01" and "PUMP-01" cannot become two types.
    public static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();
    public static string? NormalizeText(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static bool MultiLine(string text) => text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'));

    public static Dictionary<string, string[]> Validate(string? code, string? name, string? category, string? description)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(code)) errors["code"] = ["required"];
        else if (code.Any(char.IsControl) || !CodePattern().IsMatch(NormalizeCode(code))) errors["code"] = ["invalid_code"];
        ValidateTexts(errors, name, category, description);
        return errors;
    }

    // An update carries no code: the code is fixed once the type exists (JSON with a code member is refused before this point).
    public static Dictionary<string, string[]> ValidateUpdate(string? name, string? category, string? description, uint? expectedVersion)
    {
        var errors = ValidateVersion(expectedVersion);
        ValidateTexts(errors, name, category, description);
        return errors;
    }

    private static void ValidateTexts(Dictionary<string, string[]> errors, string? name, string? category, string? description)
    {
        if (string.IsNullOrWhiteSpace(name)) errors["name"] = ["required"];
        else if (name.Trim().Length > NameLimit || name.Any(char.IsControl)) errors["name"] = ["invalid_length_or_control"];
        // Category is optional: blank means "not recorded", never a default group.
        if (category != null && (category.Trim().Length > CategoryLimit || category.Any(char.IsControl))) errors["category"] = ["invalid_length_or_control"];
        // The description is multi-line: line breaks and tabs are allowed, other control characters are not.
        if (description != null && (description.Length > DescriptionLimit || MultiLine(description))) errors["description"] = ["invalid_length_or_control"];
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
        if (reason != null && (reason.Length > ReasonLimit || MultiLine(reason))) errors["reason"] = ["invalid_length_or_control"];
        else if (status == Inactive && (text == null || text.Length < ReasonMinimum)) errors["reason"] = ["reason_required"];
        return errors;
    }

    // Delete is offered only for a type nothing references; otherwise it is deactivated.
    public static bool CanDelete(bool referenced) => !referenced;

    // ---- Choosing a catalog type on an equipment record ----
    public const string InactiveSelection = "equipment_type_inactive";
    public const string UnknownReference = "unknown_reference";
    // Link state shown with an equipment record: Linked to a catalog type; ReviewRequired when it names a type by free text only (a
    // person must choose the catalog type, nothing is invented); None when no type is recorded at all (unknown, never "not applicable").
    public const string Linked = "Linked", ReviewRequired = "ReviewRequired", NotRecorded = "None";

    // A new selection must be a type of the caller's tenant (Found) that is Active. The type a record already carries (Current) stays
    // valid after it was deactivated, so an existing record keeps it; it is never offered for a new selection.
    public static string? SelectionRejection(EquipmentTypeChoice choice) =>
        !choice.Found ? UnknownReference : !choice.Current && choice.Status != Active ? InactiveSelection : null;

    // With a chosen type the stored text is the type's name unless the request repeats the type's code or name (any case); a different
    // text sent with a type is refused rather than overwritten.
    public static bool TextMatches(string? text, string typeCode, string typeName) =>
        string.IsNullOrWhiteSpace(text) || string.Equals(text.Trim(), typeCode, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(text.Trim(), typeName.Trim(), StringComparison.OrdinalIgnoreCase);

    // A save that does not name a type (imports, older clients) keeps the record's link only while its text still names that type;
    // a blank or different text drops the link (the record is then None or ReviewRequired, never silently re-typed).
    public static bool KeepsLink(string? text, string typeCode, string typeName) =>
        !string.IsNullOrWhiteSpace(text) && TextMatches(text, typeCode, typeName);

    // QA MD-03 equipment M1: the record's stored text is the denormalized name of its linked type at the last save. After the type was
    // renamed, a client (or an import) resends that stored text: it still names the linked type, so it is accepted and refreshed to the
    // type's current name. Any other text keeps the TextMatches/KeepsLink rules.
    public static bool IsStoredText(string? text, string? storedText) =>
        !string.IsNullOrWhiteSpace(text) && storedText != null && string.Equals(text.Trim(), storedText.Trim(), StringComparison.OrdinalIgnoreCase);

    // A text sent with a chosen type that names another type (400 validation_failed on the text field).
    public const string TextMismatch = "equipment_type_text_mismatch";

    // MD-03/MD-04: the one link rule of every record that names an equipment type (equipment record, part catalog item). chosenId is the
    // type the request names (null for imports and older clients), chosen/current are the chosen and the record's present type as read in
    // the caller's tenant (null when not found), storedText the record's text before this save.
    // - A chosen type must be the tenant's (UnknownReference) and Active unless the record already carries it (InactiveSelection); a text
    //   naming another type is refused (TextMismatch); a blank text, or the record's stored pre-rename text, becomes the type's name.
    // - Without a chosen type the present link is kept only while the text still names it (or is the stored text); otherwise the record
    //   is unlinked and keeps the text (review required). Nothing is ever linked by text here: only the backfill does that.
    public static EquipmentTypeLinkResolution ResolveLink(Guid? chosenId, EquipmentTypeReference? chosen, string? text, Guid? currentId,
        EquipmentTypeReference? current, string? storedText)
    {
        if (chosenId is { } id)
        {
            var rejection = SelectionRejection(new EquipmentTypeChoice(chosen != null && chosen.Id == id, chosen?.Status, currentId == id));
            if (rejection != null) return new(null, null, rejection);
            var staleOwn = currentId == id && IsStoredText(text, storedText);
            var matches = TextMatches(text, chosen!.Code, chosen.Name);
            if (!staleOwn && !matches) return new(null, null, TextMismatch);
            return new(id, string.IsNullOrWhiteSpace(text) || !matches ? chosen.Name : text, null);
        }
        if (currentId is { } linked && current != null && current.Id == linked &&
            (KeepsLink(text, current.Code, current.Name) || IsStoredText(text, storedText)))
            return new(linked, TextMatches(text, current.Code, current.Name) ? text : current.Name, null);
        return new(null, text, null);
    }

    public static string LinkState(Guid? equipmentTypeId, string? text) =>
        equipmentTypeId != null ? Linked : string.IsNullOrWhiteSpace(text) ? NotRecorded : ReviewRequired;

    // Backfill of records written before the catalog existed: the text must be exactly (ordinal, untransformed) the code of one type of the
    // same tenant, or exactly the name of exactly one type of it. Anything else (other case, surrounding space, an ambiguous name, a code
    // of one type that is the name of another) stays unlinked and is shown as ReviewRequired; a catalog entry is never created for it.
    public static Guid? BackfillMatch(string? text, IReadOnlyCollection<(Guid Id, string Code, string Name)> tenantTypes)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var matches = tenantTypes.Where(t => string.Equals(t.Code, text, StringComparison.Ordinal) || string.Equals(t.Name, text, StringComparison.Ordinal))
            .Select(t => t.Id).Distinct().Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }
}

// The catalog type as read under the tenant scope, for ResolveLink.
public sealed record EquipmentTypeReference(Guid Id, string Code, string Name, string Status);

// The outcome of ResolveLink: the link and text to store, or a rejection code (InactiveSelection, UnknownReference, TextMismatch).
public sealed record EquipmentTypeLinkResolution(Guid? Id, string? Text, string? Rejection);

// The chosen equipment type as read under the tenant scope: Found=false for an id that is not the tenant's.
// Current=true when the record already carries this type.
public sealed record EquipmentTypeChoice(bool Found, string? Status, bool Current);
