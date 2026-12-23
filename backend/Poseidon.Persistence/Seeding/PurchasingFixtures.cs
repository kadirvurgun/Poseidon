using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-12 optional administrative fixture, loaded only with --demo-fixtures. Per tenant two FICTIONAL suppliers without contacts, one shore store and one
// DRAFT of approval limits; per vessel one store and one incomplete requisition DRAFT without a quantity. No stock movement, price, quotation, order,
// receipt or approval is seeded, so no balance and no money decision exists. Add-missing by deterministic id and code; operator edits are kept.
public static class PurchasingFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Guid Id(string kind, Guid owner) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"poseidon.synthetic.purchasing.v1:{kind}:{owner:D}")).AsSpan(0, 16));
    public static readonly string[] SupplierCodes = ["KURGUSAL-CHANDLER", "KURGUSAL-ENGINE"];

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic purchasing fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants.Select(t => t.Id))
        {
            foreach (var code in SupplierCodes)
            {
                var id = Id("supplier:" + code, tenant); if (await db.Suppliers.AnyAsync(s => s.TenantId == tenant && (s.Id == id || s.Code == code), ct)) continue;
                db.Suppliers.Add(new() { TenantId = tenant, Id = id, Code = code, Name = code == SupplierCodes[0] ? "KURGUSAL ship chandler" : "KURGUSAL engine parts", CategoriesJson = JsonSerializer.Serialize(new[] { "KURGUSAL" }, Json), Notes = "FICTIONAL demo supplier; not a real company." });
            }
            await Location(tenant, null);
            var limits = Id("limits", tenant);
            if (!await db.PurchaseLimitSets.AnyAsync(l => l.TenantId == tenant, ct))
                db.PurchaseLimitSets.Add(new() { TenantId = tenant, Id = limits, SavedAt = now, Provenance = "SyntheticUnverified", ContentJson = JsonSerializer.Serialize(new PurchaseLimitContent("FICTIONAL purchase approval limits",
                    "FICTIONAL example, not a company decision. Replace role, currency and amount and have another person approve them.", [new("shore-ops", null, "USD", "1000")]), Json) });
            await db.SaveChangesAsync(ct);
        }
        foreach (var vessel in vessels)
        {
            await Location(vessel.TenantId, vessel.Id); await db.SaveChangesAsync(ct);
            var id = Id("requisition", vessel.Id); if (await db.PurchaseRequisitions.AnyAsync(r => r.TenantId == vessel.TenantId && r.Id == id, ct)) continue;
            var number = (await db.PurchaseRequisitions.Where(r => r.TenantId == vessel.TenantId).MaxAsync(r => (long?)r.Number, ct) ?? 0) + 1;
            db.PurchaseRequisitions.Add(new() { TenantId = vessel.TenantId, Id = id, VesselId = vessel.Id, Number = number, Title = "FICTIONAL requisition - incomplete draft", SavedAt = now });
            db.PurchaseRequisitionLines.Add(new() { TenantId = vessel.TenantId, RequisitionId = id, LineNo = 1, Description = "FICTIONAL fuel oil filter element" });
            db.PurchaseEvents.Add(new() { TenantId = vessel.TenantId, Id = Id("requisition-event", vessel.Id), VesselId = vessel.Id, RequisitionId = id, Revision = 1, Action = "CREATE", State = PurchasePolicy.Draft, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
        async Task Location(Guid tenant, Guid? vessel)
        {
            var id = Id("location", vessel ?? tenant); var code = vessel == null ? "KURGUSAL-SHORE" : "KURGUSAL-STORE";
            if (!await db.StockLocations.AnyAsync(l => l.TenantId == tenant && (l.Id == id || l.VesselId == vessel && l.Code == code), ct))
                db.StockLocations.Add(new() { TenantId = tenant, Id = id, VesselId = vessel, Code = code, Name = vessel == null ? "KURGUSAL shore store" : "KURGUSAL engine store" });
        }
    }
}
