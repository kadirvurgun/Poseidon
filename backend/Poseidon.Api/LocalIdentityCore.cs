using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 shared core. Every sign-in method (password, OIDC, LDAP, impersonation) ends in SessionIssuer, which applies
// the same membership admission as the former OIDC OnTokenValidated path and issues the BFF cookie with a server session row.

public static class LocalIdentityClaims
{
    public const string SessionId = "poseidon:sid";
    public const string Method = "poseidon:amr";
    public const string Impersonator = "poseidon:imp";
    public const string ImpersonationId = "poseidon:impid";
}

// System database contexts for identity flows that run before an actor exists (sign-in, reset, verification, mail dispatch).
// Never constructed from request-supplied tenant ids: the tenant always comes from a credential/token/provider row.
public sealed class IdentityDatabase(IConfiguration configuration, IHostEnvironment environment)
{
    public const string Actor = "system:identity";

    private string Connection() => OperatorSecretReferences.Database(configuration, environment) is { Length: > 0 } c ? c : throw new AuditUnavailableException();

    public PoseidonDbContext ForTenant(Guid tenantId, string correlationId) =>
        new(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(Connection()).Options, tenantId,
            new ActorContext(Actor, "System", correlationId, Source: "Identity"));

    // Cross-tenant lookup context (query filters must be ignored explicitly per query). Read-only by convention: callers
    // locate one row by a server-validated key (normalized login, token hash, provider id) and then switch to ForTenant.
    public PoseidonDbContext Locator(string correlationId) => ForTenant(Guid.Empty, correlationId);

    // WP-B: a tenant context attributed to the signed-in user (account self-service) or an administrator (identity
    // administration). The actor is the server-resolved TrustedActor, never request input; Source is not "WebCommand", so
    // the S1 web-command provenance rule does not apply (the endpoint checks permission and write attribution itself).
    public PoseidonDbContext As(Guid tenantId, ActorContext actor) =>
        new(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(Connection()).Options, tenantId, actor);
}

// Effective tenant identity policy: the latest Approved revision, otherwise the secure defaults.
public static class IdentityPolicyReader
{
    public static async Task<IdentityPolicySettings> ReadAsync(PoseidonDbContext db, CancellationToken ct)
    {
        var approved = await db.IdentityPolicyRevisions.AsNoTracking().Where(r => r.State == "Approved")
            .OrderByDescending(r => r.Revision).FirstOrDefaultAsync(ct);
        return approved?.ToSettings() ?? LocalIdentityPolicy.Defaults;
    }
}

// Data Protection for identity secrets (TOTP secret, provider client secret / LDAP bind password, mail payloads).
public sealed class IdentitySecrets(IDataProtectionProvider provider)
{
    private readonly IDataProtector totp = provider.CreateProtector("Poseidon.Identity.Totp.v1");
    private readonly IDataProtector providerSecret = provider.CreateProtector("Poseidon.Identity.ProviderSecret.v1");
    private readonly IDataProtector mail = provider.CreateProtector("Poseidon.Identity.Mail.v1");
    private readonly IDataProtector pending = provider.CreateProtector("Poseidon.Identity.PendingSignIn.v1");

