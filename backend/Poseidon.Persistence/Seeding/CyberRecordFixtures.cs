using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// SCREENS-CYBER optional administrative fixture (not startup data, not normal seed).
// Adds one FICTIONAL unclassified system and one FICTIONAL incomplete control draft per synthetic vessel, and one unclassified company
// system per company of these vessels. Nothing is submitted, reviewed or linked to evidence, and no case is opened. Add-missing only.
public static class CyberRecordFixtures
{
    public const string AssetCode = "FICTIONAL-SYSTEM", ControlCode = "FICTIONAL-CONTROL";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Guid Id(Guid owner, string slot) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.cyber-records.v1:" + owner.ToString("D") + ":" + slot)).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic cyber rows require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow(); var list = vessels.ToArray();
        async Task Asset(Guid tenant, Guid? vessel, Guid? company)
        {
            var id = Id((vessel ?? company)!.Value, "asset");
            if (await db.CyberAssets.AnyAsync(a => a.TenantId == tenant && (a.Id == id || a.VesselId == vessel && a.CompanyId == company && a.Code == AssetCode), ct)) return;
            var content = new CyberAssetContent(AssetCode, "FICTIONAL system", null, null, CyberAssetPolicy.Unknown, null, null, null, null);
            db.CyberAssets.Add(new() { TenantId = tenant, Id = id, VesselId = vessel, CompanyId = company, Code = content.Code, Name = content.Name, SavedAt = now });
            db.CyberRevisions.Add(Revision(CyberAssetPolicy.Kind, tenant, id, vessel, CyberAssetPolicy.Declared, content, now));
            await db.SaveChangesAsync(ct);
        }
        foreach (var company in list.Select(v => (v.TenantId, v.CompanyId)).Distinct()) await Asset(company.TenantId, null, company.CompanyId);
        foreach (var vessel in list)
        {
            await Asset(vessel.TenantId, vessel.Id, null);
            var id = Id(vessel.Id, "control");
            if (await db.CyberControls.AnyAsync(c => c.TenantId == vessel.TenantId && (c.Id == id || c.VesselId == vessel.Id && c.Code == ControlCode), ct)) continue;
            var content = new CyberControlContent(ControlCode, "FICTIONAL control draft", null, null, null, CyberControlPolicy.Unknown, null, null, CyberControlPolicy.Unknown, CyberControlPolicy.Unknown,
                CyberControlPolicy.Unknown, null, CyberControlPolicy.NoRestriction, CyberControlPolicy.Unknown, null, null, null, [], []);
            db.CyberControls.Add(new() { TenantId = vessel.TenantId, Id = id, VesselId = vessel.Id, Code = content.Code, Title = content.Title, SavedAt = now });
            db.CyberRevisions.Add(Revision(CyberControlPolicy.Kind, vessel.TenantId, id, vessel.Id, CyberControlPolicy.Draft, content, now));
            await db.SaveChangesAsync(ct);
        }
    }
    private static CyberRevision Revision(string kind, Guid tenant, Guid id, Guid? vessel, string state, object content, DateTimeOffset now) =>
        new() { TenantId = tenant, Kind = kind, RecordId = id, Revision = 1, VesselId = vessel, State = state, Action = CyberControlPolicy.Save, ContentJson = JsonSerializer.Serialize(content, Json), SavedAt = now };
}
