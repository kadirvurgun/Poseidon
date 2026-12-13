using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OP-01 (docs/analysis/product-ux-gap-20261211.md §2.2): an operation list opens on every vessel the reader may see. The vessel filter
// and the New dialog read this list; CanWrite is the create predicate of the module for that vessel, decided on the server.
// B1: Status (Active|Retired) marks a retired vessel: it stays in the filter (history) but is not offered for New. CanWrite stays the
// module write predicate (it also gates updates of existing records, which a retired vessel still allows).
public sealed record OperationVesselDto(Guid Id, string Code, string Name, string Kind, bool CanWrite, string Status);

internal static class OperationVesselList
{
    // Ships of one tenant are few; above this the list says so in its coverage instead of reading an unbounded set.
    internal const int MaxVessels = 500;
    internal const string VesselLimitExceeded = "VesselScopeLimitExceeded";

    // An optional ?vesselId=: absent is "all vessels in scope"; present must be one canonical, non-empty GUID.
    // OP-04: an endpoint whose public key is another name (regulatory reviews: ?vessel=) passes that name; the rule is the same.
    internal static bool OptionalVessel(IQueryCollection query, out Guid? vessel, string key = "vesselId")
    {
        vessel = null;
        if (!query.TryGetValue(key, out var raw)) return true;
        if (raw.Count != 1 || !Guid.TryParseExact(raw[0], "D", out var id) || id == Guid.Empty) return false;
        vessel = id; return true;
    }

    // Every key is known and given once; the same rule as the vessel-scoped reads.
    internal static bool KnownKeys(IQueryCollection query, params string[] allowed) => KnownKeysOf(query, "vesselId", allowed);

    // OP-04: KnownKeys for an endpoint whose vessel key is another name; "vesselId" is then an unknown key like any other.
    internal static bool KnownKeysOf(IQueryCollection query, string vesselKey, params string[] allowed) =>
        !query.Any(q => q.Value.Count != 1 || q.Key != vesselKey && !allowed.Contains(q.Key));

    // The reader's vessels (tenant and vessel scope of the actor), by code. Limited says that more vessels exist than were read.
    internal static async Task<(Vessel[] Vessels, bool Limited)> Scoped(PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var rows = await a.Scope(db.Vessels.AsNoTracking()).OrderBy(v => v.Code).ThenBy(v => v.Id).Take(MaxVessels + 1).ToArrayAsync(ct);
        return rows.Length > MaxVessels ? (rows[..MaxVessels], true) : (rows, false);
    }

    internal static OperationVesselDto[] Describe(IEnumerable<Vessel> vessels, Func<Guid, bool> canWrite) =>
        [.. vessels.Select(v => new OperationVesselDto(v.Id, v.Code, v.Name, v.Kind.ToString(), canWrite(v.Id), v.Status))];

    // OP-02: the coverage of a page. Only a page without a vessel filter can be cut by the vessel bound.
    internal static string[] Coverage(bool limited, Guid? filter) => limited && filter == null ? [VesselLimitExceeded] : [];

    // OP-02: the vessels one list reads. A given filter is that vessel alone; null when it is unknown or outside the reader's scope,
    // which the caller answers with its one generic 404. Without a filter every vessel of Scoped is read.
    internal static async Task<OperationVesselReach?> Reach(PoseidonDbContext db, TrustedActor a, Guid? filter, CancellationToken ct)
    {
        var wanted = filter is { } f ? await a.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == f).SingleOrDefaultAsync(ct) : null;
        if (filter != null && wanted == null) return null;
        var (scoped, limited) = await Scoped(db, a, ct);
        return new(filter, wanted != null ? [wanted] : scoped, scoped, limited);
    }
}

// Read: the vessels whose rows the list holds. Scoped: the reader's vessels, for the filter and the New dialog. Limited: Scoped was cut.
internal sealed record OperationVesselReach(Guid? Filter, Vessel[] Read, Vessel[] Scoped, bool Limited)
{
    internal Guid[] Ids => [.. Read.Select(v => v.Id)];
    internal string[] Coverage => OperationVesselList.Coverage(Limited, Filter);
    internal Vessel Named(Guid id) => Read.First(v => v.Id == id);
}
