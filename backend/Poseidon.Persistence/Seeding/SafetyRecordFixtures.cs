using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// FIELDS-SAFETY, opt-in (--demo-fixtures): one FICTIONAL incomplete muster list DRAFT per ship. Nobody is named, so a tester has to choose the
// people before it can be submitted, and a second account approves it. No drill, support request, acknowledgement or decision. Operator edits are kept.
public static class SafetyRecordFixtures
{
    private static Guid Key(string kind, Guid vessel) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.safety-record." + kind + ".v1:" + vessel.ToString("D"))).AsSpan(0, 16));
    public static Guid MusterId(Guid vessel) => Key("muster", vessel);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic safety records require an administrative audited transaction.");
        var muster = new MusterContent("FIRE", null, "FICTIONAL SMS procedure", [new("A1", "FICTIONAL aft deck", 20)], [new("D1", "FICTIONAL fire team leader", null, [], "A1", true, null), new("D2", "FICTIONAL boundary cooling", null, [], "A1", false, null)],
            [new("DPA", "FICTIONAL contact line")], [], "FICTIONAL: general alarm, then the working channel", [], "FICTIONAL example. Choose the people, set the date and save it.");
        var json = JsonSerializer.Serialize(new SafetyRecordContent(Muster: muster), JsonSerializerOptions.Web);
        foreach (var v in vessels)
        {
            var id = MusterId(v.Id); if (await db.SafetyRecords.AnyAsync(r => r.TenantId == v.TenantId && r.Id == id, ct)) continue;
            var author = Key("author", v.Id); var now = db.Clock.GetUtcNow(); var hash = RegisterStorage.Hash(JsonSerializer.Serialize(new { Id = id, Kind = SafetyRecordPolicy.Muster, content = json }, JsonSerializerOptions.Web));
            db.SafetyRecords.Add(new() { TenantId = v.TenantId, VesselId = v.Id, Id = id, Scenario = "FIRE", ContentJson = json, Hash = hash, CreatedBy = author, CreatedAt = now, SavedAt = now });
            db.SafetyRecordRevisions.Add(new() { TenantId = v.TenantId, VesselId = v.Id, RecordId = id, Revision = 1, ContentJson = json, Hash = hash, ActorId = author, SavedAt = now });
        }
        // Caller commits.
    }
}
