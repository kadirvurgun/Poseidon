using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-02. A source of weather for one towage request and one window. Null = this source could not be read, and the whole check stays UNKNOWN. An adapter for a
// weather provider is registered next to the recorded one; its readings go through the same policy, the same approved limits and the same greatest age.
public interface ITugWeatherSource
{
    // tug: the vessel that does the work. What is known about its weather counts whatever request it was written for; a reading for another one says so (OtherJob).
    Task<TugWeatherReading[]?> Read(PoseidonDbContext db, TrustedActor actor, TugJob job, Guid tug, DateTimeOffset from, DateTimeOffset to, CancellationToken ct);
}
public sealed class RecordedTugWeatherSource : ITugWeatherSource
{
    public async Task<TugWeatherReading[]?> Read(PoseidonDbContext db, TrustedActor actor, TugJob job, Guid tug, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        if (!actor.CanReadTug || db.TenantId != actor.TenantId) return null;
        // Every state but a withdrawn one: a record that still waits for verification keeps the question open.
        // One more than the policy accepts, so that a cut list is never taken for the whole list.
        // An unverified record is asked for by everything that was ever written in it: moving it to another time with a correction does not take it out of this window.
        var rows = await db.TugWeatherRecords.AsNoTracking().Where(r => (r.VesselId == job.VesselId || r.VesselId == tug) && r.State != TugWeatherPolicy.Withdrawn && (r.ValidFrom < to && r.ValidTo > from ||
                r.State != TugWeatherPolicy.Verified && db.TugWeatherRevisions.Any(v => v.RecordId == r.Id && v.ValidFrom < to && v.ValidTo > from)))
            .OrderBy(r => r.Id).Take(TugWeatherPolicy.MaxRecords + 1).ToArrayAsync(ct);
        var open = rows.Where(r => r.State != TugWeatherPolicy.Verified).Select(r => r.Id).ToArray();
        var history = open.Length == 0 ? [] : await db.TugWeatherRevisions.AsNoTracking().Where(v => open.Contains(v.RecordId)).ToArrayAsync(ct);
        TugWeatherReading Reading(TugWeatherRecord r, TugWeatherValues v, long revision, string state, bool earlier) => new(r.Id, revision, state, v.JobRevision, v.OperationArea, v.Kind, v.Source, v.Location, v.IssuedAt, v.ValidFrom, v.ValidTo,
            v.WindKnots, v.GustKnots, v.WaveMetres, v.VisibilityMiles, v.CurrentKnots, r.JobId != job.Id, earlier);
        return [.. rows.SelectMany(r => Standing(history.Where(v => v.RecordId == r.Id)).SkipLast(1).Select(v => Reading(r, v, v.Revision, v.State, true)).Append(Reading(r, r, r.Revision, r.State, false)))];
    }
    internal static TugWeatherRevision[] Standing(IEnumerable<TugWeatherRevision> history) => TugWeatherPolicy.Standing(history, v => (v.Revision, v.Action));
}
internal static class TugWeatherReader
{
    internal static async Task<TugWeatherRule?> Rule(PoseidonDbContext db, CancellationToken ct) => await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.TugWeather, ct) is { } rule &&
        CompanyRuleEndpoints.Content(rule) is { ValidityMinutes: { } age } c && TugWeatherPolicy.Limits(c.Items.Select(i => (i.Area, i.Text))) is { } limits &&
        TugWeatherPolicy.Times(c.Items.Select(i => (i.Area, i.Text))) is { } times ? new(rule.Id, rule.Revision, age, times.Age, times.StartWithin, limits) : null;

    // Who asked for or confirmed that bad weather leaves this job does not decide about it. tug.guard_go_weather holds the same rule in the database.
    // NP-02 QA5: compared both ways (PersonAccounts.Distinct): when bad weather was taken away, the GO waits until every account that took it away and the deciding one
    // are linked to persons. null: no refusal; weather_removed_by_decider, person_link_required_to_decide or writer_person_link_required otherwise.
    internal const string RemovedByDecider = "weather_removed_by_decider";
    internal static async Task<string?> TookAdverseAway(PoseidonDbContext db, TugAssignmentProposal p, Guid actor, CancellationToken ct)
    {
        var since = p.PlannedStart.AddDays(-1);
        var removers = await (from w in db.TugWeatherRecords.AsNoTracking() join r in db.TugWeatherRevisions.AsNoTracking() on w.Id equals r.RecordId
            where (w.VesselId == p.VesselId || w.VesselId == p.TugId) && r.RemovesAdverse && (r.Action != TugWeatherPolicy.RequestWithdrawal || w.State == TugWeatherPolicy.Withdrawn) &&
                (w.JobId == p.JobId || db.TugWeatherRevisions.Any(o => o.RecordId == w.Id && o.ValidFrom < p.PlannedEnd && o.ValidTo > since)) select r.ActorId).Distinct().ToArrayAsync(ct);
        if (removers.Length == 0) return null;
        return await PersonAccounts.Distinct(db, actor, [.. removers.Select(r => (Guid?)r)], ct) is { } refusal ? (refusal == PersonAccounts.SamePerson ? RemovedByDecider : refusal) : null;
    }

    internal static async Task<TugReadinessCheck[]> Checks(HttpContext h, PoseidonDbContext db, TrustedActor a, TugJob job, Guid tug, DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, CancellationToken ct)
    {
        var readings = new List<TugWeatherReading>(); var readable = false;
        // The start is judged by an observation from before it, so the sources are asked from the oldest moment that can still count.
        var since = now.AddMinutes(-TugWeatherPolicy.MaxObservationMinutes); if (from < since) since = from;
        foreach (var source in h.RequestServices.GetServices<ITugWeatherSource>())
        {
            if (await source.Read(db, a, job, tug, since, to > now ? to : now, ct) is not { } found) { readable = false; break; }
            readable = true; readings.AddRange(found);
        }
        return TugWeatherPolicy.Checks(readable ? readings : null, await Rule(db, ct), new(job.JobType, job.OperationArea, job.Revision), from, to, now);
    }
}
