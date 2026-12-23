using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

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

    // Samples for a tester of the runs: a file import, an HTTPS source that the opt-in fictional partner answers (Integration:TestPartner:Enabled),
    // an export file and the two mappings. No owner, author, submission, decision or activation. The mappings have no pinned target, so a person
    // checks and saves them before they can be sent for review.
    public const string PartnerCode = "FICTIONAL-PARTNER", PartnerAddress = "https://fictional-partner.invalid/feed", PartnerSecret = "fictional/test-partner", PartnerSecretVersion = "v1";
    public static Guid SampleId(Guid company, string sample) => Key("sample-" + sample, company);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static async Task AddMissingSamplesAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic integration fixtures require an administrative audited transaction.");
        ConnectorContent file = new("KURGUSAL ekipman dosyası", "FILE_IMPORT", "INBOUND", IntegrationPolicy.ControlledFile, "NONE", null, null, ["equipment"], new("MANUAL", null), "STANDARD", null, "KURGUSAL örnek. Bir sorumlu seçip kaydedin."),
            pull = file with { Name = "KURGUSAL iş ortağı veri akışı", ConnectorType = "PULL_API", Protocol = IntegrationPolicy.HttpsJson, AuthType = "OAUTH2_CLIENT", EndpointPolicyCode = PartnerCode, SecretRef = new(PartnerSecret, PartnerSecretVersion), Schedule = new("INTERVAL", 3600) },
            export = file with { Name = "KURGUSAL ekipman dışa aktarımı", ConnectorType = "OUTBOUND_COMMAND", Direction = "OUTBOUND" };
        MappingEntry Copy(string target, string path) => new(target, [path], null, null, [new("TRIM", null, null, null)], null, "REJECT_ROW", null);
        MappingContent mapping = new("equipment", [new("/id", "STRING", true), new("/number", "STRING", false), new("/title", "STRING", false), new("/kind", "STRING", false), new("/maker", "STRING", false)],
            [Copy("record_key", "/id"), Copy("code", "/number"), Copy("name", "/title"), Copy("level", "/kind"), Copy("maker", "/maker")], ["/id"]);
        foreach (var company in companies)
        {
            Task Put(string sample, string code, string kind, object content, Guid? connector = null, string? pin = null) => Add(db, company, SampleId(company.Id, sample), kind, connector, JsonSerializer.Serialize(content, content.GetType(), Web), pin, ct, code);
            await Put("file", "FICTIONAL-FILE-IN", "CONNECTOR", file); await Put("pull", "FICTIONAL-FEED-IN", "CONNECTOR", pull, null, PartnerAddress); await Put("export", "FICTIONAL-FILE-OUT", "CONNECTOR", export);
            await Put("file-map", "FICTIONAL-FILE-MAP", "MAPPING", mapping, SampleId(company.Id, "file")); await Put("pull-map", "FICTIONAL-FEED-MAP", "MAPPING", mapping, SampleId(company.Id, "pull"));
        }
        // Caller commits.
    }
    private static async Task Add(PoseidonDbContext db, Company company, Guid id, string kind, Guid? connector, string json, string? pin, CancellationToken ct, string? code = null)
    {
        code ??= "FICTIONAL-" + id.ToString("N")[..8].ToUpperInvariant();
        // A definition of a person with the same code wins; its mapping sample is then left out as well.
        if (await db.IntegrationDefinitions.AnyAsync(d => d.TenantId == company.TenantId && (d.Id == id || d.CompanyId == company.Id && d.Kind == kind && d.Code == code), ct) ||
            connector != null && !await db.IntegrationDefinitions.AnyAsync(d => d.TenantId == company.TenantId && d.Id == connector, ct)) return;
        var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(string.Join(':', id, "1", pin, json));
        db.IntegrationDefinitions.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, Kind = kind, ConnectorId = connector, Code = code, ContentJson = json,
            Pin = pin, Hash = hash, SavedAt = now, Provenance = "SyntheticUnverified" });
        await db.SaveChangesAsync(ct);
        db.IntegrationDefinitionRevisions.Add(new() { TenantId = company.TenantId, DefinitionId = id, Revision = 1, VersionNo = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", ContentJson = json, Pin = pin, Hash = hash, SavedAt = now });
        await db.SaveChangesAsync(ct);
    }
}
