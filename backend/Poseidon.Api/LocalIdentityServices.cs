using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Security;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-B shared services: tenancy mode, account authority lookup, sign-in rate limits, the pending (second
// factor / forced password change) state and password-setting rules. No password, code, token, login or e-mail is logged.

// Marks an identity endpoint that runs WITHOUT a trusted actor (sign-in, reset, verification, invitation acceptance): the
// inline S1 critical-write gate in Startup admits it, because its tenant and attribution come from a server-located
// credential, token or invitation row, never from the caller.
public sealed class AnonymousIdentityOperation;

public sealed record TenancyState(string Mode, Guid? DefaultTenantId);

// identity.PlatformSettings (single row) or, without a row, configuration Platform:TenancyMode (default SingleTenant).
// Cached for 30 seconds; a database failure falls back to configuration without caching.
public sealed class PlatformTenancy(IdentityDatabase databases, IConfiguration configuration, TimeProvider clock)
{
    private TenancyState? cached;
    private DateTimeOffset cachedAt;

    public TenancyState Configured()
    {
        var mode = configuration["Platform:TenancyMode"];
        return new(LocalIdentityStorage.TenancyModes.Contains(mode) ? mode! : LocalIdentityStorage.SingleTenant, null);
    }

    public async Task<TenancyState> ReadAsync(string correlationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        if (cached != null && now - cachedAt < TimeSpan.FromSeconds(30)) return cached;
        try
        {
            await using var db = databases.Locator(correlationId);
            var row = await db.PlatformSettings.IgnoreQueryFilters().AsNoTracking().Where(p => p.Singleton).Select(p => new { p.TenancyMode, p.DefaultTenantId })
                .SingleOrDefaultAsync(ct);
            cached = row == null ? Configured() : new TenancyState(row.TenancyMode, row.DefaultTenantId);
            cachedAt = now;
            return cached;
        }
        catch (Exception ex) when (MembershipSessionGate.StateUnavailable(ex)) { return Configured(); }
    }
    // WP-C: tenant of the public sign-in page.
    // Row first (operator-managed), then Platform:TenancyMode (default SingleTenant). SingleTenant: the row's default tenant,
    // else Platform:DefaultTenantCode, else the only tenant. MultiTenant: org (Tenant.Code, case-insensitive) only.
    public async Task<SignInTenant> ResolveAsync(string? org, string correlationId, CancellationToken ct)
    {
        await using var db = databases.Locator(correlationId);
        var row = await db.PlatformSettings.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(ct);
        var mode = row?.TenancyMode ?? configuration["Platform:TenancyMode"] switch
        {
            null or "" => LocalIdentityStorage.SingleTenant,
            var v when LocalIdentityStorage.TenancyModes.Contains(v) => v,
            _ => throw new InvalidOperationException("Platform:TenancyMode is outside its closed contract.")
        };
        Tenant? tenant;
        if (mode == LocalIdentityStorage.SingleTenant)
        {
            var code = configuration["Platform:DefaultTenantCode"];
            tenant = row != null ? await db.Tenants.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(t => t.Id == row.DefaultTenantId, ct)
                : !string.IsNullOrWhiteSpace(code) ? await ByCode(db, code, ct)
                : (await db.Tenants.IgnoreQueryFilters().AsNoTracking().Take(2).ToArrayAsync(ct)) is [var only] ? only : null;
        }
        else tenant = ValidOrg(org) ? await ByCode(db, org!, ct) : null;
        return new SignInTenant(mode, tenant?.Id, tenant?.Name);
    }

    public static bool ValidOrg(string? org) => org is { Length: >= 1 and <= 64 } && org.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private static Task<Tenant?> ByCode(PoseidonDbContext db, string code, CancellationToken ct)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return db.Tenants.IgnoreQueryFilters().AsNoTracking().Where(t => t.Code.ToLower() == normalized).SingleOrDefaultAsync(ct);
    }

}

