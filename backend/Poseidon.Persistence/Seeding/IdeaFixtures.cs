using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// v6 IDEA-01..07 optional administrative fixture, loaded only with --demo-fixtures. Per company one FICTIONAL idea DRAFT without an area or a
// proposal, so it cannot be sent as it is. No submission, evaluation, score, benefit measurement or person is seeded; the administrative
// import is its writer and nobody can evaluate a draft. Add-missing; operator edits are kept.
public static class IdeaFixtures
{
    public static Guid IdeaId(Guid company) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.idea.v1:" + company.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic idea fixtures require an administrative audited transaction.");
        foreach (var company in companies)
        {
            var id = IdeaId(company.Id); if (await db.Ideas.AnyAsync(r => r.TenantId == company.TenantId && r.Id == id, ct)) continue;
            var now = db.Clock.GetUtcNow();
            const string json = """{"title":"FICTIONAL idea - incomplete draft","area":null,"problem":"FICTIONAL problem text for trying the idea screens.","proposal":null,"expectedBenefit":null,"anonymous":false}""";
            db.Ideas.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, Code = "IDEA-" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = json, SavedAt = now });
            await db.SaveChangesAsync(ct);
            db.IdeaEvents.Add(new() { TenantId = company.TenantId, IdeaId = id, Revision = 1, ReasonCode = "CREATE", ContentJson = json, SavedAt = now }); await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
