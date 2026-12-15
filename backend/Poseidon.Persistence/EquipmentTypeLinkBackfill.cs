using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;

namespace Poseidon.Persistence;

// MD-03 equipment types: links equipment records written before the catalog existed (free text Asset.EquipmentType) and - MD-04 -
// part catalog items (free text PartCatalogItem.EquipmentType) to the tenant's equipment type whose code or name their text names
// exactly (EquipmentTypePolicy.BackfillMatch). Tenant by tenant: a text is only
// ever looked up in the record's own tenant. Unmatched records stay unlinked and are shown as review required; no catalog entry is
// created and no text is rewritten. Idempotent: only records without a link are read, so a second run changes nothing. The link is
// reference metadata, not a new revision of the equipment: Revision, revision snapshots and the lifecycle state stay as they were.
// Writes go through the audited SaveChanges path of the caller's context (administrative import, explicit system actor), never
// ExecuteUpdate or raw SQL. A part's link is reference metadata as well: its Revision stays as it was.
public static class EquipmentTypeLinkBackfill
{
    public sealed record Result(int Linked, int Unmatched, int PartsLinked = 0, int PartsUnmatched = 0);

    public static async Task<Result> RunAsync(PoseidonDbContext db, CancellationToken ct = default)
    {
        if (!db.IsAdministrativeImport) throw new InvalidOperationException("The equipment type link backfill runs only on an administrative import context.");
        int linked = 0, unmatched = 0, partsLinked = 0, partsUnmatched = 0;
        var tenants = await db.EquipmentTypes.AsNoTracking().Select(t => t.TenantId).Distinct().ToArrayAsync(ct);
        foreach (var tenant in tenants)
        {
            var types = (await db.EquipmentTypes.AsNoTracking().Where(t => t.TenantId == tenant).Select(t => new { t.Id, t.Code, t.Name }).ToArrayAsync(ct))
                .Select(t => (t.Id, t.Code, t.Name)).ToArray();
            var assets = await db.Assets.Where(a => a.TenantId == tenant && a.EquipmentTypeId == null && a.EquipmentType != null).ToArrayAsync(ct);
            foreach (var asset in assets)
            {
                if (EquipmentTypePolicy.BackfillMatch(asset.EquipmentType, types) is { } id) { asset.EquipmentTypeId = id; linked++; }
                else if (EquipmentTypePolicy.LinkState(null, asset.EquipmentType) == EquipmentTypePolicy.ReviewRequired) unmatched++;
            }
            var parts = await db.PartCatalogItems.Where(p => p.TenantId == tenant && p.EquipmentTypeId == null && p.EquipmentType != null).ToArrayAsync(ct);
            foreach (var part in parts)
            {
                if (EquipmentTypePolicy.BackfillMatch(part.EquipmentType, types) is { } id) { part.EquipmentTypeId = id; partsLinked++; }
                else if (EquipmentTypePolicy.LinkState(null, part.EquipmentType) == EquipmentTypePolicy.ReviewRequired) partsUnmatched++;
            }
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
        // Records of tenants without any catalog type are still review required; they are counted, never linked.
        unmatched += (await db.Assets.AsNoTracking().Where(a => !tenants.Contains(a.TenantId) && a.EquipmentTypeId == null && a.EquipmentType != null)
            .Select(a => a.EquipmentType).ToArrayAsync(ct)).Count(text => EquipmentTypePolicy.LinkState(null, text) == EquipmentTypePolicy.ReviewRequired);
        partsUnmatched += (await db.PartCatalogItems.AsNoTracking().Where(p => !tenants.Contains(p.TenantId) && p.EquipmentTypeId == null && p.EquipmentType != null)
            .Select(p => p.EquipmentType).ToArrayAsync(ct)).Count(text => EquipmentTypePolicy.LinkState(null, text) == EquipmentTypePolicy.ReviewRequired);
        return new(linked, unmatched, partsLinked, partsUnmatched);
    }
}
