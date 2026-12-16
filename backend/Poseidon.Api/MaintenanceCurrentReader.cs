using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

internal sealed record MaintenanceCurrentProjection(MaintenanceRow Row, long? CurrentAssetRevision, bool JobAvailable, bool OwnerEligible,
    DateTimeOffset? SourceObservedAt, MaintenanceHeld? Held = null);

// The earlier due state that still counts, and who wrote the revisions since then (null: not known).
internal sealed record MaintenanceHeld(MaintenancePlanStep Step, long FromRevision, Guid?[] Editors);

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
        // One person does not edit due maintenance away: the earlier state counts until a second person confirms the change.
        var holding = await Held(vessel, result, db, observations, ct);
        for (var i = 0; i < result.Count; i++) if (holding.TryGetValue(result[i].Row.Id, out var h))
            result[i] = result[i] with { Held = h, Row = result[i].Row with { Due = h.Step.Due with { Reason = MaintenanceDueRemovalPolicy.Reason },
                Confirmation = new(h.FromRevision, h.Step.Revision, h.Step.Critical, result[i].Row.Due, false) } };
        // DEV-052 closed criticality (UNKNOWN when undeclared) and DEV-109 overlay: the open/active
        // postponement with its readiness impact. The due itself is unchanged by a postponement.
        var assetIds = result.Select(x => x.Row.AssetId).Distinct().ToArray();
        var criticality = (await db.Assets.AsNoTracking().Where(a => a.VesselId == vessel && assetIds.Contains(a.Id)).Select(a => new { a.Id, a.Criticality }).ToArrayAsync(ct))
            .ToDictionary(a => a.Id, a => Poseidon.Domain.EquipmentCriticality.Of(a.Criticality));
        var summaries = withPostponements ? await MaintenancePostponementEndpoints.Summaries(db, vessel, result.Select(x => x.Row.Id).ToArray(), criticality, assessmentAt, ct) : [];
        return result.Select(x => x with { Row = x.Row with { AssetCriticality = criticality.GetValueOrDefault(x.Row.AssetId, Poseidon.Domain.EquipmentCriticality.Unknown),
            Postponement = summaries.GetValueOrDefault(x.Row.Id) } }).ToArray();
    }

    private static async Task<Dictionary<Guid, MaintenanceHeld>> Held(Guid vessel, List<MaintenanceCurrentProjection> plans, PoseidonDbContext db, MaintenanceObservationSettings observations, CancellationToken ct)
    {
        var held = new Dictionary<Guid, MaintenanceHeld>(); var ids = plans.Where(p => p.Row.Revision > 1).Select(p => p.Row.Id).ToArray(); if (ids.Length == 0) return held;
        var confirmed = (await db.MaintenancePlanConfirmations.AsNoTracking().Where(c => c.VesselId == vessel && ids.Contains(c.PlanId)).Select(c => new { c.PlanId, c.FromRevision, c.Revision }).ToArrayAsync(ct)).ToLookup(c => c.PlanId);
        // The work of that revision was done, and a person who did not do it verified it.
        var worked = (await (from e in db.WorkOrderExecutions.AsNoTracking() join x in db.WorkOrderExecutionRevisions.AsNoTracking() on new { e.VesselId, e.WorkOrderId, e.Revision } equals new { x.VesselId, x.WorkOrderId, x.Revision }
            join w in db.WorkOrderRevisions.AsNoTracking() on new { x.VesselId, x.WorkOrderId, Revision = x.WorkOrderRevision } equals new { w.VesselId, w.WorkOrderId, w.Revision }
            where e.VesselId == vessel && (e.State == "VERIFIED" || e.State == "CLOSED") && w.PlanId != null && ids.Contains(w.PlanId.Value) select new { PlanId = w.PlanId!.Value, w.PlanRevision }).ToArrayAsync(ct)).ToLookup(w => w.PlanId, w => w.PlanRevision);
        var revisions = (await db.MaintenancePlanRevisions.AsNoTracking().Where(r => r.VesselId == vessel && ids.Contains(r.PlanId)).OrderBy(r => r.Revision).ToArrayAsync(ct)).ToLookup(r => r.PlanId);
        var writers = (await db.CommandReceipts.AsNoTracking().Where(r => r.Action == "MaintenanceSave" && ids.Contains(r.ResourceId)).Select(r => new { r.ResourceId, r.RegisterRevision, r.ActorId }).ToArrayAsync(ct)).ToLookup(r => (r.ResourceId, r.RegisterRevision), r => (Guid?)r.ActorId);
        foreach (var p in plans.Where(p => p.Row.Revision > 1))
        {
            var all = revisions[p.Row.Id].ToArray(); var steps = new List<MaintenancePlanStep>();
            for (var i = 0; i + 1 < all.Length; i++)
            {
                var r = all[i]; if (confirmed[p.Row.Id].Any(c => c.FromRevision <= r.Revision && r.Revision < c.Revision)) continue;
                var inputs = JsonSerializer.Deserialize<MaintenanceInputs>(r.ContentJson)!; var due = JsonSerializer.Deserialize<MaintenanceDue>(r.CalculationJson)!;
                if (due.State != "Due")
                {
                    // It may have become due after it was saved: it is judged at the moment the next revision replaced it, whatever job or role it named.
                    var at = all[i + 1].SavedAt;
                    var resolved = inputs.ObservationId != null ? await MaintenanceObservationEndpoints.ResolveOwned(vessel, r.AssetId, inputs, db, observations, at, ct)
                        : inputs.MeasurementPointId != null ? await MeasurementPointEndpoints.ResolveForPlan(vessel, r.AssetId, inputs, db, observations, at, ct) : null;
                    if (resolved?.Assessment is { Ready: false }) continue;
                    due = resolved == null ? MaintenanceCalculation.Evaluate(inputs, at) : MaintenanceCalculation.Evaluate(resolved.Assessment.Inputs, at, resolved.Assessment);
                }
                steps.Add(new(r.Revision, due, PmsCommandCenterPolicy.PlanDeclaredCritical(inputs.Criticality), worked[p.Row.Id].Contains(r.Revision), r.AssetId));
            }
            if (MaintenanceDueRemovalPolicy.Held(steps, p.Row.Due, PmsCommandCenterPolicy.PlanDeclaredCritical(p.Row.Inputs.Criticality)) is not { } step) continue;
            var from = MaintenanceDueRemovalPolicy.From(steps)!.Value;
            held[p.Row.Id] = new(step, from, [.. all.Where(r => r.Revision > from).SelectMany(r => writers[(p.Row.Id, r.Revision)].DefaultIfEmpty(null)).Distinct()]);
        }
        return held;
    }
}
