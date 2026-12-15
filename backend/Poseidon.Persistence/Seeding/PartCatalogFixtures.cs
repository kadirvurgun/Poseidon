using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// MD-04 optional demo fixture (--demo-fixtures only): per tenant a few FICTIONAL catalog parts, all Active, so
// "Tanımlamalar › Parça kataloğu" has rows to show. Maker names and part numbers are invented (KURGUSAL/FICTIONAL); no part is
// stocked, requisitioned, approved or declared fit for any equipment. Add-missing by deterministic id and code; operator rows
// (even inactive ones) are kept.
public static class PartCatalogFixtures
{
    public static readonly (string Code, string Name, string Maker, string MakerPartNumber, string Unit, string? EquipmentType)[] Parts =
    [
        ("KURGUSAL-FLT-001", "KURGUSAL fuel oil filter element", "KURGUSAL Marine Works", "FICT-FOF-100", "pcs", "Main engine"),
        ("KURGUSAL-GSK-002", "KURGUSAL cylinder cover gasket", "KURGUSAL Marine Works", "FICT-CCG-220", "pcs", "Main engine"),
        ("KURGUSAL-IMP-003", "KURGUSAL sea water pump impeller", "KURGUSAL Pumps Ltd", "FICT-SWP-031", "pcs", "Sea water pump"),
        ("KURGUSAL-OIL-004", "KURGUSAL hydraulic oil ISO VG 46", "KURGUSAL Lubricants", "FICT-HYD-46", "L", null),
    ];

    public static Guid Id(Guid tenant, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.part-catalog.v1:" + tenant.ToString("D") + ":" + code)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        foreach (var tenant in tenants)
        {
            foreach (var (code, name, maker, number, unit, type) in Parts)
            {
                var id = Id(tenant.Id, code);
                if (await db.PartCatalogItems.AnyAsync(p => p.TenantId == tenant.Id && (p.Id == id || p.Code == code), ct)) continue;
                db.PartCatalogItems.Add(new PartCatalogItem { TenantId = tenant.Id, Id = id, Code = code, Name = name, Maker = maker,
                    MakerPartNumber = number, Unit = unit, EquipmentType = type, Notes = "FICTIONAL demo catalog part; not a real maker or part number." });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
