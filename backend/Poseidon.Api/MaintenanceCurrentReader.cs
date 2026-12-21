using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

internal sealed record MaintenanceCurrentProjection(MaintenanceRow Row, long? CurrentAssetRevision, bool JobAvailable, bool OwnerEligible,
    DateTimeOffset? SourceObservedAt, MaintenanceHeld? Held = null);

// A change waits for a second person. Proposed is what the plan says by itself; Critical and AssetIds also count what it said before.
internal sealed record MaintenanceHeld(MaintenanceDue Proposed, bool Critical, Guid[] AssetIds);

internal static class MaintenanceCurrentReader
{
    internal static bool Permitted(TrustedActor actor) => actor.CanRead && actor.Permissions.Contains("maintenance.read") && actor.Permissions.Contains("equipment.read");

    internal static async Task<MaintenanceCurrentProjection[]?> Read(Guid vessel, HttpContext http, PoseidonDbContext db,
        TrustedActor actor, DateTimeOffset readAt, Guid? planId = null, DateTimeOffset? referenceAt = null)
    {
        // The same owning-module gate protects direct reads AND cross-module projections.
        if (!Permitted(actor) || !await actor.Scope(db.Vessels).AnyAsync(v => v.Id == vessel, http.RequestAborted)) return null;
        return await ReadOwned(vessel, db, TechnicalEndpoints.EligibleOwners(http, vessel),
            http.RequestServices.GetRequiredService<MaintenanceObservationSettings>(), readAt, http.RequestAborted, planId, referenceAt);
    }

    // Callers establish their own trusted user/service scope first. The context
    // keeps its normal tenant filter; this reader never creates an admin actor.
    internal static async Task<MaintenanceCurrentProjection[]> ReadOwned(Guid vessel, PoseidonDbContext db, IReadOnlyCollection<Guid> ownerRoles,
        MaintenanceObservationSettings observations, DateTimeOffset readAt, CancellationToken ct, Guid? planId = null,
        DateTimeOffset? referenceAt = null, int offset = 0, int? limit = null, Guid[]? planIds = null, bool withPostponements = true)
    {
        var owners = ownerRoles.ToHashSet();
        var query = from p in db.MaintenancePlans.AsNoTracking().Where(x => x.VesselId == vessel && (planId == null || x.Id == planId) && (planIds == null || planIds.Contains(x.Id)))
            join r in db.MaintenancePlanRevisions.AsNoTracking() on new { p.TenantId, p.VesselId, PlanId = p.Id, p.Revision } equals new { r.TenantId, r.VesselId, r.PlanId, r.Revision }
            orderby p.Id select new { p.Id, p.AssetId, p.JobId, p.OwnerRoleId, p.Version, p.Revision, p.Status, p.Provenance,
                r.ContentJson, r.SavedAt, r.AssetRevision,
                CurrentAssetRevision = db.Assets.Where(a => a.VesselId == vessel && a.Id == p.AssetId).Select(a => (long?)a.Revision).SingleOrDefault(),
                JobAvailable = p.JobId != null && db.MaintenanceJobs.Any(j => j.VesselId == vessel && j.Id == p.JobId) };
        if (limit != null) query = query.Skip(offset).Take(limit.Value);
        var rows = await query.ToArrayAsync(ct);
        var result = new List<MaintenanceCurrentProjection>();
        var assessmentAt = referenceAt ?? readAt;
        foreach (var p in rows) {
            var inputs = JsonSerializer.Deserialize<MaintenanceInputs>(p.ContentJson)!;
            // DEV-108: a measurement point source is resolved like an observation (exclusive at save time).
            var resolved = inputs.ObservationId != null ? await MaintenanceObservationEndpoints.ResolveOwned(vessel, p.AssetId, inputs, db, observations, assessmentAt, ct)
                : inputs.MeasurementPointId != null ? await MeasurementPointEndpoints.ResolveForPlan(vessel, p.AssetId, inputs, db, observations, assessmentAt, ct) : null;
            var observation = resolved?.Assessment;
            var ownerEligible = p.OwnerRoleId != null && owners.Contains(p.OwnerRoleId.Value);
            var due = MaintenancePlanningPolicy.Evaluate(inputs, assessmentAt,
                new(p.JobAvailable, ownerEligible, p.CurrentAssetRevision == p.AssetRevision), observation);
            result.Add(new(new(p.Id, p.AssetId, p.JobId, p.OwnerRoleId, p.Version, p.Revision, p.Status, p.Provenance, inputs,
                due, assessmentAt, p.SavedAt, p.AssetRevision, observation?.State ?? "NotRequested", observation == null ? null : assessmentAt),
                p.CurrentAssetRevision, p.JobAvailable, ownerEligible,
                inputs.ObservationId == null && inputs.MeasurementPointId == null ? inputs.ObservedAt : resolved?.ObservedAt));
        }
        if (result.Count == 0) return result.ToArray();
        // One person alone makes no plan less strict: the stricter earlier state counts until a second person confirms the change.
        await Hold(vessel, result, db, observations, assessmentAt, ct);
        // DEV-052 closed criticality (UNKNOWN when undeclared) and DEV-109 overlay: the open/active
        // postponement with its readiness impact. The due itself is unchanged by a postponement.
        var equipment = await ReadinessEasing.Equipment(db, vessel, ct); var criticality = equipment.ToDictionary(a => a.Key, a => a.Value.Criticality);
        var summaries = withPostponements ? await MaintenancePostponementEndpoints.Summaries(db, vessel, result.Select(x => x.Row.Id).ToArray(), criticality, assessmentAt, ct) : [];
        return result.Select(x => x with { Row = x.Row with { AssetCriticality = criticality.GetValueOrDefault(x.Row.AssetId, Poseidon.Domain.EquipmentCriticality.Unknown),
            Postponement = summaries.GetValueOrDefault(x.Row.Id), Waiting = equipment.GetValueOrDefault(x.Row.AssetId).Waiting ? [.. x.Row.Waiting ?? [], new(ReadinessEasingPolicy.Equipment, x.Row.AssetId)] : x.Row.Waiting } }).ToArray();
    }

