using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// MD-02 optional demo fixture (--demo-fixtures only): per tenant two FICTIONAL fleet groups and a starter vessel type catalog
// (common ship and tug types), all Active, so "Tanımlamalar › Filo grupları / Gemi tipleri" has rows to show. A type is a
// company classification, not a class, flag or survey fact: no vessel is classified, no regulatory profile ShipType is written,
// nothing is verified, approved or receipted. Add-missing by deterministic id and code; operator rows (even retired) are kept.
public static class FleetClassificationFixtures
{
    public static readonly (string Code, string Name, string Description)[] Groups =
    [
        ("KURGUSAL-DOGU", "KURGUSAL Doğu filosu", "FICTIONAL example fleet group. A company chooses which vessels it groups here."),
        ("KURGUSAL-LIMAN", "KURGUSAL Liman hizmetleri", "FICTIONAL example group for harbour service craft."),
    ];

    public static readonly (string Code, string Name, VesselKind Kind)[] Types =
    [
        ("BULK", "Bulk carrier", VesselKind.Ship),
        ("TANKER-OC", "Oil/chemical tanker", VesselKind.Ship),
        ("CONTAINER", "Container ship", VesselKind.Ship),
        ("GENERAL-CARGO", "General cargo", VesselKind.Ship),
        ("HARBOUR-TUG", "Harbour tug", VesselKind.Tug),
        ("ASD-TUG", "ASD tug", VesselKind.Tug),
    ];

    public static Guid Id(Guid tenant, string kind, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.fleet-classification.v1:" + kind + ":" + tenant.ToString("D") + ":" + code)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        foreach (var tenant in tenants)
        {
            foreach (var (code, name, description) in Groups)
            {
                var id = Id(tenant.Id, "fleet-group", code);
                if (await db.FleetGroups.AnyAsync(g => g.TenantId == tenant.Id && (g.Id == id || g.Code == code), ct)) continue;
                db.FleetGroups.Add(new FleetGroup { TenantId = tenant.Id, Id = id, Code = code, Name = name, Description = description });
            }
            foreach (var (code, name, kind) in Types)
            {
                var id = Id(tenant.Id, "vessel-type", code);
                if (await db.VesselTypes.AnyAsync(t => t.TenantId == tenant.Id && (t.Id == id || t.Code == code), ct)) continue;
                db.VesselTypes.Add(new VesselType { TenantId = tenant.Id, Id = id, Code = code, Name = name, Kind = kind });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
