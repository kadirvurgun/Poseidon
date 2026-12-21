using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record WorkspaceLensItem(string Key, string Href, string Group);
public sealed record WorkspaceLens(Guid Reference, string Tr, string En, WorkspaceLensItem[] Items);
public sealed record WorkspaceLenses(Guid TenantId, Guid ActorId, Guid? VesselId, string Mode,
    string State, string? Version, WorkspaceLens[] Lenses, bool CanSearch);

// NAVIGATION-ROLE-LENS-01: a presentation intersection, never an authorization input.
public static class WorkspaceLensPolicy
{
    public static WorkspaceLensItem[] Available(TrustedActor actor, Guid? vessel, VesselKind? kind)
    {
        var items = WorkspaceEndpoints.Destinations(actor)
            .Where(x => x.Key is not ("fuel-bunker-log" or "port-activity-sof" or "operational-downtime" or "reliability-analytics") || kind != VesselKind.Tug)
            .Where(x => x.Key is not ("noon-report" or "deck-daily-log" or "engine-daily-log") || kind != VesselKind.Tug || actor.Permissions.Contains("mode.cross"))
            .Where(x => !(x.Key.StartsWith("tug-", StringComparison.Ordinal) || x.Key.StartsWith("towage-", StringComparison.Ordinal)) || kind != VesselKind.Ship)
            // SCREENS-READONLY-A: a ship or tug screen refuses a vessel of the other kind, so it is not offered for one.
            .Where(x => kind == null || CommandDashboards.Find(x.Key)?.Mode is not { } mode || mode == (kind == VesselKind.Tug ? CommandDashboards.TugMode : CommandDashboards.ShipMode))
            .Where(x => x.Key != "tug-job-intake" || actor.HasWriteAttribution && actor.Permissions.Contains("tug.write") &&
                (actor.TenantWideManage || vessel != null && actor.VesselGrants.Any(g => g.VesselId == vessel && g.CanEdit)))
            .Select(x => new WorkspaceLensItem(x.Key,
                (x.Key.StartsWith("tug-", StringComparison.Ordinal) || x.Key.StartsWith("towage-", StringComparison.Ordinal) || x.Key == "drydock-planning" || x.Key == "ptw-center" || CommandDashboards.VesselHref(x.Key) || RegulatoryScreens.Find(x.Key) != null) && vessel != null ? x.Href + "?vessel=" + vessel :
                x.Key is "safety-inbox" or "safety-workspace" or "safety-command" or "dpa-bridge" or "masters-command" or "management-of-change" or "emergency-readiness" or "safety-barrier-health" or "safety-intelligence" or "recommendation-inbox" or "future-regulation-sandbox" or "competency-management" or "crew-competence" or "qr-asset-scan" or "watchkeeping" or "emergency-role-readiness" or "crew-eligibility" or "crew-rotation-planner" or "ocimf-crew-matrix" or "fatigue-intelligence" or "audit-ready" or "voice-event-draft" or "document-compare" or "operational-downtime" or "risk-assessment" or "pms-command-center" or "technical-workspace" or "asset-reliability" or "job-pool" or "maintenance-history" or "running-hours-meter" or "condition-monitoring" or "reliability-analytics" or "spare-parts-catalog" or "inventory-stock" or "supplier-order-tracking" or "departure-signoff" or "regulatory-review" or "service-engineer-report" or "work-order-center" or "defects" or "today" or "noon-report" or "deck-daily-log" or "engine-daily-log" or "fuel-bunker-log" or "port-activity-sof" or "certificate-command-center" or "renewal-workflow" or "pre-survey-checklist" && vessel != null ? x.Href + "/" + vessel : x.Href,
                RegulatoryScreens.Find(x.Key) != null || x.Key is "sources" or "competency-pool" or "competency-management" or "crew-competence" or "crew-eligibility" or "ocimf-crew-matrix" or "fatigue-intelligence" or "requirements" or "audit" or "audit-ready" or "data-trust-center" or "industry-assurance" or "certificate-command-center" or "renewal-workflow" or "risk-template-library" or "high-risk-work" or "ptw-center" or "pre-survey-checklist" or "survey-planner" or "regulatory-review" or "analytics-reports" or "metric-catalog" or "management-review" or "management-governance" or "connector-catalog" or "integration-mapping" or "recommendation-inbox" or "recognition-review" or "reward-and-incentive" or "future-regulation-sandbox" or "workflow-engine" or "auditor-dashboard" or "management-of-change" or "safety-barrier-health" or "safety-intelligence" or "safety-performance" or "fleet-control-tower" or "fleet-risk-clusters" or "fleet-learning" ? "review" : "daily")).ToList();
        if (!actor.CanRead || vessel == null) return items.ToArray();
        if (actor.Permissions.Contains("crew.read")) items.Add(new("crew", $"/app/crew-roster/{vessel}", "daily"));
        // S7 WP-A screens: server menu authorization mirrors each endpoint's read permission.
        if (actor.Permissions.Contains("crew.read") && actor.Permissions.Contains("crew.certificate.read") && actor.Permissions.Contains("crew.identity.read"))
            items.Add(new("crew-certificates", $"/app/crew-certificates/{vessel}", "review"));
        if (actor.Permissions.Contains("crew.read") && actor.Permissions.Contains("crew.competence.read"))
            items.Add(new("training-position-matrix", $"/app/training-position-matrix/{vessel}", "review"));
        if (actor.Permissions.Contains("crew.read") && actor.Permissions.Contains("crew.safe_manning.read"))
            items.Add(new("safe-manning", $"/app/safe-manning/{vessel}", "review"));
        if (actor.Permissions.Contains("equipment.read")) items.Add(new("equipment", $"/app/equipment-hierarchy/{vessel}", "daily"));
        // The plans workspace loads equipment alongside plans, so both endpoints must be allowed.
        if (actor.Permissions.Contains("equipment.read") && actor.Permissions.Contains("maintenance.read"))
            items.Add(new("maintenance", $"/app/maintenance-plan/{vessel}", "daily"));
        if (actor.Permissions.Contains("import.read")) items.Add(new("import", $"/app/excel-migration/{vessel}", "review"));
        // S11 WP-A DEV-070: same server predicate as /api/v1/vessels/{vessel}/reconciliation-reports.
        if (ImportReconciliationEndpoints.CanRead(actor)) items.Add(new("data-reconciliation", $"/app/data-reconciliation/{vessel}", "review"));
        return items.ToArray();
    }

