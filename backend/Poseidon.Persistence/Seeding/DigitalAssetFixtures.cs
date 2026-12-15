using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// RAD-005 optional demo fixture (DemoFixtureCommand only; not startup data, not normal seed). A few FICTIONAL digital infrastructure
// entries per synthetic vessel, all declared and none checked: no software version and no check day, so every entry stays
// REVIEW_REQUIRED. No network address, credential, type approval or verification is invented. Add-missing only; operator edits stay.
public static class DigitalAssetFixtures
{
    public static readonly (string Code, string Name, string DeviceClass, string? ItOt)[] Entries =
    [
        ("KURGUSAL-NET-SW", "KURGUSAL ana ağ anahtarı", "NETWORK_DEVICE", "IT"),
        ("KURGUSAL-SAT-TERM", "KURGUSAL uydu terminali", "SATELLITE_TERMINAL", null),
        ("KURGUSAL-NAV-WS", "KURGUSAL köprüüstü navigasyon iş istasyonu", "NAVIGATION", "OT"),
    ];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Guid Id(Guid vessel, string code) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.digital-assets.v1:" + vessel.ToString("D") + ":" + code)).AsSpan(0, 16));
    public static CyberAssetContent Content((string Code, string Name, string DeviceClass, string? ItOt) e) =>
        new(e.Code, e.Name, null, e.ItOt, CyberAssetPolicy.Unknown, null, null, null, null, DeviceClass: e.DeviceClass, Manufacturer: "KURGUSAL üretici");

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic digital inventory rows require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels)
        foreach (var entry in Entries)
        {
            var id = Id(vessel.Id, entry.Code);
            if (await db.CyberAssets.AnyAsync(a => a.TenantId == vessel.TenantId && (a.Id == id || a.VesselId == vessel.Id && a.Code == entry.Code), ct)) continue;
            var content = Content(entry);
            db.CyberAssets.Add(new() { TenantId = vessel.TenantId, Id = id, VesselId = vessel.Id, Code = content.Code, Name = content.Name, ItOt = content.ItOt, DeviceClass = content.DeviceClass, SavedAt = now });
            db.CyberRevisions.Add(new() { TenantId = vessel.TenantId, Kind = CyberAssetPolicy.Kind, RecordId = id, Revision = 1, VesselId = vessel.Id, State = CyberAssetPolicy.Declared,
                Action = CyberAssetPolicy.Save, ContentJson = JsonSerializer.Serialize(content, Json), SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
    }
}
