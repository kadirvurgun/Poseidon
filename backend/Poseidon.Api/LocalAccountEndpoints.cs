using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Security;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-B: account self-service for the signed-in user (52.02 §7). Every write needs antiforgery, is
// attributed to the user (ActorContext Type User, Source AccountSelfService) and goes through the audited SaveChanges path.
// Changing the password or a second factor requires the current password; an impersonated session cannot reach these
// writes (UserSessionGate, read-only).
public sealed record PasswordPolicySummaryDto(int MinLength, int MaxLength, bool RequireUppercase, bool RequireLowercase, bool RequireDigit,
    bool RequireSymbol, int History, string MfaMode, bool AllowTotp, bool AllowEmailOtp, bool MfaRequired);
public sealed record AccountSecurityDto(bool CredentialPresent, bool PasswordSet, DateTimeOffset? PasswordChangedAt, string? Email, bool EmailVerified,
    bool TotpEnabled, bool EmailOtpEnabled, int RecoveryCodesRemaining, bool MustChangePassword, PasswordPolicySummaryDto Policy);
public sealed record AccountPasswordCommand(string? Current, string? New);
public sealed record CurrentPasswordCommand(string? Password);
// SEC-HARDENING-20261225: turning the e-mail code OFF removes a second factor, so it needs the current password like disabling the
// authenticator (a stolen session must not downgrade the account's sign-in). Not needed to turn it on, nor for an account without a password.
public sealed record EmailOtpCommand(bool? Enabled, string? Password = null);
public sealed record RecoveryCodesDto(string[] RecoveryCodes);
public sealed record UserSessionDto(Guid Id, string Method, string? MfaMethod, string? ClientLabel, DateTimeOffset CreatedAt, DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt, bool Current, bool Impersonation);

public static partial class LocalIdentityEndpoints
{
    private const string SelfService = "AccountSelfService";

    private static void MapAccount(IEndpointRouteBuilder app)
    {
        var account = app.MapGroup("/api/v1/account").RequireAuthorization();
        account.MapGet("/security", (Delegate)AccountSecurity).WithName("GetAccountSecurity")
            .WithSummary("Own sign-in security: password state, e-mail verification, second factors, remaining recovery codes and the effective policy summary. No secret is returned.")
            .Produces<AccountSecurityDto>().Produces(401).Produces(503);
        Self(account.MapPost("/password", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ChangePassword(h)), "ChangeAccountPassword",
            "Changes the own password (current password required; policy and history apply). Other sessions are signed out and a notice is mailed. 403 current_password_invalid; 400 password_policy / password_reused.")
            .Accepts<AccountPasswordCommand>("application/json");
        Self(account.MapPost("/mfa/totp/setup", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => SetupTotp(h)), "SetupAccountTotp",
            "Starts authenticator enrolment: returns the otpauth URI and base32 secret once (stored protected, unconfirmed). 409 invalid_state when an authenticator is already enabled.")
            .Produces<TotpSetupDto>();
        Self(account.MapPost("/mfa/totp/confirm", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ConfirmAccountTotp(h)), "ConfirmAccountTotp",
            "Enables the authenticator with a current code and returns 10 recovery codes once.")
            .Accepts<IdentityCodeCommand>("application/json").Produces<RecoveryCodesDto>();
        Self(account.MapPost("/mfa/totp/disable", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => DisableTotp(h)), "DisableAccountTotp",
            "Disables the authenticator (current password required) and removes the recovery codes. 409 mfa_required when the policy requires a second factor that would then be missing.")
            .Accepts<CurrentPasswordCommand>("application/json");
        Self(account.MapPost("/mfa/email", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => SetEmailOtp(h)), "SetAccountEmailOtp",
            "Turns the e-mail sign-in code on or off. Turning it on requires a verified e-mail and a policy that allows it. Turning it off requires the current password when the account has one (403 current_password_invalid).")
            .Accepts<EmailOtpCommand>("application/json");
        Self(account.MapPost("/mfa/recovery-codes", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => RegenerateRecoveryCodes(h)), "RegenerateAccountRecoveryCodes",
            "Replaces the recovery codes (current password and an enabled authenticator required); the 10 new codes are returned once.")
            .Accepts<CurrentPasswordCommand>("application/json").Produces<RecoveryCodesDto>();
        Self(account.MapPost("/email/verification", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ResendVerification(h)), "ResendAccountEmailVerification",
            "Mails a new verification link for the own e-mail address. Always 202 (also when already verified); 429 when throttled.");
        account.MapGet("/sessions", (Delegate)OwnSessions).WithName("ListAccountSessions")
            .WithSummary("Own open sessions (browser family / OS label, created, last seen, end). No IP address or full user agent is kept.")
            .Produces<UserSessionDto[]>().Produces(401).Produces(503);
        Self(account.MapPost("/sessions/{id:guid}/revoke", (Guid id, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => RevokeOwnSession(id, h)), "RevokeAccountSession", "Signs out one own session. 404 when it is not an open own session.");
        Self(account.MapPost("/sessions/revoke-others", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => RevokeOtherSessions(h)), "RevokeOtherAccountSessions", "Signs out every own session except the current one.");
    }

    private static RouteHandlerBuilder Self(RouteHandlerBuilder builder, string name, string description) =>
        builder.WithName(name).WithSummary(name).WithDescription(description).Produces(200).ProducesProblem(400).Produces(401).ProducesProblem(403)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(429).Produces(503);

    private sealed record SelfContext(TrustedActor Actor, PoseidonDbContext Db, LocalCredential? Credential, IdentityPolicySettings Policy) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    private static async Task<(SelfContext? Context, IResult? Failure)> SelfBegin(HttpContext h, bool write)
    {
        var actor = Service<ActorResolver>(h).Resolve(h.User);
        if (actor == null) return (null, IdentityHttp.Problem(h, 401, "authentication_required"));
        if (write && !await IdentityHttp.CsrfValid(h))
        {
            await Audit(h, "AccountProfile", "csrf_invalid");
            return (null, IdentityHttp.Problem(h, 403, "csrf_invalid"));
        }
        var db = Service<IdentityDatabase>(h).As(actor.TenantId, IdentityHttp.UserActor(h, actor, SelfService));
        var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == actor.Id, h.RequestAborted);
        return (new SelfContext(actor, db, credential, await IdentityPolicyReader.ReadAsync(db, h.RequestAborted)), null);
    }

