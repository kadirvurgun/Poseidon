using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// 50.01 Rev3 §14 optional administrative fixture, not wired into normal startup or seed import. Per vessel one FICTIONAL incomplete
// change DRAFT: no type, period, temporary answer, risk link, submission, review, approval or receipt. Add-missing; operator edits kept.
public static class MocFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Guid MocId(Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.moc.v1:" + vessel.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic change fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels)
        {
            if (!await db.Vessels.AnyAsync(v => v.TenantId == vessel.TenantId && v.Id == vessel.Id, ct)) throw new InvalidOperationException("Synthetic change scope is unavailable.");
            var id = MocId(vessel.Id);
            if (await db.MocRecords.AnyAsync(r => r.TenantId == vessel.TenantId && r.Id == id, ct)) continue;
            var content = new MocContent(null, "FICTIONAL change - incomplete draft", "FICTIONAL placeholder description", null, null, [vessel.Id], [], [], null, null, null, null, [], [], null, null, [], null, []);
            if (!MocPolicy.ValidDraft(content, vessel.Id)) throw new InvalidOperationException("Synthetic change schema unavailable.");
            var json = JsonSerializer.Serialize(content, Json); var hash = RegisterStorage.Hash("SyntheticUnverified:" + vessel.Id + ":" + json);
            db.MocRecords.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, Id = id, MocNo = "FICTIONAL-MOC-" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = json, Hash = hash,
                SavedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.MocRevisions.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, MocId = id, Revision = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", ContentJson = json, Hash = hash,
                SavedAt = now, Provenance = "SyntheticUnverified" });
            db.MocVessels.Add(new() { TenantId = vessel.TenantId, MocId = id, VesselId = vessel.Id, LeadVesselId = vessel.Id });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
