using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-11 B, opt-in (--demo-fixtures): one FICTIONAL appraisal template DRAFT per tenant, with a visible placeholder as its basis. It is not approved, so no
// appraisal can start from it, and no appraisal of a person, rating or acknowledgement is ever seeded. Operator edits are kept.
public static class CrewAppraisalFixtures
{
    public const string Code = "FIC-APPRAISAL";
    private static Guid Key(string kind, Guid tenant) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.crew-appraisal." + kind + ".v1:" + tenant.ToString("D"))).AsSpan(0, 16));
    public static Guid TemplateId(Guid tenant) => Key("template", tenant);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic appraisal templates require an administrative audited transaction.");
        foreach (var t in tenants)
        {
            var id = TemplateId(t.Id); if (await db.AppraisalTemplates.AnyAsync(x => x.TenantId == t.Id && (x.Id == id || x.Code == Code), ct)) continue;
            var content = new AppraisalTemplateContent("FICTIONAL appraisal template", null, [new(1, "FICTIONAL below the expectation"), new(2, "FICTIONAL meets the expectation"), new(3, "FICTIONAL above the expectation")],
                [new("WORK", "FICTIONAL work on board"), new("SAFETY", "FICTIONAL safety conduct")], [new("Q1", "WORK", "FICTIONAL: plans and finishes the own work.", true), new("Q2", "SAFETY", "FICTIONAL: follows the permit and lock-out rules.", true),
                    new("Q3", "SAFETY", "FICTIONAL: proposes improvements.", false)], true, [], "NONE");
            var json = JsonSerializer.Serialize(content, JsonSerializerOptions.Web); var author = Key("author", t.Id); var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { Id = id, content = json }, JsonSerializerOptions.Web));
            db.AppraisalTemplates.Add(new() { TenantId = t.Id, Id = id, Code = Code, ContentJson = json, Hash = hash, CreatedBy = author, CreatedAt = now, SavedAt = now });
            db.AppraisalTemplateRevisions.Add(new() { TenantId = t.Id, TemplateId = id, Revision = 1, ContentJson = json, Hash = hash, ActorId = author, SavedAt = now });
        }
        // Caller commits.
    }
}
