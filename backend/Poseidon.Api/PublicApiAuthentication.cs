using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-08 public read API authentication: a separate scheme used ONLY by the policy "PublicApiRead" on GET /api/v1/public/*. It never becomes the
// default scheme, so a key opens no session route, and a session cookie opens no public route. The presented key names its tenant; the hash is
// looked up in that tenant's context (query filters on, no administrative import). Unknown, expired and revoked keys get one neutral 401.
// Guards: per client network before any lookup, and per key after it (PublicApi:RequestsPerMinute). Every attempt is security-audited.
public static class PublicApiAuthentication
{
    public const string Scheme = "PoseidonApiKey", Policy = "PublicApiRead", AuditAction = "PublicApiRead";
    public const string KeyClaim = "poseidon.api_key", TenantClaim = "poseidon.api_key.tenant", CompanyClaim = "poseidon.api_key.company", ScopeClaim = "poseidon.api_key.scope";
    internal const string RefusalItem = "PublicApiRefusal";

    public static string Actor(Guid key) => "public-api:" + key.ToString("N");

    // The system context of the key's tenant. The writer identity is never used: the public API reads only.
    internal static PoseidonDbContext Context(HttpContext h, Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(h.RequestServices.GetRequiredService<IConfiguration>(), h.RequestServices.GetRequiredService<IHostEnvironment>());
        if (string.IsNullOrWhiteSpace(connection)) throw new AuditUnavailableException();
        return new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant, new ActorContext("system:public-api", "System", h.TraceIdentifier, Source: "PublicApi"),
            qualifiedInputs: h.RequestServices.GetRequiredService<IQualifiedInputRuntime>(), timeProvider: h.RequestServices.GetRequiredService<TimeProvider>());
    }
}

// The caller of a public API request as the scheme authenticated it.
public sealed record PublicApiCaller(Guid KeyId, Guid TenantId, Guid? CompanyId, string[] Scopes)
{
    public static PublicApiCaller? From(ClaimsPrincipal user)
    {
        if (user.Identity is not { IsAuthenticated: true, AuthenticationType: PublicApiAuthentication.Scheme }) return null;
        if (!Guid.TryParse(user.FindFirstValue(PublicApiAuthentication.KeyClaim), out var key) || !Guid.TryParse(user.FindFirstValue(PublicApiAuthentication.TenantClaim), out var tenant)) return null;
        Guid? company = Guid.TryParse(user.FindFirstValue(PublicApiAuthentication.CompanyClaim), out var c) ? c : null;
        return new(key, tenant, company, [.. user.FindAll(PublicApiAuthentication.ScopeClaim).Select(x => x.Value)]);
    }
}

// Technical abuse guards (RATE-LIMIT-01 shared limiter): per client network for every presented key, and per key per minute.
public sealed class PublicApiLimiter(SharedRateLimiter limiter, PublicApiSettings settings)
{
    public static readonly RateLimitPolicy NetworkPolicy = new("public-api.network", 600, TimeSpan.FromMinutes(5));
    private readonly RateLimitPolicy keyPolicy = new("public-api.key", settings.RequestsPerMinute, TimeSpan.FromMinutes(1));
    public Task<RateLimitDecision> NetworkAsync(string network, CancellationToken ct) => limiter.AcquireAsync(NetworkPolicy, ["network", network], ct);
    public Task<RateLimitDecision> KeyAsync(Guid key, CancellationToken ct) => limiter.AcquireAsync(keyPolicy, ["key", key.ToString("N")], ct);
}

public sealed class PublicApiKeyAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization;
        var services = Context.RequestServices; var ct = Context.RequestAborted;
        var audit = services.GetRequiredService<SecurityAudit>(); var limits = services.GetRequiredService<PublicApiLimiter>();
        async Task<AuthenticateResult> Limited(RateLimitDecision decision, Guid? tenant, Guid? key)
        {
            RateLimitingRuntime.RetryAfter(Context, decision); Context.Items[PublicApiAuthentication.RefusalItem] = "request_limit";
            // One audit row per window and network/key (Limited once, LimitedRepeat silent).
            if (decision.Outcome == RateLimitOutcome.Limited)
                await audit.WriteAsync(Context, PublicApiAuthentication.AuditAction, "request_limit", resourceId: key, attributedTenant: key == null ? null : tenant,
                    attributedActor: key is { } k ? PublicApiAuthentication.Actor(k) : null, unverifiedTenant: key == null ? tenant : null);
            return AuthenticateResult.Fail("request_limit");
        }
        var network = await limits.NetworkAsync(LoginRateLimiter.Network(Context.Connection.RemoteIpAddress), ct);
        if (!network.Allowed) return await Limited(network, null, null);
        // A request without a key is refused and audited like a wrong key (this scheme runs only for the /api/v1/public policy).
        if (header.Count != 1 || !PublicApiPolicy.TryParse(PublicApiPolicy.Bearer(header[0]), out var tenant, out var secret))
        {
            Context.Items[PublicApiAuthentication.RefusalItem] = PublicApiPolicy.KeyInvalid;
            await audit.WriteAsync(Context, PublicApiAuthentication.AuditAction, PublicApiPolicy.KeyInvalid);
            return AuthenticateResult.Fail(PublicApiPolicy.KeyInvalid);
        }
        PublicApiKey? key;
        await using (var db = PublicApiAuthentication.Context(Context, tenant))
        {
            var hash = PublicApiPolicy.Hash(secret);
            key = await db.PublicApiKeys.AsNoTracking().SingleOrDefaultAsync(k => k.SecretHash == hash, ct);
        }
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        if (key == null || !PublicApiPolicy.Usable(key.ExpiresAt, key.RevokedAt, now))
        {
            Context.Items[PublicApiAuthentication.RefusalItem] = PublicApiPolicy.KeyInvalid;
            await audit.WriteAsync(Context, PublicApiAuthentication.AuditAction, PublicApiPolicy.KeyInvalid, resourceId: key?.Id, attributedTenant: key == null ? null : tenant,
                attributedActor: key == null ? null : PublicApiAuthentication.Actor(key.Id), unverifiedTenant: key == null ? tenant : null);
            return AuthenticateResult.Fail(PublicApiPolicy.KeyInvalid);
        }
        var perKey = await limits.KeyAsync(key.Id, ct);
        if (!perKey.Allowed) return await Limited(perKey, tenant, key.Id);
        var claims = new List<Claim> { new(PublicApiAuthentication.KeyClaim, key.Id.ToString("D")), new(PublicApiAuthentication.TenantClaim, tenant.ToString("D")) };
        if (key.CompanyId is { } company) claims.Add(new(PublicApiAuthentication.CompanyClaim, company.ToString("D")));
        claims.AddRange((System.Text.Json.JsonSerializer.Deserialize<string[]>(key.ScopesJson) ?? []).Where(PublicApiPolicy.Scopes.Contains).Select(s => new Claim(PublicApiAuthentication.ScopeClaim, s)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, PublicApiAuthentication.Scheme));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, PublicApiAuthentication.Scheme));
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var limited = Context.Items[PublicApiAuthentication.RefusalItem] as string == "request_limit";
        Response.StatusCode = limited ? 429 : 401;
        Response.Headers.CacheControl = "no-store";
        if (!limited) Response.Headers.WWWAuthenticate = "Bearer";
        await Response.WriteAsJsonAsync(new { code = limited ? "request_limit" : PublicApiPolicy.KeyInvalid, correlationId = Context.TraceIdentifier });
    }

    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = 403; Response.Headers.CacheControl = "no-store";
        await Response.WriteAsJsonAsync(new { code = "permission_denied", correlationId = Context.TraceIdentifier });
    }
}
