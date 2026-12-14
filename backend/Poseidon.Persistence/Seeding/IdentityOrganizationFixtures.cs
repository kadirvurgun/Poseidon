using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// IDENTITY-LOCAL-01 WP-D optional demo fixture (--demo-fixtures only): per tenant three example job titles and two FICTIONAL user
// groups WITHOUT members, roles or permissions, so the identity administration screens have something to pick. A group grants
// nothing until an administrator links roles/permissions within the administrator's own authority. No account, credential, profile,
// policy revision, approval or receipt is seeded. Add-missing by deterministic id and code; operator rows are kept.
public static class IdentityOrganizationFixtures
{
    public const string Actor = "system:synthetic-demo-fixture";

    public static readonly (string Code, string Name)[] JobTitles =
        [("FLEET_MANAGER", "Filo Müdürü"), ("SUPERINTENDENT", "Teknik Süpervizör"), ("CREWING_OFFICER", "Personel Sorumlusu")];

    public static readonly (string Code, string Name, string Description)[] Groups =
    [
        ("KURGUSAL_FILO_OFISI", "KURGUSAL Filo ofisi", "FICTIONAL example group without permissions. An administrator adds roles or permissions within the own authority."),
        ("KURGUSAL_TEKNIK_EKIP", "KURGUSAL Teknik ekip", "FICTIONAL example group without permissions. An administrator adds roles or permissions within the own authority."),
    ];

    public static Guid Id(Guid tenant, string kind, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.identity-organization.v1:" + kind + ":" + tenant.ToString("D") + ":" + code)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants)
        {
            foreach (var (code, name) in JobTitles)
            {
                var id = Id(tenant.Id, "job-title", code);
                if (await db.JobTitles.AnyAsync(t => t.TenantId == tenant.Id && (t.Id == id || t.Code == code), ct)) continue;
                db.JobTitles.Add(new JobTitle { TenantId = tenant.Id, Id = id, Code = code, Name = name, Status = UserGroupStorage.Active, CreatedBy = Actor, CreatedAt = now });
            }
            foreach (var (code, name, description) in Groups)
            {
                var id = Id(tenant.Id, "user-group", code);
                if (await db.UserGroups.AnyAsync(g => g.TenantId == tenant.Id && (g.Id == id || g.Code == code), ct)) continue;
                db.UserGroups.Add(new UserGroup { TenantId = tenant.Id, Id = id, Code = code, Name = name, Description = description,
                    Status = UserGroupStorage.Active, CreatedBy = Actor, CreatedAt = now });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
