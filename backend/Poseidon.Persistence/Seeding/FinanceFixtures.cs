using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-13 optional administrative fixture, loaded only with --demo-fixtures. Per tenant one DRAFT of finance settings with no tolerance, no base
// currency and no portal link lifetime (so matching differences stay UNKNOWN and no link can be issued until people decide); per vessel one budget
// DRAFT with two FICTIONAL lines. No invoice, payment, portal link, submission or approval is seeded. Add-missing by deterministic id; operator edits are kept.
public static class FinanceFixtures
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static Guid Id(string kind, Guid owner) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"poseidon.synthetic.finance.v1:{kind}:{owner:D}")).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic finance fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants.Select(t => t.Id))
        {
            if (await db.FinanceSettingSets.AnyAsync(s => s.TenantId == tenant, ct)) continue;
            db.FinanceSettingSets.Add(new() { TenantId = tenant, Id = Id("settings", tenant), SavedAt = now, Provenance = "SyntheticUnverified", ContentJson = JsonSerializer.Serialize(new FinanceSettingContent("FICTIONAL finance settings",
                "FICTIONAL example, not a company decision. Decide tolerances, base currency and portal link lifetime and have another person approve them.", null, null, null, null), Json) });
            await db.SaveChangesAsync(ct);
        }
        foreach (var vessel in vessels)
        {
            var id = Id("budget", vessel.Id); if (await db.Budgets.AnyAsync(b => b.TenantId == vessel.TenantId && b.Id == id, ct)) continue;
            const int year = 2027; const string centre = "KURGUSAL-ENGINE";
            if (await db.Budgets.AnyAsync(b => b.TenantId == vessel.TenantId && b.VesselId == vessel.Id && b.Year == year && b.CostCentre == centre, ct)) continue;
            db.Budgets.Add(new() { TenantId = vessel.TenantId, Id = id, SeriesId = id, VesselId = vessel.Id, Year = year, CostCentre = centre, Currency = "USD", Title = "FICTIONAL engine budget - draft", Total = 1500, SavedAt = now, Provenance = "SyntheticUnverified",
                Notes = "FICTIONAL demo figures; not a company budget." });
            db.BudgetLines.Add(new() { TenantId = vessel.TenantId, BudgetId = id, LineNo = 1, Period = 1, Category = "KURGUSAL-SPARES", Amount = 1000 });
            db.BudgetLines.Add(new() { TenantId = vessel.TenantId, BudgetId = id, LineNo = 2, Period = 2, Category = "KURGUSAL-SERVICE", Amount = 500 });
            db.FinanceEvents.Add(new() { TenantId = vessel.TenantId, Id = Id("budget-event", vessel.Id), VesselId = vessel.Id, BudgetId = id, Revision = 1, Action = "CREATE", State = FinancePolicy.Draft, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
