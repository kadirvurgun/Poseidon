using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// PS-VDR-AN-01 optional demo fixture (DemoFixtureCommand only; not startup data). One FICTIONAL, incomplete VDR profile per synthetic vessel:
// a ship declares a VDR with a fictional maker and model but no serial number, installation date or file profile, so automatic reading stays off;
// a tug declares UNKNOWN with an explanation. Applicability stays REVIEW_REQUIRED, no test, certificate, preservation task, package, sample,
// statement or review is invented. Add-missing only; operator edits stay.
public static class VdrFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static Guid Id(string kind, Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.vdr.v1:" + kind + ":" + vessel.ToString("D"))).AsSpan(0, 16));
    public static Guid DeviceId(Guid vessel) => Id("device", vessel);
    public static Guid SyntheticActor(Guid tenant) => Id("actor", tenant);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic VDR profiles require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var vessel in vessels)
        {
            if (await db.VdrDevices.AnyAsync(d => d.TenantId == vessel.TenantId && d.VesselId == vessel.Id, ct)) continue;
            var tug = vessel.Kind == VesselKind.Tug;
            var d = new VdrDevice
            {
                TenantId = vessel.TenantId, VesselId = vessel.Id, Id = DeviceId(vessel.Id), Revision = 1,
                DeviceStatus = tug ? VdrPolicy.Unknown : VdrPolicy.Vdr,
                StatusReason = tug ? "KURGUSAL: römorkörde kayıt cihazı bulunup bulunmadığı doğrulanmadı." : null,
                StatusSourceDate = tug ? DateOnly.FromDateTime(now.UtcDateTime) : null,
                Manufacturer = tug ? null : "KURGUSAL üretici", Model = tug ? null : "KURGUSAL VR-1",
                ChannelsJson = tug ? "[]" : JsonSerializer.Serialize(new[] { "COG", "ENGINE_ORDER", "HEADING", "POSITION_LAT", "POSITION_LON", "SOG" }
                    .Select(c => new VdrPolicy.ChannelSupportItem(c, VdrPolicy.ChannelUnverified)).ToArray(), Json),
                Applicability = VdrPolicy.ReviewRequired, SavedBy = SyntheticActor(vessel.TenantId), SavedAt = now, Provenance = "SyntheticUnverified"
            };
            db.VdrDevices.Add(d);
            var content = JsonSerializer.Serialize(new { d.DeviceStatus, d.StatusReason, d.StatusSourceDate, d.Manufacturer, d.Model, d.ChannelsJson, d.Applicability }, Json);
            db.VdrDeviceRevisions.Add(new() { TenantId = d.TenantId, VesselId = d.VesselId, DeviceId = d.Id, Revision = 1, ReasonCode = "SAVE", ContentJson = content,
                Hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant(), ActorId = d.SavedBy, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
    }
}