// Current authority of an account for a sign-in decision (MFA "RequiredForAdmins", impersonation bounds, administration
// bounds). Same admission as SessionIssuer: the operator entry (Issuer urn:poseidon:local, Subject = account id) first, then
// an admin-provisioned binding; a suspended/revoked/conflicting membership or a missing grant has no authority (null).
public sealed record AccountAuthority(Guid TenantId, Guid AccountId, string[] Permissions, bool Provisioned);

public sealed class LocalAccountAuthority(FederationSettings settings, ProvisionedIdentityLocator locator, MembershipStateReader states)
{
    public async Task<AccountAuthority?> ResolveAsync(Guid tenantId, Guid accountId, string correlationId, CancellationToken ct)
    {
        var subject = accountId.ToString("D");
        var configured = settings.Memberships.Where(m => m.Issuer == LocalIdentityPolicy.LocalIssuer && m.Subject == subject).Take(2).ToArray();
        if (configured.Length > 1) return null;
        if (configured.Length == 1)
        {
            var m = configured[0];
            if (m.ActorId != accountId || m.TenantId != tenantId) return null;
            var snapshot = await states.ReadAsync(new ConfiguredIdentity(m.Issuer, m.Subject, m.ActorId, m.TenantId), correlationId, ct);
            if (snapshot != null && (snapshot.IdentityConflict || snapshot.Status != MembershipStatus.Active)) return null;
            var permissions = ActorResolver.ConfiguredPermissions(m);
            return permissions.Contains("directory.read") ? new(tenantId, accountId, permissions, false) : null;
        }
        var identity = await locator.FindAsync(LocalIdentityPolicy.LocalIssuer, subject, correlationId, ct);
        if (identity == null || identity.TenantId != tenantId || identity.ActorId != accountId) return null;
        var persisted = await states.ReadAsync(identity, correlationId, ct);
        if (persisted is not { IdentityConflict: false, Status: MembershipStatus.Active, Grant: { } grant }) return null;
        // Same expansion as the per-request actor (ActorResolver.Provisioned): a system administrator grant follows the current catalog.
        var effective = ActorResolver.TrustedPermissions([.. ActorResolver.GrantPermissions(grant), .. persisted.RolePermissions]);
        return effective.Contains("directory.read") ? new(tenantId, accountId, effective, true) : null;
    }

    // SEC-HARDENING-20261225: every permission the account holds OR would hold again once reactivated (lifecycle status ignored),
    // used to bound identity administration of an account that currently resolves to no authority (suspended, revoked, no
    // directory.read). Null when the account has no membership grant at all in this tenant (nothing to exceed).
    public async Task<string[]?> LatentPermissionsAsync(Guid tenantId, Guid accountId, string correlationId, CancellationToken ct)
    {
        var subject = accountId.ToString("D");
        var configured = settings.Memberships.Where(m => m.Issuer == LocalIdentityPolicy.LocalIssuer && m.Subject == subject).ToArray();
        if (configured.Length > 0)
            return [.. configured.Where(m => m.TenantId == tenantId && m.ActorId == accountId).SelectMany(ActorResolver.ConfiguredPermissions).Distinct(StringComparer.Ordinal)];
        var identity = await locator.FindAsync(LocalIdentityPolicy.LocalIssuer, subject, correlationId, ct);
        if (identity == null || identity.TenantId != tenantId || identity.ActorId != accountId) return null;
        var persisted = await states.ReadAsync(identity, correlationId, ct);
        return persisted?.Grant is not { } grant ? null : ActorResolver.TrustedPermissions([.. ActorResolver.GrantPermissions(grant), .. persisted.RolePermissions]);
    }
}

