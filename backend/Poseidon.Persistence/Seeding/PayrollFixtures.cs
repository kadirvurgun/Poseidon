using System.Security.Cryptography;
using System.Text;
using Poseidon.Domain;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// NP-14 optional administrative fixture, loaded only with --demo-fixtures. Per tenant one company wage scale DRAFT with FICTIONAL figures and no
// pro rata basis, marked SyntheticUnverified: it is never submitted or approved until a person saves it as his own, and without an approved scale
// every monthly account stays UNKNOWN. No statement, expense claim, allotment, person or approval is seeded. Add-missing by deterministic id.
public static class PayrollFixtures
{
    public static Guid Id(string kind, Guid owner) => new(SHA256.HashData(Encoding.UTF8.GetBytes($"poseidon.synthetic.payroll.v1:{kind}:{owner:D}")).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Tenant> tenants, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null) throw new UnauthorizedAccessException("Synthetic payroll fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow();
        foreach (var tenant in tenants.Select(t => t.Id))
        {
            var id = Id("scale", tenant);
            if (await db.WageScales.AnyAsync(s => s.TenantId == tenant && (s.Id == id || s.VesselId == null), ct)) continue;
            db.WageScales.Add(new() { TenantId = tenant, Id = id, SeriesId = id, Title = "FICTIONAL company wage scale - draft", Currency = "USD", SavedAt = now, Provenance = "SyntheticUnverified",
                Notes = "FICTIONAL demo figures; not a company wage scale, collective agreement or ILO minimum. Decide the figures and the pro rata basis and have another person approve them." });
            db.WageScaleLines.Add(new() { TenantId = tenant, ScaleId = id, LineNo = 1, Rank = "KURGUSAL-MASTER", Component = "BASIC", MonthlyAmount = 1000 });
            db.WageScaleLines.Add(new() { TenantId = tenant, ScaleId = id, LineNo = 2, Rank = "KURGUSAL-RATING", Component = "BASIC", MonthlyAmount = 500 });
            db.PayrollEvents.Add(new() { TenantId = tenant, Id = Id("scale-event", tenant), ScaleId = id, Revision = 1, Action = "CREATE", State = PayrollPolicy.Draft, SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