    public static WorkspaceLenses Describe(TrustedActor actor, Guid? vessel, VesselKind? kind, IConfiguration config)
    {
        var mode = kind?.ToString() ?? "Fleet";
        WorkspaceLenses Empty(string state) => new(actor.TenantId, actor.Id, vessel, mode, state, null, [], actor.CanSearch);
        if (!actor.CanRead) return Empty("Unavailable");
        var roles = WorkspaceRoleContext.Describe(actor.TenantId, actor.RoleContext, config);
        if (roles.State != "Configured") return Empty(roles.State);
        var catalog = config.GetSection("WorkspaceNavigation");
        var version = catalog["Version"];
        if (string.IsNullOrWhiteSpace(version) || version.Length > 64 || version.Trim() != version || version.Any(char.IsControl))
            return Empty("Unavailable");
        var rows = catalog.GetSection("Mappings").GetChildren().Take(4097).ToArray();
        if (rows.Length > 4096) return Empty("Unavailable");
        var mappings = new Dictionary<Guid, (string[] Keys, string[] Modes)>();
        string[] known = [.. CommandDashboards.Screens.Select(s => s.Id), .. RegulatoryScreens.Screens.Select(s => s.Id), "system-lookups", "system-branding", "report-builder", "permission-matrix", "safety-inbox", "safety-workspace", "safety-command", "dpa-bridge", "masters-command", "management-of-change", "ptw-center", "management-review", "management-governance", "connector-catalog", "integration-mapping", "recommendation-inbox", "recognition-review", "reward-and-incentive", "future-regulation-sandbox", "workflow-engine", "emergency-readiness", "safety-barrier-health", "safety-intelligence", "safety-performance", "fleet-control-tower", "fleet-risk-clusters", "fleet-learning", "my-safety-impact", "technical-workspace", "asset-reliability", "job-pool", "maintenance-history", "running-hours-meter", "condition-monitoring", "reliability-analytics", "spare-parts-catalog", "inventory-stock", "supplier-order-tracking", "supplier-master", "stock-ledger", "stock-locations", "purchase-requisitions", "purchase-rfqs", "purchase-orders", "purchase-approval-limits", "finance-budgets", "finance-invoices", "supplier-portal-links", "finance-settings", "payroll", "payroll-expenses", "payroll-allotments", "wage-scales", "people-workspace", "position-definitions", "training-plan", "crew-qualification-review", "crew-hr-dashboard", "crew-assignments", "competency-pool", "competency-management", "watchkeeping", "emergency-role-readiness", "crew-eligibility", "crew-rotation-planner", "ocimf-crew-matrix", "fatigue-intelligence", "executive-dashboard", "analytics-reports", "metric-catalog", "tenant-configuration", "data-trust-center", "industry-assurance", "voice-event-draft", "document-compare", "operational-downtime", "risk-assessment", "pms-command-center", "departure-signoff", "regulatory-review", "service-engineer-report", "risk-template-library", "high-risk-work", "safety-events", "towage-plan", "towage-risk-briefing", "towage-execution", "tug-daily-log", "tug-operation-history", "tug-operations-offline", "tug-demo-journey", "drydock-planning", "work-order-center", "critical-spares", "defects", "today", "fleet", "companies", "crew", "crew-certificates", "crew-competence", "training-position-matrix", "confidential-reporting", "qr-asset-scan", "safe-manning", "equipment", "maintenance", "import", "data-reconciliation", "audit", "audit-ready", "sources", "requirements", "tug-command", "tug-job-board", "tug-job-intake", "tug-assignment", "tug-readiness", "tug-equipment-readiness", "tug-crew-readiness", "noon-report", "deck-daily-log", "engine-daily-log", "certificate-command-center", "renewal-workflow", "pre-survey-checklist", "survey-planner", "fuel-bunker-log", "port-activity-sof"];
        foreach (var row in rows) {
            if (!Guid.TryParse(row["TenantId"], out var tenant) || tenant != actor.TenantId) continue;
            var keys = row.GetSection("Keys").GetChildren().Select(x => x.Value ?? "").ToArray();
            var modes = row.GetSection("Modes").GetChildren().Select(x => x.Value ?? "").ToArray();
            if (!Guid.TryParse(row["Reference"], out var reference) || reference == Guid.Empty ||
                keys.Length < 1 || keys.Length > known.Length || keys.Distinct().Count() != keys.Length || keys.Any(x => !known.Contains(x)) ||
                modes.Length is < 1 or > 3 || modes.Distinct().Count() != modes.Length || modes.Any(x => x is not ("Fleet" or "Ship" or "Tug")) ||
                !mappings.TryAdd(reference, (keys, modes))) return Empty("Unavailable");
        }
        if (roles.Roles.Any(r => !mappings.ContainsKey(r.Reference))) return Empty("Unavailable");
        var available = Available(actor, vessel, kind);
        var lenses = roles.Roles.Where(r => mappings[r.Reference].Modes.Contains(mode)).Select(r =>
            new WorkspaceLens(r.Reference, r.Tr, r.En, available.Where(i => mappings[r.Reference].Keys.Contains(i.Key)).ToArray())).ToArray();
        return new(actor.TenantId, actor.Id, vessel, mode, "Configured", version, lenses, actor.CanSearch);
    }
}

