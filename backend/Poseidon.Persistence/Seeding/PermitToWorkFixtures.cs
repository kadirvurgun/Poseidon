using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// PTW (50.01 Rev3 N19-N39) optional administrative fixture, loaded with the demo fixtures. Per vessel one FICTIONAL incomplete permit DRAFT:
// no team, no risk link, no window, no answers, no isolation, no gas reading, no submission, approval, activation or receipt. Add-missing; operator edits kept.
public static class PermitToWorkFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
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
            if (await db.WorkPermits.AnyAsync(r => r.TenantId == vessel.TenantId && r.Id == id, ct)) continue;
            var content = PermitContent.Empty with { Title = "FICTIONAL permit - incomplete draft", Location = "FICTIONAL location" };
            if (!PermitToWorkPolicy.ValidDraft(content)) throw new InvalidOperationException("Synthetic permit schema unavailable.");
            var json = JsonSerializer.Serialize(content, Json); var hash = RegisterStorage.Hash("SyntheticUnverified:" + vessel.Id + ":" + json);
            db.WorkPermits.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, Id = id, PermitNo = "FICTIONAL-PTW-" + id.ToString("N")[..8].ToUpperInvariant(), ContentJson = json, Hash = hash,
                SavedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.WorkPermitEvents.Add(new() { TenantId = vessel.TenantId, VesselId = vessel.Id, PermitId = id, Revision = 1, Action = "CREATE", State = PermitToWorkPolicy.Draft, ContentJson = json, Hash = hash, RecordedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
