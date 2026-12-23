using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record ParameterEffectiveSummaryDto(string Status, JsonElement? Value, string? SourceScope, long? SourceVersion,
    DateTimeOffset? SelectedFrom, bool FallbackUsed, bool PositiveUseAllowed, string[] ReasonCodes);
public sealed record ParameterInventoryItemDto(int Ordinal, string Key, string Classification, string OwnerDomain, string? OwnerDocument, string SourceLocator,
    string? Risk, string? ValueType, string? Unit, string? Minimum, string? Maximum, string[] AllowedScopes, string[] RequiredSelectors, string Fallback,
    string? SourceDefault, string Status, bool Writable, string? ManagedAt, string EffectiveState, ParameterEffectiveSummaryDto? Effective,
    DateTimeOffset? LastChangedAt, Guid? PendingChangeId);
public sealed record ParameterInventoryDto(ParameterInventoryItemDto[] Items, ParameterSourceDto Source, bool CanResolve, bool CanDraft, bool CanApprove, bool CanReject);
public sealed record ParameterChangeSummaryDto(Guid Id, string Key, string ScopeKind, Guid ScopeId, string? ScopeLabel, JsonElement Applicability, long Revision,
    uint Version, ParameterRevisionDto? Pending, ParameterRevisionDto? Current, ParameterRevisionDto[] Scheduled);
public sealed record ParameterChangePageDto(ParameterChangeSummaryDto[] Items, int Offset, int Limit, bool HasMore, DateTimeOffset AsOf);

// 54.01 section 6 read projections of the CFG screens (paragraph:58-71). The inventory is the source contract
// (contracts/parameters.v1.json): a definition without an implementation is listed with its owner document and is never
// writable. No consumer, epoch, quorum or impact figure is produced here because no adapter records one.
public static partial class ParameterEndpoints
{
    private const int PageSize = 25;
    private sealed record InventoryFile(InventoryRow[] Inventory);
    private sealed record InventoryRow(int Ordinal, string Key, string Classification, string OwnerDomain, string SourceLocator, string? Risk, string Status,
        string? OwnerDocument, string? ValueType, string? Unit, string? Minimum, string? Maximum, string[] AllowedScopes, string[] RequiredSelectors, string Fallback, string? SourceDefault);
    private static readonly Lazy<InventoryRow[]> Inventory = new(() =>
    {
        using var stream = typeof(ParameterEndpoints).Assembly.GetManifestResourceStream("Poseidon.ParameterInventory")
            ?? throw new InvalidOperationException("The parameter inventory is unavailable.");
        var rows = JsonSerializer.Deserialize<InventoryFile>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Inventory ?? [];
        if (rows.Length != ParameterRegistry.SourceDefinitionCount) throw new InvalidOperationException("The parameter inventory is invalid.");
        return rows;
    });

    // Definitions whose tenant value is owned and edited by an existing domain screen (52.02 paragraph:277, USER-ADMIN-03).
    // The governance and voyage closing references name a company rule; its versions are entered and approved on the rules tab.
    private static string? ManagedAt(string key, TrustedActor actor) => key switch
    {
        "account.invite_hours" when MembershipEndpoints.ShowsUserAdministration(actor) => "/app/user-admin",
        "governance.review.policy_ref" or "governance.mandate.policy_ref" or "governance.independence.policy_ref" or "ops.voyage.closure_policy_ref" => "/app/tenant-configuration/rules",
        // U-20: 52.01 HR08 keeps the notice period on each contract type of a company; the contract list uses it for "ending soon".
        "hr.contract.notice_days" when HrEndpoints.Allowed(actor, "hr.contract.read") => "/app/people-workspace/contracts/types",
        _ => null
    };

    // PO6-B (PO UAT 23.12.2026, "Okunamayan tanım sayısı: 1"): account.invite_hours is in the UXF-03 tenant settings registry, but
    // the invitation lifetime is still read from the user administration record (MembershipInvitationEndpoints, USER-ADMIN-03).
    // A registered key with an owner screen was sent as IMPLEMENTED + managedAt, which the client contract rejects (managedAt
    // only with OWNER_SCREEN), so the definition was set aside as unreadable. The value has one owner: its own screen.
    private static readonly HashSet<string> OwnedByScreen = new(StringComparer.Ordinal) { "account.invite_hours" };

