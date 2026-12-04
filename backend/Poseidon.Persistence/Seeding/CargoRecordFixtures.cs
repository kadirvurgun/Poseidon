using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// SCREENS-CARGO optional administrative fixture (not startup data, not normal seed). Adds one FICTIONAL incomplete declaration draft per
// synthetic ship, without a UN number, class, group, limit, document, observation or review. Add-missing only.
public static class CargoRecordFixtures
{
    public const string Code = "FICTIONAL-C001";
    public static Guid Id(Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.cargo-records.v1:" + vessel.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic cargo rows require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow(); const string name = "FICTIONAL cargo", unknown = CargoCasePolicy.Unknown;
        foreach (var vessel in vessels.Where(v => v.Kind == VesselKind.Ship))
        {
            var id = Id(vessel.Id);
            if (await db.CargoCases.AnyAsync(c => c.TenantId == vessel.TenantId && (c.Id == id || c.VesselId == vessel.Id && c.Code == Code), ct)) continue;
            var content = new CargoContent(Code, name, unknown, "FICTIONAL shipper", null,
                new(null, null, null, [], unknown, unknown, null, null, null, null, null, "FICTIONAL incomplete draft", [], [], [], []), new(null, null, []));
            db.CargoCases.Add(new() { TenantId = vessel.TenantId, Id = id, VesselId = vessel.Id, Code = Code, Name = name, SavedAt = now });
            db.CargoCaseRevisions.Add(new() { TenantId = vessel.TenantId, CaseId = id, VesselId = vessel.Id, Revision = 1, ContentJson = JsonSerializer.Serialize(content, JsonSerializerOptions.Web), SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
    }
}