public static class WorkspaceLensEndpoints
{
    public static void MapWorkspaceLenses(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/workspace/lenses", (HttpContext h, ActorResolver a, PoseidonDbContext db, SecurityAudit audit, IConfiguration c) => Read(null, h, a, db, audit, c))
            .RequireAuthorization("DirectoryRead").WithName("WorkspaceLenses").Produces<WorkspaceLenses>()
            .Produces(400).Produces(401).Produces(403).Produces(503);
        app.MapGet("/api/v1/workspace/lenses/{vessel:guid}", (Guid vessel, HttpContext h, ActorResolver a, PoseidonDbContext db, SecurityAudit audit, IConfiguration c) => Read(vessel, h, a, db, audit, c))
            .RequireAuthorization("DirectoryRead").WithName("VesselWorkspaceLenses").Produces<WorkspaceLenses>()
            .Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
    }
    private static async Task<IResult> Read(Guid? vessel, HttpContext h, ActorResolver actors, PoseidonDbContext db, SecurityAudit audit, IConfiguration config)
    {
        h.Response.Headers.CacheControl = "no-store"; h.Response.Headers.Pragma = "no-cache";
        if (h.Request.Query.Count != 0) {
            await audit.WriteAsync(h, "WorkspaceRead", "Invalid");
            return Results.BadRequest(new { code = "invalid_request" });
        }
        var actor = actors.Resolve(h.User)!;
        VesselKind? kind = null;
        if (vessel != null) {
            kind = await actor.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == vessel)
                .Select(v => (VesselKind?)v.Kind).SingleOrDefaultAsync(h.RequestAborted);
            if (kind == null) {
                // DEV-022: same 404 for foreign, ungranted and missing vessels; the probe stays attributable.
                await audit.WriteAsync(h, "WorkspaceRead", "NotFound", resourceId: vessel);
                return Results.NotFound(new { code = "resource_not_found" });
            }
        }
        var value = WorkspaceLensPolicy.Describe(actor, vessel, kind, config);
        await audit.WriteAsync(h, "WorkspaceRead", "Success", resourceId: vessel);
        return Results.Ok(value);
    }
}
