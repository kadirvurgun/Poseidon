using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-D, tenancy mode (user decision 09.12.2026 "SaaS bir yerde, on-prem bir yerde"; IDN-11). One installation row
// (identity.PlatformSettings) owned by the platform operator tenant: MultiTenant (SaaS) or SingleTenant (on-prem). Until the first save
// the mode comes from configuration (Platform:TenancyMode, Platform:DefaultTenantCode) and any platform.tenant.manage holder may save it,
// which makes that holder's tenant the operator tenant; afterwards only actors of the operator tenant administer the platform.
// SingleTenant refuses a second tenant and hides tenant administration (except for a manager who must be able to switch back). Tenant
// isolation stays server-enforced in both modes. Cross-tenant reads here are fixed platform reads (tenant list, counts, the one setting
// row) that take no tenant selector from the request; a tenant write uses a context bound to that server-located tenant.
public sealed record PlatformSettingsDto(string TenancyMode, Guid? DefaultTenantId, string? DefaultTenantCode, string Source, bool OperatorTenant,
    bool CanManage, int TenantCount, uint? Version);
public sealed record PlatformTenantDto(Guid Id, string Code, string Name, int MemberCount, bool Default, bool Own, uint Version);
public sealed record PlatformTenantListDto(PlatformTenantDto[] Items, string TenancyMode, bool CanCreate, bool CanManage);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlatformSettingsCommand(long? ExpectedVersion, string? TenancyMode, Guid? DefaultTenantId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlatformTenantCreateCommand(string? Code, string? Name);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PlatformTenantUpdateCommand(long? ExpectedVersion, string? Name);

internal sealed record PlatformState(string Mode, Guid? DefaultTenantId, Guid? OwnerTenantId, bool Stored, uint? Version)
{
    // Platform actions belong to the operator tenant once the row exists.
    public bool Admits(TrustedActor actor) => !Stored || OwnerTenantId == actor.TenantId;
}

public static class PlatformTenancyEndpoints
{
    private const string Audit = "TenantAdministration";

    internal static bool CanReadPlatform(TrustedActor a) => IdentityCommands.Reads(a, "platform.tenant.read", "platform.tenant.manage");
    internal static bool CanManagePlatform(TrustedActor a) => IdentityCommands.Manages(a, "platform.tenant.manage");

    internal static async Task<PlatformState> ReadAsync(PoseidonDbContext db, IConfiguration configuration, CancellationToken ct)
    {
        var row = await db.PlatformSettings.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(ct);
        if (row != null) return new(row.TenancyMode, row.DefaultTenantId, row.TenantId, true, row.Version);
        var configured = configuration["Platform:TenancyMode"];
        var mode = TenancyPolicy.ValidMode(configured) ? configured! : TenancyPolicy.MultiTenant;
        var code = configuration["Platform:DefaultTenantCode"];
        Guid? tenant = string.IsNullOrWhiteSpace(code) ? null
            : await db.Tenants.IgnoreQueryFilters().AsNoTracking().Where(t => t.Code == code).Select(t => (Guid?)t.Id).SingleOrDefaultAsync(ct);
        return new(mode, tenant, null, false, null);
    }

    // Menu: the same read predicate plus the mode rule (TenancyPolicy.ShowsPlatformAdministration); actors outside the operator tenant never see it.
    internal static async Task<bool> ShowsPlatformAdministrationAsync(HttpContext h, TrustedActor actor)
    {
        if (!CanReadPlatform(actor)) return false;
        var state = await ReadAsync(h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestServices.GetRequiredService<IConfiguration>(), h.RequestAborted);
        return state.Admits(actor) && TenancyPolicy.ShowsPlatformAdministration(true, CanManagePlatform(actor), state.Mode);
    }

    public static void MapPlatformTenancy(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/platform/settings", ReadSettings).RequireAuthorization("DirectoryRead").WithName("GetPlatformSettings")
            .WithSummary("Installation tenancy mode (MultiTenant = SaaS, SingleTenant = on-prem) and default tenant. platform.tenant.read, operator tenant only once saved.")
            .Produces<PlatformSettingsDto>().Produces(401).ProducesProblem(403).Produces(503);
        IdentityCommands.RouteCommand(app.MapPut("/api/v1/platform/settings", (Delegate)(SaveSettings)), "PlatformSettingsSave",
            "Saves the tenancy mode and default tenant (platform.tenant.manage, operator tenant; the first save makes the caller's tenant the operator tenant). SingleTenant needs exactly one tenant, the default one (409 tenancy_multiple_tenants). expectedVersion once saved.");
        app.MapGet("/api/v1/platform/tenants", ListTenants).RequireAuthorization("DirectoryRead").WithName("ListPlatformTenants")
            .WithSummary("Tenants of the installation with their active member count (platform.tenant.read, operator tenant).")
            .Produces<PlatformTenantListDto>().Produces(401).ProducesProblem(403).Produces(503);
        IdentityCommands.RouteCommand(app.MapPost("/api/v1/platform/tenants", CreateTenant), "PlatformTenantCreate",
            "Creates a tenant {code, name} (platform.tenant.manage, operator tenant). SingleTenant mode: 409 single_tenant_mode. code ^[A-Z][A-Z0-9_-]{1,39}$ unique (409 duplicate_code). No account, credential or administrator is created.");
        IdentityCommands.RouteCommand(app.MapPut("/api/v1/platform/tenants/{id:guid}", UpdateTenant), "PlatformTenantUpdate",
            "Renames a tenant (platform.tenant.manage, operator tenant; expectedVersion). The code is immutable.");
    }

    private static async Task<int> TenantCount(PoseidonDbContext db, CancellationToken ct) => await db.Tenants.IgnoreQueryFilters().CountAsync(ct);

    private static async Task<PlatformSettingsDto> SettingsView(PoseidonDbContext db, IConfiguration configuration, TrustedActor actor, CancellationToken ct)
    {
        var state = await ReadAsync(db, configuration, ct);
        var code = state.DefaultTenantId is { } id ? await db.Tenants.IgnoreQueryFilters().AsNoTracking().Where(t => t.Id == id).Select(t => t.Code).SingleOrDefaultAsync(ct) : null;
        return new(state.Mode, state.DefaultTenantId, code, state.Stored ? "stored" : "configured", state.OwnerTenantId == actor.TenantId,
            CanManagePlatform(actor) && state.Admits(actor), await TenantCount(db, ct), state.Version);
    }

    private static async Task<IResult> ReadSettings(HttpContext h, PoseidonDbContext db, IConfiguration configuration, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadPlatform(actor) || !(await ReadAsync(db, configuration, h.RequestAborted)).Admits(actor))
        { await audit.WriteAsync(h, Audit, "permission_denied"); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var view = await SettingsView(db, configuration, actor, h.RequestAborted);
        await audit.WriteAsync(h, Audit, "Success");
        return Results.Ok(view);
    }

    private static Task<IResult> SaveSettings(HttpContext h)
    {
        var configuration = h.RequestServices.GetRequiredService<IConfiguration>();
        return IdentityCommands.RunAsync<PlatformSettingsCommand>(h, Audit, "PlatformSettingSave", CanManagePlatform, null, null, async (ctx, c) =>
        {
            var state = await ReadAsync(ctx.Db, configuration, ctx.Ct);
            if (!state.Admits(ctx.Actor)) return IdentityCommands.Outcome.Refuse(403, "permission_denied");
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!TenancyPolicy.ValidMode(c.TenancyMode)) errors["tenancyMode"] = ["invalid"];
            if (c.DefaultTenantId is not { } defaultTenant || !await ctx.Db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == defaultTenant, ctx.Ct))
                errors["defaultTenantId"] = ["unavailable"];
            if (state.Stored && c.ExpectedVersion == null) errors["expectedVersion"] = ["required"];
            if (errors.Count > 0) return IdentityCommands.Outcome.Invalid(errors);
            var count = await TenantCount(ctx.Db, ctx.Ct);
            if (TenancyPolicy.SwitchRefusal(c.TenancyMode!, count, count == 1) is { } refusal) return IdentityCommands.Outcome.Refuse(409, refusal);
            // Visible through the tenant filter only when owned by the caller's tenant (checked above).
            var row = await ctx.Db.PlatformSettings.SingleOrDefaultAsync(ctx.Ct);
            if (row == null)
            {
                row = new PlatformSetting { TenantId = ctx.Actor.TenantId, TenancyMode = c.TenancyMode!, DefaultTenantId = c.DefaultTenantId!.Value,
                    UpdatedBy = ctx.Actor.Id.ToString("D"), UpdatedAt = ctx.Now };
                ctx.Db.PlatformSettings.Add(row);
            }
            else
            {
                if (!IdentityCommands.Expect(ctx.Db, row, c.ExpectedVersion)) return IdentityCommands.Outcome.Refuse(409, "version_conflict");
                row.TenancyMode = c.TenancyMode!; row.DefaultTenantId = c.DefaultTenantId!.Value; row.UpdatedBy = ctx.Actor.Id.ToString("D"); row.UpdatedAt = ctx.Now;
            }
            return IdentityCommands.Outcome.Done(ctx.Actor.TenantId);
        }, async (ctx, _) => await SettingsView(ctx.Db, configuration, ctx.Actor, ctx.Ct));
    }

    private static async Task<PlatformTenantListDto> TenantList(PoseidonDbContext db, IConfiguration configuration, TrustedActor actor, CancellationToken ct)
    {
        var state = await ReadAsync(db, configuration, ct);
        var tenants = await db.Tenants.IgnoreQueryFilters().AsNoTracking().OrderBy(t => t.Code).Take(1000).ToArrayAsync(ct);
        var counts = await db.AccountMemberships.IgnoreQueryFilters().AsNoTracking().Where(m => m.Status == "Active")
            .GroupBy(m => m.TenantId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, ct);
        var manage = CanManagePlatform(actor) && state.Admits(actor);
        return new([.. tenants.Select(t => new PlatformTenantDto(t.Id, t.Code, t.Name, counts.GetValueOrDefault(t.Id), t.Id == state.DefaultTenantId, t.Id == actor.TenantId, t.Version))],
            state.Mode, manage && TenancyPolicy.CreateRefusal(state.Mode) == null, manage);
    }

    private static async Task<IResult> ListTenants(HttpContext h, PoseidonDbContext db, IConfiguration configuration, SecurityAudit audit)
    {
        var actor = IdentityCommands.Actor(h)!;
        if (!CanReadPlatform(actor) || !(await ReadAsync(db, configuration, h.RequestAborted)).Admits(actor))
        { await audit.WriteAsync(h, Audit, "permission_denied"); return IdentityCommands.Problem(h, 403, "permission_denied"); }
        var view = await TenantList(db, configuration, actor, h.RequestAborted);
        await audit.WriteAsync(h, Audit, "Success");
        return Results.Ok(view);
    }

    // A context bound to one server-located tenant (never a request-supplied tenant selector), with the caller's audited identity.
    private static PoseidonDbContext TenantContext(HttpContext h, TrustedActor actor, Guid tenant)
    {
        var configuration = h.RequestServices.GetRequiredService<IConfiguration>();
        var connection = OperatorSecretReferences.Database(configuration, h.RequestServices.GetRequiredService<IHostEnvironment>());
        if (string.IsNullOrWhiteSpace(connection)) throw new AuditUnavailableException();
        return new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant,
            new ActorContext(actor.Id.ToString(), "User", h.TraceIdentifier, actor.AuditCapabilities, "WebCommand", actor.RoleContext, S1SecurityContract.Command(h)),
            timeProvider: h.RequestServices.GetRequiredService<TimeProvider>());
    }

    private static async Task<IResult?> Replay(HttpContext h, PoseidonDbContext db, TrustedActor actor, string key, string action, string fingerprint, IConfiguration configuration)
    {
        var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, h.RequestAborted);
        if (receipt == null) return null;
        if (receipt.Action != action || receipt.Fingerprint != fingerprint) return await IdentityCommands.Fail(h, Audit, 409, "idempotency_key_reused");
        h.Response.Headers["Idempotency-Replayed"] = "true";
        return Results.Ok(await TenantList(db, configuration, actor, h.RequestAborted));
    }

    // The receipt only makes a later replay of this key cheap; the tenant row (unique code) is the durable dedup record.
    private static async Task AddReceipt(HttpContext h, PoseidonDbContext db, TrustedActor actor, string key, string action, string fingerprint, Guid resource)
    {
        db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = action, Fingerprint = fingerprint,
            ResourceId = resource, CommittedAt = h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow() });
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (Exception error) when (error is DbUpdateConcurrencyException || PostgresFailure.IsDatabase(error)) { db.ChangeTracker.Clear(); }
    }

    private static async Task<IResult> CreateTenant(HttpContext h, PoseidonDbContext db, IConfiguration configuration)
    {
        var (prelude, failure) = await IdentityCommands.BeginAsync<PlatformTenantCreateCommand>(h, Audit, CanManagePlatform, null);
        if (prelude == null) return failure!;
        var (actor, key, c) = (prelude.Actor, prelude.Key, prelude.Command);
        const string action = "PlatformTenantCreate";
        var fingerprint = IdentityCommands.Fingerprint(action, null, null, c);
        try
        {
            if (await Replay(h, db, actor, key, action, fingerprint, configuration) is { } replayed) return replayed;
            var state = await ReadAsync(db, configuration, h.RequestAborted);
            if (!state.Admits(actor)) return await IdentityCommands.Fail(h, Audit, 403, "permission_denied");
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!TenancyPolicy.ValidTenantCode(c.Code)) errors["code"] = ["invalid"];
            if (!TenancyPolicy.ValidTenantName(c.Name)) errors["name"] = ["invalid"];
            if (errors.Count > 0) return await IdentityCommands.Fail(h, Audit, 400, "validation_failed", null, errors);
            if (TenancyPolicy.CreateRefusal(state.Mode) is { } refusal) return await IdentityCommands.Fail(h, Audit, 409, refusal);
            if (await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Code == c.Code, h.RequestAborted)) return await IdentityCommands.Fail(h, Audit, 409, "duplicate_code");
            if (IdentityCommands.Actor(h) is not { } live || live.Id != actor.Id || !CanManagePlatform(live)) return await IdentityCommands.Fail(h, Audit, 403, "permission_denied");
            var id = Guid.NewGuid();
            await using (var tenantDb = TenantContext(h, actor, id))
            {
                tenantDb.Tenants.Add(new Tenant { Id = id, Code = c.Code!, Name = c.Name! });
                await tenantDb.SaveChangesAsync(h.RequestAborted);
            }
            await AddReceipt(h, db, actor, key, action, fingerprint, id);
            return Results.Ok(await TenantList(db, configuration, actor, h.RequestAborted));
        }
        catch (Exception error) when (PostgresFailure.IsDatabase(error))
        {
            return PostgresFailure.IsConflict(error) ? await IdentityCommands.Fail(h, Audit, 409, "duplicate_code")
                : await IdentityCommands.Fail(h, Audit, 503, "service_unavailable");
        }
    }

    private static async Task<IResult> UpdateTenant(Guid id, HttpContext h, PoseidonDbContext db, IConfiguration configuration)
    {
        var (prelude, failure) = await IdentityCommands.BeginAsync<PlatformTenantUpdateCommand>(h, Audit, CanManagePlatform, id);
        if (prelude == null) return failure!;
        var (actor, key, c) = (prelude.Actor, prelude.Key, prelude.Command);
        const string action = "PlatformTenantUpdate";
        var fingerprint = IdentityCommands.Fingerprint(action, id, null, c);
        try
        {
            if (await Replay(h, db, actor, key, action, fingerprint, configuration) is { } replayed) return replayed;
            if (!(await ReadAsync(db, configuration, h.RequestAborted)).Admits(actor)) return await IdentityCommands.Fail(h, Audit, 403, "permission_denied", id);
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
            if (!TenancyPolicy.ValidTenantName(c.Name)) errors["name"] = ["invalid"];
            if (c.ExpectedVersion == null) errors["expectedVersion"] = ["required"];
            if (errors.Count > 0) return await IdentityCommands.Fail(h, Audit, 400, "validation_failed", id, errors);
            if (!await db.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == id, h.RequestAborted)) return await IdentityCommands.Fail(h, Audit, 404, "resource_not_found", id);
            await using (var tenantDb = TenantContext(h, actor, id))
            {
                var tenant = await tenantDb.Tenants.SingleAsync(t => t.Id == id, h.RequestAborted);
                if (!IdentityCommands.Expect(tenantDb, tenant, c.ExpectedVersion)) return await IdentityCommands.Fail(h, Audit, 409, "version_conflict", id);
                tenant.Name = c.Name!;
                await tenantDb.SaveChangesAsync(h.RequestAborted);
            }
            await AddReceipt(h, db, actor, key, action, fingerprint, id);
            return Results.Ok(await TenantList(db, configuration, actor, h.RequestAborted));
        }
        catch (DbUpdateConcurrencyException) { return await IdentityCommands.Fail(h, Audit, 409, "version_conflict", id); }
        catch (Exception error) when (PostgresFailure.IsDatabase(error)) { return await IdentityCommands.Fail(h, Audit, 503, "service_unavailable", id); }
    }
}
