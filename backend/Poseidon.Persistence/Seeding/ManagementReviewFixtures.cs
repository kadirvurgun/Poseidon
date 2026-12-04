using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace Poseidon.Persistence.Seeding;

// 63.04 optional administrative fixture, not wired into normal startup or seed import. Per company one FICTIONAL review DRAFT:
// no plan, meeting, attendance, minutes, decision or approval. Add-missing; operator edits kept.
public static class ManagementReviewFixtures
{
    public static Guid ReviewId(Guid company) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.management-review.v1:" + company.ToString("D"))).AsSpan(0, 16));

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Company> companies, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport || db.Database.CurrentTransaction == null)
            throw new UnauthorizedAccessException("Synthetic management review fixtures require an administrative audited transaction.");
        var now = db.Clock.GetUtcNow(); var year = now.Year - 1;
        foreach (var company in companies)
        {
            if (!await db.Companies.AnyAsync(c => c.TenantId == company.TenantId && c.Id == company.Id, ct)) throw new InvalidOperationException("Synthetic management review scope is unavailable.");
            var id = ReviewId(company.Id);
            if (await db.ManagementReviews.AnyAsync(r => r.TenantId == company.TenantId && r.Id == id, ct)) continue;
            db.ManagementReviews.Add(new() { TenantId = company.TenantId, Id = id, CompanyId = company.Id, ReviewNo = "FICTIONAL-MR-" + id.ToString("N")[..8].ToUpperInvariant(), Title = "FICTIONAL management review - incomplete draft",
                PeriodFrom = new(year, 1, 1), PeriodTo = new(year, 12, 31), SavedAt = now, Provenance = "SyntheticUnverified" });
            await db.SaveChangesAsync(ct);
            db.ManagementReviewEvents.Add(new() { TenantId = company.TenantId, ReviewId = id, Revision = 1, ReasonCode = "SYNTHETIC_INCOMPLETE_DRAFT", SavedAt = now });
            await db.SaveChangesAsync(ct);
        }
        // Caller commits.
    }
}
