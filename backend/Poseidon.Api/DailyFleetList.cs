using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OP-05 (docs/analysis/product-ux-gap-20261211.md §2.2): the noon report, deck log and engine log pages open on the reports of that kind
// across every vessel the reader may read them on. A row is the declared draft as the one-vessel list returns it (same field reading,
// same review decoration) reduced to its list columns; it stays DRAFT/UserDeclaredUnverified and never reads as reviewed or ready.
// Fleet names the reader's vessels of this module (ships, or every kind with mode.cross) with the create predicate per vessel.
public sealed record DailyFleetItemDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Kind, long Revision, DailyValue Day,
    string ReviewState, string Provenance, DateTimeOffset SavedAt, bool Cancelled, bool CanEdit, bool CanCancel);
public sealed record DailyFleetPageDto(DailyFleetItemDto[] Items, bool Truncated, bool CanWrite, OperationVesselDto[] Fleet, string[] Coverage);

public static partial class DailyOperationsEndpoints
{
    internal const int FleetPage = 200;

    // GET /api/v1/{noon-reports|deck-daily-logs|engine-daily-logs}/fleet?vesselId= — closed query keys; 400, 403, 404 in the order of the
    // one-vessel read; an unknown, a foreign and a non-module (tug without mode.cross) vessel read one generic 404. Newest saved first.
    private static async Task<IResult> Fleet(string kind, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!OperationVesselList.KnownKeys(h.Request.Query) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return await Fail(h, 400, "invalid_query");
        var a = Actor(h); if (a == null || !CanRead(a, kind)) return await Fail(h, 403, "permission_denied");
        var rights = Rights(a);
        if (filter is { } f && !await Vessels(db, a, f).AnyAsync(ct)) return await Fail(h, 404, "resource_not_found");
        var scoped = await ModuleVessels(db, a).OrderBy(v => v.Code).ThenBy(v => v.Id).Take(OperationVesselList.MaxVessels + 1)
            .Select(v => new { v.Id, v.Code, v.Name, v.Kind, v.Status }).ToArrayAsync(ct);
        var limited = scoped.Length > OperationVesselList.MaxVessels; if (limited) scoped = scoped[..OperationVesselList.MaxVessels];
        var names = scoped.ToDictionary(v => v.Id);
        if (filter is { } named && !names.ContainsKey(named))
            names[named] = await Vessels(db, a, named).Select(v => new { v.Id, v.Code, v.Name, v.Kind, v.Status }).SingleAsync(ct);
        var ids = filter is { } one ? [one] : scoped.Select(v => v.Id).ToArray();
        var rows = await db.DailyOperations.AsNoTracking().Where(r => ids.Contains(r.VesselId) && r.Kind == kind)
            .OrderByDescending(r => r.SavedAt).ThenBy(r => r.Id).Take(FleetPage + 1).ToArrayAsync(ct);
        // The review decoration of the one-vessel list, per vessel; the row order of the page is kept.
        var decorated = new Dictionary<Guid, DailyRecordDto>();
        foreach (var group in rows.Take(FleetPage).GroupBy(r => r.VesselId))
            foreach (var record in await DailyReviewEndpoints.Decorate(db, group.Key, kind, [.. group.Select(Dto)], ct)) decorated[record.Id] = record;
        var steps = await RecordCancellationEndpoints.Rows(h, db, a, kind, [.. decorated.Keys], ct);
        var dayKey = kind == "Noon" ? "report_date" : "log_date";
        var items = rows.Take(FleetPage).Select(r => decorated[r.Id]).Select(r => { var step = steps(r.Id, r.VesselId); return new DailyFleetItemDto(r.Id, r.VesselId, names[r.VesselId].Code, names[r.VesselId].Name,
            r.Kind, r.Revision, r.Fields.GetValueOrDefault(dayKey) ?? new("Missing", null), r.ReviewState, r.Provenance, r.SavedAt,
            step.Cancelled, !step.Cancelled && CanWrite(a, kind, r.VesselId), step.CanCancel); }).ToArray();
        var fleet = scoped.Select(v => new OperationVesselDto(v.Id, v.Code, v.Name, v.Kind.ToString(), CanWrite(a, kind, v.Id), v.Status)).ToArray();
        var result = new DailyFleetPageDto(items, rows.Length > FleetPage, filter is { } w ? CanWrite(a, kind, w) : fleet.Any(v => v.CanWrite), fleet,
            OperationVesselList.Coverage(limited, filter));
        // The rights the rows were read under must still hold, before and after the audit record (as on the one-vessel read).
        if (!await FleetCurrent(h, kind, filter, rights)) return await Fail(h, 403, "permission_denied");
        await Audit(h, "Success", filter);
        if (!await FleetCurrent(h, kind, filter, rights)) return await Fail(h, 403, "permission_denied");
        return Results.Ok(result);
    }

    // The vessels this module reads for the actor: the tenant and vessel scope, ships only unless the actor holds mode.cross.
    internal static IQueryable<Vessel> ModuleVessels(PoseidonDbContext db, TrustedActor actor) =>
        actor.Scope(db.Vessels.AsNoTracking()).Where(v => v.Kind == VesselKind.Ship || actor.Permissions.Contains("mode.cross"));

    private static async Task<bool> FleetCurrent(HttpContext h, string kind, Guid? filter, string rights)
    {
        if (filter is { } vessel) return await Current(h, kind, vessel, rights);
        await using var scope = h.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<ActorResolver>(); var a = resolver.Resolve(h.User);
        if (!CanRead(a, kind) || Rights(a!) != rights) return false;
        if (scope.ServiceProvider.GetRequiredService<PoseidonDbContext>().TenantId != a!.TenantId) return false;
        var after = resolver.Resolve(h.User);
        return CanRead(after, kind) && Rights(after!) == rights;
    }
}
