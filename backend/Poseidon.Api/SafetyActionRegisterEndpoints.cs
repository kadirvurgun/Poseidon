using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record SafetyActionRegisterItemDto(Guid Id, Guid EventId, string EventNo, string? EventCategory, string Kind, string Title, Guid OwnerId, DateOnly DueDate,
    bool Overdue, string State, string Effectiveness, DateTimeOffset CreatedAt, Guid VesselId, string VesselCode, string VesselName);
// OP-01: VesselId is the filtered vessel, null when the register reads every vessel in the reader's scope (Vessels).
public sealed record SafetyActionRegisterDto(Guid? VesselId, DateOnly AsOf, SafetyActionRegisterItemDto[] Items, bool HasMore, string SourceVersion,
    OperationVesselDto[] Vessels, string[] Coverage);

// action-plan (v6 INC, PO UAT 05.12.2026 U-01; 61.01 Rev3 actions of a closed investigation): every corrective and preventive action of one
// vessel across its events, read-only. Each action is still completed, verified and judged effective by people inside its own event; this
// list neither moves nor closes anything. Only a reader of safety events sees it; no reporter identity is part of a row.
internal static class SafetyActionRegisterEndpoints
{
    private const int Max = 200;

    internal static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        var a = SafetyEventCommands.Actor(h);
        if (!SafetyEventAccess.Reader(a)) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 403, "permission_denied");
        if (!OperationVesselList.KnownKeys(h.Request.Query) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter))
            return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 400, "invalid_query");
        var wanted = filter is { } f ? await SafetyEventCommands.Vessels(db, a!, f).SingleOrDefaultAsync(ct) : null;
        if (filter != null && wanted == null) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 404, "resource_not_found");
        var (scoped, limited) = await OperationVesselList.Scoped(db, a!, ct);
        var names = scoped.ToDictionary(v => v.Id); if (wanted != null) names[wanted.Id] = wanted;
        var ids = wanted != null ? [wanted.Id] : names.Keys.ToArray();
        var today = DateOnly.FromDateTime(SafetyEventCommands.Now(h).UtcDateTime);
        // Open actions first, the oldest due date first, so that a long history never hides an overdue one.
        var rows = await (from x in db.SafetyActions.AsNoTracking().Where(x => ids.Contains(x.VesselId))
                          join e in db.SafetyEvents.AsNoTracking() on new { x.TenantId, x.EventId } equals new { e.TenantId, EventId = e.Id }
                          orderby x.State != "OPEN", x.DueDate, x.Id
                          select new { x.Id, x.VesselId, x.EventId, e.EventNo, e.Category, x.Kind, x.Title, x.OwnerId, x.DueDate, x.State, x.Effectiveness, x.CreatedAt })
            .Take(Max + 1).ToArrayAsync(ct);
        var items = rows.Take(Max).Select(r => new SafetyActionRegisterItemDto(r.Id, r.EventId, r.EventNo, r.Category, r.Kind, r.Title, r.OwnerId, r.DueDate,
            r.State == "OPEN" && r.DueDate < today, r.State, r.Effectiveness, r.CreatedAt, r.VesselId, names[r.VesselId].Code, names[r.VesselId].Name)).ToArray();
        await SafetyEventCommands.Audit(h, SafetyEventCommands.ReadAction, "Success", filter);
        return Results.Json(new SafetyActionRegisterDto(filter, today, items, rows.Length > Max, SafetyEventPolicy.SourceVersion,
            OperationVesselList.Describe(scoped, _ => a!.HasWriteAttribution && SafetyEventAccess.ActionWriter(a)), limited && wanted == null ? [OperationVesselList.VesselLimitExceeded] : []), SafetyEventCommands.Json);
    }
}