    private static void MapScreens(RouteGroupBuilder g)
    {
        g.MapGet("/parameter-inventory", InventoryList).WithName("ListParameterInventory").Produces<ParameterInventoryDto>()
            .ProducesProblem(400).Produces(401).ProducesProblem(403).Produces(503)
            .WithDescription("config.read. Every 54.01 source definition with owner document, type, scope and status IMPLEMENTED|OWNER_SCREEN|NOT_IMPLEMENTED. With config.resolve, the current tenant value of implemented definitions that need no selector or narrower scope.");
        g.MapGet("/parameter-changes", ChangeList).WithName("ListParameterChanges").Produces<ParameterChangePageDto>()
            .ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503)
            .WithDescription("config.read. Visible parameter roots (25 per page). Optional query key, state PENDING|SCHEDULED|PLANNED (pending or approved-future), offset; or the exact context key+scopeKind+scopeId+applicability. Pending, current and future approved selections; no hidden total.");
    }

    private static async Task<IResult> InventoryList(HttpContext http, PoseidonDbContext db, TimeProvider clock)
    {
        var actor = Actor(http); var ct = http.RequestAborted;
        if (!Can(actor, "config.read")) return await Fail(http, "ParameterRead", 403, "permission_denied");
        if (http.Request.Query.Count != 0) return await Fail(http, "ParameterRead", 400, "invalid_query");
        var canResolve = Can(actor, "config.resolve");
        var now = ParameterValuePolicy.Micro(clock.GetUtcNow());
        ParameterScopeLevel[] tenant = [new("TENANT", actor!.TenantId), new("GLOBAL", null)];
        var items = new List<ParameterInventoryItemDto>(Inventory.Value.Length);
        // UXF-03 grid: the latest recorded step (proposal or decision) and the open proposal of the tenant-wide value of each key.
        var tenantHash = ParameterValuePolicy.Hash("{}");
        var tenantRoots = await db.ParameterRoots.AsNoTracking().Where(r => r.ScopeKind == "TENANT" && r.ScopeId == actor!.TenantId && r.SelectorHash == tenantHash)
            .Select(r => new { r.Id, r.Key, r.PendingRevisionId,
                Authored = db.ParameterRevisions.Where(v => v.RootId == r.Id).Max(v => (DateTimeOffset?)v.AuthoredAt),
                Decided = db.ParameterDecisions.Where(d => d.RootId == r.Id).Max(d => (DateTimeOffset?)d.DecidedAt) })
            .ToDictionaryAsync(r => r.Key, StringComparer.Ordinal, ct);
        foreach (var row in Inventory.Value)
        {
            var managed = ManagedAt(row.Key, actor);
            var registered = OwnedByScreen.Contains(row.Key) ? null : ParameterRegistry.Find(row.Key);
            var state = registered == null ? managed != null ? "OWNER_SCREEN" : "NOT_IMPLEMENTED" : "NOT_AUTHORIZED";
            ParameterEffectiveSummaryDto? effective = null;
            if (registered != null && canResolve)
            {
                var definition = registered.AliasTarget is { } target ? ParameterRegistry.Find(target)! : registered;
                if (definition.Writable && definition.RequiredSelectors.Length > 0) state = "SELECTOR_REQUIRED";
                else if (definition.Writable && !definition.AllowedScopes.Contains("TENANT", StringComparer.Ordinal)) state = "SCOPE_REQUIRED";
                else
                {
                    state = "EVALUATED";
                    var hash = ParameterValuePolicy.Hash("{}");
                    var candidates = definition.Writable ? await ParameterWriter.CandidatesAsync(db, definition.Key, tenant, hash, ct) : [];
                    var result = ParameterResolver.Resolve(definition, tenant, hash, candidates, now, now);
                    effective = new(result.Status, Value(result.ValueJson), result.SourceScope, result.SourceVersion, result.SelectedFrom, result.FallbackUsed,
                        result.PositiveUseAllowed, result.ReasonCodes);
                }
            }
            items.Add(new(row.Ordinal, row.Key, row.Classification, row.OwnerDomain, row.OwnerDocument, row.SourceLocator, row.Risk, row.ValueType, row.Unit,
                row.Minimum, row.Maximum, row.AllowedScopes, row.RequiredSelectors, row.Fallback, row.SourceDefault,
                registered != null ? "IMPLEMENTED" : managed != null ? "OWNER_SCREEN" : "NOT_IMPLEMENTED", registered?.Writable ?? false, managed, state, effective,
                tenantRoots.TryGetValue(row.Key, out var tenantRoot) ? Latest(tenantRoot.Authored, tenantRoot.Decided) : null,
                tenantRoot?.PendingRevisionId != null ? tenantRoot.Id : null));
        }
        await http.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(http, "ParameterRead", "Success");
        var human = actor != null && HumanMembership.Is(http, actor);
        return Results.Ok(new ParameterInventoryDto([.. items], new(ParameterRegistry.SourcePath, ParameterRegistry.SourceSha256), canResolve,
            CanWrite(actor, "config.draft"), human && CanWrite(actor, "config.approve"), human && CanWrite(actor, "config.reject")));
    }

    private static DateTimeOffset? Latest(DateTimeOffset? a, DateTimeOffset? b) => a == null ? b : b == null ? a : a > b ? a : b;

    private static ParameterRevisionDto RevisionDto(ParameterRevision r, ParameterDecision? decision, Guid? pending) =>
        new(r.Id, r.Sequence, r.DefinitionVersion, r.ValueMode, Value(r.ValueJson), r.EffectiveFrom, r.EffectiveTo, r.Reason, r.AuthorId, r.AuthoredAt,
            r.Provenance, r.ContentHash, decision?.Outcome ?? (pending == r.Id ? "IN_REVIEW" : "UNDECIDED"),
            decision == null ? null : new(decision.Id, decision.Outcome, decision.DeciderId, decision.DecidedAt, decision.SelectedFrom, decision.Reason));

    private static async Task<IResult> ChangeList(HttpContext http, PoseidonDbContext db, TimeProvider clock)
    {
        var actor = Actor(http); var ct = http.RequestAborted;
        if (!Can(actor, "config.read")) return await Fail(http, "ParameterRead", 403, "permission_denied");
        var query = http.Request.Query;
        string[] allowed = ["key", "state", "scopeKind", "scopeId", "applicability", "offset"];
        if (query.Any(q => !allowed.Contains(q.Key, StringComparer.Ordinal) || q.Value.Count != 1)) return await Fail(http, "ParameterRead", 400, "invalid_query");
        string? Q(string name) => query.TryGetValue(name, out var v) ? v[0] : null;
        var offset = 0;
        if (Q("offset") is { } rawOffset && (!int.TryParse(rawOffset, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out offset) || offset > 100000) ||
            Q("state") is not (null or "PENDING" or "SCHEDULED" or "PLANNED"))
            return await Fail(http, "ParameterRead", 400, "invalid_query");
        var now = ParameterValuePolicy.Micro(clock.GetUtcNow());
        // Visibility precedes every other filter, as for the single-root read.
        var vessels = actor!.Scope(db.Vessels.AsNoTracking());
        var roots = db.ParameterRoots.AsNoTracking().Where(r => r.ScopeKind != "VESSEL" || vessels.Any(v => v.Id == r.ScopeId));
        if (Q("key") is { } key)
        {
            var definition = ParameterRegistry.Find(key);
            if (definition == null) return await Fail(http, "ParameterRead", 404, "resource_not_found");
            roots = roots.Where(r => r.Key == key);
            if (Q("scopeKind") is { } scopeKind)
            {
                Guid? scopeId = null;
                if (Q("scopeId") is { } rawScope) { if (!Guid.TryParseExact(rawScope, "D", out var parsed)) return await Fail(http, "ParameterRead", 400, "invalid_query"); scopeId = parsed; }
                var selector = Applicability(Q("applicability")) is { } values ? ParameterValuePolicy.Selectors(definition, values) : null;
                if (selector is not { } exact) return await Fail(http, "ParameterRead", 400, "selector_invalid");
                var chain = await Chain(actor, db, scopeKind, scopeId, ct);
                if (chain == null) return await Fail(http, "ParameterRead", 404, "resource_not_found");
                var scope = chain[0].Id!.Value; var hash = exact.Hash;
                roots = roots.Where(r => r.ScopeKind == scopeKind && r.ScopeId == scope && r.SelectorHash == hash);
            }
            else if (Q("scopeId") != null || Q("applicability") != null) return await Fail(http, "ParameterRead", 400, "invalid_query");
        }
        else if (Q("scopeKind") != null || Q("scopeId") != null || Q("applicability") != null) return await Fail(http, "ParameterRead", 400, "invalid_query");
        if (Q("state") == "PENDING") roots = roots.Where(r => r.PendingRevisionId != null);
        if (Q("state") == "SCHEDULED") roots = roots.Where(r => db.ParameterDecisions.Any(d => d.RootId == r.Id && d.Outcome == "APPROVED" && d.SelectedFrom > now));
        // UXF-03 change calendar: every open proposal (it waits for its decision) and every approved change that starts later.
        if (Q("state") == "PLANNED") roots = roots.Where(r => r.PendingRevisionId != null || db.ParameterDecisions.Any(d => d.RootId == r.Id && d.Outcome == "APPROVED" && d.SelectedFrom > now));
        var page = await roots.OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id).Skip(offset).Take(PageSize + 1).ToArrayAsync(ct);
        var shown = page.Take(PageSize).ToArray();
        var ids = shown.Select(r => r.Id).ToArray();
        var pendingIds = shown.Where(r => r.PendingRevisionId != null).Select(r => r.PendingRevisionId!.Value).ToArray();
        var approved = await db.ParameterDecisions.AsNoTracking().Where(d => ids.Contains(d.RootId) && d.Outcome == "APPROVED").ToArrayAsync(ct);
        // Append-only cutover (resolver rule): the latest reached selection is current; later boundaries are scheduled.
        var current = approved.Where(d => d.SelectedFrom <= now).GroupBy(d => d.RootId).ToDictionary(g => g.Key, g => g.OrderByDescending(d => d.SelectedFrom).First());
        var future = approved.Where(d => d.SelectedFrom > now).ToArray();
        var revisionIds = pendingIds.Concat(current.Values.Select(d => d.RevisionId)).Concat(future.Select(d => d.RevisionId)).Distinct().ToArray();
        var revisions = await db.ParameterRevisions.AsNoTracking().Where(r => revisionIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var scopeIds = shown.Select(r => r.ScopeId).Distinct().ToArray();
        var labels = await db.Companies.AsNoTracking().Where(c => scopeIds.Contains(c.Id)).Select(c => new { c.Id, c.Code, c.Name }).ToDictionaryAsync(c => c.Id, c => c.Code + " · " + c.Name, ct);
        foreach (var v in await vessels.Where(v => scopeIds.Contains(v.Id)).Select(v => new { v.Id, v.Code, v.Name }).ToArrayAsync(ct)) labels[v.Id] = v.Code + " · " + v.Name;
        var items = shown.Select(r => new ParameterChangeSummaryDto(r.Id, r.Key, r.ScopeKind, r.ScopeId, labels.GetValueOrDefault(r.ScopeId),
            JsonDocument.Parse(r.SelectorJson).RootElement.Clone(), r.Revision, r.Version,
            r.PendingRevisionId is { } p && revisions.TryGetValue(p, out var pending) ? RevisionDto(pending, null, p) : null,
            current.TryGetValue(r.Id, out var selected) && revisions.TryGetValue(selected.RevisionId, out var active) ? RevisionDto(active, selected, null) : null,
            [.. future.Where(d => d.RootId == r.Id && revisions.ContainsKey(d.RevisionId)).OrderBy(d => d.SelectedFrom).Select(d => RevisionDto(revisions[d.RevisionId], d, null))])).ToArray();
        await http.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(http, "ParameterRead", "Success");
        return Results.Ok(new ParameterChangePageDto(items, offset, PageSize, page.Length > PageSize, now));
    }
}
