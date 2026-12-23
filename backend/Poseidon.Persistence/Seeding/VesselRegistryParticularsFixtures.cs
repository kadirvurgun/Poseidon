using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// MD-01 optional demo fixture (--demo-fixtures only): FICTIONAL registry particulars on the synthetic demo vessels, so the
// "Gemiler ve römorkörler" grid has IMO, MMSI and call sign values to show. The IMO numbers are the made-up 1000xxx series of
// VesselProfileFixtures (valid check digit, no real ship); the MMSIs use MID 200, which is not allocated to any administration,
// so they cannot be a real ship station; call signs carry the FIC prefix; tonnages and build years repeat the fictional profile
// values. Declared master data only: nothing is verified, certified or receipted. A vessel whose registry particulars already
// carry any value (an operator edit) is left as it is; a second run changes nothing.
public static class VesselRegistryParticularsFixtures
{
    public sealed record Particulars(string ImoNumber, string Mmsi, string CallSign, decimal GrossTonnage, decimal NetTonnage, decimal Deadweight,
        int BuildYear, string PortOfRegistry, decimal? BollardPullTonnes);

    public static IReadOnlyDictionary<Guid, Particulars> Values { get; } = new Dictionary<Guid, Particulars>
    {
        [Guid.Parse("30000000-0000-0000-0000-000000000001")] = new("1000019", "200000019", "FIC0001", 12000m, 6400m, 17500m, 2011, "KURGUSAL Liman A", null),
        [Guid.Parse("30000000-0000-0000-0000-000000000002")] = new("1000021", "200000021", "FIC0002", 450m, 135m, 190m, 2016, "KURGUSAL Liman B", 65m),
        [Guid.Parse("30000000-0000-0000-0000-000000000003")] = new("1000033", "200000033", "FIC0003", 8000m, 4300m, 12600m, 2008, "KURGUSAL Liman C", null),
        [Guid.Parse("30000000-0000-0000-0000-000000000004")] = new("1000045", "200000045", "FIC0004", 4200m, 1900m, 6500m, 2014, "KURGUSAL Liman D", null),
        [Guid.Parse("30000000-0000-0000-0000-000000000005")] = new("1000057", "200000057", "FIC0005", 28500m, 16200m, 50400m, 2019, "KURGUSAL Liman E", null),
        [Guid.Parse("30000000-0000-0000-0000-000000000006")] = new("1000069", "200000069", "FIC0006", 2950m, 1100m, 900m, 2003, "KURGUSAL Liman B", null),
        // No tug profile measurement exists for this tug: its bollard pull stays unknown (null), never 0.
        [Guid.Parse("30000000-0000-0000-0000-000000000007")] = new("1000071", "200000071", "FIC0007", 290m, 87m, 120m, 1998, "KURGUSAL Liman B", null),
    };

    public static async Task<int> AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic registry particulars require an administrative audited transaction.");
        var changed = 0;
        foreach (var seeded in vessels)
        {
            if (!Values.TryGetValue(seeded.Id, out var p)) continue;
            var vessel = await db.Vessels.SingleOrDefaultAsync(x => x.TenantId == seeded.TenantId && x.Id == seeded.Id, ct);
            if (vessel == null || vessel.ImoNumber != null || vessel.Mmsi != null || vessel.CallSign != null || vessel.GrossTonnage != null ||
                vessel.NetTonnage != null || vessel.Deadweight != null || vessel.BuildYear != null || vessel.PortOfRegistry != null || vessel.BollardPullTonnes != null)
                continue;
            // The IMO number is unique per tenant: never take one an operator already gave to another vessel.
            if (await db.Vessels.AnyAsync(x => x.TenantId == vessel.TenantId && x.ImoNumber == p.ImoNumber, ct)) continue;
            var input = new VesselRegistryParticularsInput(p.ImoNumber, p.Mmsi, p.CallSign, p.GrossTonnage, p.NetTonnage, p.Deadweight, p.BuildYear,
                p.PortOfRegistry, vessel.Kind == VesselKind.Tug ? p.BollardPullTonnes : null, vessel.Version == 0 ? 1u : vessel.Version);
            if (VesselRegistryParticularsPolicy.Validate(input, vessel.Kind == VesselKind.Tug, db.Clock.GetUtcNow().Year).Count > 0)
                throw new InvalidOperationException("Synthetic registry particulars are invalid.");
            vessel.ImoNumber = input.ImoNumber; vessel.Mmsi = input.Mmsi; vessel.CallSign = input.CallSign;
            vessel.GrossTonnage = input.GrossTonnage; vessel.NetTonnage = input.NetTonnage; vessel.Deadweight = input.Deadweight;
            vessel.BuildYear = input.BuildYear; vessel.PortOfRegistry = input.PortOfRegistry; vessel.BollardPullTonnes = input.BollardPullTonnes;
            changed++;
        }
        await db.SaveChangesAsync(ct);
        // Caller commits.
        return changed;
    }
}
