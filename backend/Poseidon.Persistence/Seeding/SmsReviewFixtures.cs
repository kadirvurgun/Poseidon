using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-11, opt-in (--demo-fixtures): one FICTIONAL unfinished review DRAFT per vessel. No section has an answer and nothing is submitted, acknowledged or
// accepted, so a tester who is appointed as Master completes it and another account answers it. Operator edits are kept.
public static class SmsReviewFixtures
{
    private static Guid Key(string kind, Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.sms-review." + kind + ".v1:" + vessel.ToString("D"))).AsSpan(0, 16));
    public static Guid ReviewId(Guid vessel) => Key("review", vessel);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic reviews of the Master require an administrative audited transaction.");
        foreach (var v in vessels)
        {
            var id = ReviewId(v.Id); if (await db.SmsReviews.AnyAsync(r => r.TenantId == v.TenantId && r.Id == id, ct)) continue;
            var content = SmsReviewContent.Empty with { Findings = [new(Key("finding", v.Id), "ISM_8", "FICTIONAL example: the emergency contact list on board is out of date.")],
                Recommendations = [new(Key("recommendation", v.Id), "ISM_8", "FICTIONAL example: send the contact list to the vessel after every change.", Key("finding", v.Id), null)] };
            var json = JsonSerializer.Serialize(content, JsonSerializerOptions.Web); var author = Key("author", v.Id); var now = db.Clock.GetUtcNow();
            var hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { Id = id, Edition = 1, content = json }, JsonSerializerOptions.Web));
            db.SmsReviews.Add(new() { TenantId = v.TenantId, VesselId = v.Id, Id = id, ContentJson = json, Hash = hash, CreatedBy = author, CreatedAt = now, SavedAt = now });
            db.SmsReviewRevisions.Add(new() { TenantId = v.TenantId, VesselId = v.Id, ReviewId = id, Revision = 1, ContentJson = json, Hash = hash, ActorId = author, SavedAt = now });
        }
        // Caller commits.
    }
}
