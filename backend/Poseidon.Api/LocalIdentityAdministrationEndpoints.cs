using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-B: tenant identity administration of local credentials and sessions, and impersonation (login-as).
// identity.account.manage / identity.session.manage / identity.impersonate with tenant-wide scope and trusted write
// attribution. The target is located in the caller's tenant only (tenant query filter, 404 otherwise); an administrator
// never acts on their own account here, never on an account holding a permission they lack, and never disables the last
// active identity administrator. No secret (hash, TOTP secret, token, code) is ever returned.
public sealed record AdminCredentialDto(Guid AccountId, bool Exists, string? Email, string? Status, bool EmailVerified, bool PasswordSet, bool Locked,
    DateTimeOffset? LockoutEndsAt, int FailedAttempts, bool TotpEnabled, bool EmailOtpEnabled, int RecoveryCodesRemaining, bool MustChangePassword,
    DateTimeOffset? PasswordChangedAt, DateTimeOffset? LastSignInAt);
// UXF-07 users-mfa grid: one row per local credential of the tenant; no e-mail, no secret, no code count.
public sealed record AccountSignInSecurityDto(Guid AccountId, string Status, bool Locked, bool TotpEnabled, bool EmailOtpEnabled, DateTimeOffset? LastSignInAt);
public sealed record CredentialCreateCommand(string? Email, bool? MustChangePassword = null);
public sealed record CredentialStatusCommand(string? Status);
public sealed record ImpersonationStartCommand(Guid? TargetAccountId, string? ReasonCode, string? Reference, int? Minutes);
public sealed record ImpersonationStartedDto(Guid ImpersonationId, Guid TargetAccountId, DateTimeOffset ExpiresAt);

public static partial class LocalIdentityEndpoints
{
    private const string AdminAction = "IdentityAdministration";

