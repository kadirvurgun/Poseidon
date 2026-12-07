using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// PTW (50.01 Rev3 N19-N39) optional administrative fixture, loaded with the demo fixtures. Per vessel one FICTIONAL incomplete permit DRAFT:
// no team, no risk link, no window, no answers, no isolation, no gas reading, no submission, approval, activation or receipt. Add-missing; operator edits kept.
// UAT4: per such permit one FICTIONAL incomplete SIMOPS review DRAFT (50.01 Rev3 paragraph 176): no coordinator, communication, controls or measures,
// no frozen membership, never submitted or decided (no signed safety decision is seeded).
public static class PermitToWorkFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Guid SimopsReviewId(Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.simops-review.v1:" + vessel.ToString("D"))).AsSpan(0, 16));
    public static Guid PermitId(Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.permit-to-work.v1:" + vessel.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic permit fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels)
        {
            if (!await db.Vessels.AnyAsync(v => v.TenantId == vessel.TenantId && v.Id == vessel.Id, ct)) throw new InvalidOperationException("Synthetic permit scope is unavailable.");
            var id = PermitId(vessel.Id);
            if (await db.WorkPermits.AnyAsync(r => r.TenantId == vessel.TenantId && r.Id == id, ct)) { await AddMissingReviewAsync(db, vessel, id, now, ct); continue; }
            var content = PermitContent.Empty with { Title = "FICTIONAL permit - incomplete draft", Location = "FICTIONAL location" };
            if (!PermitToWorkPolicy.ValidDraft(content)) throw new InvalidOperationException("Synthetic permit schema unavailable.");
            var json = JsonSerializer.Serialize(content, Json); var hash = RegisterStorage.Hash("SyntheticUnverified:" + vessel.Id + ":" + json);
            db.WorkPermits.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, Id = id, PermitNo = "FICTIONAL-PTW-" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = json, Hash = hash,
                SavedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.WorkPermitEvents.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, PermitId = id, Revision = 1, Action = "CREATE", State = PermitToWorkPolicy.Draft, ContentJson = json, Hash = hash, RecordedAt = now });
            await db.SaveChangesAsync(ct);
            await AddMissingReviewAsync(db, vessel, id, now, ct);
        }
        // Caller commits.
    }

    // Only for the synthetic permit, and only while that permit has no live review (an operator's own review is never replaced).
    private static async Task AddMissingReviewAsync(PoseidonDbContext db, Vessel vessel, Guid permit, DateTimeOffset now, CancellationToken ct)
    {
        var id = SimopsReviewId(vessel.Id);
        if (await db.SimopsReviews.AnyAsync(r => r.TenantId == vessel.TenantId && (r.Id == id || r.PermitId == permit && r.State != SimopsReviewPolicy.Withdrawn), ct)) return;
        if (!await db.WorkPermits.AnyAsync(r => r.TenantId == vessel.TenantId && r.VesselId == vessel.Id && r.Id == permit && r.Provenance == "SyntheticUnverified", ct)) return;
        var content = SimopsReviewContent.Empty;
        if (!SimopsReviewPolicy.ValidDraft(content)) throw new InvalidOperationException("Synthetic SIMOPS review schema unavailable.");
        var json = JsonSerializer.Serialize(content, Json); var hash = RegisterStorage.Hash("SyntheticUnverified:simops:" + vessel.Id + ":" + json);
        db.SimopsReviews.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, Id = id, PermitId = permit, ContentJson = json, ContentHash = hash, SavedAt = now, Provenance = "SyntheticUnverified" });
        await db.SaveChangesAsync(ct);
        db.SimopsReviewEvents.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, ReviewId = id, Revision = 1, Action = SimopsReviewPolicy.Create, State = SimopsReviewPolicy.Draft,
            ContentJson = json, ContentHash = hash, RecordedAt = now });
        await db.SaveChangesAsync(ct);
    }
}
