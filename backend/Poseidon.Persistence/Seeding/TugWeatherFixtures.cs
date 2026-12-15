using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence.Seeding;

// NP-02 optional demo fixture (--demo-fixtures only): one FICTIONAL forecast for the synthetic towage request of each seeded tug. Its window lies in the past and
// visibility and current are not given, so it can never make a weather check PASS. Nobody verified it. No approved limit, no GO. Add-missing by deterministic id; a record that a person corrected or withdrew is kept.
public static class TugWeatherFixtures
{
    public static Guid Id(Guid tug) => new(SHA256.HashData(Encoding.UTF8.GetBytes("poseidon.synthetic.tug-weather.v1:" + tug.ToString("D"))).AsSpan(0, 16));
    public static TugWeatherInputs Example { get; } = new(TugWeatherPolicy.Forecast, "FICTIONAL weather office", new(2026, 1, 1, 6, 0, 0, TimeSpan.Zero), new(2026, 1, 1, 8, 0, 0, TimeSpan.Zero), new(2026, 1, 1, 20, 0, 0, TimeSpan.Zero),
        "FICTIONAL bay", 12, 18, 0.5m, null, null, "FICTIONAL example for testing. Not a real forecast.");

    public static async Task AddMissingAsync(PoseidonDbContext db, IEnumerable<Vessel> vessels, CancellationToken ct = default)
    {
        foreach (var v in vessels.Where(v => v.Kind == VesselKind.Tug))
        {
            var id = Id(v.Id);
            if (await db.TugWeatherRecords.AnyAsync(r => r.TenantId == v.TenantId && r.Id == id, ct) ||
                await db.TugJobs.AsNoTracking().SingleOrDefaultAsync(j => j.TenantId == v.TenantId && j.VesselId == v.Id && j.Id == v.Id && j.Provenance == "SyntheticUnverified", ct) is not { } job) continue;
            var row = new TugWeatherRecord { TenantId = v.TenantId, VesselId = v.Id, Id = id, JobId = job.Id, JobRevision = job.Revision, OperationArea = job.OperationArea, CreatedBy = Guid.Empty, CreatedAt = Example.IssuedAt, SavedAt = Example.IssuedAt };
            row.Apply(Example); db.TugWeatherRecords.Add(row); db.TugWeatherRevisions.Add(row.Snapshot("CREATE", Guid.Empty, null));
        }
        await db.SaveChangesAsync(ct);
    }
}