    private static void MapIdentityAdministration(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/identity/accounts/sign-in-security", (HttpContext h, CancellationToken _) => AccountSignInSecurity(h)).RequireAuthorization().WithName("ListIdentityAccountSignInSecurity")
            .WithSummary("Sign-in security of every local credential of the tenant (status, lockout, authenticator app, e-mail code, last sign-in); at most 2000 rows, no e-mail or secret. Accounts without a row sign in through an external provider. Requires identity.account.read or identity.account.manage with tenant-wide scope.")
            .Produces<AccountSignInSecurityDto[]>().Produces(401).ProducesProblem(403).Produces(503);
        var accounts = app.MapGroup("/api/v1/identity/accounts/{accountId:guid}").RequireAuthorization();
        accounts.MapGet("/credential", (Guid accountId, HttpContext h) => AdminCredential(accountId, h)).WithName("GetIdentityAccountCredential")
            .WithSummary("Credential state of a tenant account (status, lockout, second factors). Requires identity.account.read or identity.account.manage with tenant-wide scope.")
            .Produces<AdminCredentialDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Admin(accounts.MapPost("/credential", (Guid accountId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => CreateCredential(accountId, h)), "CreateIdentityAccountCredential",
            "Creates the password credential (login = e-mail) for an existing membership account of the tenant and mails a single-use set-password link (expiry: policy verification hours). 409 identity_unavailable when the login is taken.")
            .Accepts<CredentialCreateCommand>("application/json").Produces<AdminCredentialDto>();
        Admin(accounts.MapPost("/credential/status", (Guid accountId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => SetCredentialStatus(accountId, h)), "SetIdentityAccountCredentialStatus",
            "Activates or disables the credential. Disabling signs out every session; the last active identity administrator cannot be disabled (409 last_admin).")
            .Accepts<CredentialStatusCommand>("application/json").Produces<AdminCredentialDto>();
        Admin(accounts.MapPost("/unlock", (Guid accountId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Unlock(accountId, h)), "UnlockIdentityAccount", "Clears the lockout and failure counters.").Produces<AdminCredentialDto>();
        Admin(accounts.MapPost("/reset-mfa", (Guid accountId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ResetMfa(accountId, h)), "ResetIdentityAccountMfa",
            "Removes the authenticator, recovery codes and the e-mail code setting; signs out every session of the account.").Produces<AdminCredentialDto>();
        Admin(accounts.MapPost("/send-password-reset", (Guid accountId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => SendPasswordReset(accountId, h)), "SendIdentityAccountPasswordReset",
            "Mails the holder a single-use password reset link. The link is never shown to the administrator. 409 mail_not_configured without a link origin.").Produces(202);
        accounts.MapGet("/sessions", (Guid accountId, HttpContext h) => AdminSessions(accountId, h)).WithName("ListIdentityAccountSessions")
            .WithSummary("Open sessions of a tenant account. Requires identity.session.manage with tenant-wide scope.")
            .Produces<UserSessionDto[]>().Produces(401).ProducesProblem(403).Produces(503);
        Admin(accounts.MapPost("/sessions/revoke-all", (Guid accountId, HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => AdminRevokeSessions(accountId, h)), "RevokeIdentityAccountSessions",
            "Signs out every session of a tenant account (identity.session.manage).");
        Admin(app.MapPost("/api/v1/identity/impersonation", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => StartImpersonation(h)).RequireAuthorization(), "StartImpersonation",
            "Login-as (52.02 §9): off unless the approved identity policy enables it; identity.impersonate, a closed reason code and a time box (1..policy maximum minutes) are required. The target must be another active account of the tenant, not an identity administrator, and hold no permission the caller lacks. The impersonated session is read-only (403 impersonation_read_only) and fully audited.")
            .Accepts<ImpersonationStartCommand>("application/json").Produces<ImpersonationStartedDto>();
    }

    private static RouteHandlerBuilder Admin(RouteHandlerBuilder builder, string name, string description) =>
        builder.WithName(name).WithSummary(name).WithDescription(description).Produces(200).ProducesProblem(400).Produces(401).ProducesProblem(403)
            .ProducesProblem(404).ProducesProblem(409).ProducesProblem(429).Produces(503);

    private static bool TenantWide(TrustedActor a) => a.TenantWideManage || a.TenantWideRead;

    private sealed record AdminContext(TrustedActor Actor, PoseidonDbContext Db, Guid Target, LocalCredential? Credential) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    // Permission, scope, antiforgery (writes), self-target and authority bound. The target credential is read in the
    // caller's tenant only.
    private static async Task<(AdminContext? Context, IResult? Failure)> AdminBegin(HttpContext h, Guid target, string[] permissions, bool write, bool allowSelf = false)
    {
        var actor = Service<ActorResolver>(h).Resolve(h.User);
        if (actor == null) return (null, IdentityHttp.Problem(h, 401, "authentication_required"));
        if (!permissions.Any(actor.Permissions.Contains) || !TenantWide(actor) || write && (!actor.TenantWideManage || !actor.HasWriteAttribution))
        {
            await Audit(h, AdminAction, "permission_denied", resource: target);
            return (null, IdentityHttp.Problem(h, 403, "permission_denied"));
        }
        if (write && !await IdentityHttp.CsrfValid(h)) { await Audit(h, AdminAction, "csrf_invalid", resource: target); return (null, IdentityHttp.Problem(h, 403, "csrf_invalid")); }
        if (write && !allowSelf && target == actor.Id) { await Audit(h, AdminAction, "self_modification", resource: target); return (null, IdentityHttp.Problem(h, 403, "self_modification")); }
        var accounts = Service<LocalAccountAuthority>(h);
        var authority = await accounts.ResolveAsync(actor.TenantId, target, h.TraceIdentifier, h.RequestAborted);
        // SEC-HARDENING-20261225: an account without a current authority (suspended, revoked) is bounded by what it would regain on
        // reactivation, so a lesser administrator cannot prepare a credential, unlock or MFA reset on a dormant superior account.
        var bound = write ? authority?.Permissions ?? await accounts.LatentPermissionsAsync(actor.TenantId, target, h.TraceIdentifier, h.RequestAborted) : null;
        if (write && bound != null && bound.Any(p => !actor.Permissions.Contains(p)))
        {
            await Audit(h, AdminAction, "exceeds_grantor_authority", resource: target);
            return (null, IdentityHttp.Problem(h, 403, "exceeds_grantor_authority"));
        }
        var db = Service<IdentityDatabase>(h).As(actor.TenantId, IdentityHttp.UserActor(h, actor, AdminAction));
        var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == target, h.RequestAborted);
        return (new AdminContext(actor, db, target, credential), null);
    }

    private static async Task<AdminCredentialDto> CredentialView(HttpContext h, PoseidonDbContext db, Guid account, LocalCredential? c)
    {
        if (c == null) return new(account, false, null, null, false, false, false, null, 0, false, false, 0, false, null, null);
        var remaining = await db.RecoveryCodes.CountAsync(r => r.AccountId == account && r.UsedAt == null, h.RequestAborted);
        return new(account, true, c.Email, c.Status, c.EmailVerifiedAt != null, c.PasswordHash != null, LocalIdentityPolicy.IsLockedOut(c.LockoutEndsAt, Now(h)),
            c.LockoutEndsAt, c.FailedAttempts, c.TotpEnabledAt != null, c.EmailOtpEnabled, remaining, c.MustChangePassword, c.PasswordChangedAt, c.LastSignInAt);
    }

    // The account must be a membership of the caller's tenant: a database account (tenant filter) or an operator entry.
    private static async Task<bool> TenantAccount(HttpContext h, PoseidonDbContext db, TrustedActor actor, Guid account) =>
        await db.UserAccounts.AsNoTracking().AnyAsync(a => a.Id == account, h.RequestAborted) ||
        Service<FederationSettings>(h).Memberships.Any(m => m.TenantId == actor.TenantId && m.ActorId == account && m.Issuer == LocalIdentityPolicy.LocalIssuer &&
            m.Subject == account.ToString("D"));

    private static async Task<IResult> AdminCredential(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.account.read", "identity.account.manage"], write: false);
        if (c == null) return failure!;
        await using var _ = c;
        if (c.Credential == null && !await TenantAccount(h, c.Db, c.Actor, accountId)) { await Audit(h, AdminAction, "resource_not_found", resource: accountId); return IdentityHttp.Problem(h, 404, "resource_not_found"); }
        await Audit(h, AdminAction, "Success", resource: accountId);
        return Results.Ok(await CredentialView(h, c.Db, accountId, c.Credential));
    }

    // UXF-07 (PO 21.12.2026 users-mfa: "a grid of users with their MFA state"): the tenant's local credentials in one read (tenant query filter).
    internal const int SignInSecurityLimit = 2000;
    private static async Task<IResult> AccountSignInSecurity(HttpContext h)
    {
        var actor = Service<ActorResolver>(h).Resolve(h.User);
        if (actor == null) return IdentityHttp.Problem(h, 401, "authentication_required");
        if (!new[] { "identity.account.read", "identity.account.manage" }.Any(actor.Permissions.Contains) || !TenantWide(actor))
        {
            await Audit(h, AdminAction, "permission_denied");
            return IdentityHttp.Problem(h, 403, "permission_denied");
        }
        await using var db = Service<IdentityDatabase>(h).As(actor.TenantId, IdentityHttp.UserActor(h, actor, AdminAction));
        var rows = await db.LocalCredentials.AsNoTracking().OrderBy(c => c.AccountId).Take(SignInSecurityLimit)
            .Select(c => new { c.AccountId, c.Status, c.LockoutEndsAt, Totp = c.TotpEnabledAt != null, c.EmailOtpEnabled, c.LastSignInAt }).ToListAsync(h.RequestAborted);
        await Audit(h, AdminAction, "Success");
        var now = Now(h);
        return Results.Ok(rows.Select(r => new AccountSignInSecurityDto(r.AccountId, r.Status, LocalIdentityPolicy.IsLockedOut(r.LockoutEndsAt, now), r.Totp, r.EmailOtpEnabled, r.LastSignInAt)).ToArray());
    }

    private static async Task<IResult> AdminDone(HttpContext h, AdminContext c, string result = "Success")
    {
        try { await c.Db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { await Audit(h, AdminAction, "conflict_changed", resource: c.Target); return IdentityHttp.Problem(h, 409, "conflict_changed"); }
        await Audit(h, AdminAction, result, resource: c.Target);
        return Results.Ok(await CredentialView(h, c.Db, c.Target, c.Credential));
    }

    private static async Task<IResult> NotFound(HttpContext h, Guid target)
    {
        await Audit(h, AdminAction, "resource_not_found", resource: target);
        return IdentityHttp.Problem(h, 404, "resource_not_found");
    }

    private static async Task<IResult> CreateCredential(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.account.manage"], write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<CredentialCreateCommand>(h);
        if (command == null || !LocalIdentityPolicy.IsValidLogin(command.Email))
            return IdentityHttp.Problem(h, 400, "validation_failed", new() { ["email"] = ["invalid"] });
        if (!await TenantAccount(h, c.Db, c.Actor, accountId)) return await NotFound(h, accountId);
        if (c.Credential != null) { await Audit(h, AdminAction, "invalid_state", resource: accountId); return IdentityHttp.Problem(h, 409, "invalid_state"); }
        // SEC-HARDENING-20261225: an account that already signs in through a linked external identity is not given a second, administrator-
        // chosen sign-in address: the set-password link would go to a mailbox of the administrator's choosing and hand over the account
        // (a full session, unlike the audited, read-only and policy-gated impersonation). The holder recovers through their provider.
        if (await c.Db.ExternalLogins.AsNoTracking().AnyAsync(l => l.AccountId == accountId, h.RequestAborted))
        { await Audit(h, AdminAction, "invalid_state", resource: accountId); return IdentityHttp.Problem(h, 409, "invalid_state"); }
        var login = LocalIdentityPolicy.NormalizeLogin(command.Email);
        bool taken;
        await using (var locator = Service<IdentityDatabase>(h).Locator(h.TraceIdentifier))
            taken = await locator.LocalCredentials.IgnoreQueryFilters().AnyAsync(x => x.LoginName == login, h.RequestAborted);
        if (taken) { await Audit(h, AdminAction, "identity_unavailable", resource: accountId); return IdentityHttp.Problem(h, 409, "identity_unavailable"); }
        var now = Now(h);
        var credential = new LocalCredential { TenantId = c.Actor.TenantId, AccountId = accountId, LoginName = login, Email = command.Email!.Trim(), Status = "Active",
            MustChangePassword = command.MustChangePassword == true, CreatedBy = c.Actor.Id.ToString("D"), CreatedAt = now };
        c.Db.LocalCredentials.Add(credential);
        var mailed = await QueueSetPassword(h, c.Db, credential, now);
        try { await c.Db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateException ex) when (PostgresFailure.Provider(ex)?.SqlState == PostgresErrorCodes.UniqueViolation)
        { await Audit(h, AdminAction, "identity_unavailable", resource: accountId); return IdentityHttp.Problem(h, 409, "identity_unavailable"); }
        await Audit(h, AdminAction, mailed ? "Success" : "Unavailable", resource: accountId);
        return Results.Ok(await CredentialView(h, c.Db, accountId, credential));
    }

    // First password: a reset-purpose token with the (longer) verification lifetime, mailed as an invitation notice. Setting
    // the password through it also verifies the e-mail address.
    private static async Task<bool> QueueSetPassword(HttpContext h, PoseidonDbContext db, LocalCredential credential, DateTimeOffset now)
    {
        var token = LocalIdentityPolicy.NewUrlToken();
        var link = IdentityHttp.Link(h, "/app/reset-password", token);
        if (link == null) return false;
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        db.IdentityTokens.Add(new IdentityToken { TenantId = credential.TenantId, Id = Guid.NewGuid(), AccountId = credential.AccountId,
            Purpose = LocalIdentityPolicy.PurposePasswordReset, TokenHash = LocalIdentityPolicy.Hash(token), CreatedAt = now,
            ExpiresAt = now.AddHours(Math.Clamp(policy.VerificationTokenHours, 1, 168)) });
        await Mail(h, db, credential, "Invitation", link, null, now);
        return true;
    }

    private static async Task<IResult> SetCredentialStatus(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.account.manage"], write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var command = await IdentityHttp.Body<CredentialStatusCommand>(h);
        if (command is not { Status: "Active" or "Disabled" }) return IdentityHttp.Problem(h, 400, "validation_failed", new() { ["status"] = ["invalid"] });
        if (c.Credential == null) return await NotFound(h, accountId);
        if (command.Status == "Disabled" && c.Credential.Status == "Active")
        {
            var admins = await MembershipEndpoints.ActiveAdministrators(c.Db, Service<FederationSettings>(h), c.Actor.TenantId, h.RequestAborted);
            if (admins.Contains(accountId) && admins.Count <= 1)
            { await Audit(h, AdminAction, MembershipLifecyclePolicy.LastAdmin, resource: accountId); return IdentityHttp.Problem(h, 409, MembershipLifecyclePolicy.LastAdmin); }
            await LocalSessions.RevokeAsync(c.Db, accountId, "AccountDisabled", c.Actor.Id.ToString("D"), Now(h), null, h.RequestAborted);
        }
        c.Credential.Status = command.Status;
        return await AdminDone(h, c);
    }

    private static async Task<IResult> Unlock(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.account.manage"], write: true);
        if (c == null) return failure!;
        await using var _ = c;
        if (c.Credential == null) return await NotFound(h, accountId);
        c.Credential.FailedAttempts = 0; c.Credential.LockoutEndsAt = null; c.Credential.LockoutCount = 0;
        return await AdminDone(h, c);
    }

    private static async Task<IResult> ResetMfa(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.account.manage"], write: true);
        if (c == null) return failure!;
        await using var _ = c;
        if (c.Credential == null) return await NotFound(h, accountId);
        c.Credential.TotpSecret = null; c.Credential.TotpEnabledAt = null; c.Credential.TotpLastStep = null; c.Credential.EmailOtpEnabled = false;
        c.Db.RecoveryCodes.RemoveRange(await c.Db.RecoveryCodes.Where(r => r.AccountId == accountId).ToArrayAsync(h.RequestAborted));
        await LocalSessions.RevokeAsync(c.Db, accountId, "MfaChanged", c.Actor.Id.ToString("D"), Now(h), null, h.RequestAborted);
        return await AdminDone(h, c);
    }

    private static async Task<IResult> SendPasswordReset(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.account.manage"], write: true);
        if (c == null) return failure!;
        await using var _ = c;
        if (c.Credential is not { Status: "Active" }) return await NotFound(h, accountId);
        if (await Throttled(h, await Service<InvitationIssueRateLimiter>(h).AcquireAsync(c.Actor.TenantId, c.Actor.Id, h.RequestAborted), AdminAction) is { } limited) return limited;
        if (!await QueueReset(h, c.Db, c.Credential, Now(h)))
        { await Audit(h, AdminAction, "mail_not_configured", resource: accountId); return IdentityHttp.Problem(h, 409, "mail_not_configured"); }
        await Audit(h, "PasswordReset", "Attempted", resource: accountId);
        return Results.Accepted();
    }

    private static async Task<IResult> AdminSessions(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.session.manage"], write: false);
        if (c == null) return failure!;
        await using var _ = c;
        var now = Now(h);
        var rows = await c.Db.UserSessions.AsNoTracking().Where(s => s.AccountId == accountId && s.RevokedAt == null && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastSeenAt).Take(100).ToArrayAsync(h.RequestAborted);
        await Audit(h, AdminAction, "Success", resource: accountId);
        var current = IdentityHttp.SessionId(h.User);
        return Results.Ok(rows.Select(s => SessionView(s, current)).ToArray());
    }

    private static async Task<IResult> AdminRevokeSessions(Guid accountId, HttpContext h)
    {
        var (c, failure) = await AdminBegin(h, accountId, ["identity.session.manage"], write: true);
        if (c == null) return failure!;
        await using var _ = c;
        var count = await LocalSessions.RevokeAsync(c.Db, accountId, "AdminRevoked", c.Actor.Id.ToString("D"), Now(h), null, h.RequestAborted);
        await c.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "SessionRevoke", "Success", resource: accountId);
        return Results.Ok(new { revoked = count });
    }

    private static async Task<IResult> StartImpersonation(HttpContext h)
    {
        var actor = Service<ActorResolver>(h).Resolve(h.User);
        if (actor == null) return IdentityHttp.Problem(h, 401, "authentication_required");
        if (!await IdentityHttp.CsrfValid(h)) { await Audit(h, "Impersonation", "csrf_invalid"); return IdentityHttp.Problem(h, 403, "csrf_invalid"); }
        var command = await IdentityHttp.Body<ImpersonationStartCommand>(h);
        if (command?.TargetAccountId is not { } target || command.Minutes is not { } minutes || command.Reference is { Length: > 120 } ||
            command.Reference != null && command.Reference.Any(char.IsControl))
            return IdentityHttp.Problem(h, 400, "invalid_request");
        if (IdentityHttp.SessionId(h.User) is not { } origin)
        { await Audit(h, "Impersonation", "invalid_state", resource: target); return IdentityHttp.Problem(h, 409, "invalid_state"); }
        await using var db = Service<IdentityDatabase>(h).As(actor.TenantId, IdentityHttp.UserActor(h, actor, "Impersonation"));
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        var authority = await Service<LocalAccountAuthority>(h).ResolveAsync(actor.TenantId, target, h.TraceIdentifier, h.RequestAborted);
        var credential = await db.LocalCredentials.AsNoTracking().SingleOrDefaultAsync(c => c.AccountId == target, h.RequestAborted);
        var violation = LocalIdentityPolicy.ImpersonationViolation(policy, actor.Permissions.Contains("identity.impersonate") && actor.TenantWideManage && actor.HasWriteAttribution,
            actor.Id, target, authority?.TenantId == actor.TenantId, authority != null && credential is not { Status: "Disabled" }, actor.Permissions,
            authority?.Permissions ?? [], command.ReasonCode, minutes, actor.ImpersonatorId != null);
        if (violation != null)
        {
            await Audit(h, "Impersonation", violation, resource: target);
            return IdentityHttp.Problem(h, violation is "impersonation_target_unavailable" ? 404 : violation is "reason_required" or "impersonation_duration" ? 400 :
                violation is "impersonation_nested" ? 409 : 403, violation);
        }
        var now = Now(h);
        var record = new ImpersonationRecord { TenantId = actor.TenantId, Id = Guid.NewGuid(), ImpersonatorAccountId = actor.Id, TargetAccountId = target,
            ReasonCode = command.ReasonCode!, Reference = string.IsNullOrWhiteSpace(command.Reference) ? null : command.Reference.Trim(), OriginSessionId = origin,
            SessionId = Guid.NewGuid(), StartedAt = now, ExpiresAt = now.AddMinutes(minutes) };
        db.Impersonations.Add(record);
        await db.SaveChangesAsync(h.RequestAborted);
        var outcome = await Service<SessionIssuer>(h).IssueAsync(h, new SignInGrant(actor.TenantId, target, "Impersonation", ImpersonationId: record.Id,
            ImpersonatorAccountId: actor.Id, NotAfter: record.ExpiresAt, SessionId: record.SessionId));
        if (outcome != SignInOutcome.SignedIn)
        {
            record.EndedAt = Now(h); record.EndReason = "Revoked";
            await db.SaveChangesAsync(h.RequestAborted);
            await Audit(h, "Impersonation", "impersonation_target_unavailable", resource: target);
            return IdentityHttp.Problem(h, 404, "impersonation_target_unavailable");
        }
        return Results.Ok(new ImpersonationStartedDto(record.Id, target, record.ExpiresAt));
    }
}
