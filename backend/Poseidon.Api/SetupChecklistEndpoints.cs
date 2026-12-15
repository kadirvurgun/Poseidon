using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SET-01 "İlk kurulum": read-only checklist of the master data a tenant still lacks, in the setup order of
// docs/analysis/product-ux-gap-20261211.md §1.5/§2.1. Every step reuses the read gate of the step's own list endpoint and counts
// through the tenant query filters (never IgnoreQueryFilters). A step the caller cannot read is NOT_READABLE with a null count.
public sealed record SetupChecklistStepDto(string Key, string State, int? Count);
public sealed record SetupChecklistDto(string ContractVersion, DateTimeOffset AsOf, SetupChecklistStepDto[] Steps);

public static class SetupChecklistEndpoints
{
    private const string ReadAction = "SetupChecklistRead";

    public static void MapSetupChecklist(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/v1/setup-checklist", Get).RequireAuthorization("DirectoryRead").WithName("GetSetupChecklist")
            .WithDescription("First-time setup checklist (tenant-wide directory readers and managers): the 15 master-data steps in setup order with " +
                "COMPLETE (count > 0), MISSING (count 0) or NOT_READABLE (the caller lacks the read right of the step's own list, or the source " +
                "cannot be counted; count null). No query keys are accepted (⇒ 400).")
            .Produces<SetupChecklistDto>().Produces(400).Produces(401).Produces(403).Produces(503);

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;

    // Same visibility as GET /api/v1/company-registry and /api/v1/companies: tenant-wide readers and managers only.
    internal static bool Visible(TrustedActor actor) => actor.TenantWideRead || actor.TenantWideManage;

    private static IResult Problem(HttpContext http, int status, string code) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = new Dictionary<string, string[]>(), ["correlationId"] = http.TraceIdentifier });

    private static async Task<IResult> Get(HttpContext http, PoseidonDbContext db, SecurityAudit audit, TimeProvider clock)
    {
        if (http.Request.Query.Count != 0) { await audit.WriteAsync(http, ReadAction, "Invalid"); return Results.BadRequest(new { code = "invalid_filter" }); }
        var actor = Actor(http);
        if (!Visible(actor) || db.TenantId != actor.TenantId) { await audit.WriteAsync(http, ReadAction, "Denied"); return Problem(http, 403, "permission_denied"); }
        var ct = http.RequestAborted;
        var steps = new List<SetupChecklistStepDto>(SetupChecklistPolicy.Keys.Length);
        foreach (var key in SetupChecklistPolicy.Keys)
        {
            var (readable, count) = await Count(key, actor, db, ct);
            var state = SetupChecklistPolicy.Resolve(readable, count);
            steps.Add(new(key, state.State, state.Count));
        }
        await audit.WriteAsync(http, ReadAction, "Success");
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new SetupChecklistDto(SetupChecklistPolicy.ContractVersion, clock.GetUtcNow(), [.. steps]));
    }

    private static async Task<(bool Readable, int? Count)> Count(string key, TrustedActor actor, PoseidonDbContext db, CancellationToken ct)
    {
        switch (key)
        {
            // CompanyRegistryEndpoints.Visible. Required legal fields: CK_Company_LegalEntityActive guarantees legal name, country, time
            // zone, locale and effective start on every non-draft company, so an Active legal entity is a company with them complete.
            case SetupChecklistPolicy.Company:
                return (true, await db.Companies.AsNoTracking().CountAsync(c => c.LegalEntityStatus == "Active", ct));
            // FleetClassificationEndpoints / PartCatalogEndpoints: every directory reader; Active rows only.
            case SetupChecklistPolicy.FleetGroups:
                return (true, await db.FleetGroups.AsNoTracking().CountAsync(g => g.Status == VesselRegistryPolicy.Active, ct));
            case SetupChecklistPolicy.VesselTypes:
                return (true, await db.VesselTypes.AsNoTracking().CountAsync(t => t.Status == VesselRegistryPolicy.Active, ct));
            case SetupChecklistPolicy.PartCatalog:
                return (true, await db.PartCatalogItems.AsNoTracking().CountAsync(p => p.Status == PartCatalogPolicy.Active, ct));
            // VesselRegistryEndpoints: the actor's vessel scope (includes the ship/tug mode), Active vessels only.
            case SetupChecklistPolicy.Vessels:
                return (true, await actor.Scope(db.Vessels.AsNoTracking()).CountAsync(v => v.Status == VesselRegistryPolicy.Active, ct));
            // HrEndpoints.ListPositionDefinitions gate (hr.position.read); Active definitions only.
            case SetupChecklistPolicy.Positions:
                if (!HrEndpoints.Allowed(actor, "hr.position.read")) return (false, null);
                return (true, await db.HrPositionDefinitions.AsNoTracking().CountAsync(p => p.State == HrPositionCatalogPolicy.Active, ct));
            // TrainingTypeEndpoints.List: every directory reader; Active types only.
            case SetupChecklistPolicy.TrainingTypes:
                return (true, await db.TrainingTypes.AsNoTracking().CountAsync(t => t.Status == TrainingTypePolicy.Active, ct));
            // HrEndpoints.ListPeople gate (hr.person.read); every person master record (Draft or Verified).
            case SetupChecklistPolicy.Crew:
                if (!HrEndpoints.Allowed(actor, "hr.person.read")) return (false, null);
                return (true, await db.Persons.AsNoTracking().CountAsync(ct));
            // EquipmentTypeEndpoints.List: every directory reader; Active types only.
            case SetupChecklistPolicy.EquipmentTypes:
                return (true, await db.EquipmentTypes.AsNoTracking().CountAsync(t => t.Status == EquipmentTypePolicy.Active, ct));
            // TechnicalEndpoints equipment snapshot gate (equipment.read) over the vessels in scope; Draft and Active (not Inactive).
            case SetupChecklistPolicy.Equipment:
                if (!TechnicalEndpoints.Read(actor, "equipment")) return (false, null);
                var vessels = actor.Scope(db.Vessels.AsNoTracking()).Select(v => v.Id);
                return (true, await db.Assets.AsNoTracking().CountAsync(a => vessels.Contains(a.VesselId) && a.Status != EquipmentLifecyclePolicy.Inactive, ct));
            // CompanyRuleEndpoints.List gate (config.read): entries of the one APPROVED version of the list; none ⇒ 0.
            case SetupChecklistPolicy.Ports: return await RuleList(CompanyRulePolicy.Ports, actor, db, ct);
            case SetupChecklistPolicy.Suppliers: return await RuleList(CompanyRulePolicy.Suppliers, actor, db, ct);
            case SetupChecklistPolicy.PtwWorkTypes: return await RuleList(CompanyRulePolicy.PtwWorkTypes, actor, db, ct);
            case SetupChecklistPolicy.RequiredCertificates: return await RuleList(CompanyRulePolicy.Certificates, actor, db, ct);
            // MembershipEndpoints.List gate (membership.read or membership.manage, tenant-wide); Active memberships of the tenant.
            case SetupChecklistPolicy.Users:
                if (!MembershipEndpoints.CanReadMemberships(actor)) return (false, null);
                var active = MembershipLifecyclePolicy.Wire(MembershipStatus.Active);
                return (true, await db.AccountMemberships.AsNoTracking().CountAsync(m => m.Status == active, ct));
            default:
                return (false, null);
        }
    }

    private static async Task<(bool Readable, int? Count)> RuleList(string kind, TrustedActor actor, PoseidonDbContext db, CancellationToken ct)
    {
        if (!ParameterEndpoints.Can(actor, CompanyRulePolicy.ReadPermission)) return (false, null);
        if (await CompanyRuleEndpoints.Current(db, kind, ct) is not { } approved) return (true, 0);
        // An approved version whose stored content cannot be read is uncountable: NOT_READABLE, never MISSING.
        try { return (true, CompanyRuleEndpoints.Content(approved).Items.Length); }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or NotSupportedException) { return (true, null); }
    }
}
