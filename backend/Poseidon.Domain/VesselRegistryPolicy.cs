using System.Globalization;

namespace Poseidon.Domain;

// MD-01 "Gemiler ve römorkörler" registry. Structural rules only: retiring a vessel keeps it (history, audit and
// references stay); it is not a safety, class or flag decision. Particulars are read from the regulatory profile draft
// and are never inferred: anything not recorded as Known stays null (UNKNOWN is not converted to a value).
public static class VesselRegistryPolicy
{
    public const string Active = "Active";
    public const string Retired = "Retired";

    // QA B5 (13.12.2026): search folds case the same way on both sides. Invariant upper-casing keeps İ and ı as they are, so
    // "istanbul" would miss "İstanbul" and "kizil" would miss "Kızıl"; folding both Turkish forms to I makes them match.
    // The SQL side mirrors it with replace(replace(upper(name),'İ','I'),'ı','I') (see FleetClassificationEndpoints).
    public static string SearchFold(string value) => value.ToUpperInvariant().Replace('İ', 'I').Replace('ı', 'I');
    public static bool SearchMatches(string? text, string foldedNeedle) => text != null && SearchFold(text).Contains(foldedNeedle, StringComparison.Ordinal);
    public const int ReasonLimit = 500;
    public static readonly string[] Statuses = [Active, Retired];
    // MD-02 adds the tenant classification columns (fleet group and catalog vessel type, ordered by their code).
    // MD-01 registry particulars add imoNumber, mmsi and callSign (stored on the vessel, sorted in SQL).
    public static readonly string[] SortKeys = ["code", "name", "kind", "company", "status", "imo", "flag", "shipType", "gt", "fleetGroup", "vesselType",
        "imoNumber", "mmsi", "callSign"];
    // Sorting/searching on profile particulars happens in memory after the scoped query; this bounds that path.
    public const int InMemoryLimit = 2000;

    public static bool IsStatus(string? value) => value is Active or Retired;

    // B1 (product-ux-gap §2.2 delete rule): used master data is deactivated, never deleted, and a deactivated vessel accepts no
    // NEW operational records while its history stays readable and exportable. Updates and closures of existing records stay
    // allowed (open work is closed out after a sale); reactivation lifts the refusal. Fail-closed: only Active accepts.
    public const string RetiredRefusal = "vessel_retired";
    public static bool AcceptsNewRecords(string? status) => status == Active;
    public static bool IsParticularSort(string sort) => sort is "imo" or "flag" or "shipType" or "gt";

    // Classification filter: a definition id, or "none" for vessels without one.
    public const string Unassigned = "none";
    public static bool IsClassificationFilter(string? value, out Guid? id)
    {
        id = null;
        if (value is null || value == Unassigned) return true;
        if (Guid.TryParseExact(value, "D", out var parsed) && parsed != Guid.Empty) { id = parsed; return true; }
        return false;
    }

    public static Dictionary<string, string[]> ValidateStatusChange(string? status, string? reason, uint? expectedVersion)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrEmpty(status)) errors["status"] = ["required"];
        else if (!IsStatus(status)) errors["status"] = ["unknown_status"];
        if (expectedVersion is null or 0) errors["expectedVersion"] = ["required_version"];
        var text = reason?.Trim();
        if (reason != null && (reason.Length > ReasonLimit || reason.Any(char.IsControl))) errors["reason"] = ["invalid_length_or_control"];
        else if (status == Retired && string.IsNullOrEmpty(text)) errors["reason"] = ["reason_required"];
        return errors;
    }

    public static string? NormalizeReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    // The registry grid search: bounded, no control characters.
    public static bool IsSearch(string? q) => q is null || (q.Length <= 100 && !q.Any(char.IsControl));

    public static VesselParticulars Particulars(RegulatoryDraftContent? content)
    {
        if (content == null) return VesselParticulars.None;
        static string? Known(TextInput? input) => input is { State: "Known", Value: { Length: > 0 } value } ? value : null;
        decimal? gt = content.Gt is { State: "Known", Value: { } raw } &&
            decimal.TryParse(raw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0 ? parsed : null;
        return new(Known(content.Imo), Known(content.Flag), Known(content.ShipType), Known(content.ClassSociety), gt);
    }
}

public sealed record VesselParticulars(string? Imo, string? Flag, string? ShipType, string? ClassSociety, decimal? GrossTonnage)
{
    public static readonly VesselParticulars None = new(null, null, null, null, null);
}
