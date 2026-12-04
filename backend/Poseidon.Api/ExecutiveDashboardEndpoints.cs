using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record DashboardVesselDto(Guid Id, string Code, string Name, string Kind);
public sealed record DashboardVesselValueDto(Guid VesselId, string State, string? Value, string Quality, int UnknownCount, string[] Reasons);
public sealed record DashboardIndicatorDto(MetricScalarDto Metric, DashboardVesselValueDto[] ByVessel);
public sealed record ExecutiveDashboardDto(string ContractVersion, DateTimeOffset AsOf, Guid? VesselId, DashboardVesselDto[] Vessels, DashboardIndicatorDto[] Indicators);

// SCREENS-REPORTS, 13.05 screen 4 (executive-dashboard). Operational indicators of the registered metrics the actor
// may read, for the visible fleet or one vessel. Read-only: no target, threshold, score, ranking or readiness verdict.
public static class ExecutiveDashboardEndpoints
{
    public const string ContractVersion = "executive-dashboard.v1";
    private const string ReadAction = "ExecutiveDashboardRead";

    internal static MetricDefinition[] Definitions(TrustedActor actor) =>
        MetricRegistry.All.Where(d => MetricRegistry.Operational.Contains(d.Id) && MetricRegistry.Permits(d, actor.Permissions)).ToArray();
    // At least one operational indicator must be readable; also opens the report library and the metric catalog menu entries.
    internal static bool CanRead(TrustedActor? actor) => actor?.CanRead == true && Definitions(actor).Length > 0;

    public static void MapExecutiveDashboard(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/executive-dashboard", (HttpContext h, PoseidonDbContext db, [FromQuery] string? vesselId) => Read(h, db)).RequireAuthorization("DirectoryRead")
            .WithName("GetExecutiveDashboard").Produces<ExecutiveDashboardDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503)
            .WithSummary("Operational indicators over records the actor can currently read, with a per-vessel breakdown. UNKNOWN and UNAVAILABLE carry no value.");

    // Absent -> whole visible scope; present -> exactly one canonical vessel id. Returns false for anything else.
    internal static bool Vessel(HttpContext h, out Guid? vessel)
    {
        vessel = null;
        if (!h.Request.Query.TryGetValue("vesselId", out var raw)) return true;
        if (raw.Count != 1 || !Guid.TryParseExact(raw[0], "D", out var parsed) || parsed == Guid.Empty) return false;
        vessel = parsed;
        return true;
    }

    // Above the vessel bound no partial fleet is listed; the indicators answer QUERY_LIMIT_EXCEEDED.
    internal static DashboardVesselDto[] VesselRows(MetricVessel[] vessels) => vessels.Length > MetricRegistry.MaxSourceVessels ? []
        : vessels.Select(v => new DashboardVesselDto(v.Id, v.Code, v.Name, v.Kind.ToString())).ToArray();

    // Shared with the command dashboards: one composition of registered metrics over the same scoped vessels.
    internal static async Task<DashboardIndicatorDto[]> Indicators(MetricDefinition[] definitions, MetricVessel[] vessels, Guid? vesselId, OperationalMetricReader reader, DateTimeOffset asOf)
    {
        var indicators = new List<DashboardIndicatorDto>();
        foreach (var definition in definitions)
        {
            if (vessels.Length > MetricRegistry.MaxSourceVessels)
            {
                indicators.Add(new(MetricEndpoints.Evaluate(definition, vesselId, new(vessels.Length, 0, null, 0, null, "QUERY_LIMIT_EXCEEDED"), null, asOf), []));
                continue;
            }
            var ids = OperationalMetricReader.Applicable(definition.Id, vessels).Select(v => v.Id).ToArray();
            var facts = await reader.Facts(definition.Id, ids);
            var (observation, watermark) = OperationalMetricReader.Observe(ids, facts);
            indicators.Add(new(MetricEndpoints.Evaluate(definition, vesselId, observation, watermark, asOf), ids.Select(id => {
                var outcome = MetricScalarPolicy.Evaluate(definition, OperationalMetricReader.Observe([id], facts).Observation);
                return new DashboardVesselValueDto(id, outcome.State, outcome.Value?.ToString(System.Globalization.CultureInfo.InvariantCulture), outcome.Quality, outcome.UnknownCount, outcome.Reasons);
            }).ToArray()));
        }
        return indicators.ToArray();
    }

    private static async Task<IResult> Read(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Keys.Any(k => k != "vesselId") || !Vessel(h, out var vesselId)) return await MetricEndpoints.Fail(h, ReadAction, 400, "invalid_query");
        var actor = MetricEndpoints.Actor(h);
        if (actor == null || !CanRead(actor)) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        var access = MetricEndpoints.AccessHash(actor);
        var ct = h.RequestAborted;
        ExecutiveDashboardDto dto;
        // One read-only snapshot for the vessel scope and every indicator.
        await using (var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct))
        {
            var asOf = h.UtcNow();
            var scope = actor.Scope(db.Vessels.AsNoTracking());
            if (vesselId is { } selected) scope = scope.Where(v => v.Id == selected);
            var vessels = await MetricEndpoints.Vessels(scope, ct);
            if (vesselId != null && vessels.Length == 0)
            {
                await tx.RollbackAsync(ct);
                return await MetricEndpoints.Fail(h, ReadAction, 404, "resource_not_found");
            }
            var indicators = await Indicators(Definitions(actor), vessels, vesselId, new OperationalMetricReader(db, actor, asOf, ct), asOf);
            await tx.RollbackAsync(ct);
            dto = new(ContractVersion, asOf, vesselId, VesselRows(vessels), indicators);
        }
        // A grant or permission withdrawn during evaluation denies the response instead of returning a stale scope.
        bool Current() => MetricEndpoints.Actor(h) is { } live && MetricEndpoints.AccessHash(live) == access;
        if (!Current()) return await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, ReadAction, "Success", resourceId: vesselId);
        return Current() ? Results.Ok(dto) : await MetricEndpoints.Fail(h, ReadAction, 403, "permission_denied");
    }
}
