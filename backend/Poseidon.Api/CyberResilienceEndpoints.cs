using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using static Poseidon.Api.CrewComplianceEndpoints;

namespace Poseidon.Api;

// One restore test in the fleet list. Targets and DueAt come from the approved company list (null without it); Overdue is false then.
// Newest: this test decides for its system (CyberReadinessPolicy.Newest among the tests read). Required: null without an approved list.
public sealed record CyberFleetRestoreTestDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, Guid AssetId, string? AssetCode, string? AssetName, string State, string Outcome,
    double RecoveryMinutes, double? DataLossMinutes, int? TargetRecoveryMinutes, int? TargetDataLossMinutes, bool Newest, bool? Required, bool Overdue, DateTimeOffset CompletedAt, DateTimeOffset? DueAt,
    DateTimeOffset RecordedAt, DateTimeOffset? VerifiedAt);
public sealed record CyberFleetRestoreTestPage(CyberFleetRestoreTestDto[] Items, int Total, int Page, int PageSize, bool Truncated, OperationVesselDto[] Vessels, string[] Coverage,
    CyberRequiredListDto? Required);
// One vessel of the resilience overview. OpenIncidents is null when the reader may not open cyber cases (IncidentsState WITHHELD).
public sealed record CyberResilienceVesselDto(Guid VesselId, string VesselCode, string VesselName, string Kind, string VesselStatus, string Status, bool ReviewRequired,
    int RequiredSystems, int Passing, int Failed, int Overdue, int Missing, int NotConfirmed, int Unknown, int Unclassified, DateTimeOffset? NewestTestAt, DateTimeOffset? NextDueAt, int? OpenIncidents);
public sealed record CyberResilienceOverview(DateTimeOffset AsOf, CyberResilienceVesselDto[] Items, OperationVesselDto[] Vessels, string[] Coverage, CyberRequiredListDto? Required, string IncidentsState);

// RAD-003-B (docs/requirements/po-rad-20261210.md RAD-003, PO source L27-L38): the cyber resilience center reads restore tests of every vessel
// in the reader's scope (OP-01). Read-only; the per-vessel screen (/app/cyber-control?vessel=) keeps recording and checking. The same right
// and audited read action as the per-vessel restore list (CyberControlRead): restore tests belong to the controls.
public static class CyberResilienceEndpoints
{
    private const string ReadAction = "CyberControlRead";
    // Restore tests are few (a handful per system and year); above this bound the page says so instead of reading an unbounded set.
    internal const int ReadLimit = 2000, MaxPageSize = 500, DefaultPageSize = 50;
    internal static readonly string[] Sorts = ["completedAt", "recordedAt", "vessel", "asset", "outcome", "state", "recoveryMinutes", "dataLossMinutes"];
    internal static readonly string[] ListKeys = ["q", "outcome", "state", "sort", "dir", "page", "pageSize"];

    public static void MapCyberResilience(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/cyber-restore-tests", (HttpContext h, PoseidonDbContext db) => List(h, db)).RequireAuthorization("DirectoryRead")
            .WithName("CyberFleetRestoreTestList").Produces<CyberFleetRestoreTestPage>()
            .WithDescription("Restore tests (CYP-006) of every vessel in the reader's scope. Query: vessel, q, outcome (PASS|FAIL|UNKNOWN), state (RECORDED|VERIFIED|RETURNED), " +
                "sort (completedAt|recordedAt|vessel|asset|outcome|state|recoveryMinutes|dataLossMinutes), dir (asc|desc), page, pageSize (1-500). Unknown or repeated key => 400 invalid_query.");
        app.MapGet("/api/v1/cyber-resilience", (HttpContext h, PoseidonDbContext db) => Overview(h, db)).RequireAuthorization("DirectoryRead")
            .WithName("CyberResilienceOverview").Produces<CyberResilienceOverview>()
            .WithDescription("One row per vessel in the reader's scope: systems that need a restore test under the approved company list, and how many pass, failed, are overdue, " +
                "missing, not confirmed or unknown. Without an approved list a vessel is NOT_CONFIGURED (review required). Query: vessel.");
    }

    internal sealed record ListQuery(Guid? Vessel, string? Q, string? Outcome, string? State, string Sort, bool Descending, int Page, int PageSize);

    internal static ListQuery? Parse(IQueryCollection query)
    {
        if (!OperationVesselList.KnownKeysOf(query, "vessel", ListKeys) || !OperationVesselList.OptionalVessel(query, out var vessel, "vessel")) return null;
        string? One(string key) => query.TryGetValue(key, out var v) ? v[0] : null;
        var q = One("q")?.Trim(); var outcome = One("outcome"); var state = One("state"); var sort = One("sort") ?? "completedAt"; var dir = One("dir");
        if (q is { Length: > 100 } || outcome != null && !CyberRestorePolicy.Integrities.Contains(outcome) || state != null && !CyberRestorePolicy.States.Contains(state) ||
            !Sorts.Contains(sort) || dir is not (null or "asc" or "desc")) return null;
        static bool Number(string? raw, int min, int max, int fallback, out int value)
        {
            value = fallback;
            return raw == null || int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
        }
        if (!Number(One("page"), 1, 100000, 1, out var page) || !Number(One("pageSize"), 1, MaxPageSize, DefaultPageSize, out var size)) return null;
        // Dates and measured times are read newest/largest first unless asked otherwise; names are read A to Z.
        var descending = dir == null ? sort is "completedAt" or "recordedAt" or "recoveryMinutes" or "dataLossMinutes" : dir == "desc";
        return new(vessel, string.IsNullOrEmpty(q) ? null : q, outcome, state, sort, descending, page, size);
    }

