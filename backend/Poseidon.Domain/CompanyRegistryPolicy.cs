namespace Poseidon.Domain;

// MD-03 "Tanımlamalar › Şirketler": read-only registry grid over the single company master (52.01 LegalEntity).
// Status values are the legal-entity lifecycle (HrLegalEntityPolicy.Statuses); the status change itself stays on the
// HR legal-entity command. Query keys form a closed set: an unknown or repeated key is refused, never ignored.
public static class CompanyRegistryPolicy
{
    public const string AllStatuses = "all";
    public static readonly string[] SortKeys = ["code", "name", "status", "vessels"];
    public static readonly string[] QueryKeys = ["q", "status", "sort", "dir", "offset", "limit"];

    public static bool IsQueryClosed(IEnumerable<KeyValuePair<string, int>> query) =>
        query.All(p => QueryKeys.Contains(p.Key, StringComparer.OrdinalIgnoreCase) && p.Value == 1);

    // null or "all" lists every status; otherwise an exact legal-entity status (Draft|Active|Inactive).
    public static bool IsStatusFilter(string? value) =>
        value is null or AllStatuses || HrLegalEntityPolicy.Statuses.Contains(value, StringComparer.Ordinal);

    public static bool IsSort(string? value) => value is null || SortKeys.Contains(value, StringComparer.Ordinal);
    public static bool IsDirection(string? value) => value is null or "asc" or "desc";

    // Same bound as the vessel registry search: at most 100 characters, no control characters.
    public static bool IsSearch(string? q) => VesselRegistryPolicy.IsSearch(q);

    // Vessel registry company filter: a company id (no "none": every vessel belongs to a company).
    public static bool IsCompanyFilter(string? value, out Guid? id)
    {
        id = null;
        if (value is null) return true;
        if (Guid.TryParseExact(value, "D", out var parsed) && parsed != Guid.Empty) { id = parsed; return true; }
        return false;
    }
}
