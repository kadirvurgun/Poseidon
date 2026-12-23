using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// MD-03 optional demo fixture (--demo-fixtures only): per tenant a few FICTIONAL equipment types, all Active, so
// "Tanımlamalar › Ekipman tipleri" has rows to show and the equipment form has something to choose. Codes and names are invented
// (KURGUSAL/FICTIONAL); they are not a class-approved equipment list or a maker catalog, and no equipment is linked, verified or
// declared fit for service because of them. Add-missing by deterministic id and code; operator rows (even inactive ones) are kept.
public static class EquipmentTypeFixtures
{
    public static readonly (string Code, string Name, string Category)[] Types =
    [
        ("KURGUSAL-EQT-ME", "KURGUSAL demo main engine", "Propulsion"),
        ("KURGUSAL-EQT-GEN", "KURGUSAL demo generator", "Electrical"),
        ("KURGUSAL-EQT-PUMP", "KURGUSAL demo pump", "Auxiliary"),
        ("KURGUSAL-EQT-CRANE", "KURGUSAL demo crane", "Deck"),
        ("KURGUSAL-EQT-TWINCH", "KURGUSAL demo towing winch", "Towing"),
    ];

    public static Guid Id(Guid tenant, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.equipment-type.v1:" + tenant.ToString("D") + ":" + code)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        foreach (var tenant in tenants)
        {
            foreach (var (code, name, category) in Types)
            {
                var id = Id(tenant.Id, code);
                if (await db.EquipmentTypes.AnyAsync(t => t.TenantId == tenant.Id && (t.Id == id || t.Code == code), ct)) continue;
                db.EquipmentTypes.Add(new EquipmentType { TenantId = tenant.Id, Id = id, Code = code, Name = name, Category = category,
                    Description = "FICTIONAL demo equipment type; not a class-approved equipment list or maker catalog entry." });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