    // The current password, counted like a sign-in attempt (a stolen session cannot brute-force it).
    private static async Task<bool> CurrentPasswordValid(HttpContext h, SelfContext c, string? password)
    {
        var hashing = Service<PasswordHashing>(h);
        var now = Now(h);
        if (c.Credential?.PasswordHash == null || string.IsNullOrEmpty(password) || password.Length > 512) { hashing.VerifyDummy(password); return false; }
        if (!Usable(c.Credential, now)) { hashing.VerifyDummy(password); return false; }
        if (hashing.Verify(c.Credential.PasswordHash, password) != PasswordVerificationResult.Failed) { c.Credential.FailedAttempts = 0; return true; }
        await RegisterFailure(h, c.Db, c.Credential, c.Policy, now);
        return false;
    }

    private static async Task<IResult> CurrentPasswordRefused(HttpContext h, SelfContext c, string action)
    {
        await Audit(h, action, "current_password_invalid", c.Actor.TenantId, c.Actor.Id);
        return IdentityHttp.Problem(h, 403, "current_password_invalid");
    }

    private static bool MfaRequiredFor(SelfContext c, bool enrolledAfter) =>
        LocalIdentityPolicy.RequiresMfa(c.Policy, enrolledAfter, LocalIdentityPolicy.IsAdministrator(c.Actor.Permissions)) && !enrolledAfter;

