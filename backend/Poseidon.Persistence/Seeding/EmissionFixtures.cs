using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-05, opt-in (--demo-fixtures). Per tenant one PROPOSED DRAFT of every emission factor kind, with the values and source citations of
// EmissionFactorPolicy.Proposal: nothing is approved, so every figure stays UNKNOWN until a second person compares a draft with the text in force and
// approves it. Per vessel one FICTIONAL incomplete fuel report DRAFT; nothing is submitted or verified. Add-missing; operator edits are kept.
public static class EmissionFixtures
{
    private static Guid Key(string kind, Guid owner) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.emission." + kind + ".v1:" + owner.ToString("D"))).AsSpan(0, 16));
    public static Guid SetId(Guid tenant, string kind) => Key("set." + kind, tenant);
    public static Guid ReportId(Guid vessel) => Key("report", vessel);
    private static string Hash(Guid id, string json) => EmissionRecords.Hash(id, json);

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic emission records require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var t in tenants)
            foreach (var kind in EmissionFactorPolicy.Kinds)
            {
                var id = SetId(t.Id, kind); if (await db.EmissionFactorSets.AnyAsync(x => x.TenantId == t.Id && (x.Id == id || x.Kind == kind), ct)) continue;
                var json = JsonSerializer.Serialize(EmissionFactorPolicy.Proposal(kind), JsonSerializerOptions.Web); var author = Key("author", t.Id); var hash = Hash(id, json);
                db.EmissionFactorSets.Add(new() { TenantId = t.Id, Id = id, Kind = kind, ContentJson = json, Hash = hash, AuthorsJson = JsonSerializer.Serialize(new[] { author }), CreatedBy = author, CreatedAt = now, SavedAt = now });
                db.EmissionFactorSetRevisions.Add(new() { TenantId = t.Id, SetId = id, Revision = 1, ContentJson = json, Hash = hash, ActorId = author, SavedAt = now });
            }
        foreach (var v in vessels)
        {
            var id = ReportId(v.Id); if (await db.EmissionReports.AnyAsync(x => x.TenantId == v.TenantId && x.Id == id, ct)) continue;
            var content = EmissionReportContent.Empty with { FromPort = "FICTIONAL port A", ToPort = "FICTIONAL port B", Note = "FICTIONAL incomplete fuel report for testing; times, scope and quantities are still open." };
            var json = JsonSerializer.Serialize(content, JsonSerializerOptions.Web); var author = Key("author", v.Id); var hash = Hash(id, json);
            db.EmissionReports.Add(new() { TenantId = v.TenantId, VesselId = v.Id, Id = id, ContentJson = json, Hash = hash, AuthorsJson = JsonSerializer.Serialize(new[] { author }), CreatedBy = author, CreatedAt = now, SavedAt = now });
            db.EmissionReportRevisions.Add(new() { TenantId = v.TenantId, VesselId = v.Id, ReportId = id, Revision = 1, ContentJson = json, Hash = hash, ActorId = author, SavedAt = now });
        }
        // Caller commits.
    }
}
