using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// MD-03 remainder: links matrix requirements (TRAINING/FAMILIARIZATION) and HR training plan items written before the catalog link
// existed to the tenant's training type whose code their text names exactly (TrainingTypePolicy.BackfillMatch). Tenant by tenant: a
// code is only ever looked up in the row's own tenant. Unmatched rows stay unlinked and are shown as review required; no catalog
// entry is created. Idempotent: only rows without a link are read, so a second run changes nothing. The link is reference metadata,
// not a new revision of the record: Revision and history stay as they were. Writes go through the audited SaveChanges path of the
// caller's context (administrative import, explicit system actor), never ExecuteUpdate or raw SQL.
public static class TrainingTypeLinkBackfill
{
    public sealed record Result(int RequirementsLinked, int PlanItemsLinked, int RequirementsUnmatched, int PlanItemsUnmatched);

    public static async Task<Result> RunAsync(PoseidonDbContext db, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport) throw new InvalidOperationException("The training type link backfill runs only on an administrative import context.");
        int requirementsLinked = 0, itemsLinked = 0, requirementsUnmatched = 0, itemsUnmatched = 0;
        var tenants = await db.TrainingTypes.AsNoTracking().Select(t => t.TenantId).Distinct().ToArrayAsync(ct);
        foreach (var tenant in tenants)
        {
            var codes = await db.TrainingTypes.AsNoTracking().Where(t => t.TenantId == tenant).ToDictionaryAsync(t => t.Code, t => t.Id, StringComparer.Ordinal, ct);
            var requirements = await db.CrewCompetenceRequirements.Where(r => r.TenantId == tenant && r.TrainingTypeId == null &&
                (r.RequirementType == CrewRequirementTypes.Training || r.RequirementType == CrewRequirementTypes.Familiarization)).ToArrayAsync(ct);
            foreach (var requirement in requirements)
            {
                if (TrainingTypePolicy.BackfillMatch(requirement.Reference, codes) is { } id) { requirement.TrainingTypeId = id; requirementsLinked++; }
                else requirementsUnmatched++;
            }
            var items = await db.HrTrainingPlanItems.Where(i => i.TenantId == tenant && i.TrainingTypeId == null && i.RequirementCode != null).ToArrayAsync(ct);
            // QA MD-03 #1: a gap item of a non-training requirement (certificate, medical, ...) is never linked or counted.
            var gapIds = items.Where(i => i.RequirementId != null).Select(i => i.RequirementId!.Value).Distinct().ToArray();
            var gapTypes = await db.CrewCompetenceRequirements.AsNoTracking().Where(r => r.TenantId == tenant && gapIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.RequirementType, ct);
            foreach (var item in items)
            {
                var requirementType = item.RequirementId is { } rid ? gapTypes.GetValueOrDefault(rid) : null;
                if (requirementType != null && !TrainingTypePolicy.AppliesTo(requirementType)) continue;
                if (TrainingTypePolicy.BackfillMatch(item.RequirementCode, codes) is { } id) { item.TrainingTypeId = id; itemsLinked++; }
                else if (TrainingTypePolicy.PlanLinkState(item.RequirementCode, null, requirementType) == TrainingTypePolicy.ReviewRequired) itemsUnmatched++;
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        // Unlinked rows of tenants without any catalog type are still review required; they are counted, never linked.
        requirementsUnmatched += await db.CrewCompetenceRequirements.CountAsync(r => !tenants.Contains(r.TenantId) && r.TrainingTypeId == null &&
            (r.RequirementType == CrewRequirementTypes.Training || r.RequirementType == CrewRequirementTypes.Familiarization), ct);
        // QA MD-03 #7: plan items of such tenants are counted too (manual items whose code names a training; gap items are judged above).
        itemsUnmatched += (await db.HrTrainingPlanItems.AsNoTracking().Where(i => !tenants.Contains(i.TenantId) && i.TrainingTypeId == null &&
                i.RequirementCode != null && i.RequirementId == null).Select(i => i.RequirementCode).ToArrayAsync(ct))
            .Count(code => TrainingTypePolicy.PlanLinkState(code, null) == TrainingTypePolicy.ReviewRequired);
        return new(requirementsLinked, itemsLinked, requirementsUnmatched, itemsUnmatched);
    }
}
