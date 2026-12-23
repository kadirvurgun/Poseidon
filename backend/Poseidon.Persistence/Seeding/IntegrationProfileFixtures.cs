using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// UXF-05 optional demo fixture (--demo-fixtures only): per company three FICTIONAL integration profiles so the "Entegrasyon profilleri" grid has
// rows to show. All are DRAFT (or DISABLED) and SyntheticUnverified, which the database refuses to switch on; addresses end in ".invalid" (no
// resolver answers them), secret entries are invented names under "fictional/" and no secret value exists anywhere. No test result, no delivery.
// Add-missing by deterministic id and name; operator rows and edits are kept.
public static class IntegrationProfileFixtures
{
    // NP-08: the ERP profiles follow a mapping template (ErpMappingTemplates); the templates themselves stay NOT_VERIFIED.
    public static readonly (string Key, string Name, string Type, string Direction, string? Endpoint, string Auth, string? Secret, string[] Events, string? Schedule, string Status, string? Erp)[] Profiles =
    [
        ("webhook", "KURGUSAL olay bildirimi (webhook)", IntegrationProfilePolicy.Webhook, IntegrationProfilePolicy.Outbound, "https://hooks.fictional-partner.invalid/poseidon",
            IntegrationProfilePolicy.Hmac, "fictional/webhook-signing", [IntegrationProfilePolicy.RunFinished], IntegrationProfilePolicy.OnEvent, IntegrationProfilePolicy.Draft, null),
        ("erp", "KURGUSAL ERP bağlantısı", IntegrationProfilePolicy.Erp, IntegrationProfilePolicy.Inbound, "https://erp.fictional-partner.invalid/api",
            IntegrationProfilePolicy.Bearer, "fictional/erp-api", [], "DAILY", IntegrationProfilePolicy.Draft, ErpMappingTemplates.Sap),
        ("erp-logo", "KURGUSAL Logo sipariş aktarımı", IntegrationProfilePolicy.Erp, IntegrationProfilePolicy.Outbound, "https://logo.fictional-partner.invalid/rest",
            IntegrationProfilePolicy.Bearer, "fictional/logo-api", [], "DAILY", IntegrationProfilePolicy.Draft, ErpMappingTemplates.Logo),
        ("sftp", "KURGUSAL SFTP CSV aktarımı", IntegrationProfilePolicy.SftpCsv, IntegrationProfilePolicy.Outbound, null,
            IntegrationProfilePolicy.NoAuth, null, [], "MANUAL", IntegrationProfilePolicy.Disabled, null),
    ];

    public static Guid Id(Guid company, string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.integration-profile.v1:" + company.ToString("D") + ":" + key)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, DateTimeOffset now, CancellationToken ct = default)
    {
        foreach (var company in companies)
        {
            foreach (var p in Profiles)
            {
                var id = Id(company.Id, p.Key);
                if (await db.IntegrationProfiles.AnyAsync(x => x.TenantId == company.TenantId && (x.Id == id || x.CompanyId == company.Id && x.Name == p.Name), ct)) continue;
                db.IntegrationProfiles.Add(new IntegrationProfile
                {
                    TenantId = company.TenantId, Id = id, CompanyId = company.Id, Name = p.Name, ConnectorType = p.Type, Direction = p.Direction, EndpointUrl = p.Endpoint,
                    AuthType = p.Auth, SecretId = p.Secret, SecretVersion = p.Secret == null ? null : "v1", EventsJson = System.Text.Json.JsonSerializer.Serialize(p.Events), Schedule = p.Schedule, ErpSystem = p.Erp,
                    Notes = "FICTIONAL demo profile; not a real connection. Edit the address and the secret entry name before testing it.",
                    Status = p.Status, StatusChangedAt = p.Status == IntegrationProfilePolicy.Draft ? null : now, CreatedAt = now, UpdatedAt = now, Provenance = "SyntheticUnverified",
                });
            }
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
