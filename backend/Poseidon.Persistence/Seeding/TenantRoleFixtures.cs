using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// UAT5-ACCESS optional demo fixture: per tenant one FICTIONAL tenant role with one DRAFT revision (Today and Fleet: View). Provenance
// SyntheticUnverified, so it can never be published (CHECK CK_TenantRoles_Closed, storage guard and the publish command refuse it), assigned
// (assignment needs a published role) or edited by a person. No publication, assignment, approval or receipt is seeded. Add-missing.
public static class TenantRoleFixtures
{
    public const string Code = "KURGUSAL_ORNEK_ROL";
    public static Guid RoleId(Guid tenant) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.tenant-role.v1:" + tenant.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants)
        {
            var id = RoleId(tenant.Id);
            if (await db.TenantRoles.AnyAsync(r => r.TenantId == tenant.Id && (r.Id == id || r.Code == Code), ct)) continue;
            var grants = TenantRolePolicy.Modules.ToDictionary(m => m, m => m is "today" or "fleet" ? AccessLevel.View : AccessLevel.None);
            var canonical = TenantRolePolicy.Canonical(grants);
            db.TenantRoles.Add(new TenantRole { TenantId = tenant.Id, Id = id, Code = Code, Name = "KURGUSAL örnek rol (taslak)", Automated = false,
                CreatedBy = "system:synthetic-demo-fixture", CreatedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            // The permission snapshot of a draft is a preview only; the server recomputes it at publication, which this role never reaches.
            db.TenantRoleRevisions.Add(new TenantRoleRevision { TenantId = tenant.Id, RoleId = id, Revision = 1, State = TenantRolePolicy.Draft, Grants = canonical,
                Permissions = "", ContentHash = TenantRolePolicy.ContentHash(Code, false, canonical),
                Reason = "FICTIONAL example draft for testing the role editor. Never published; not a company role.",
                AuthorId = "system:synthetic-demo-fixture", CreatedAt = now, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