// Technical abuse guards (not approved quotas), keyed-HMAC partitions like every RATE-LIMIT-01 policy.
public sealed class IdentityRateLimiter(SharedRateLimiter limiter)
{
    public static readonly RateLimitPolicy PasswordPolicy = new("auth.password", 10, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy SecondFactorPolicy = new("auth.mfa", 10, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy EmailCodePolicy = new("auth.mfa.email", 5, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy RecoveryPolicy = new("auth.recovery", 5, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy TokenPolicy = new("auth.token", 20, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy AccountMailPolicy = new("account.mail", 5, TimeSpan.FromMinutes(15));

    public Task<RateLimitDecision> PasswordAsync(HttpContext h, string login) =>
        limiter.AcquireAsync(PasswordPolicy, [LoginRateLimiter.Network(h.Connection.RemoteIpAddress), login], h.RequestAborted);
    public Task<RateLimitDecision> SecondFactorAsync(HttpContext h, Guid account) =>
        limiter.AcquireAsync(SecondFactorPolicy, [account.ToString("D")], h.RequestAborted);
    public Task<RateLimitDecision> EmailCodeAsync(HttpContext h, Guid account) =>
        limiter.AcquireAsync(EmailCodePolicy, [account.ToString("D")], h.RequestAborted);
    public Task<RateLimitDecision> RecoveryAsync(HttpContext h, string login) =>
        limiter.AcquireAsync(RecoveryPolicy, [LoginRateLimiter.Network(h.Connection.RemoteIpAddress), login], h.RequestAborted);
    public Task<RateLimitDecision> TokenAsync(HttpContext h) =>
        limiter.AcquireAsync(TokenPolicy, [LoginRateLimiter.Network(h.Connection.RemoteIpAddress)], h.RequestAborted);
    public Task<RateLimitDecision> AccountMailAsync(HttpContext h, Guid account) =>
        limiter.AcquireAsync(AccountMailPolicy, [account.ToString("D")], h.RequestAborted);
}

// Password accepted, something still outstanding: the second factor ("mfa"), an authenticator enrolment the policy requires
// ("mfa_enroll") or a forced password change ("change_password"). Protected and time-limited (5 minutes) with the identity
// Data Protection purpose; the cookie is HttpOnly, Secure, SameSite=Strict, host-only.
public sealed record PendingSignIn(Guid AccountId, Guid TenantId, string Stage, string[] Methods, int Attempts, bool EmailChecked = true,
    string Method = "Password", Guid? ProviderId = null);

public static class PendingSignInCookie
{
    public const string Name = "__Host-poseidon-mfa";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public const int MaxAttempts = 5;
    public const string StageMfa = "mfa";
    public const string StageEnroll = "mfa_enroll";
    public const string StageChangeCredential = "change_password";

    public static void Write(HttpContext h, IdentitySecrets secrets, PendingSignIn state)
    {
        var value = secrets.Pending.Protect(JsonSerializer.Serialize(state), Lifetime);
        h.Response.Cookies.Append(Name, value, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", IsEssential = true, MaxAge = Lifetime
        });
    }

    public static PendingSignIn? Read(HttpContext h, IdentitySecrets secrets)
    {
        if (!h.Request.Cookies.TryGetValue(Name, out var value) || string.IsNullOrEmpty(value) || value.Length > 4096) return null;
        try
        {
            var state = JsonSerializer.Deserialize<PendingSignIn>(secrets.Pending.Unprotect(value));
            return state is { Attempts: >= 0 and < MaxAttempts } && state.AccountId != Guid.Empty && state.TenantId != Guid.Empty ? state : null;
        }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JsonException or FormatException) { return null; }
    }

    public static void Clear(HttpContext h) => h.Response.Cookies.Delete(Name, new CookieOptions { Secure = true, SameSite = SameSiteMode.Strict, Path = "/" });
}

// Closed next-step decision after a correct password (pure; unit-tested). Order: forced change, then second factor.
public static class LocalSignInFlow
{
    public const string Done = "done";

    public sealed record Facts(bool MustChangePassword, DateTimeOffset? PasswordChangedAt, bool TotpEnabled, bool EmailOtpEnabled, bool EmailVerified,
        bool HasRecoveryCodes, bool Administrator);

    public sealed record Step(string Next, string[] Methods);

    public static Step Next(IdentityPolicySettings policy, Facts f, DateTimeOffset now)
    {
        if (f.MustChangePassword || LocalIdentityPolicy.PasswordExpired(f.PasswordChangedAt, policy, now))
            return new(PendingSignInCookie.StageChangeCredential, []);
        return SecondFactor(policy, f);
    }

    public static Step SecondFactor(IdentityPolicySettings policy, Facts f)
    {
        var methods = new List<string>();
        if (policy.AllowTotp && f.TotpEnabled) methods.Add("Totp");
        if (policy.AllowEmailOtp && f.EmailOtpEnabled && f.EmailVerified) methods.Add("EmailOtp");
        if (!LocalIdentityPolicy.RequiresMfa(policy, methods.Count > 0, f.Administrator)) return new(Done, []);
        if (methods.Count == 0)
        {
            // Required but not enrolled: e-mail OTP to a verified address when allowed, otherwise authenticator enrolment.
            if (policy.AllowEmailOtp && f.EmailVerified) return new(PendingSignInCookie.StageMfa, ["EmailOtp"]);
            if (policy.AllowTotp) return new(PendingSignInCookie.StageEnroll, ["Totp"]);
            return new("unavailable", []);
        }
        if (f.TotpEnabled && f.HasRecoveryCodes) methods.Add("RecoveryCode");
        return new(PendingSignInCookie.StageMfa, [.. methods]);
    }
}

// Setting a password: tenant policy (length, block list, personal words, composition), then history (current hash and the
// last N policy entries), then the Identity hash. Returns closed codes; empty = accepted.
public sealed class LocalPasswords(PasswordHashing hashing)
{
    public async Task<string[]> RefusalAsync(PoseidonDbContext db, LocalCredential? credential, IdentityPolicySettings policy, string? password,
        string? displayName, CancellationToken ct)
    {
        var errors = LocalIdentityPolicy.ValidatePassword(password, policy, credential?.LoginName, credential?.Email, displayName);
        if (errors.Length > 0 || credential == null) return errors;
        if (credential.PasswordHash != null && hashing.Verify(credential.PasswordHash, password!) != PasswordVerificationResult.Failed) return ["password_reused"];
        if (policy.PasswordHistory > 0)
        {
            var history = await db.PasswordHistory.AsNoTracking().Where(x => x.AccountId == credential.AccountId)
                .OrderByDescending(x => x.CreatedAt).Take(policy.PasswordHistory).Select(x => x.PasswordHash).ToArrayAsync(ct);
            if (history.Any(hash => hashing.Verify(hash, password!) != PasswordVerificationResult.Failed)) return ["password_reused"];
        }
        return [];
    }

    // Sets the new hash, appends it to the history, clears lockout and forced-change state.
    public void Apply(PoseidonDbContext db, LocalCredential credential, IdentityPolicySettings policy, string password, DateTimeOffset now)
    {
        credential.PasswordHash = hashing.Hash(password, policy.PasswordMinLength);
        credential.PasswordChangedAt = now;
        credential.MustChangePassword = false;
        credential.FailedAttempts = 0;
        credential.LockoutEndsAt = null;
        db.PasswordHistory.Add(new PasswordHistoryEntry { TenantId = credential.TenantId, AccountId = credential.AccountId, Id = Guid.NewGuid(),
            PasswordHash = credential.PasswordHash, CreatedAt = now });
    }
}

// Small transport helpers shared by the identity endpoints (anonymous and authenticated).
public static class IdentityHttp
{
    public const int BodyLimit = 4096;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static IResult Problem(HttpContext h, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
            { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = h.TraceIdentifier });

    public static async Task<bool> CsrfValid(HttpContext h)
    {
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }

    // Bounded JSON body with closed members; null = invalid request (never echoed).
    public static async Task<T?> Body<T>(HttpContext h, int limit = BodyLimit) where T : class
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

    public static IResult Limited(HttpContext h, RateLimitDecision decision)
    {
        RateLimitingRuntime.RetryAfter(h, decision);
        return Problem(h, 429, "request_limit");
    }

    public static Guid? SessionId(ClaimsPrincipal user)
    {
        var values = user.FindAll(LocalIdentityClaims.SessionId).ToArray();
        return values.Length == 1 && Guid.TryParseExact(values[0].Value, "D", out var id) ? id : null;
    }

    public static Guid? ImpersonationId(ClaimsPrincipal user)
    {
        var values = user.FindAll(LocalIdentityClaims.ImpersonationId).ToArray();
        return values.Length == 1 && Guid.TryParseExact(values[0].Value, "D", out var id) ? id : null;
    }

    public static ActorContext UserActor(HttpContext h, TrustedActor actor, string source) =>
        new(actor.Id.ToString("D"), "User", h.TraceIdentifier, actor.AuditCapabilities, WebSource(h, actor.RoleContext, source), actor.RoleContext, S1SecurityContract.Command(h));

    // A request that matches an S1 critical-write operation is a current web command: its rows carry Source "WebCommand"
    // with the command provenance, like every other audited web write (PoseidonDbContext enforces User + command + a
    // trusted role snapshot for that source). Other identity requests (sign-in, token use, security observations) keep
    // their own source. A role context that is not a trusted snapshot keeps the fallback so the write is never refused here.
    public static string WebSource(HttpContext h, string? roleContext, string fallback) =>
        S1SecurityContract.Command(h) != null && TrustedRoleSnapshot(roleContext) ? "WebCommand" : fallback;

    private static bool TrustedRoleSnapshot(string? value)
    {
        if (value is not { Length: > 0 and <= 600 }) return false;
        var roles = value.Split(',');
        return roles.Length is > 0 and <= 16 && roles.All(x => x.Length == 36 && Guid.TryParseExact(x, "D", out var id) && id != Guid.Empty) &&
            roles.Distinct(StringComparer.OrdinalIgnoreCase).Count() == roles.Length;
    }

    // Link origin for mails: the operator-configured https origin (InvitationDelivery:PublicBaseUrl), never the request Host.
    public static string? Link(HttpContext h, string path, string token)
    {
        var origin = h.RequestServices.GetRequiredService<InvitationDeliverySettings>().PublicBaseUrl;
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        return origin!.TrimEnd('/') + path + "#token=" + Uri.EscapeDataString(token);
    }
}

// Session revocation shared by logout, password change/reset, MFA change, admin revoke and account disable.
public static class LocalSessions
{
    public static async Task<int> RevokeAsync(PoseidonDbContext db, Guid accountId, string reason, string revokedBy, DateTimeOffset now,
        Guid? except, CancellationToken ct)
    {
        var keep = except ?? Guid.Empty;
        var open = await db.UserSessions.Where(s => s.AccountId == accountId && s.RevokedAt == null && s.Id != keep).ToArrayAsync(ct);
        var sessionIds = open.Select(s => s.Id).ToArray();
        // An impersonation ends with either side: the impersonated session, or every session of the impersonator.
        var impersonations = await db.Impersonations.Where(i => i.EndedAt == null && (sessionIds.Contains(i.SessionId) || i.ImpersonatorAccountId == accountId))
            .ToArrayAsync(ct);
        var impersonated = impersonations.Select(i => i.SessionId).Where(id => !sessionIds.Contains(id) && id != keep).ToArray();
        var all = open.Concat(await db.UserSessions.Where(s => impersonated.Contains(s.Id) && s.RevokedAt == null).ToArrayAsync(ct)).ToArray();
        foreach (var s in all) { s.RevokedAt = now; s.RevokedBy = revokedBy; s.RevocationReason = reason; }
        foreach (var i in impersonations) { i.EndedAt = now; i.EndReason = "Revoked"; }
        return open.Length;
    }
}
