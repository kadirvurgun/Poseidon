using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record SessionDto(bool Authenticated, bool SetupRequired, string? ActorId, Guid? TenantId, bool CanRead, string CsrfToken, string? TenantName = null, bool CanReadCompanies = false, bool CanCreate = false, bool CanSearch = false,
    // USER-ADMIN-02 (retired by IDENTITY-LOCAL-01): invitation sessions no longer exist; always false, kept for wire compatibility.
    bool InvitationSession = false)
{
    // IDENTITY-LOCAL-01 WP-B: what the SPA needs around the built-in sign-in. Never a secret, a token or another person's login.
    public string? DisplayName { get; init; }
    // DESIGN-03 (PO 15.12.2026, "kim oturum açmış belli değil"): the signed-in caller's OWN sign-in name, so the top bar names
    // the person when no display name is saved yet. Only the authenticated owner receives it; never logged or audited as data.
    public string? AccountName { get; init; }
    // UAT QA-047 (29.12.2026): whether the caller has a saved picture, so the top bar asks for /account/avatar only then (no 404 on every page).
    public bool Avatar { get; init; }
    public string? Language { get; init; }
    // Password | Oidc | Ldap | Impersonation (server session method).
    public string? SignInMethod { get; init; }
    public ImpersonationSessionDto? Impersonation { get; init; }
    public bool MustChangePassword { get; init; }
    // SingleTenant (on-prem) | MultiTenant (SaaS): identity.PlatformSettings, else configuration Platform:TenancyMode.
    public string TenancyMode { get; init; } = "SingleTenant";
    // MultiTenant without a configured default organisation: the sign-in page asks for the organisation code (?org=).
    public bool OrganizationRequired { get; init; }
}
public sealed record ImpersonationSessionDto(Guid ImpersonatorId, DateTimeOffset? ExpiresAt);
// SEC-HARDENING-20261225 QA M1: the sign-out answer. Next is where the browser goes now: "/app" or the identity provider's
// https end-session URL (RP-initiated logout). The SPA navigates there itself (location.assign); a form POST that the server
// redirected cross-origin would be blocked by the strict CSP form-action 'self'.
public sealed record SignOutDto(string Next);
public sealed record CompanyDto(Guid Id, string Code, string Name, uint Version, bool CanEdit);
// B1: Status (VesselRegistryPolicy.Statuses) lets every picker mark a retired vessel and keep it out of "new record" choices.
public sealed record VesselDto(Guid Id, Guid CompanyId, string Code, string Name, string Kind, uint Version, bool CanEdit, string Status);
public sealed record PageDto<T>(T[] Items, int Offset, int Limit, bool HasMore);

public static class FoundationEndpoints
{

