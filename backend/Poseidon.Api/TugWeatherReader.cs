using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-02. A source of weather for one towage request and one window. Null = this source could not be read, and the whole check stays UNKNOWN. An adapter for a
// weather provider is registered next to the recorded one; its readings go through the same policy, the same approved limits and the same greatest age.
public interface ITugWeatherSource
{
    Task<TugWeatherReading[]?> Read(PoseidonDbContext db, TrustedActor actor, TugJob job, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
public sealed class RecordedTugWeatherSource : ITugWeatherSource
{
    public async Task<TugWeatherReading[]?> Read(PoseidonDbContext db, TrustedActor actor, TugJob job, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        if (!actor.CanReadTug || db.TenantId != actor.TenantId) return null;
        // Every state but a withdrawn one: a record that still waits for verification keeps the question open.
        // One more than the policy accepts, so that a cut list is never taken for the whole list.
        return await db.TugWeatherRecords.AsNoTracking().Where(r => r.VesselId == job.VesselId && r.JobId == job.Id && r.State != TugWeatherPolicy.Withdrawn && r.ValidFrom < to && r.ValidTo > from)
            .OrderBy(r => r.Id).Take(TugWeatherPolicy.MaxRecords + 1)
            .Select(r => new TugWeatherReading(r.Id, r.Revision, r.State, r.JobRevision, r.OperationArea, r.Kind, r.Source, r.Location, r.IssuedAt, r.ValidFrom, r.ValidTo, r.WindKnots, r.GustKnots, r.WaveMetres, r.VisibilityMiles, r.CurrentKnots)).ToArrayAsync(ct);
    }
}
internal static class TugWeatherReader
{
    internal static async Task<TugWeatherRule?> Rule(PoseidonDbContext db, CancellationToken ct) => await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.TugWeather, ct) is { } rule &&
        CompanyRuleEndpoints.Content(rule) is { ValidityMinutes: { } age } c && TugWeatherPolicy.Limits(c.Items.Select(i => (i.Area, i.Text))) is { } limits &&
        TugWeatherPolicy.Times(c.Items.Select(i => (i.Area, i.Text))) is { } times ? new(rule.Id, rule.Revision, age, times.Age, times.StartWithin, limits) : null;

    internal static async Task<TugReadinessCheck[]> Checks(HttpContext h, PoseidonDbContext db, TrustedActor a, TugJob job, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken ct)
    {
        var readings = new List<TugWeatherReading>(); var readable = false;
        // The start is judged by an observation from before it, so the sources are asked from the oldest moment that can still count.
        var since = now.AddMinutes(-TugWeatherPolicy.MaxObservationMinutes); if (from < since) since = from;
        foreach (var source in h.RequestServices.GetServices<ITugWeatherSource>())
        {
            if (await source.Read(db, a, job, since, to > now ? to : now, ct) is not { } found) { readable = false; break; }
            readable = true; readings.AddRange(found);
        }
        return TugWeatherPolicy.Checks(readable ? readings : null, await Rule(db, ct), new(job.JobType, job.OperationArea, job.Revision), from, to, now);
    }
}
