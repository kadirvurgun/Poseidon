using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// 17.01 s34 and 57.01 optional administrative fixture, not wired into normal startup or seed import. Per company one FICTIONAL recognition
// program DRAFT without criteria; per vessel one FICTIONAL open recommendation without an owner or a date. No nomination, decision or person.
// Add-missing; operator edits are kept.
public static class FollowUpFixtures
{
    private static Guid Key(string kind, Guid id) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.follow-up." + kind + ".v1:" + id.ToString("D"))).AsSpan(0, 16));
    public static Guid ProgramId(Guid company) => Key("program", company);
    public static Guid RecommendationId(Guid vessel) => Key("recommendation", vessel);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic follow-up fixtures require an administrative audited transaction.");
        foreach (var company in companies)
        {
            var id = ProgramId(company.Id); if (await db.RecognitionRecords.AnyAsync(r => r.TenantId == company.TenantId && r.Id == id, ct)) continue;
            var now = db.Clock.GetUtcNow(); const string json = """{"name":"FICTIONAL recognition program - incomplete draft","periodStart":null,"periodEnd":null,"criteria":[]}""";
            db.RecognitionRecords.Add(new() { TenantId = company.TenantId, CompanyId = company.Id, Id = id, Code = "FICTIONAL-" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = json, SavedAt = now }); await db.SaveChangesAsync(ct);
            db.RecognitionEvents.Add(new() { TenantId = company.TenantId, RecordId = id, Revision = 1, ReasonCode = "CREATE", ContentJson = json, SavedAt = now }); await db.SaveChangesAsync(ct);
        }
        foreach (var vessel in vessels)
        {
            var id = RecommendationId(vessel.Id); if (await db.RecommendationReviews.AnyAsync(r => r.TenantId == vessel.TenantId && r.Id == id, ct)) continue;
            var now = db.Clock.GetUtcNow();
            db.RecommendationReviews.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, Id = id, Title = "FICTIONAL recommendation", Text = "FICTIONAL text for trying the follow-up list. It refers to no real finding.", Domain = "TECHNICAL", CreatedAt = now, SavedAt = now });
            await db.SaveChangesAsync(ct);
            db.RecommendationEvents.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, ReviewId = id, Revision = 1, ReasonCode = "CREATE", SavedAt = now }); await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