    public static void MapFoundation(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/auth/session", async (HttpContext http, ActorResolver actors, IAntiforgery csrf, SecurityAudit audit, PlatformTenancy tenancy,
            IdentityDatabase databases, IConfiguration configuration) =>
        {
            var actor = actors.Resolve(http.User);
            string? tenantName = null;
            if (actor?.CanRead == true && (actor.TenantWideRead || actor.TenantWideManage))
                tenantName = await http.RequestServices.GetRequiredService<PoseidonDbContext>().Tenants.AsNoTracking()
                    .Select(x => x.Name).SingleOrDefaultAsync(http.RequestAborted);
            if (http.User.Identity?.IsAuthenticated == true) await audit.WriteAsync(http, "Session", actor == null ? "Denied" : "Success");
            // IDENTITY-LOCAL-01: anonymous callers get a token too; the sign-in, recovery and invitation endpoints require it.
            // After a sign-in the SPA reads the session again (the token is bound to the signed-in identity).
            // The session and antiforgery cookies are Secure (__Host-): without HTTPS no sign-in can work, so the installation
            // reports setup required with no token instead of failing (the cookie policy is never relaxed).
            var setupRequired = !http.Request.IsHttps;
            var token = setupRequired ? "" : csrf.GetAndStoreTokens(http).RequestToken!;
            var mode = await tenancy.ReadAsync(http.TraceIdentifier, http.RequestAborted);
            var organizationRequired = mode.Mode == LocalIdentityStorage.MultiTenant && mode.DefaultTenantId == null &&
                string.IsNullOrWhiteSpace(configuration["Identity:DefaultTenantCode"]) && string.IsNullOrWhiteSpace(configuration["Platform:DefaultTenantCode"]);
            string? displayName = null, language = null, accountName = null; bool mustChange = false, avatar = false; ImpersonationSessionDto? impersonation = null;
            if (actor != null)
            {
                await using var db = databases.ForTenant(actor.TenantId, http.TraceIdentifier);
                var profile = await db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == actor.Id).Select(p => new { p.DisplayName, p.Language, Avatar = p.AvatarUpdatedAt != null && p.AvatarContentType != null })
                    .SingleOrDefaultAsync(http.RequestAborted);
                displayName = profile?.DisplayName; language = profile?.Language; avatar = profile?.Avatar == true;
                var credentials = await db.LocalCredentials.AsNoTracking().Where(c => c.AccountId == actor.Id)
                    .Select(c => new { c.LoginName, c.MustChangePassword }).Take(2).ToArrayAsync(http.RequestAborted);
                mustChange = credentials.Any(c => c.MustChangePassword);
                accountName = credentials.Length == 1 ? credentials[0].LoginName : null;
                if (actor.ImpersonatorId is { } impersonator)
                {
                    var id = IdentityHttp.ImpersonationId(http.User);
                    var expires = id == null ? null : await db.Impersonations.AsNoTracking().Where(i => i.Id == id).Select(i => (DateTimeOffset?)i.ExpiresAt)
                        .SingleOrDefaultAsync(http.RequestAborted);
                    impersonation = new ImpersonationSessionDto(impersonator, expires);
                }
            }
            return TypedResults.Ok(new SessionDto(http.User.Identity?.IsAuthenticated == true, setupRequired,
                actor?.Id.ToString(), actor?.TenantId, actor?.CanRead == true, token, tenantName, actor?.CanRead == true && (actor.TenantWideRead || actor.TenantWideManage),
                actor?.CanManage == true, actor?.CanSearch == true, false)
            {
                DisplayName = displayName, AccountName = accountName, Language = language, MustChangePassword = mustChange, Impersonation = impersonation, Avatar = avatar,
                SignInMethod = actor == null ? null : http.User.FindFirst(LocalIdentityClaims.Method)?.Value,
                TenancyMode = mode.Mode, OrganizationRequired = organizationRequired
            });
        }).WithName("GetSession");

        // IDENTITY-LOCAL-01: no external identity provider; the former OIDC start now sends a browser to the POSEIDON sign-in
        // page (a local path, never an open redirect) and refuses nothing else.
        app.MapGet("/api/v1/auth/login", (string? returnUrl) =>
        {
            var target = FoundationIdentity.LocalReturn(returnUrl);
            return Results.LocalRedirect(target == "/app" ? FoundationIdentity.SignInPage : FoundationIdentity.SignInPage + "?returnUrl=" + Uri.EscapeDataString(target));
        }).WithName("Login").WithDescription("Redirects to the POSEIDON sign-in page (/app/sign-in). Sign-in itself is POST /api/v1/auth/password.")
            .Produces(302);

        app.MapPost("/api/v1/auth/logout", async (HttpContext http, IAntiforgery csrf, SecurityAudit audit, ActorResolver actors, IdentityDatabase databases, TimeProvider clock,
            ExternalOidcClient oidc) =>
        {
            try { await csrf.ValidateRequestAsync(http); }
            catch (AntiforgeryValidationException)
            {
                await audit.WriteAsync(http, "Logout", "Denied");
                return Results.StatusCode(403);
            }
            // IDENTITY-LOCAL-01: the server session row ends with the cookie (and an impersonation with its session).
            Guid? providerId = null, providerTenant = null;
            if (IdentityHttp.SessionId(http.User) is { } sessionId && actors.SessionIdentityFor(http.User) is { } identity)
            {
                await using var db = databases.ForTenant(identity.TenantId, http.TraceIdentifier);
                var now = clock.GetUtcNow();
                if (await db.UserSessions.SingleOrDefaultAsync(s => s.Id == sessionId && s.AccountId == identity.ActorId && s.RevokedAt == null, http.RequestAborted) is { } row)
                {
                    row.RevokedAt = now; row.RevokedBy = identity.ActorId.ToString("D"); row.RevocationReason = "SignOut";
                    if (row.Method == Poseidon.Domain.LocalIdentityPolicy.ProviderOidc && row.ImpersonationId == null) { providerId = row.ProviderId; providerTenant = row.TenantId; }
                    if (row.ImpersonationId is { } imp && await db.Impersonations.SingleOrDefaultAsync(i => i.Id == imp && i.EndedAt == null, http.RequestAborted) is { } record)
                    { record.EndedAt = now; record.EndReason = "SignOut"; }
                    try { await db.SaveChangesAsync(http.RequestAborted); }
                    catch (DbUpdateConcurrencyException) { } // Revoked concurrently: the outcome is the same.
                }
            }
            // SEC-HARDENING-20261225 (old AUTH-L03): read the ID token hint before the cookie is removed.
            var hint = providerId == null ? null : (await http.AuthenticateAsync(FoundationIdentity.Cookie)).Properties?.GetString(ExternalIdentityProtocol.IdTokenHintItem);
            await audit.WriteAsync(http, "Logout", "Success");
            await http.SignOutAsync(FoundationIdentity.Cookie);
            if (hint != null && providerId is { } provider && providerTenant is { } tenant)
            {
                try
                {
                    await using var db = databases.ForTenant(tenant, http.TraceIdentifier);
                    var p = await db.IdentityProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == provider, http.RequestAborted);
                    var config = p is { Enabled: true, Authority: { } authority } ? await oidc.DiscoverAsync(authority, http.RequestAborted) : null;
                    if (ExternalIdentityProtocol.EndSessionUrl(config?.EndSessionEndpoint, hint, p?.ClientId) is { } endSession) return Results.Ok(new SignOutDto(endSession));
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // The POSEIDON session has already ended; a provider that cannot be reached only leaves its own session open.
                }
            }
            return Results.Ok(new SignOutDto("/app"));
        }).RequireAuthorization().WithName("Logout").Produces<SignOutDto>().Produces(401).Produces(403).Produces(503);

        app.MapDirectoryCommands();
        app.MapVesselRegistry();
        app.MapCompanyRegistry();
        app.MapFleetClassification();
        app.MapPartCatalog();
        app.MapTrainingTypes();
        app.MapEquipmentTypes();
        app.MapSetupChecklist();
        app.MapWorkspace();

        var companies = app.MapGroup("/api/v1/companies").RequireAuthorization("DirectoryRead");
        companies.MapGet("", async (HttpContext http, PoseidonDbContext db, SecurityAudit audit, ActorResolver actors, int? offset, int? limit, string? q) =>
        {
            var (skip, take) = Bounds(offset, limit);
            if (q is { Length: > 100 } || q?.Any(char.IsControl) == true) { await audit.WriteAsync(http, "CompaniesRead", "Invalid"); return Results.BadRequest(new { code = "invalid_search" }); }
            var search = q?.Trim() ?? "";
            if (skip < 0) { await audit.WriteAsync(http, "CompaniesRead", "Invalid"); return Results.BadRequest(new { code = "invalid_pagination" }); }
            var actor = actors.Resolve(http.User)!;
            var rows = await db.Companies.AsNoTracking().Where(_ => actor.TenantWideRead || actor.TenantWideManage)
                .Where(x => search == "" || x.Code.Contains(search) || x.Name.Contains(search)).OrderBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take + 1)
                .Select(x => new CompanyDto(x.Id, x.Code, x.Name, x.Version, actor.CanManage)).ToArrayAsync(http.RequestAborted);
            await audit.WriteAsync(http, "CompaniesRead", "Success");
            return Results.Ok(new PageDto<CompanyDto>(rows.Take(take).ToArray(), skip, take, rows.Length > take));
        }).WithName("ListCompanies").Produces<PageDto<CompanyDto>>().Produces(400).Produces(401).Produces(403).Produces(503);
        companies.MapGet("/{id:guid}", async (Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit, ActorResolver actors) =>
        {
            var actor = actors.Resolve(http.User)!;
            var row = await db.Companies.AsNoTracking().Where(_ => actor.TenantWideRead || actor.TenantWideManage).Where(x => x.Id == id).Select(x => new CompanyDto(x.Id, x.Code, x.Name, x.Version, actor.CanManage)).SingleOrDefaultAsync(http.RequestAborted);
            await audit.WriteAsync(http, "CompaniesRead", row == null ? "NotFound" : "Success", resourceId: id);
            return row == null ? Results.NotFound() : Results.Ok(row);
        }).WithName("GetCompany").Produces<CompanyDto>().Produces(401).Produces(403).Produces(404).Produces(503);

        var vessels = app.MapGroup("/api/v1/vessels").RequireAuthorization("DirectoryRead");
        vessels.MapGet("", async (HttpContext http, PoseidonDbContext db, SecurityAudit audit, ActorResolver actors, int? offset, int? limit, string? kind, string? q) =>
        {
            var (skip, take) = Bounds(offset, limit);
            if (q is { Length: > 100 } || q?.Any(char.IsControl) == true) { await audit.WriteAsync(http, "VesselsRead", "Invalid"); return Results.BadRequest(new { code = "invalid_search" }); }
            var search = q?.Trim() ?? "";
            if (skip < 0 || (kind != null && kind is not ("Ship" or "Tug"))) { await audit.WriteAsync(http, "VesselsRead", "Invalid"); return Results.BadRequest(new { code = "invalid_filter" }); }
            var actor = actors.Resolve(http.User)!;
            var query = actor.Scope(db.Vessels.AsNoTracking());
            query = query.Where(x => search == "" || x.Code.Contains(search) || x.Name.Contains(search));
            if (kind != null) query = query.Where(x => x.Kind == (kind == "Ship" ? VesselKind.Ship : VesselKind.Tug));
            var rows = await query.OrderBy(x => x.Code).ThenBy(x => x.Id).Skip(skip).Take(take + 1)
                .Select(x => new VesselDto(x.Id, x.CompanyId, x.Code, x.Name, x.Kind.ToString(), x.Version, false, x.Status)).ToArrayAsync(http.RequestAborted);
            await audit.WriteAsync(http, "VesselsRead", "Success");
            return Results.Ok(new PageDto<VesselDto>(rows.Take(take).Select(x => x with { CanEdit = actor.CanEditVessel(x.Id) }).ToArray(), skip, take, rows.Length > take));
        }).WithName("ListVessels").Produces<PageDto<VesselDto>>().Produces(400).Produces(401).Produces(403).Produces(503);
        vessels.MapGet("/{id:guid}", async (Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit, ActorResolver actors) =>
        {
            var row = await actors.Resolve(http.User)!.Scope(db.Vessels.AsNoTracking()).Where(x => x.Id == id)
                .Select(x => new VesselDto(x.Id, x.CompanyId, x.Code, x.Name, x.Kind.ToString(), x.Version, false, x.Status)).SingleOrDefaultAsync(http.RequestAborted);
            await audit.WriteAsync(http, "VesselsRead", row == null ? "NotFound" : "Success", resourceId: id);
            return row == null ? Results.NotFound() : Results.Ok(row with { CanEdit = actors.Resolve(http.User)!.CanEditVessel(row.Id) });
        }).WithName("GetVessel").Produces<VesselDto>().Produces(401).Produces(403).Produces(404).Produces(503);
    }

    private static (int Skip, int Take) Bounds(int? offset, int? limit) =>
        offset is < 0 or > 100000 || limit is < 1 or > 100 ? (-1, 0) : (offset ?? 0, limit ?? 25);
}
