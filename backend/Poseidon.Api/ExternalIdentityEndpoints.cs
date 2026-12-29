using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-C (IDN-07, IDN-11; 52.02 ACC01): external sign-in (Google, Microsoft Entra ID, generic OIDC via
// authorization code + PKCE; LDAP bind), explicit account linking by the signed-in user, and the public sign-in options.
// An external identity signs in only when (provider, validated subject) is linked to an account; never by e-mail match,
// never by just-in-time account creation. Every sign-in ends in SessionIssuer (same membership admission as password).

public sealed record SignInProviderDto(Guid Id, string Kind, string DisplayName);
public sealed record SignInOptionsDto(string TenancyMode, bool OrganizationRequired, string? OrganizationName, bool PasswordEnabled, SignInProviderDto[] Providers);
public sealed record ExternalLoginDto(Guid Id, Guid ProviderId, string ProviderKind, string ProviderDisplayName, DateTimeOffset LinkedAt, DateTimeOffset? LastUsedAt);
public sealed record ExternalRedirectDto(string RedirectUrl);
public sealed record LdapSignInResultDto(bool SignedIn, string ReturnUrl);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LdapSignInCommand(Guid? ProviderId, string? Username, string? Password, string? ReturnUrl);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExternalLinkStartCommand(string? ReturnUrl);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LdapLinkCommand(string? Username, string? Password);

public static class ExternalIdentityEndpoints
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 8 };

    public static void MapExternalIdentity(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/auth/sign-in-options", SignInOptions).AllowAnonymous().WithName("GetSignInOptions")
            .WithSummary("Public sign-in page options: tenancy mode, whether an organisation code is needed, password sign-in and enabled external providers of the resolved tenant. An unknown organisation returns organizationRequired with no providers.")
            .Produces<SignInOptionsDto>().ProducesProblem(400).Produces(503);
        app.MapGet("/api/v1/auth/external/{providerId:guid}/start", StartSignIn).AllowAnonymous().WithName("StartExternalSignIn")
            .WithSummary("Starts an OIDC authorization-code + PKCE sign-in with an enabled provider (302 to the provider). Failures return 302 to /app/sign-in?error=<code>.")
            .Produces(302).ProducesProblem(429);
        app.MapGet(ExternalIdentityProtocol.CallbackPath, Callback).AllowAnonymous().WithName("ExternalSignInCallback")
            .WithSummary("OIDC redirect target. Validates state, exchanges the code, validates the ID token and either signs in the linked account or links the identity to the signed-in account (302).")
            .Produces(302);
        app.MapPost("/api/v1/auth/ldap", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => LdapSignIn(h)).AllowAnonymous().WithName("LdapSignIn")
            .WithMetadata(new AnonymousIdentityOperation())
            .WithSummary("Directory (LDAP) sign-in for a linked account. Every credential failure returns the neutral 401 sign_in_failed.")
            .Accepts<LdapSignInCommand>("application/json").Produces<LdapSignInResultDto>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(429).Produces(503);

        app.MapGet("/api/v1/account/external-logins", OwnLinks).RequireAuthorization().WithName("ListOwnExternalLogins")
            .WithSummary("The caller's linked external identities (provider, linked/last used time). Subjects are never returned.")
            .Produces<ExternalLoginDto[]>().Produces(401).ProducesProblem(403).Produces(503);
        app.MapPost("/api/v1/account/external-logins/{providerId:guid}/start", (Guid providerId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => StartLink(h, providerId))
            .RequireAuthorization().WithName("StartExternalLink")
            .WithSummary("Starts linking an OIDC identity to the caller's own account. Returns the provider URL to navigate to; the callback links the validated subject to this session's account (409-style redirect error external_already_linked when it belongs to another account).")
            .Accepts<ExternalLinkStartCommand>("application/json").Produces<ExternalRedirectDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        app.MapPost("/api/v1/account/external-logins/{providerId:guid}/ldap", (Guid providerId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => LinkLdap(h, providerId))
            .RequireAuthorization().WithName("LinkLdapLogin")
            .WithSummary("Links a directory (LDAP) identity to the caller's own account after a successful bind with the directory credentials.")
            .Accepts<LdapLinkCommand>("application/json").Produces<ExternalLoginDto>().ProducesProblem(400).ProducesProblem(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(429).Produces(503);
        app.MapPost("/api/v1/account/external-logins/{linkId:guid}/unlink", (Guid linkId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => UnlinkOwn(h, linkId))
            .RequireAuthorization().WithName("UnlinkOwnExternalLogin")
            .WithSummary("Removes one of the caller's links and ends the caller's other sessions opened through that provider. Refused with 409 last_sign_in_method when the account would keep no password and no other link.")
            .Produces(204).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);

        app.MapExternalIdentityAdministration();
    }

    // ---- shared helpers ------------------------------------------------------------------------------------------------
    internal static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
            { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    internal static async Task<bool> CsrfValid(HttpContext h)
    {
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }

    // Bounded JSON body; null for a missing/oversized/malformed body or an unknown member.
    internal static async Task<T?> ReadBody<T>(HttpContext h, int limit) where T : class
    {
        if (!h.Request.HasJsonContentType() || h.Request.ContentLength > limit) return null;
        using var buffer = new MemoryStream();
        var bytes = new byte[1024]; int read;
        while ((read = await h.Request.Body.ReadAsync(bytes, h.RequestAborted)) > 0)
        {
            if (buffer.Length + read > limit) return null;
            buffer.Write(bytes, 0, read);
        }
        try { return JsonSerializer.Deserialize<T>(buffer.ToArray(), Json); }
        catch (JsonException) { return null; }
    }

    internal static bool Impersonating(HttpContext h) => h.User.FindFirst(LocalIdentityClaims.Impersonator) != null;

    private static IResult SignInError(string code) => Results.Redirect(ExternalIdentityProtocol.WithQuery(ExternalIdentityProtocol.SignInPage, "error", code));

    private static CookieOptions FlowCookieOptions(TimeSpan? maxAge) => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Lax, Path = "/", IsEssential = true, MaxAge = maxAge
    };

    // The account's effective permissions before a session exists (operator entry, else admin-provisioned grant ∪ roles).
    // Used only to decide "RequiredForAdmins" MFA; it never grants anything.
    internal static async Task<string[]> AccountPermissionsAsync(HttpContext h, Guid accountId)
    {
        var actors = h.RequestServices.GetRequiredService<ActorResolver>();
        var principal = SessionIssuer.LocalIdentity(accountId);
        if (actors.ConfiguredIdentityFor(principal) != null) return actors.Resolve(principal)?.Permissions ?? [];
        var identity = await h.RequestServices.GetRequiredService<ProvisionedIdentityLocator>()
            .FindAsync(LocalIdentityPolicy.LocalIssuer, accountId.ToString("D"), h.TraceIdentifier, h.RequestAborted);
        if (identity == null) return [];
        var state = await h.RequestServices.GetRequiredService<MembershipStateReader>().ReadAsync(identity, h.TraceIdentifier, h.RequestAborted);
        return state?.Grant == null ? [] : ActorResolver.TrustedPermissions([.. state.Grant.Permissions, .. state.RolePermissions]);
    }

    private static Task AuditAnonymous(HttpContext h, string action, string result, Guid? tenant, Guid? resource, Guid? account = null) =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, result, resourceId: resource, attributedTenant: tenant,
            attributedActor: account?.ToString("D"));

    private static async Task<IdentityProvider?> Locate(HttpContext h, Guid providerId)
    {
        // Cross-tenant lookup by the server-generated provider id only; the tenant then comes from the row.
        await using var db = h.RequestServices.GetRequiredService<IdentityDatabase>().Locator(h.TraceIdentifier);
        return await db.IdentityProviders.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(p => p.Id == providerId, h.RequestAborted);
    }

    // Builds the flow state cookie and the provider authorization URL. Null + code on failure.
    private static async Task<(string? Url, string? Error)> BeginOidc(HttpContext h, IdentityProvider p, string purpose, string returnUrl, Guid? linkAccount, string? linkSession)
    {
        var settings = h.RequestServices.GetRequiredService<ExternalIdentitySettings>();
        var redirect = ExternalIdentityProtocol.CallbackUri(settings.PublicBaseUrl);
        if (redirect == null || p.Authority == null || p.ClientId == null) return (null, "provider_unavailable");
        var config = await h.RequestServices.GetRequiredService<ExternalOidcClient>().DiscoverAsync(p.Authority, h.RequestAborted);
        if (config == null) return (null, "provider_unavailable");
        var now = h.UtcNow();
        var verifier = ExternalIdentityProtocol.NewRandomValue();
        var flow = new ExternalIdentityProtocol.FlowState(p.Id, p.TenantId, ExternalIdentityProtocol.NewRandomValue(), ExternalIdentityProtocol.NewRandomValue(),
            verifier, FoundationIdentity.LocalReturn(returnUrl), purpose, linkAccount, linkSession, now);
        var protector = ExternalIdentityProtocol.FlowProtector(h.RequestServices.GetRequiredService<IdentitySecrets>());
        h.Response.Cookies.Append(ExternalIdentityProtocol.FlowCookie, ExternalIdentityProtocol.ProtectFlow(protector, flow, now + ExternalIdentityProtocol.FlowLifetime),
            FlowCookieOptions(ExternalIdentityProtocol.FlowLifetime));
        return (ExternalIdentityProtocol.AuthorizationUrl(config.AuthorizationEndpoint, p.ClientId, redirect, p.Scopes ?? ExternalIdentityProtocol.DefaultScopes,
            flow.State, flow.Nonce, ExternalIdentityProtocol.CodeChallenge(verifier), p.Kind), null);
    }

    // Post-authentication checks shared by OIDC and LDAP sign-in: credential state, MFA requirement, session issue.
    // Outcome "Success" (session issued), "Pending" (second factor hand-off result returned) or a closed refusal code.
    private static async Task<(string Outcome, IResult? Pending)> Complete(HttpContext h, Guid tenant, Guid linkId, string method, Guid providerId, bool mfaAsserted,
        string? idTokenHint = null)
    {
        var now = h.UtcNow();
        await using var db = h.RequestServices.GetRequiredService<IdentityDatabase>().ForTenant(tenant, h.TraceIdentifier);
        var link = await db.ExternalLogins.SingleAsync(l => l.Id == linkId, h.RequestAborted);
        var credential = await db.LocalCredentials.AsNoTracking().SingleOrDefaultAsync(c => c.AccountId == link.AccountId, h.RequestAborted);
        if (credential?.Status == "Disabled") return ("account_disabled", null);
        if (LocalIdentityPolicy.IsLockedOut(credential?.LockoutEndsAt, now)) return ("account_locked", null);
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        var enrolled = credential?.TotpEnabledAt != null || credential?.EmailOtpEnabled == true;
        var administrator = LocalIdentityPolicy.IsAdministrator(await AccountPermissionsAsync(h, link.AccountId));
        if (LocalIdentityPolicy.RequiresMfa(policy, enrolled, administrator) && !mfaAsserted)
            return ("Pending", await h.RequestServices.GetRequiredService<IPendingSecondFactor>().BeginAsync(h, tenant, link.AccountId, method, providerId));
        var outcome = await h.RequestServices.GetRequiredService<SessionIssuer>().IssueAsync(h, new SignInGrant(tenant, link.AccountId, method, ProviderId: providerId, IdTokenHint: idTokenHint));
        if (outcome != SignInOutcome.SignedIn) return ("Denied", null);
        link.LastUsedAt = now;
        await db.SaveChangesAsync(h.RequestAborted);
        return ("Success", null);
    }

    // ---- public sign-in options ----------------------------------------------------------------------------------------
    private static async Task<IResult> SignInOptions(HttpContext h, string? org)
    {
        if (org != null && !PlatformTenancy.ValidOrg(org)) return Problem(h, 400, "invalid_request");
        var tenancy = await h.RequestServices.GetRequiredService<PlatformTenancy>().ResolveAsync(org, h.TraceIdentifier, h.RequestAborted);
        if (tenancy.TenantId is not { } tenant)
            return Results.Ok(new SignInOptionsDto(tenancy.TenancyMode, true, null, LocalIdentityPolicy.Defaults.AllowPasswordSignIn, []));
        await using var db = h.RequestServices.GetRequiredService<IdentityDatabase>().ForTenant(tenant, h.TraceIdentifier);
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        var providers = await db.IdentityProviders.AsNoTracking().Where(p => p.Enabled).OrderBy(p => p.DisplayName).ThenBy(p => p.Code)
            .Select(p => new SignInProviderDto(p.Id, p.Kind, p.DisplayName)).Take(20).ToArrayAsync(h.RequestAborted);
        // The organisation name is shown only for an explicitly requested (MultiTenant) organisation or the single tenant.
        return Results.Ok(new SignInOptionsDto(tenancy.TenancyMode, false, tenancy.TenantName, policy.AllowPasswordSignIn, providers));
    }

    // ---- OIDC sign-in --------------------------------------------------------------------------------------------------
    private static async Task<IResult> StartSignIn(Guid providerId, string? returnUrl, HttpContext h)
    {
        var limit = await h.RequestServices.GetRequiredService<LoginRateLimiter>().AcquireAsync(h.Connection.RemoteIpAddress, h.RequestAborted);
        if (!limit.Allowed)
        {
            RateLimitingRuntime.RetryAfter(h, limit);
            if (limit.Outcome == RateLimitOutcome.Limited) await AuditAnonymous(h, "ExternalSignIn", "request_limit", null, null);
            return SignInError("request_limit");
        }
        var p = await Locate(h, providerId);
        if (p == null || !p.Enabled || p.Kind == LocalIdentityPolicy.ProviderLdap)
        {
            await AuditAnonymous(h, "ExternalSignIn", "provider_disabled", p?.TenantId, p?.Id);
            return SignInError("provider_disabled");
        }
        var (url, error) = await BeginOidc(h, p, ExternalIdentityProtocol.PurposeSignIn, returnUrl ?? "/app", null, null);
        if (url == null)
        {
            await AuditAnonymous(h, "ExternalSignIn", error!, p.TenantId, p.Id);
            return SignInError(error!);
        }
        await AuditAnonymous(h, "ExternalSignIn", "Started", p.TenantId, p.Id);
        return Results.Redirect(url);
    }

    private static async Task<IResult> Callback(HttpContext h, string? code, string? state, string? error)
    {
        var raw = h.Request.Cookies[ExternalIdentityProtocol.FlowCookie];
        // Single use: the flow cookie is removed whatever the outcome.
        h.Response.Cookies.Delete(ExternalIdentityProtocol.FlowCookie, FlowCookieOptions(null));
        var flow = ExternalIdentityProtocol.UnprotectFlow(ExternalIdentityProtocol.FlowProtector(h.RequestServices.GetRequiredService<IdentitySecrets>()), raw, h.UtcNow());
        if (flow == null || !ExternalIdentityProtocol.SameValue(flow.State, state))
        {
            await AuditAnonymous(h, "ExternalSignIn", "token_invalid", null, null);
            return SignInError("external_failed");
        }
        var link = flow.Purpose == ExternalIdentityProtocol.PurposeLink;
        IResult Fail(string c) => link ? Results.Redirect(ExternalIdentityProtocol.WithQuery(flow.ReturnUrl, "error", c)) : SignInError(c);
        var action = link ? "ExternalLink" : "ExternalSignIn";
        if (error != null || code is not { Length: > 0 and <= 4096 })
        {
            await AuditAnonymous(h, action, "Denied", flow.TenantId, flow.ProviderId);
            return Fail("external_cancelled");
        }
        IdentityProvider? p;
        await using (var db = h.RequestServices.GetRequiredService<IdentityDatabase>().ForTenant(flow.TenantId, h.TraceIdentifier))
            p = await db.IdentityProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == flow.ProviderId, h.RequestAborted);
        if (p == null || !p.Enabled || p.Kind == LocalIdentityPolicy.ProviderLdap || p.Authority == null || p.ClientId == null)
        {
            await AuditAnonymous(h, action, "provider_disabled", flow.TenantId, flow.ProviderId);
            return Fail("provider_disabled");
        }
        var oidc = h.RequestServices.GetRequiredService<ExternalOidcClient>();
        var settings = h.RequestServices.GetRequiredService<ExternalIdentitySettings>();
        var config = await oidc.DiscoverAsync(p.Authority, h.RequestAborted);
        var secret = h.RequestServices.GetRequiredService<IdentitySecrets>().UnprotectProviderSecret(p.ProtectedSecret);
        var redirect = ExternalIdentityProtocol.CallbackUri(settings.PublicBaseUrl);
        if (config == null || redirect == null || p.ProtectedSecret != null && secret == null)
        {
            await AuditAnonymous(h, action, "provider_unavailable", p.TenantId, p.Id);
            return Fail("provider_unavailable");
        }
        var idToken = await oidc.ExchangeAsync(config, p.ClientId, secret, code, flow.Verifier, redirect, h.RequestAborted);
        var identity = idToken == null ? null : await oidc.ValidateAsync(p.Kind, p.Authority, config, p.ClientId, idToken, flow.Nonce, h.RequestAborted);
        if (identity == null)
        {
            await AuditAnonymous(h, action, "token_invalid", p.TenantId, p.Id);
            return Fail("external_failed");
        }
        if (!ExternalIdentityProtocol.DomainAllowed(identity.Email, identity.EmailVerified, p.AllowedDomains))
        {
            await AuditAnonymous(h, action, "external_domain_not_allowed", p.TenantId, p.Id);
            return Fail("external_domain_not_allowed");
        }
        return link ? await CompleteLink(h, flow, p, identity.Subject) : await CompleteSignIn(h, flow, p, identity, idToken);
    }

    private static async Task<IResult> CompleteSignIn(HttpContext h, ExternalIdentityProtocol.FlowState flow, IdentityProvider p, ExternalIdentity identity, string? idToken = null)
    {
        ExternalLogin? link;
        await using (var db = h.RequestServices.GetRequiredService<IdentityDatabase>().ForTenant(p.TenantId, h.TraceIdentifier))
            link = await db.ExternalLogins.AsNoTracking().SingleOrDefaultAsync(l => l.ProviderId == p.Id && l.Subject == identity.Subject, h.RequestAborted);
        if (link == null)
        {
            await AuditAnonymous(h, "ExternalSignIn", "external_unlinked", p.TenantId, p.Id);
            return SignInError("external_unlinked");
        }
        var (outcome, pending) = await Complete(h, p.TenantId, link.Id, LocalIdentityPolicy.ProviderOidc, p.Id, identity.MfaAsserted, idToken);
        await AuditAnonymous(h, "ExternalSignIn", outcome == "Pending" ? "mfa_required" : outcome, p.TenantId, p.Id, link.AccountId);
        return outcome switch
        {
            "Success" => Results.Redirect(flow.ReturnUrl),
            "Pending" => pending!,
            "Denied" => SignInError("membership_unavailable"),
            _ => SignInError("sign_in_failed")
        };
    }

    private static async Task<IResult> CompleteLink(HttpContext h, ExternalIdentityProtocol.FlowState flow, IdentityProvider p, string subject)
    {
        var actor = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        var session = h.User.FindFirst(LocalIdentityClaims.SessionId)?.Value;
        // The link is bound to the exact account AND session that started it (a different or ended session cannot complete it).
        if (actor == null || actor.Id != flow.LinkAccountId || actor.TenantId != flow.TenantId || actor.TenantId != p.TenantId ||
            session != flow.LinkSessionId || Impersonating(h))
        {
            await AuditAnonymous(h, "ExternalLink", "Denied", p.TenantId, p.Id);
            return Results.Redirect(ExternalIdentityProtocol.WithQuery(flow.ReturnUrl, "error", "external_link_failed"));
        }
        var result = await AddLink(h, actor, p.Id, subject);
        return Results.Redirect(result == "Success"
            ? ExternalIdentityProtocol.WithQuery(flow.ReturnUrl, "external", "linked")
            : ExternalIdentityProtocol.WithQuery(flow.ReturnUrl, "error", result));
    }

    // Links (provider, subject) to the actor's own account through an actor-attributed identity context (EF write audit). Not the
    // scoped WebCommand context: the OIDC callback is a GET with no S1 command provenance, and that context refuses such a write.
    private static async Task<string> AddLink(HttpContext h, TrustedActor actor, Guid providerId, string subject)
    {
        await using var db = h.RequestServices.GetRequiredService<IdentityDatabase>().As(actor.TenantId, IdentityHttp.UserActor(h, actor, "ExternalLink"));
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var existing = await db.ExternalLogins.AsNoTracking().SingleOrDefaultAsync(l => l.ProviderId == providerId && l.Subject == subject, h.RequestAborted);
        string result;
        if (existing != null) result = existing.AccountId == actor.Id ? "Success" : "external_already_linked";
        else if (await db.ExternalLogins.AnyAsync(l => l.AccountId == actor.Id && l.ProviderId == providerId, h.RequestAborted)) result = "external_link_exists";
        else if (!await db.UserAccounts.AnyAsync(a => a.Id == actor.Id, h.RequestAborted)) result = "resource_unavailable";
        else
        {
            db.ExternalLogins.Add(new ExternalLogin
            {
                TenantId = actor.TenantId, Id = Guid.NewGuid(), AccountId = actor.Id, ProviderId = providerId, Subject = subject,
                LinkedBy = actor.Id.ToString("D"), LinkedAt = h.UtcNow()
            });
            try { await db.SaveChangesAsync(h.RequestAborted); result = "Success"; }
            catch (DbUpdateException ex) when (PostgresFailure.IsConflict(ex)) { db.ChangeTracker.Clear(); result = "external_already_linked"; }
        }
        await audit.WriteAsync(h, "ExternalLink", result, resourceId: providerId);
        return result;
    }

    // ---- LDAP sign-in --------------------------------------------------------------------------------------------------
    private static async Task<IResult> LdapSignIn(HttpContext h)
    {
        var neutral = Problem(h, 401, "sign_in_failed");
        if (!await CsrfValid(h)) { await AuditAnonymous(h, "ExternalSignIn", "csrf_invalid", null, null); return Problem(h, 403, "csrf_invalid"); }
        var command = await ReadBody<LdapSignInCommand>(h, 4096);
        if (command?.ProviderId is not { } providerId || !ExternalIdentityProtocol.ValidLdapUsername(command.Username) || command.Password is { Length: > 1024 })
        { await AuditAnonymous(h, "ExternalSignIn", "invalid_request", null, null); return Problem(h, 400, "invalid_request"); }
        var network = await h.RequestServices.GetRequiredService<LoginRateLimiter>().AcquireAsync(h.Connection.RemoteIpAddress, h.RequestAborted);
        var attempt = network.Allowed
            ? await h.RequestServices.GetRequiredService<LdapSignInRateLimiter>().AcquireAsync(h.Connection.RemoteIpAddress, providerId, command.Username!, h.RequestAborted)
            : network;
        if (!attempt.Allowed)
        {
            RateLimitingRuntime.RetryAfter(h, attempt);
            if (attempt.Outcome == RateLimitOutcome.Limited) await AuditAnonymous(h, "ExternalSignIn", "request_limit", null, null);
            return Problem(h, 429, "request_limit");
        }
        if (string.IsNullOrEmpty(command.Password)) { await AuditAnonymous(h, "ExternalSignIn", "sign_in_failed", null, null); return neutral; }
        var p = await Locate(h, providerId);
        if (p == null || !p.Enabled || p.Kind != LocalIdentityPolicy.ProviderLdap || p.LdapHost == null || p.LdapBaseDn == null)
        { await AuditAnonymous(h, "ExternalSignIn", "provider_disabled", p?.TenantId, p?.Id); return neutral; }
        var secret = h.RequestServices.GetRequiredService<IdentitySecrets>().UnprotectProviderSecret(p.ProtectedSecret);
        if (p.ProtectedSecret != null && secret == null)
        { await AuditAnonymous(h, "ExternalSignIn", "provider_unavailable", p.TenantId, p.Id); return Problem(h, 503, "provider_unavailable"); }
        var directory = await h.RequestServices.GetRequiredService<ILdapDirectory>()
            .AuthenticateAsync(LdapProviderSettingsFactory.From(p, secret), command.Username!, command.Password, h.RequestAborted);
        if (directory.Outcome == LdapOutcome.Unavailable)
        { await AuditAnonymous(h, "ExternalSignIn", "provider_unavailable", p.TenantId, p.Id); return Problem(h, 503, "provider_unavailable"); }
        if (directory.Outcome != LdapOutcome.Success || directory.Subject == null)
        { await AuditAnonymous(h, "ExternalSignIn", "sign_in_failed", p.TenantId, p.Id); return neutral; }
        if (!ExternalIdentityProtocol.DomainAllowed(directory.Email, null, p.AllowedDomains))
        { await AuditAnonymous(h, "ExternalSignIn", "external_domain_not_allowed", p.TenantId, p.Id); return neutral; }
        ExternalLogin? link;
        await using (var db = h.RequestServices.GetRequiredService<IdentityDatabase>().ForTenant(p.TenantId, h.TraceIdentifier))
            link = await db.ExternalLogins.AsNoTracking().SingleOrDefaultAsync(l => l.ProviderId == p.Id && l.Subject == directory.Subject, h.RequestAborted);
        if (link == null) { await AuditAnonymous(h, "ExternalSignIn", "external_unlinked", p.TenantId, p.Id); return neutral; }
        var (outcome, pending) = await Complete(h, p.TenantId, link.Id, LocalIdentityPolicy.ProviderLdap, p.Id, false);
        await AuditAnonymous(h, "ExternalSignIn", outcome == "Pending" ? "mfa_required" : outcome, p.TenantId, p.Id, link.AccountId);
        return outcome switch
        {
            "Success" => Results.Ok(new LdapSignInResultDto(true, FoundationIdentity.LocalReturn(command.ReturnUrl))),
            "Pending" => pending!,
            _ => neutral
        };
    }

    // ---- own links -----------------------------------------------------------------------------------------------------
    private static async Task<IResult> OwnLinks(HttpContext h, PoseidonDbContext db, ActorResolver actors, SecurityAudit audit)
    {
        if (actors.Resolve(h.User) is not { } actor) { await audit.WriteAsync(h, "ExternalLink", "permission_denied"); return Problem(h, 403, "permission_denied"); }
        var rows = await LinksOf(db, actor.Id, h.RequestAborted);
        await audit.WriteAsync(h, "ExternalLink", "Success");
        return Results.Ok(rows);
    }

    internal static Task<ExternalLoginDto[]> LinksOf(PoseidonDbContext db, Guid account, CancellationToken ct) =>
        db.ExternalLogins.AsNoTracking().Where(l => l.AccountId == account)
            .Join(db.IdentityProviders.AsNoTracking(), l => l.ProviderId, p => p.Id, (l, p) => new { Link = l, Provider = p })
            // Order and page on entity columns; EF Core cannot translate an ordering on a constructor-projected record.
            .OrderBy(x => x.Provider.DisplayName).ThenBy(x => x.Link.Id).Take(50)
            .Select(x => new ExternalLoginDto(x.Link.Id, x.Provider.Id, x.Provider.Kind, x.Provider.DisplayName, x.Link.LinkedAt, x.Link.LastUsedAt))
            .ToArrayAsync(ct);

    // Common prelude for the caller's own link commands: an actor, not impersonating, valid CSRF.
    private static async Task<(TrustedActor? Actor, IResult? Failure)> OwnCommand(HttpContext h, Guid? resource)
    {
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var actor = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (actor == null) { await audit.WriteAsync(h, "ExternalLink", "permission_denied", resourceId: resource); return (null, Problem(h, 403, "permission_denied")); }
        if (Impersonating(h)) { await audit.WriteAsync(h, "ExternalLink", "impersonation_read_only", resourceId: resource); return (null, Problem(h, 403, "impersonation_read_only")); }
        if (!await CsrfValid(h)) { await audit.WriteAsync(h, "ExternalLink", "csrf_invalid", resourceId: resource); return (null, Problem(h, 403, "csrf_invalid")); }
        return (actor, null);
    }

    private static async Task<IResult> StartLink(HttpContext h, Guid providerId)
    {
        var (actor, failure) = await OwnCommand(h, providerId);
        if (actor == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = h.Request.ContentLength is null or 0 ? new ExternalLinkStartCommand(null) : await ReadBody<ExternalLinkStartCommand>(h, 2048);
        if (command == null) { await audit.WriteAsync(h, "ExternalLink", "invalid_request", resourceId: providerId); return Problem(h, 400, "invalid_request"); }
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var p = await db.IdentityProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == providerId, h.RequestAborted);
        if (p == null || !p.Enabled || p.Kind == LocalIdentityPolicy.ProviderLdap)
        { await audit.WriteAsync(h, "ExternalLink", "resource_not_found", resourceId: providerId); return Problem(h, 404, "resource_not_found"); }
        var (url, error) = await BeginOidc(h, p, ExternalIdentityProtocol.PurposeLink, command.ReturnUrl ?? ExternalIdentityProtocol.AccountPage, actor.Id,
            h.User.FindFirst(LocalIdentityClaims.SessionId)?.Value);
        if (url == null) { await audit.WriteAsync(h, "ExternalLink", error!, resourceId: providerId); return Problem(h, 503, error!); }
        await audit.WriteAsync(h, "ExternalLink", "Started", resourceId: providerId);
        return Results.Ok(new ExternalRedirectDto(url));
    }

    private static async Task<IResult> LinkLdap(HttpContext h, Guid providerId)
    {
        var (actor, failure) = await OwnCommand(h, providerId);
        if (actor == null) return failure!;
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var command = await ReadBody<LdapLinkCommand>(h, 4096);
        if (command == null || !ExternalIdentityProtocol.ValidLdapUsername(command.Username) || command.Password is not { Length: > 0 and <= 1024 })
        { await audit.WriteAsync(h, "ExternalLink", "invalid_request", resourceId: providerId); return Problem(h, 400, "invalid_request"); }
        var attempt = await h.RequestServices.GetRequiredService<LdapSignInRateLimiter>().AcquireAsync(h.Connection.RemoteIpAddress, providerId, command.Username!, h.RequestAborted);
        if (!attempt.Allowed)
        {
            RateLimitingRuntime.RetryAfter(h, attempt);
            if (attempt.Outcome == RateLimitOutcome.Limited) await audit.WriteAsync(h, "ExternalLink", "request_limit", resourceId: providerId);
            return Problem(h, 429, "request_limit");
        }
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var p = await db.IdentityProviders.AsNoTracking().SingleOrDefaultAsync(x => x.Id == providerId, h.RequestAborted);
        if (p == null || !p.Enabled || p.Kind != LocalIdentityPolicy.ProviderLdap || p.LdapHost == null || p.LdapBaseDn == null)
        { await audit.WriteAsync(h, "ExternalLink", "resource_not_found", resourceId: providerId); return Problem(h, 404, "resource_not_found"); }
        var secret = h.RequestServices.GetRequiredService<IdentitySecrets>().UnprotectProviderSecret(p.ProtectedSecret);
        var directory = p.ProtectedSecret != null && secret == null ? new LdapResult(LdapOutcome.Unavailable)
            : await h.RequestServices.GetRequiredService<ILdapDirectory>().AuthenticateAsync(LdapProviderSettingsFactory.From(p, secret), command.Username!, command.Password, h.RequestAborted);
        if (directory.Outcome == LdapOutcome.Unavailable) { await audit.WriteAsync(h, "ExternalLink", "provider_unavailable", resourceId: providerId); return Problem(h, 503, "provider_unavailable"); }
        if (directory.Outcome != LdapOutcome.Success || directory.Subject == null) { await audit.WriteAsync(h, "ExternalLink", "sign_in_failed", resourceId: providerId); return Problem(h, 401, "sign_in_failed"); }
        if (!ExternalIdentityProtocol.DomainAllowed(directory.Email, null, p.AllowedDomains))
        { await audit.WriteAsync(h, "ExternalLink", "external_domain_not_allowed", resourceId: providerId); return Problem(h, 403, "external_domain_not_allowed"); }
        var result = await AddLink(h, actor, p.Id, directory.Subject);
        if (result != "Success") return Problem(h, 409, result);
        return Results.Ok((await LinksOf(db, actor.Id, h.RequestAborted)).Single(x => x.ProviderId == p.Id));
    }

    private static async Task<IResult> UnlinkOwn(HttpContext h, Guid linkId)
    {
        var (actor, failure) = await OwnCommand(h, linkId);
        if (actor == null) return failure!;
        var (status, code) = await RemoveLink(h, actor.Id, linkId, actor.Id, requireRemainingMethod: true);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "ExternalLink", code, resourceId: linkId);
        return status == 204 ? Results.NoContent() : Problem(h, status, code);
    }

    // Removes a link of `account` (tenant from the request context) and revokes that account's open sessions opened through the
    // provider (except the caller's current session). requireRemainingMethod: the account must keep a password or another link.
    internal static async Task<(int Status, string Code)> RemoveLink(HttpContext h, Guid account, Guid linkId, Guid by, bool requireRemainingMethod)
    {
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var link = await db.ExternalLogins.SingleOrDefaultAsync(l => l.Id == linkId && l.AccountId == account, h.RequestAborted);
        if (link == null) return (404, "resource_not_found");
        if (requireRemainingMethod)
        {
            var password = await db.LocalCredentials.AnyAsync(c => c.AccountId == account && c.PasswordHash != null && c.Status == "Active", h.RequestAborted);
            var others = await db.ExternalLogins.AnyAsync(l => l.AccountId == account && l.Id != linkId, h.RequestAborted);
            if (!password && !others) return (409, "last_sign_in_method");
        }
        var now = h.UtcNow();
        var current = Guid.TryParse(h.User.FindFirst(LocalIdentityClaims.SessionId)?.Value, out var sid) ? sid : Guid.Empty;
        var sessions = await db.UserSessions.Where(s => s.AccountId == account && s.ProviderId == link.ProviderId && s.RevokedAt == null && s.ExpiresAt > now && s.Id != current)
            .Take(200).ToArrayAsync(h.RequestAborted);
        foreach (var s in sessions)
        {
            s.RevokedAt = now; s.RevokedBy = by.ToString("D");
            s.RevocationReason = by == account ? "UserRevoked" : "AdminRevoked";
        }
        db.ExternalLogins.Remove(link);
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return (409, "conflict_changed"); }
        return (204, "Success");
    }
}
