using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// Opt-in FICTIONAL tenant definitions for a test environment, loaded with the demo fixtures: per tenant one code list draft and one draft of added
// fields for the change (MOC) form that uses it (one of them conditional). Nothing is published: a second account with config.approve publishes the list and then the fields.
// Add-missing; a definition of the tenant itself (any revision) always wins over the example.
public static class TenantDefinitionFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public const string ListCode = "KURGUSAL_ONCELIK";
    public static Guid DefinitionId(Guid tenant, string kind, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.tenant-definition.v1:" + tenant.ToString("D") + ":" + kind + ":" + code)).AsSpan(0, 16));

    public static TenantDefinitionContent List() => new("KURGUSAL değişiklik önceliği",
        [new("LOW", "KURGUSAL düşük", true, 10), new("MEDIUM", "KURGUSAL orta", true, 20), new("HIGH", "KURGUSAL yüksek", true, 30)], []);
    public static TenantDefinitionContent MocFields() => new(null, [],
    [
        new("kurgusal_oncelik", "KURGUSAL öncelik", TenantDefinitionPolicy.Lookup, true, ListCode, 10, true, "KURGUSAL örnek alan; şirket kuralı değildir."),
        new("kurgusal_maliyet", "KURGUSAL tahmini maliyet (EUR)", TenantDefinitionPolicy.Number, false, null, 20, true, null),
        new("kurgusal_tarih", "KURGUSAL hedef tarih", TenantDefinitionPolicy.Date, false, null, 30, true, null),
        // UAT3-DYNFIELD-CONDITIONS-20261207: a conditional example. Shown and required only when the fictional priority is HIGH.
        new("kurgusal_gerekce", "KURGUSAL yüksek öncelik gerekçesi", TenantDefinitionPolicy.Text, true, null, 40, true, "KURGUSAL koşullu alan örneği; şirket kuralı değildir.",
            VisibleWhen: new(DynamicFieldConditions.All, [new("kurgusal_oncelik", DynamicFieldConditions.EqualsOp, ["HIGH"])])),
    ]);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic definition fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants)
            foreach (var (kind, code, content) in new[] { (TenantDefinitionPolicy.LookupList, ListCode, List()), (TenantDefinitionPolicy.FieldSet, TenantDefinitionPolicy.Moc, MocFields()) })
            {
                if (await db.TenantDefinitions.AnyAsync(r => r.TenantId == tenant.Id && r.Kind == kind && r.Code == code, ct)) continue;
                if (TenantDefinitionPolicy.DraftErrors(kind, content).Count > 0 || TenantDefinitionPolicy.Missing(kind, content).Length > 0)
                    throw new InvalidOperationException("Synthetic definition schema unavailable.");
                var id = DefinitionId(tenant.Id, kind, code); var json = JsonSerializer.Serialize(content, Json);
                db.TenantDefinitions.Add(new() { TenantId = tenant.Id, Id = id, Kind = kind, Code = code, Revision = 1, ContentJson = json, SavedAt = now, Provenance = "SyntheticUnverified",
                    Hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { Id = id, Kind = kind, Code = code, Revision = 1L, content = json }, Json)) });
            }
        await db.SaveChangesAsync(ct);
        // Caller commits.
    }
}
