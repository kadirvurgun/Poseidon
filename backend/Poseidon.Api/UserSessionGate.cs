using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-B (IDN-05, IDN-06). Runs right after MembershipSessionGate.
// 1. A POSEIDON cookie session must carry exactly one server session id (poseidon:sid) whose UserSessions row belongs to the
//    same account, is not revoked and has not passed its absolute end; otherwise the request becomes anonymous and the cookie
//    is removed (fail closed). LastSeenAt is refreshed at most once a minute. A row past its end is closed as Expired.
// 2. An impersonated session is read-only: every POST/PUT/PATCH/DELETE under /api/v1 except ending the impersonation and
//    logout is refused with 403 impersonation_read_only and audited.
public sealed class UserSessionGate(RequestDelegate next)
{
    public static readonly TimeSpan LastSeenThrottle = TimeSpan.FromSeconds(60);
    public const string EndImpersonationPath = "/api/v1/auth/impersonation/end";
    public const string LogoutPath = "/api/v1/auth/logout";

    // Pure rule (unit-tested): what an impersonated session may still do.
    public static bool AllowedWhileImpersonating(string method, PathString path)
    {
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method)) return true;
        if (!path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase)) return true;
        return path.Equals(EndImpersonationPath, StringComparison.OrdinalIgnoreCase) || path.Equals(LogoutPath, StringComparison.OrdinalIgnoreCase);
    }

    public async Task InvokeAsync(HttpContext context, ActorResolver actors, IdentityDatabase databases, SecurityAudit audit, TimeProvider clock)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true && actors.SessionIdentityFor(user) is { } identity &&
            (user.Identity.AuthenticationType == FoundationIdentity.Cookie || user.HasClaim(c => c.Type == LocalIdentityClaims.SessionId)))
        {
            var valid = false;
            try { valid = await CheckAsync(context, user, identity, databases, clock); }
            catch (Exception ex) when (MembershipSessionGate.StateUnavailable(ex))
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity());
                if (context.Response.HasStarted) throw;
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new { code = "service_unavailable", correlationId = context.TraceIdentifier }, context.RequestAborted);
                return;
            }
            if (!valid)
            {
                await audit.WriteAsync(context, "SessionRevalidation", "session_revoked");
                if (!context.Response.HasStarted) await context.SignOutAsync(FoundationIdentity.Cookie);
                context.User = new ClaimsPrincipal(new ClaimsIdentity());
            }
            else if (ActorResolver.Impersonator(user) != null && !AllowedWhileImpersonating(context.Request.Method, context.Request.Path))
            {
                await audit.WriteAsync(context, "Impersonation", "impersonation_read_only");
                await IdentityHttp.Problem(context, 403, "impersonation_read_only").ExecuteAsync(context);
                return;
            }
        }
        await next(context);
    }

    private static async Task<bool> CheckAsync(HttpContext context, ClaimsPrincipal user, ConfiguredIdentity identity, IdentityDatabase databases, TimeProvider clock)
    {
        if (IdentityHttp.SessionId(user) is not { } sessionId) return false;
        var impersonation = user.FindAll(LocalIdentityClaims.ImpersonationId).ToArray();
        var impersonationId = IdentityHttp.ImpersonationId(user);
        if (impersonation.Length > 1 || impersonation.Length == 1 && impersonationId == null) return false;
        await using var db = databases.ForTenant(identity.TenantId, context.TraceIdentifier);
        var row = await db.UserSessions.SingleOrDefaultAsync(s => s.Id == sessionId, context.RequestAborted);
        var now = clock.GetUtcNow();
        if (row == null || row.AccountId != identity.ActorId || row.RevokedAt != null || row.ImpersonationId != impersonationId) return false;
        if (row.ExpiresAt <= now)
        {
            row.RevokedAt = now; row.RevokedBy = IdentityDatabase.Actor; row.RevocationReason = "Expired";
            if (row.ImpersonationId is { } id && await db.Impersonations.SingleOrDefaultAsync(i => i.Id == id && i.EndedAt == null, context.RequestAborted) is { } record)
            { record.EndedAt = now; record.EndReason = "Expired"; }
            await SaveQuietly(db, context.RequestAborted);
            return false;
        }
        if (now - row.LastSeenAt >= LastSeenThrottle)
        {
            row.LastSeenAt = now;
            await SaveQuietly(db, context.RequestAborted);
        }
        return true;
    }

    // A concurrent request may have refreshed or revoked the same row first; the next request reads the outcome.
    private static async Task SaveQuietly(PoseidonDbContext db, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { }
    }
}