    // Filter, order (stable: then by completion time and id) and cut one page of the rows read.
    internal static (CyberFleetRestoreTestDto[] Items, int Total) Shape(IEnumerable<CyberFleetRestoreTestDto> rows, ListQuery query)
    {
        bool Has(string? text) => text != null && text.Contains(query.Q!, StringComparison.OrdinalIgnoreCase);
        var filtered = rows.Where(r => (query.Q == null || Has(r.VesselCode) || Has(r.VesselName) || Has(r.AssetCode) || Has(r.AssetName)) &&
            (query.Outcome == null || r.Outcome == query.Outcome) && (query.State == null || r.State == query.State)).ToArray();
        IOrderedEnumerable<CyberFleetRestoreTestDto> Order<TKey>(Func<CyberFleetRestoreTestDto, TKey> key, IComparer<TKey>? comparer = null) =>
            query.Descending ? filtered.OrderByDescending(key, comparer) : filtered.OrderBy(key, comparer);
        var ordered = query.Sort switch {
            "recordedAt" => Order(r => r.RecordedAt),
            "vessel" => Order(r => r.VesselCode, StringComparer.OrdinalIgnoreCase),
            "asset" => Order(r => r.AssetCode ?? "", StringComparer.OrdinalIgnoreCase),
            "outcome" => Order(r => r.Outcome, StringComparer.Ordinal),
            "state" => Order(r => r.State, StringComparer.Ordinal),
            "recoveryMinutes" => Order(r => r.RecoveryMinutes),
            // Unknown data loss is never zero: it sorts after every known value in both directions.
            "dataLossMinutes" => query.Descending ? filtered.OrderBy(r => r.DataLossMinutes == null).ThenByDescending(r => r.DataLossMinutes) : filtered.OrderBy(r => r.DataLossMinutes == null).ThenBy(r => r.DataLossMinutes),
            _ => Order(r => r.CompletedAt),
        };
        var all = ordered.ThenByDescending(r => r.CompletedAt).ThenBy(r => r.Id).ToArray();
        return ([.. all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)], all.Length);
    }

    private static async Task<(CompanyRule? Rule, CyberReadinessPolicy.List? List)> RequiredList(PoseidonDbContext db, CancellationToken ct)
    {
        var rule = await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.CyberControls, ct);
        return (rule, CyberReadinessPolicy.From(rule == null ? null : CompanyRuleEndpoints.Content(rule), rule?.ApprovedAt));
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h); var now = Now(h);
        h.Response.Headers.CacheControl = "no-store";
        if (!CyberAccess.ReadsControls(actor)) return await Fail(h, ReadAction, 403, "permission_denied");
        if (Parse(h.Request.Query) is not { } query) return await Fail(h, ReadAction, 400, "invalid_query");
        var reach = await OperationVesselList.Reach(db, actor!, query.Vessel, ct);
        if (reach == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var ids = reach.Ids;
        // The newest test of every system first: a long history never takes the place of the test that tells an overdue system. The vessel in the
        // subquery lets it use the (TenantId, VesselId, AssetId, CompletedAt) index (DESIGN-06 QA L3); a system is recorded on one vessel.
        var tests = await db.CyberRestoreTests.AsNoTracking().Where(t => ids.Contains(t.VesselId))
            .OrderBy(t => db.CyberRestoreTests.Any(n => n.VesselId == t.VesselId && n.AssetId == t.AssetId && n.CompletedAt > t.CompletedAt)).ThenByDescending(t => t.CompletedAt).ThenByDescending(t => t.RecordedAt).ThenBy(t => t.Id)
            .Take(ReadLimit + 1).ToArrayAsync(ct);
        var read = tests.Take(ReadLimit).ToArray(); var assetIds = read.Select(t => t.AssetId).Distinct().ToArray();
        var assets = assetIds.Length == 0 ? [] : await db.CyberAssets.AsNoTracking().Where(a => a.VesselId != null && ids.Contains(a.VesselId.Value) && assetIds.Contains(a.Id))
            .Select(a => new { a.Id, a.Code, a.Name, a.Criticality, a.State }).ToDictionaryAsync(a => a.Id, ct);
        var (rule, list) = await RequiredList(db, ct);
        var policy = read.Select(t => new CyberReadinessPolicy.Test(t.AssetId, t.State, CyberRestoreEndpoints.Content(t), t.RecordedAt, t.Id)).ToArray();
        var newest = policy.GroupBy(t => t.AssetId).Select(g => CyberReadinessPolicy.Newest([.. g])?.Id).OfType<Guid>().ToHashSet();
        var rows = read.Zip(policy).Select(pair => {
            var (t, p) = pair; var vessel = reach.Named(t.VesselId); var asset = assets.GetValueOrDefault(t.AssetId);
            var due = list == null ? (DateTimeOffset?)null : p.Content.CompletedAt.AddMonths(list.Targets.MaxAgeMonths);
            bool? required = list == null || asset == null ? null : asset.State == CyberAssetPolicy.Declared && list.Criticalities.Contains(asset.Criticality);
            return new CyberFleetRestoreTestDto(t.Id, vessel.Id, vessel.Code, vessel.Name, t.AssetId, asset?.Code, asset?.Name, t.State, CyberRestorePolicy.Outcome(t.State, p.Content, list?.Targets, now),
                CyberRestorePolicy.RecoveryMinutes(p.Content), CyberRestorePolicy.DataLossMinutes(p.Content), list?.Targets.RecoveryMinutes, list?.Targets.DataLossMinutes, newest.Contains(t.Id), required,
                due < now, p.Content.CompletedAt, due, t.RecordedAt, t.VerifiedAt);
        });
        var (items, total) = Shape(rows, query);
        var vessels = OperationVesselList.Describe(reach.Scoped, v => CyberRestoreEndpoints.Writes(h, actor, v));
        await Audit(h, ReadAction, "Success", query.Vessel);
        return Results.Ok(new CyberFleetRestoreTestPage(items, total, query.Page, query.PageSize, tests.Length > read.Length, vessels, reach.Coverage, CyberRequiredListDto.From(rule)));
    }

    private static async Task<IResult> Overview(HttpContext h, PoseidonDbContext db)
    {
        var ct = h.RequestAborted; var actor = Actor(h); var now = Now(h);
        h.Response.Headers.CacheControl = "no-store";
        if (!CyberAccess.ReadsControls(actor)) return await Fail(h, ReadAction, 403, "permission_denied");
        if (!OperationVesselList.KnownKeysOf(h.Request.Query, "vessel") || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter, "vessel")) return await Fail(h, ReadAction, 400, "invalid_query");
        var reach = await OperationVesselList.Reach(db, actor!, filter, ct);
        if (reach == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        var ids = reach.Ids;
        var assets = (await db.CyberAssets.AsNoTracking().Where(a => a.VesselId != null && ids.Contains(a.VesselId.Value) && a.State == CyberAssetPolicy.Declared)
            .Select(a => new { VesselId = a.VesselId!.Value, a.Id, a.Criticality }).ToArrayAsync(ct)).ToLookup(a => a.VesselId, a => new CyberResiliencePolicy.Asset(a.Id, a.Criticality));
        // The tests that can be the newest of their system (the same filter as the readiness section): a returned one only until it was recorded again.
        var tests = (await db.CyberRestoreTests.AsNoTracking().Where(t => ids.Contains(t.VesselId) && (t.State == CyberRestorePolicy.Returned
                ? !db.CyberRestoreTests.Any(n => n.AssetId == t.AssetId && n.RecordedAt > t.RecordedAt)
                : !db.CyberRestoreTests.Any(n => n.AssetId == t.AssetId && n.State != CyberRestorePolicy.Returned && n.CompletedAt > t.CompletedAt))).ToArrayAsync(ct))
            .ToLookup(t => t.VesselId, t => new CyberReadinessPolicy.Test(t.AssetId, t.State, CyberRestoreEndpoints.Content(t), t.RecordedAt, t.Id));
        var mayIncidents = CyberAccess.ReadsIncidents(actor);
        var incidents = !mayIncidents ? null : (await db.CyberIncidents.AsNoTracking().Where(i => ids.Contains(i.VesselId) && i.State != CyberIncidentPolicy.Closed)
            .GroupBy(i => i.VesselId).Select(g => new { g.Key, Count = g.Count() }).ToArrayAsync(ct)).ToDictionary(x => x.Key, x => x.Count);
        var (rule, list) = await RequiredList(db, ct);
        var items = reach.Read.Select(v => {
            var s = CyberResiliencePolicy.Assess([.. assets[v.Id]], [.. tests[v.Id]], list, now);
            return new CyberResilienceVesselDto(v.Id, v.Code, v.Name, v.Kind.ToString(), v.Status, s.Status, s.ReviewRequired, s.Required, s.Passing, s.Failed, s.Overdue, s.Missing, s.NotConfirmed,
                s.Unknown, s.Unclassified, s.NewestTestAt, s.NextDueAt, incidents == null ? null : incidents.GetValueOrDefault(v.Id));
        }).OrderBy(r => Array.IndexOf(CyberResiliencePolicy.Statuses, r.Status)).ThenBy(r => r.VesselCode, StringComparer.Ordinal).ToArray();
        var vessels = OperationVesselList.Describe(reach.Scoped, v => CyberRestoreEndpoints.Writes(h, actor, v));
        await Audit(h, ReadAction, "Success", filter);
        return Results.Ok(new CyberResilienceOverview(now, items, vessels, reach.Coverage, CyberRequiredListDto.From(rule), mayIncidents ? "AVAILABLE" : "WITHHELD"));
    }
}
