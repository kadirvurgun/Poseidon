using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// MD-03 optional demo fixture (--demo-fixtures only): per tenant a few FICTIONAL training types, all Active, so
// "Tanımlamalar › Eğitim tipleri" has rows to show. Codes and names are invented (KURGUSAL/FICTIONAL); they are not an approved
// STCW or company catalog, no validity is asserted (ValidityMonths stays null = not recorded) and nobody is trained, competent
// or fit for duty because of them. Add-missing by deterministic id and code; operator rows (even inactive ones) are kept.
public static class TrainingTypeFixtures
{
    public static readonly (string Code, string Name, string Category)[] Types =
    [
        ("KURGUSAL-TRN-001", "KURGUSAL demo safety training", "Stcw"),
        ("KURGUSAL-TRN-002", "KURGUSAL demo company procedure training", "Company"),
        ("KURGUSAL-FAM-003", "KURGUSAL demo ship familiarization", "Familiarization"),
    ];

    public static Guid Id(Guid tenant, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.training-type.v1:" + tenant.ToString("D") + ":" + code)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        foreach (var tenant in tenants)
        {
            foreach (var (code, name, category) in Types)
            {
                var id = Id(tenant.Id, code);
                if (await db.TrainingTypes.AnyAsync(t => t.TenantId == tenant.Id && (t.Id == id || t.Code == code), ct)) continue;
                db.TrainingTypes.Add(new TrainingType { TenantId = tenant.Id, Id = id, Code = code, Name = name, Category = category,
                    Notes = "FICTIONAL demo training type; not an approved STCW or company catalog entry." });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