    private static async Task<IResult> AccountSecurity(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: false);
        if (c == null) return failure!;
        await using var _ = c;
        var credential = c.Credential;
        var remaining = credential == null ? 0 : await c.Db.RecoveryCodes.CountAsync(r => r.AccountId == credential.AccountId && r.UsedAt == null, h.RequestAborted);
        var p = c.Policy;
        var enrolled = credential != null && (credential.TotpEnabledAt != null && p.AllowTotp || credential.EmailOtpEnabled && p.AllowEmailOtp);
        var summary = new PasswordPolicySummaryDto(p.PasswordMinLength, p.PasswordMaxLength, p.RequireUppercase, p.RequireLowercase, p.RequireDigit, p.RequireSymbol,
            p.PasswordHistory, p.MfaMode, p.AllowTotp, p.AllowEmailOtp, LocalIdentityPolicy.RequiresMfa(p, enrolled, LocalIdentityPolicy.IsAdministrator(c.Actor.Permissions)));
        await Audit(h, "AccountProfile", "Success");
        return Results.Ok(new AccountSecurityDto(credential != null, credential?.PasswordHash != null, credential?.PasswordChangedAt, credential?.Email,
            credential?.EmailVerifiedAt != null, credential?.TotpEnabledAt != null, credential?.EmailOtpEnabled == true, remaining,
            credential?.MustChangePassword == true, summary));
    }

    private static async Task<IResult> ChangePassword(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<AccountPasswordCommand>(h);
        if (command is not { New.Length: > 0 and <= 512 } || c.Credential == null) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (!await CurrentPasswordValid(h, c, command.Current)) return await CurrentPasswordRefused(h, c, "PasswordChange");
        var passwords = Service<LocalPasswords>(h);
        var displayName = await c.Db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == c.Actor.Id).Select(p => p.DisplayName).SingleOrDefaultAsync(h.RequestAborted);
        var errors = await passwords.RefusalAsync(c.Db, c.Credential, c.Policy, command.New, displayName, h.RequestAborted);
        if (errors.Length > 0) return await PolicyRefusal(h, "PasswordChange", errors, c.Credential);
        var now = Now(h);
        passwords.Apply(c.Db, c.Credential, c.Policy, command.New!, now);
        await LocalSessions.RevokeAsync(c.Db, c.Actor.Id, "PasswordChanged", c.Actor.Id.ToString("D"), now, IdentityHttp.SessionId(h.User), h.RequestAborted);
        await Mail(h, c.Db, c.Credential, "PasswordChanged", null, null, now);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "PasswordChange", "Success");
        return Results.Ok(new { changed = true });
    }

    private static async Task<IResult> SetupTotp(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        if (c.Credential == null || !c.Policy.AllowTotp) return IdentityHttp.Problem(h, 409, "invalid_state");
        if (c.Credential.TotpEnabledAt != null) { await Audit(h, "MfaEnrollment", "invalid_state"); return IdentityHttp.Problem(h, 409, "invalid_state"); }
        var setup = StartTotp(h, c.Credential);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaEnrollment", "Attempted");
        return Results.Ok(setup);
    }

    private static async Task<IResult> ConfirmAccountTotp(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<IdentityCodeCommand>(h);
        if (command is not { Code.Length: > 0 and <= 32 } || c.Credential == null) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).SecondFactorAsync(h, c.Actor.Id), "MfaEnrollment") is { } limited) return limited;
        var now = Now(h);
        if (ConfirmTotp(h, c.Credential, command.Code, now) == null)
        {
            await Audit(h, "MfaEnrollment", "mfa_failed");
            return IdentityHttp.Problem(h, 400, "mfa_failed");
        }
        var codes = await NewRecoveryCodes(c.Db, c.Credential, now, h.RequestAborted);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaEnrollment", "Success");
        return Results.Ok(new RecoveryCodesDto(codes));
    }

    private static async Task<IResult> DisableTotp(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<CurrentPasswordCommand>(h);
        if (command == null || c.Credential?.TotpSecret == null) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (!await CurrentPasswordValid(h, c, command.Password)) return await CurrentPasswordRefused(h, c, "MfaEnrollment");
        if (MfaRequiredFor(c, c.Credential.EmailOtpEnabled && c.Policy.AllowEmailOtp && c.Credential.EmailVerifiedAt != null))
        { await Audit(h, "MfaEnrollment", "mfa_required"); return IdentityHttp.Problem(h, 409, "mfa_required"); }
        c.Credential.TotpSecret = null; c.Credential.TotpEnabledAt = null; c.Credential.TotpLastStep = null;
        c.Db.RecoveryCodes.RemoveRange(await c.Db.RecoveryCodes.Where(r => r.AccountId == c.Actor.Id).ToArrayAsync(h.RequestAborted));
        await LocalSessions.RevokeAsync(c.Db, c.Actor.Id, "MfaChanged", c.Actor.Id.ToString("D"), Now(h), IdentityHttp.SessionId(h.User), h.RequestAborted);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaEnrollment", "Ended");
        return Results.Ok(new { totpEnabled = false });
    }

    private static async Task<IResult> SetEmailOtp(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<EmailOtpCommand>(h);
        if (command?.Enabled is not { } enabled || c.Credential == null) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (!enabled && c.Credential.EmailOtpEnabled && c.Credential.PasswordHash != null && !await CurrentPasswordValid(h, c, command.Password))
            return await CurrentPasswordRefused(h, c, "MfaEnrollment");
        if (enabled && (!c.Policy.AllowEmailOtp || c.Credential.EmailVerifiedAt == null))
        { await Audit(h, "MfaEnrollment", "email_unverified"); return IdentityHttp.Problem(h, 409, c.Credential.EmailVerifiedAt == null ? "email_unverified" : "invalid_state"); }
        if (!enabled && MfaRequiredFor(c, c.Credential.TotpEnabledAt != null && c.Policy.AllowTotp))
        { await Audit(h, "MfaEnrollment", "mfa_required"); return IdentityHttp.Problem(h, 409, "mfa_required"); }
        if (c.Credential.EmailOtpEnabled != enabled)
        {
            c.Credential.EmailOtpEnabled = enabled;
            await c.Db.SaveChangesAsync(h.RequestAborted);
        }
        await Audit(h, "MfaEnrollment", enabled ? "Success" : "Ended");
        return Results.Ok(new { emailOtpEnabled = enabled });
    }

    private static async Task<IResult> RegenerateRecoveryCodes(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<CurrentPasswordCommand>(h);
        if (command == null || c.Credential?.TotpEnabledAt == null) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (!await CurrentPasswordValid(h, c, command.Password)) return await CurrentPasswordRefused(h, c, "MfaEnrollment");
        var codes = await NewRecoveryCodes(c.Db, c.Credential, Now(h), h.RequestAborted);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaEnrollment", "Success");
        return Results.Ok(new RecoveryCodesDto(codes));
    }

    private static async Task<IResult> ResendVerification(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).AccountMailAsync(h, c.Actor.Id), "EmailVerification") is { } limited) return limited;
        if (c.Credential is { EmailVerifiedAt: null, Status: "Active" } credential)
        {
            var queued = await QueueVerification(h, c.Db, credential, c.Policy, Now(h));
            if (queued) await c.Db.SaveChangesAsync(h.RequestAborted);
            await Audit(h, "EmailVerification", queued ? "Attempted" : "Unavailable");
        }
        return Results.Accepted();
    }

    internal static UserSessionDto SessionView(UserSession s, Guid? current) =>
        new(s.Id, s.Method, s.MfaMethod, s.ClientLabel, s.CreatedAt, s.LastSeenAt, s.ExpiresAt, s.Id == current, s.ImpersonationId != null);

    private static async Task<IResult> OwnSessions(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: false);
        if (c == null) return failure!;
        await using var _ = c;
        var now = Now(h);
        var rows = await c.Db.UserSessions.AsNoTracking().Where(s => s.AccountId == c.Actor.Id && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastSeenAt).Take(100).ToArrayAsync(h.RequestAborted);
        await Audit(h, "Session", "Success");
        var current = IdentityHttp.SessionId(h.User);
        return Results.Ok(rows.Select(s => SessionView(s, current)).ToArray());
    }

    private static async Task<IResult> RevokeOwnSession(Guid id, HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var row = await c.Db.UserSessions.SingleOrDefaultAsync(s => s.Id == id && s.AccountId == c.Actor.Id && s.RevokedAt == null, h.RequestAborted);
        if (row == null) { await Audit(h, "SessionRevoke", "resource_not_found"); return IdentityHttp.Problem(h, 404, "resource_not_found"); }
        var now = Now(h);
        row.RevokedAt = now; row.RevokedBy = c.Actor.Id.ToString("D"); row.RevocationReason = "UserRevoked";
        if (row.ImpersonationId is { } imp && await c.Db.Impersonations.SingleOrDefaultAsync(i => i.Id == imp && i.EndedAt == null, h.RequestAborted) is { } record)
        { record.EndedAt = now; record.EndReason = "Revoked"; }
        try { await c.Db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { return IdentityHttp.Problem(h, 409, "conflict_changed"); }
        await Audit(h, "SessionRevoke", "Success", resource: id);
        return Results.Ok(new { revoked = 1 });
    }

    private static async Task<IResult> RevokeOtherSessions(HttpContext h)
    {
        var (c, failure) = await SelfBegin(h, write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var count = await LocalSessions.RevokeAsync(c.Db, c.Actor.Id, "UserRevoked", c.Actor.Id.ToString("D"), Now(h), IdentityHttp.SessionId(h.User), h.RequestAborted);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "SessionRevoke", "Success");
        return Results.Ok(new { revoked = count });
    }
}
