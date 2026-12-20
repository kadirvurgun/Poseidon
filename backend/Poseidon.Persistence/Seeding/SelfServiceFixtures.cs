using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-06 and NP-09, opt-in (--demo-fixtures). Per synthetic crew person (CrewFixtures: one per vessel) one FICTIONAL certificate DRAFT without a
// document and one FICTIONAL open correction request; per tenant one FICTIONAL risk template DRAFT copied from a starter proposal, with its copy
// record. Nothing is reviewed, verified, answered, submitted or published, no account link is created and no file is stored. Add-missing; edits kept.
public static class SelfServiceFixtures
{
    public const string TemplateCode = "FICTIONAL-STARTER-HOT-WORK", Starter = "RT-STARTER-HOT-WORK";
    private static Guid Key(string kind, Guid scope) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.self-service." + kind + ".v1:" + scope.ToString("D"))).AsSpan(0, 16));
    public static Guid DraftId(Guid person) => Key("draft", person);
    public static Guid RequestId(Guid person) => Key("request", person);
    public static Guid TemplateId(Guid tenant) => Key("starter-template", tenant);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic self-service fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels)
        {
            // The synthetic person of CrewFixtures has the id of its vessel.
            if (!await db.Persons.AnyAsync(p => p.TenantId == vessel.TenantId && p.Id == vessel.Id, ct)) continue;
            var account = Key("account", vessel.Id);
            if (!await db.CrewCredentialDrafts.AnyAsync(d => d.TenantId == vessel.TenantId && d.Id == DraftId(vessel.Id), ct))
                db.CrewCredentialDrafts.Add(new() { TenantId = vessel.TenantId, Id = DraftId(vessel.Id), PersonId = vessel.Id, AccountId = account, CertificateType = "FICTIONAL certificate type",
                    CreatedAt = now, SavedAt = now, Provenance = "SyntheticUnverified" });
            if (!await db.CrewCorrectionRequests.AnyAsync(r => r.TenantId == vessel.TenantId && r.Id == RequestId(vessel.Id), ct))
                db.CrewCorrectionRequests.Add(new() { TenantId = vessel.TenantId, Id = RequestId(vessel.Id), PersonId = vessel.Id, AccountId = account, Field = "OTHER",
                    Requested = "FICTIONAL correction request placeholder", CreatedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
        }
        foreach (var tenant in vessels.Select(v => v.TenantId).Distinct())
        {
            var id = TemplateId(tenant);
            if (await db.RiskTemplates.AnyAsync(t => t.TenantId == tenant && (t.Id == id || t.TemplateCode == TemplateCode), ct)) continue;
            var n = 0; var content = RiskStarterCatalog.TemplateContent(Starter, () => Key("starter-item-" + n++, tenant));
            var json = JsonSerializer.Serialize(content, JsonSerializerOptions.Web); var author = Key("author", tenant);
            db.RiskTemplates.Add(new() { TenantId = tenant, Id = id, TemplateCode = TemplateCode, LatestRevision = 1, CreatedBy = author, CreatedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.RiskTemplateRevisions.Add(new() { TenantId = tenant, TemplateId = id, Revision = 1, Status = RiskPolicy.Draft, ContentJson = json, Hash = RegisterStorage.Hash("SyntheticUnverified:" + id + ":" + json),
                AuthorsJson = JsonSerializer.Serialize(new[] { author }, JsonSerializerOptions.Web), ActorId = author, SavedAt = now, Provenance = "SyntheticUnverified" });
            db.RiskStarterCopies.Add(new() { TenantId = tenant, Id = Key("starter-copy", tenant), StarterCode = Starter, StarterVersion = RiskStarterCatalog.Version, TargetKind = RiskStarterCatalog.Template,
                TargetId = id, ActorId = author, CopiedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
