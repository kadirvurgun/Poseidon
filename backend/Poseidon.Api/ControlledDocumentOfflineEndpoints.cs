using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record ControlledDocumentOfflineItemDto(Guid DocumentId, string Code, string Title, string Classification, long Revision,
    DateTimeOffset EffectiveFrom, Guid FileId, string Mime, string ContentSha256, long ContentLength, string ContentState);
public sealed record ControlledDocumentOfflineSnapshotDto(Guid VesselId, string PolicyVersion, DateTimeOffset SnapshotAt, DateTimeOffset NotAfter,
    int MaxItems, long MaxContentBytes, int ItemCount, long ContentBytes, int OmittedCount, bool Truncated, ControlledDocumentOfflineItemDto[] Items,
    string Classification = "ReadOnlyControlledCopy;NotAnAcknowledgementOrApproval");

// OFF-04 / RAD-001-AC7. Read-only list of the controlled document revisions in force for one vessel, for
// the device's encrypted offline copy. Same authorization as the online list (file.read + vessel scope;
// ISPS documents hidden without document.isps.read). Metadata only: bytes are obtained per revision through
// the EXISTING classification-aware content-access record and secure file bytes route, and the device
// verifies ContentSha256 before storing. Nothing is written here (no lease row, no migration); SnapshotAt is
// server time and NotAfter only bounds how long the device may present the copy as the last synchronized one.
public static class ControlledDocumentOfflineEndpoints
{
    internal static void MapControlledDocumentOffline(RouteGroupBuilder g) =>
        g.MapGet("/offline-snapshot", Snapshot).WithName("GetControlledDocumentOfflineSnapshot").Produces<ControlledDocumentOfflineSnapshotDto>();

    private static async Task<IResult> Snapshot(Guid vessel, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = ControlledDocumentEndpoints.Actor(h); var ct = h.RequestAborted;
        if (!ControlledDocumentEndpoints.Read(a)) return await ControlledDocumentEndpoints.Fail(h, 403, "permission_denied");
        if (h.Request.Query.Count != 0) return await ControlledDocumentEndpoints.Fail(h, 400, "invalid_query");
        if (!await ControlledDocumentEndpoints.Scope(db, a!, vessel, ct)) return await ControlledDocumentEndpoints.Fail(h, 404, "resource_not_found");
        var now = h.UtcNow();
        // OFF-09: the tenant's approved offline policy setting may close the shelf or shorten its validity (never lengthen it).
        if (OfflineTenantPolicy.SnapshotNotAfter(h, a!.TenantId, OfflinePolicySettingsPolicy.DocumentShelf, now, ControlledDocumentOfflineSnapshotPolicy.NotAfter(now)) is not { } notAfter)
            return await ControlledDocumentEndpoints.Fail(h, 403, "offline_policy_denied");
        var isps = ControlledDocumentEndpoints.Isps(a);
        // SQL narrows to the eligible set (EFFECTIVE, RELEASED, published by now, undisposed, visible); the named
        // policy re-applies every rule and the quotas. The exact eligible count makes the omitted count honest.
        var eligible = db.ControlledDocumentRevisions.AsNoTracking()
            .Where(r => r.VesselId == vessel && r.PublicationState == "EFFECTIVE" && r.IntakeState == "RELEASED" && r.PublishedAt != null && r.PublishedAt <= now)
            .Join(db.ControlledDocuments.AsNoTracking().Where(d => d.VesselId == vessel && d.DisposalState != "APPROVED" && (!d.IspsRestricted || isps)),
                r => new { r.TenantId, r.DocumentId }, d => new { d.TenantId, DocumentId = d.Id },
                (r, d) => new { d.Id, d.Code, d.Title, d.Classification, d.IspsRestricted, d.DisposalState, r.Revision, r.IntakeState, r.PublicationState,
                    r.PublishedAt, r.ContentLength, r.FileId, r.Mime, r.ContentSha256 });
        var total = await eligible.CountAsync(ct);
        var rows = await eligible.OrderBy(x => x.Code).ThenBy(x => x.Id).Take(ControlledDocumentOfflineSnapshotPolicy.MaxItems + 1).ToArrayAsync(ct);
        var selection = ControlledDocumentOfflineSnapshotPolicy.Select(rows.Select(x => new ControlledDocumentOfflineSnapshotPolicy.Candidate(x.Id, x.Code, x.Classification,
            x.IspsRestricted, x.DisposalState, x.Revision, x.IntakeState, x.PublicationState, x.PublishedAt, x.ContentLength)), now, isps,
            ControlledDocumentEndpoints.RestrictedContent(a));
        var byId = rows.ToDictionary(x => (x.Id, x.Revision));
        var items = selection.Items.Select(i => { var x = byId[(i.Source.DocumentId, i.Source.Revision)];
            return new ControlledDocumentOfflineItemDto(x.Id, x.Code, x.Title, x.Classification, x.Revision, x.PublishedAt!.Value, x.FileId, x.Mime,
                x.ContentSha256, x.ContentLength, i.ContentState); }).ToArray();
        var omitted = Math.Max(selection.OmittedCount, total - items.Length);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "ControlledDocumentOfflineSnapshotRead", "Success", resourceId: vessel);
        return Results.Ok(new ControlledDocumentOfflineSnapshotDto(vessel, ControlledDocumentOfflineSnapshotPolicy.Version, now,
            notAfter, ControlledDocumentOfflineSnapshotPolicy.MaxItems, ControlledDocumentOfflineSnapshotPolicy.MaxContentBytes,
            items.Length, selection.ContentBytes, omitted, selection.Truncated || omitted > 0, items));
    }
}
