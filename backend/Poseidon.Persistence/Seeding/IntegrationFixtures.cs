using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// 63.02 optional administrative fixture, not wired into normal startup or seed import. Per company one FICTIONAL connector DRAFT and one
// FICTIONAL mapping DRAFT: no address, secret reference, owner, source field, submission, decision or delivery. Add-missing; operator edits kept.
public static class IntegrationFixtures
{
    private static Guid Key(string kind, Guid company) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.integration." + kind + ".v1:" + company.ToString("D"))).AsSpan(0, 16));
    public static Guid ConnectorId(Guid company) => Key("connector", company);
    public static Guid MappingId(Guid company) => Key("mapping", company);

    // targetPin: the current import template of the vessel target, "version|fingerprint".
    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, string targetPin, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic integration fixtures require an administrative audited transaction.");
        foreach (var company in companies)
        {
            if (!await db.Companies.AnyAsync(c => c.TenantId == company.TenantId && c.Id == company.Id, ct)) throw new InvalidOperationException("Synthetic integration scope is unavailable.");
            var connector = ConnectorId(company.Id);
            await Add(db, company, connector, "CONNECTOR", null, """{"name":"FICTIONAL file import - incomplete draft","connectorType":null,"direction":null,"protocol":null,"authType":null,"endpointPolicyCode":null,"secretRef":null,"domainCodes":[],"schedule":null,"criticality":null,"ownerId":null,"notes":null}""", null, ct);
            await Add(db, company, MappingId(company.Id), "MAPPING", connector, """{"targetSchema":"vessel","sourceFields":[],"entries":[],"identityPaths":[]}""", targetPin, ct);
        }
        // Caller commits.
    }
    private static async Task Add(PoseidonDbContext db, Company company, Guid id, string kind, Guid? connector, string json, string? pin, CancellationToken ct)
    {
        if (await db.IntegrationDefinitions.AnyAsync(d => d.TenantId == company.TenantId && d.Id == id, ct)) return;
        var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(string.Join(':', id, "1", pin, json));
        db.IntegrationDefinitions.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, Kind = kind, ConnectorId = connector, Code = "FICTIONAL-" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = json,
            Pin = pin, Hash = hash, SavedAt = now, Provenance = "SyntheticUnverified" });
        await db.SaveChangesAsync(ct);
        db.IntegrationDefinitionRevisions.Add(new() { TenantId = company.TenantId, DefinitionId = id, Revision = 1, VersionNo = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", ContentJson = json, Pin = pin, Hash = hash, SavedAt = now });
        await db.SaveChangesAsync(ct);
    }
}
