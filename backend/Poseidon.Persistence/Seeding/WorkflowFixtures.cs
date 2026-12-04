using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// 54.03 optional administrative fixture, not wired into normal startup or seed import. Per company one FICTIONAL workflow DRAFT without
// steps, owner, submission or decision, so it can never be approved as it is. Add-missing; operator edits kept.
public static class WorkflowFixtures
{
    private const string Draft = """{"name":"FICTIONAL risk assessment steps - incomplete draft","risk":null,"ownerId":null,"notes":null,"nodes":[],"edges":[]}""";
    public static Guid DefinitionId(Guid company) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.workflow.definition.v1:" + company.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic workflow fixtures require an administrative audited transaction.");
        foreach (var company in companies)
        {
            if (!await db.Companies.AnyAsync(c => c.TenantId == company.TenantId && c.Id == company.Id, ct)) throw new InvalidOperationException("Synthetic workflow scope is unavailable.");
            var id = DefinitionId(company.Id); if (await db.WorkflowDefinitions.AnyAsync(d => d.TenantId == company.TenantId && d.Id == id, ct)) continue;
            var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(string.Join(':', id, "1", "RISK_ASSESSMENT", Draft));
            db.WorkflowDefinitions.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, SubjectType = "RISK_ASSESSMENT", Code = "FICTIONAL_" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = Draft, Hash = hash, SavedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.WorkflowDefinitionRevisions.Add(new() { TenantId = company.TenantId, DefinitionId = id, Revision = 1, VersionNo = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", ContentJson = Draft, Hash = hash, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