    public string ProtectTotp(byte[] secret) => totp.Protect(Convert.ToBase64String(secret));
    public byte[]? UnprotectTotp(string? value)
    {
        if (value == null) return null;
        try { return Convert.FromBase64String(totp.Unprotect(value)); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    public string ProtectProviderSecret(string secret) => providerSecret.Protect(secret);
    public string? UnprotectProviderSecret(string? value)
    {
        if (value == null) return null;
        try { return providerSecret.Unprotect(value); }
        catch (System.Security.Cryptography.CryptographicException) { return null; }
    }

    public string ProtectMail(IdentityMailPayload payload) => mail.Protect(JsonSerializer.Serialize(payload));
    public IdentityMailPayload? UnprotectMail(string? value)
    {
        if (value == null) return null;
        try { return JsonSerializer.Deserialize<IdentityMailPayload>(mail.Unprotect(value)); }
        catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JsonException) { return null; }
    }

    // Short-lived pending sign-in (password accepted, second factor outstanding) or external sign-in state (OIDC nonce/PKCE).
    public ITimeLimitedDataProtector Pending => pending.ToTimeLimitedDataProtector();
}

// Recipient, language and the link or code; protected at rest and dropped when the mail is sent or fails.
public sealed record IdentityMailPayload(string To, string Language, string? Link, string? Code, string? DisplayName);

public static class IdentityMailOutbox
{
    // Adds a queued mail in the caller's unit of work (same SaveChanges/transaction as the token it carries).
    public static IdentityMail Enqueue(PoseidonDbContext db, IdentitySecrets secrets, Guid tenantId, Guid accountId, string kind,
        IdentityMailPayload payload, DateTimeOffset now)
    {
        if (!LocalIdentityStorage.MailKinds.Contains(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        var mail = new IdentityMail
        {
            TenantId = tenantId, Id = Guid.NewGuid(), AccountId = accountId, Kind = kind, ProtectedPayload = secrets.ProtectMail(payload),
            State = "Queued", Attempts = 0, NextAttemptAt = now, CreatedAt = now
        };
        db.IdentityMails.Add(mail);
        return mail;
    }
}

// SessionId (WP-B): a pre-allocated id for the new session row (the impersonation record names it before the session exists).
// ResumeSessionId (WP-B): re-issue the cookie for an EXISTING, still valid session row of the same account (ending an
// impersonation returns the impersonator to the origin session) instead of creating a new row.
public sealed record SignInGrant(Guid TenantId, Guid AccountId, string Method, string? MfaMethod = null, Guid? ProviderId = null,
    Guid? ImpersonationId = null, Guid? ImpersonatorAccountId = null, DateTimeOffset? NotAfter = null, Guid? SessionId = null,
    Guid? ResumeSessionId = null, string? IdTokenHint = null);

public enum SignInOutcome { SignedIn, MembershipUnavailable, Unavailable }

public sealed class SessionIssuer(ActorResolver actors, ProvisionedIdentityLocator locator,
    MembershipStateReader states, IdentityDatabase databases, SecurityAudit audit, TimeProvider clock)
{
    public static ClaimsPrincipal LocalIdentity(Guid accountId) => new(new ClaimsIdentity(
        [new Claim("sub", accountId.ToString("D")), new Claim("iss", LocalIdentityPolicy.LocalIssuer)], FoundationIdentity.Cookie));

    // Admission is identical to the former OIDC path: operator entry first, then an admin-provisioned binding; a persisted
    // suspended/revoked membership, identity conflict or missing grant refuses; the access revision is stamped.
    public async Task<SignInOutcome> IssueAsync(HttpContext http, SignInGrant grant)
    {
        var validated = LocalIdentity(grant.AccountId);
        var actor = actors.Resolve(validated);
        var identity = actors.ConfiguredIdentityFor(validated)
            ?? await locator.FindAsync(LocalIdentityPolicy.LocalIssuer, grant.AccountId.ToString("D"), http.TraceIdentifier, http.RequestAborted);
        if (identity == null || identity.TenantId != grant.TenantId || identity.ActorId != grant.AccountId ||
            !identity.Provisioned && (actor == null || !actor.Permissions.Contains("directory.read")))
            return SignInOutcome.MembershipUnavailable;
        var persisted = await states.ReadAsync(identity, http.TraceIdentifier, http.RequestAborted);
        if (persisted != null && (persisted.IdentityConflict || persisted.Status != MembershipStatus.Active) ||
            identity.Provisioned && (persisted?.Grant is not { } g || !ActorResolver.TrustedPermissions(g.Permissions).Contains("directory.read")))
            return SignInOutcome.MembershipUnavailable;

        var now = clock.GetUtcNow();
        await using var db = databases.ForTenant(grant.TenantId, http.TraceIdentifier);
        var policy = await IdentityPolicyReader.ReadAsync(db, http.RequestAborted);
        // WP-B: the cookie slides with use (idle window = policy session minutes, U-03); the server row carries the absolute
        // end (FoundationIdentity.SessionAbsoluteLifetime, or the impersonation time box), enforced by UserSessionGate.
        var idle = TimeSpan.FromMinutes(Math.Clamp(policy.SessionMinutes, 5, 720));
        UserSession session;
        if (grant.ResumeSessionId is { } resume)
        {
            var existing = await db.UserSessions.AsNoTracking().SingleOrDefaultAsync(s => s.Id == resume, http.RequestAborted);
            if (existing == null || existing.AccountId != grant.AccountId || existing.RevokedAt != null || existing.ExpiresAt <= now || existing.ImpersonationId != null)
                return SignInOutcome.MembershipUnavailable;
            session = existing;
        }
        else
        {
            var absolute = now + FoundationIdentity.SessionAbsoluteLifetime;
            if (grant.NotAfter is { } notAfter && notAfter < absolute) absolute = notAfter;
            if (absolute <= now) return SignInOutcome.MembershipUnavailable;
            session = new UserSession
            {
                TenantId = grant.TenantId, Id = grant.SessionId ?? Guid.NewGuid(), AccountId = grant.AccountId, Method = grant.Method, MfaMethod = grant.MfaMethod,
                ProviderId = grant.ProviderId, CreatedAt = now, LastSeenAt = now, ExpiresAt = absolute, ImpersonationId = grant.ImpersonationId,
                ClientLabel = ClientLabel(http.Request.Headers.UserAgent.ToString())
            };
            db.UserSessions.Add(session);
            var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == grant.AccountId, http.RequestAborted);
            if (credential != null && grant.ImpersonationId == null) credential.LastSignInAt = now;
            await db.SaveChangesAsync(http.RequestAborted);
        }
        var expires = now + idle < session.ExpiresAt ? now + idle : session.ExpiresAt;

        List<Claim> claims = [
            new("sub", grant.AccountId.ToString("D")), new("iss", LocalIdentityPolicy.LocalIssuer),
            new(ClaimTypes.NameIdentifier, identity.ActorId.ToString("D")),
            new(MembershipSession.AccessRevisionClaim, (persisted?.AccessRevision ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new(LocalIdentityClaims.SessionId, session.Id.ToString("D")), new(LocalIdentityClaims.Method, session.Method),
            FoundationIdentity.SessionStarted(session.CreatedAt)
        ];
        if (identity.Provisioned)
        {
            claims.Add(new Claim(ActorResolver.ProvisionedTenantClaim, identity.TenantId.ToString("D")));
            claims.Add(new Claim(ActorResolver.SessionSourceClaim, ActorResolver.ProvisionedSource));
        }
        if (grant.ImpersonatorAccountId is { } impersonator && grant.ImpersonationId is { } impersonation)
        {
            claims.Add(new Claim(LocalIdentityClaims.Impersonator, impersonator.ToString("D")));
            claims.Add(new Claim(LocalIdentityClaims.ImpersonationId, impersonation.ToString("D")));
        }
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, FoundationIdentity.Cookie));
        // An impersonated session never slides past its time box; any other session slides within its row's absolute end.
        var properties = new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = expires, IsPersistent = false, AllowRefresh = grant.ImpersonationId == null };
        // SEC-HARDENING-20261225: the external provider's ID token rides in the protected (encrypted, HttpOnly) cookie only, as the
        // id_token_hint for ending the provider session at sign-out. It is never stored server-side or logged.
        if (grant.IdTokenHint is { Length: > 0 and <= ExternalIdentityProtocol.MaxIdTokenHintLength } hint && grant.ImpersonationId == null)
            properties.Items[ExternalIdentityProtocol.IdTokenHintItem] = hint;
        await http.SignInAsync(FoundationIdentity.Cookie, principal, properties);
        await audit.WriteAsync(http, grant.ImpersonationId != null ? "Impersonation" : "Login", grant.ImpersonationId != null ? "Started" : "Success", principal, session.Id);
        return SignInOutcome.SignedIn;
    }

    // Coarse browser/OS label only (no version, no IP): enough for "your sessions" without fingerprinting.
    public static string? ClientLabel(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent)) return null;
        var ua = userAgent;
        var browser = ua.Contains("Edg/", StringComparison.Ordinal) ? "Edge" : ua.Contains("Firefox/", StringComparison.Ordinal) ? "Firefox" :
            ua.Contains("Chrome/", StringComparison.Ordinal) ? "Chrome" : ua.Contains("Safari/", StringComparison.Ordinal) ? "Safari" : "Browser";
        var os = ua.Contains("Windows", StringComparison.Ordinal) ? "Windows" : ua.Contains("Android", StringComparison.Ordinal) ? "Android" :
            ua.Contains("iPhone", StringComparison.Ordinal) || ua.Contains("iPad", StringComparison.Ordinal) ? "iOS" :
            ua.Contains("Mac OS", StringComparison.Ordinal) ? "macOS" : ua.Contains("Linux", StringComparison.Ordinal) ? "Linux" : "Other";
        return browser + " / " + os;
    }
}
