using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OP-05 (docs/analysis/product-ux-gap-20261211.md §2.2): the tug pages open on the jobs of every tug in the reader's scope.
// One row is the request as entered (UserDeclaredUnverified); readiness, conflict and plan evidence stay on the one-tug board
// and the job record, so this list never shows a job as ready. Fleet names the reader's tugs with the create predicate per tug.
public sealed record TugFleetJobDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string JobNumber, string State, string? Priority,
    string? JobType, string? AssistedVessel, DateTimeOffset? RequestedStart, DateTimeOffset? RequestedEnd, int MissingCount, DateTimeOffset SavedAt);
public sealed record TugFleetJobPageDto(TugFleetJobDto[] Items, bool Truncated, bool CanWrite, OperationVesselDto[] Fleet, string[] Coverage);

public static partial class TugEndpoints
{
    internal const int FleetPage = 200;

    // GET /api/v1/tug-jobs?vesselId=&state=&priority=&q= — closed query keys, 400 before scope; a foreign and an unknown tug read one 404.
    // Every state is listed (the grid filters); newest requested start first, jobs whose start is UNKNOWN last.
    private static async Task<IResult> FleetJobs(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var a = Actor(h); var ct = h.RequestAborted;
        if (!a.CanReadTug) return await Fail(h, 403, "permission_denied");
        var query = h.Request.Query;
        var state = query["state"].ToString(); var priority = query["priority"].ToString(); var q = query["q"].ToString();
        if (!OperationVesselList.KnownKeys(query, "state", "priority", "q") || !OperationVesselList.OptionalVessel(query, out var filter) ||
            query.ContainsKey("state") && !TugJobLifecycle.States.Contains(state) || query.ContainsKey("priority") && !TugRequestPolicy.Priorities.Contains(priority) ||
            q.Length > 100 || q.Any(char.IsControl))
            return await Fail(h, 400, "invalid_request");
        var tugs = await Tugs(db, a).AsNoTracking().OrderBy(v => v.Code).ThenBy(v => v.Id).Take(OperationVesselList.MaxVessels + 1)
            .Select(v => new { v.Id, v.Code, v.Name, v.Status }).ToArrayAsync(ct);
        var limited = tugs.Length > OperationVesselList.MaxVessels; if (limited) tugs = tugs[..OperationVesselList.MaxVessels];
        if (filter is { } f && !await Tugs(db, a).AnyAsync(v => v.Id == f, ct)) return await Fail(h, 404, "resource_not_found");
        var ids = filter is { } one ? [one] : tugs.Select(v => v.Id).ToArray();
        var rows = await db.TugJobs.AsNoTracking().Where(j => ids.Contains(j.VesselId) && (state == "" || j.Status == state) && (priority == "" || j.Priority == priority) &&
                (q == "" || j.JobNumber.Contains(q) || j.AssistedVessel != null && j.AssistedVessel.Contains(q)))
            .OrderBy(j => j.RequestedStart == null).ThenByDescending(j => j.RequestedStart).ThenBy(j => j.Id).Take(FleetPage + 1).ToArrayAsync(ct);
        var names = tugs.ToDictionary(v => v.Id);
        if (filter is { } named && !names.ContainsKey(named))
            names[named] = await Tugs(db, a).AsNoTracking().Where(v => v.Id == named).Select(v => new { v.Id, v.Code, v.Name, v.Status }).SingleAsync(ct);
        var items = rows.Take(FleetPage).Select(j => new TugFleetJobDto(j.Id, j.VesselId, names[j.VesselId].Code, names[j.VesselId].Name, j.JobNumber, j.Status, j.Priority,
            j.JobType, j.AssistedVessel, j.RequestedStart, j.RequestedEnd, TugRequestPolicy.Missing(j.Inputs()).Length, j.SavedAt)).ToArray();
        var fleet = tugs.Select(v => new OperationVesselDto(v.Id, v.Code, v.Name, VesselKind.Tug.ToString(), Write(a, v.Id), v.Status)).ToArray();
        await Observe(h, "Success", filter);
        return Results.Ok(new TugFleetJobPageDto(items, rows.Length > FleetPage, filter is { } w ? Write(a, w) : fleet.Any(v => v.CanWrite), fleet,
            OperationVesselList.Coverage(limited, filter)));
    }
}
