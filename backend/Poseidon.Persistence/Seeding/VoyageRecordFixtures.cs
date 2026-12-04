using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// SCREENS-VOYAGE optional administrative fixture (not startup data, not normal seed).
// Adds one FICTIONAL incomplete handover draft and one FICTIONAL incomplete voyage draft per synthetic ship. Nothing is offered,
// accepted, planned, assessed or decided. Add-missing only.
public static class VoyageRecordFixtures
{
    public const string VoyageCode = "FICTIONAL-V001";
    public static Guid Id(Guid vessel, string slot) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.voyage-records.v1:" + vessel.ToString("D") + ":" + slot)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic voyage rows require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels.Where(v => v.Kind == VesselKind.Ship))
        {
            var tenant = vessel.TenantId; var handover = Id(vessel.Id, "handover"); var voyage = Id(vessel.Id, "voyage");
            if (!await db.WatchHandovers.AnyAsync(w => w.TenantId == tenant && w.Id == handover, ct))
            {
                db.WatchHandovers.Add(new() { TenantId = tenant, Id = handover, VesselId = vessel.Id, SavedAt = now });
                db.WatchHandoverRevisions.Add(new() { TenantId = tenant, HandoverId = handover, VesselId = vessel.Id, Revision = 1, Notes = "FICTIONAL handover draft", SavedAt = now });
            }
            if (!await db.Voyages.AnyAsync(v => v.TenantId == tenant && (v.Id == voyage || v.VesselId == vessel.Id && v.Code == VoyageCode), ct))
            {
                db.Voyages.Add(new() { TenantId = tenant, Id = voyage, VesselId = vessel.Id, Code = VoyageCode, FromPort = "FICTIONAL port A", SavedAt = now });
                db.VoyageRevisions.Add(new() { TenantId = tenant, VoyageId = voyage, VesselId = vessel.Id, Revision = 1, Code = VoyageCode, FromPort = "FICTIONAL port A", SavedAt = now });
            }
            await db.SaveChangesAsync(ct);
        }
    }
}