    private sealed record Work(long Revision, Guid AssetId, Guid? JobId, DateTimeOffset At);

    // What still counts until a second person confirms: the plan as it was before one person made it less strict, and a warning or alarm that a later reading replaced. All of it is judged at the time of this reading.
    private static async Task Hold(Guid vessel, List<MaintenanceCurrentProjection> plans, PoseidonDbContext db, MaintenanceObservationSettings observations, DateTimeOffset at, CancellationToken ct)
    {
        var pending = await ReadinessEasing.Pending(db, vessel, ReadinessEasingPolicy.Plan, ct); var readings = await ReadinessEasing.Pending(db, vessel, ReadinessEasingPolicy.Measurement, ct); if (pending.Count + readings.Count == 0) return;
        bool Measured(MaintenanceInputs x) => x.MeasurementPointId is { } point && readings.Contains(point);
        var touched = plans.Select((p, i) => (p, i, before: ReadinessEasingPolicy.InForce([.. pending[p.Row.Id].Select(c => (c.Before<PlanBefore>(), c.ActorId))], new(p.Row.Revision, p.Row.AssetId, p.Row.JobId, p.Row.Inputs)))).Where(x => x.before.Length > 0 || Measured(x.p.Row.Inputs)).ToArray(); if (touched.Length == 0) return;
        var work = await Verified(vessel, [.. touched.Select(t => t.p.Row.Id)], db, ct);
        foreach (var (p, i, before) in touched)
        {
            var row = p.Row; var now = new PlanBefore(0, row.AssetId, row.JobId, row.Inputs); var waiting = new HashSet<ReadinessWaitingRef>(); var strict = row.Due; var assets = new HashSet<Guid>();
            var criticalNow = PmsCommandCenterPolicy.PlanDeclaredCritical(row.Inputs.Criticality); var critical = criticalNow;
            void Count(MaintenanceDue due) { if (ReadinessEasingPolicy.Stricter(due, strict)) strict = due; }
            async Task Readings(PlanBefore plan, DateTimeOffset? answered)
            {
                if (!Measured(plan.Inputs) || await db.MeasurementPoints.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == plan.Inputs.MeasurementPointId, ct) is not { } point) return;
                var latest = await MeasurementPointEndpoints.LatestOf(db, vessel, point.Id).Where(r => r.MeasuredAt <= at).FirstOrDefaultAsync(ct);
                foreach (var reading in ReadinessEasing.Measurements(point, latest, readings[point.Id], observations, answered))
                {
                    var assessed = await MeasurementPointEndpoints.ResolveForPlan(vessel, plan.AssetId, plan.Inputs, db, observations, at, ct, reading);
                    var due = MaintenancePlanningPolicy.Evaluate(plan.Inputs, reading.MeasuredAt!.Value, new(true, true, true), assessed.Assessment); if (due.State != "Due") continue;
                    waiting.Add(new(ReadinessEasingPolicy.Measurement, point.Id)); assets.Add(plan.AssetId); Count(due);
                }
            }
            // What a plan says by itself. Whether its job and its role are there is not what one person loosened.
            async Task<MaintenanceDue> Judge(PlanBefore plan)
            {
                var resolved = plan.Inputs.ObservationId != null ? await MaintenanceObservationEndpoints.ResolveOwned(vessel, plan.AssetId, plan.Inputs, db, observations, at, ct)
                    : plan.Inputs.MeasurementPointId != null ? await MeasurementPointEndpoints.ResolveForPlan(vessel, plan.AssetId, plan.Inputs, db, observations, at, ct) : null;
                return MaintenancePlanningPolicy.Evaluate(plan.Inputs, at, new(true, true, true), resolved?.Assessment);
            }
            await Readings(now, Answered(work[row.Id], now)); var own = before.Length == 0 ? row.Due : await Judge(now);
            foreach (var b in before)
            {
                var answered = Answered(work[row.Id], b); var inputs = answered is { } done ? ReadinessEasingPolicy.Worked(b.Inputs, row.Inputs, done) : b.Inputs; await Readings(b, answered);
                // The condition that asked for the work is answered by the verified work. A measured one is read again.
                var due = answered != null && inputs.TriggerType == "Condition" && inputs.MeasurementPointId == null ? new MaintenanceDue("NotDue", "DeclaredConditionObservation")
                    : await Judge(b with { Inputs = inputs });
                if (!ReadinessEasingPolicy.PlanEases(b with { Inputs = inputs }, PmsCommandCenterPolicy.PlanDeclaredCritical(inputs.Criticality), due, now, criticalNow, own)) continue;
                waiting.Add(new(ReadinessEasingPolicy.Plan, row.Id)); assets.Add(b.AssetId); critical |= PmsCommandCenterPolicy.PlanDeclaredCritical(inputs.Criticality); Count(due);
            }
            if (waiting.Count == 0) continue;
            plans[i] = p with { Held = new(row.Due, critical, [.. assets]), Row = row with { Waiting = [.. waiting], Due = ReferenceEquals(strict, row.Due) && critical == criticalNow || strict.State == "NotDue" ? strict : strict with { Reason = ReadinessEasingPolicy.Reason } } };
        }
    }
    private static DateTimeOffset? Answered(IEnumerable<Work> work, PlanBefore b) => work.Where(w => w.Revision >= b.Revision && w.AssetId == b.AssetId && w.JobId == b.JobId).Max(w => (DateTimeOffset?)w.At);

    // Work on these plans that was done, and that a person who did not do it verified. Two accounts of one person are one person.
    private static async Task<ILookup<Guid, Work>> Verified(Guid vessel, Guid[] ids, PoseidonDbContext db, CancellationToken ct)
    {
        var rows = await (from e in db.WorkOrderExecutions.AsNoTracking() join x in db.WorkOrderExecutionRevisions.AsNoTracking() on new { e.VesselId, e.WorkOrderId, e.Revision } equals new { x.VesselId, x.WorkOrderId, x.Revision }
            join w in db.WorkOrderRevisions.AsNoTracking() on new { x.VesselId, x.WorkOrderId, Revision = x.WorkOrderRevision } equals new { w.VesselId, w.WorkOrderId, w.Revision }
            join r in db.MaintenancePlanRevisions.AsNoTracking() on new { w.VesselId, PlanId = w.PlanId!.Value, Revision = w.PlanRevision!.Value } equals new { r.VesselId, r.PlanId, r.Revision }
            where e.VesselId == vessel && (e.State == "VERIFIED" || e.State == "CLOSED") && ids.Contains(r.PlanId) select new { r.PlanId, r.Revision, r.AssetId, r.JobId, Execution = x }).ToArrayAsync(ct);
        var done = rows.Select(r => (r, c: WorkOrderExecutionEndpoints.Content(r.Execution))).Where(x => x.c.Verification != null).ToArray();
        var person = await PersonAccounts.Canonical(db, done.SelectMany(d => Doers(d.c).Append(d.c.Verification!.ActorId)), ct);
        // NP-02 QA5: compared both ways; verified work counts only when the verifier and everyone who did it are resolved to persons (PersonAccounts.Resolved).
        var known = await PersonAccounts.Resolved(db, done.SelectMany(d => Doers(d.c).Append(d.c.Verification!.ActorId)), ct);
        return done.Where(d => !Doers(d.c).Any(a => person(a) == person(d.c.Verification!.ActorId)) && Doers(d.c).Append(d.c.Verification!.ActorId).All(known.Contains)).ToLookup(d => d.r.PlanId, d => new Work(d.r.Revision, d.r.AssetId, d.r.JobId, d.c.Verification!.RecordedAt));
        static IEnumerable<Guid> Doers(WorkOrderExecutionContent c) => c.Executors.Concat(new[] { c.Start?.ActorId, c.Submission?.ActorId }.OfType<Guid>());
    }
}
