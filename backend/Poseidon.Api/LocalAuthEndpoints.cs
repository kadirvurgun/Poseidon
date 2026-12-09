using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Security;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-B: anonymous sign-in, second factor, forced password change, password recovery and e-mail
// verification (IDN-01..04). Every refusal a stranger could use as an oracle is the same neutral 401 sign_in_failed: unknown
// login, wrong password, disabled credential, locked account (decision: a locked account answers 401 sign_in_failed even for
// the correct password, the lockout is audited as AccountLockout and mailed to the holder; no 423 is ever returned, so a
// lockout never confirms that a login exists), organisation mismatch and an account without a current membership.
public sealed record PasswordSignInCommand(string? Login, string? Password, string? Org = null);
public sealed record SignInStepDto(string Next, string[]? Methods = null, string[]? RecoveryCodes = null);
public sealed record MfaVerifyCommand(string? Method, string? Code);
public sealed record IdentityCodeCommand(string? Code);
public sealed record NewPasswordCommand(string? NewPassword);
public sealed record ForgotPasswordCommand(string? Login, string? Org = null);
public sealed record ResetPasswordCommand(string? Token, string? NewPassword);
public sealed record IdentityTokenCommand(string? Token);
public sealed record TotpSetupDto(string OtpAuthUri, string Secret);

public static partial class LocalIdentityEndpoints
{
    public const string TotpIssuer = "POSEIDON";
    public const string DefaultMailLanguage = "tr";

    public static void MapLocalIdentity(this IEndpointRouteBuilder app)
    {
        Anonymous(app.MapPost("/api/v1/auth/password", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => PasswordSignIn(h)), "PasswordSignIn",
            "Password sign-in (login = e-mail). Returns next = done (session issued), mfa (second factor; methods listed), mfa_enroll (authenticator enrolment required) or change_password; the last three set a 5-minute __Host-poseidon-mfa cookie. Unknown login, wrong password, locked or disabled account and no membership all return the same 401 sign_in_failed. 403 email_unverified only after a correct password when the policy requires a verified e-mail. 429 request_limit with Retry-After.")
            .Accepts<PasswordSignInCommand>("application/json").Produces<SignInStepDto>().ProducesProblem(401).ProducesProblem(429);
        Anonymous(app.MapPost("/api/v1/auth/mfa/email-code", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => SendEmailCode(h)), "SendSignInEmailCode",
            "Sends a 6-digit sign-in code (10 minutes, 5 tries) to the verified e-mail of the pending sign-in. Always 202 for a valid pending sign-in; 429 when throttled.")
            .Produces(202).ProducesProblem(401).ProducesProblem(429);
        Anonymous(app.MapPost("/api/v1/auth/mfa/verify", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => VerifySecondFactor(h)), "VerifySignInSecondFactor",
            "Completes a pending sign-in with method Totp, EmailOtp or RecoveryCode. A TOTP step is accepted once, an e-mail code once, a recovery code once. 401 mfa_failed; repeated failures lock the account like wrong passwords.")
            .Accepts<MfaVerifyCommand>("application/json").Produces<SignInStepDto>().ProducesProblem(401).ProducesProblem(429);
        Anonymous(app.MapPost("/api/v1/auth/mfa/enroll/totp", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => EnrollTotp(h)), "EnrollSignInTotp",
            "Pending sign-in that must enrol an authenticator: returns the otpauth URI and the base32 secret once (stored protected, unconfirmed).")
            .Produces<TotpSetupDto>().ProducesProblem(401);
        Anonymous(app.MapPost("/api/v1/auth/mfa/enroll/totp/confirm", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ConfirmEnrollTotp(h)), "ConfirmSignInTotp",
            "Confirms the authenticator with a current code, enables it, returns 10 recovery codes once and completes the sign-in.")
            .Accepts<IdentityCodeCommand>("application/json").Produces<SignInStepDto>().ProducesProblem(401);
        Anonymous(app.MapPost("/api/v1/auth/password/change", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ChangeRequiredPassword(h)), "ChangeRequiredPassword",
            "Pending sign-in whose password expired or must be changed: sets the new password (policy and history apply) and continues the sign-in.")
            .Accepts<NewPasswordCommand>("application/json").Produces<SignInStepDto>().ProducesProblem(400).ProducesProblem(401);
        Anonymous(app.MapPost("/api/v1/auth/password/forgot", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ForgotPassword(h)), "ForgotPassword",
            "Always 202. When the login belongs to an active credential, a single-use reset link ({PublicBaseUrl}/app/reset-password#token=...) is mailed.")
            .Accepts<ForgotPasswordCommand>("application/json").Produces(202).ProducesProblem(429);
        Anonymous(app.MapPost("/api/v1/auth/password/reset", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ResetPassword(h)), "ResetPassword",
            "Sets a new password with a single-use, expiring reset token; clears lockout, verifies the e-mail and signs out every session. 400 token_invalid or password_policy.")
            .Accepts<ResetPasswordCommand>("application/json").Produces<SignInStepDto>().ProducesProblem(400).ProducesProblem(429);
        Anonymous(app.MapPost("/api/v1/auth/email/verify", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => VerifyEmail(h)), "VerifyEmail",
            "Verifies the e-mail address with a single-use, expiring token. 400 token_invalid.")
            .Accepts<IdentityTokenCommand>("application/json").Produces(200).ProducesProblem(400).ProducesProblem(429);
        app.MapPost("/api/v1/auth/impersonation/end", (HttpContext h, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => EndImpersonation(h)).RequireAuthorization().WithName("EndImpersonation")
            .WithSummary("Ends the current impersonation (login-as) and returns to the impersonator's origin session when it is still valid; otherwise signs out.")
            .Produces<SignInStepDto>().Produces(401).ProducesProblem(403).ProducesProblem(409);
        MapAccount(app);
        MapIdentityAdministration(app);
    }

    private static RouteHandlerBuilder Anonymous(RouteHandlerBuilder builder, string name, string description) =>
        builder.WithName(name).WithSummary(name).WithDescription(description).WithMetadata(new AnonymousIdentityOperation())
            .ProducesProblem(400).ProducesProblem(403).Produces(503);

    private static T Service<T>(HttpContext h) where T : notnull => h.RequestServices.GetRequiredService<T>();
    private static DateTimeOffset Now(HttpContext h) => Service<TimeProvider>(h).GetUtcNow();
    private static IResult Failed(HttpContext h) => IdentityHttp.Problem(h, 401, "sign_in_failed");

    private static Task Audit(HttpContext h, string action, string result, Guid? tenant = null, Guid? resource = null) =>
        Service<SecurityAudit>(h).WriteAsync(h, action, result, resourceId: resource, attributedTenant: tenant);

    private static async Task<IResult?> Throttled(HttpContext h, RateLimitDecision decision, string action)
    {
        if (decision.Allowed) return null;
        if (decision.Outcome == RateLimitOutcome.Limited) await Audit(h, action, "request_limit");
        return IdentityHttp.Limited(h, decision);
    }

    private static async Task<IResult?> Prelude(HttpContext h, string action)
    {
        if (await IdentityHttp.CsrfValid(h)) return null;
        await Audit(h, action, "csrf_invalid");
        return IdentityHttp.Problem(h, 403, "csrf_invalid");
    }

    internal static bool ValidToken(string? token) => token is { Length: >= 20 and <= 128 } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    // Recipient, language and display name for an identity mail of this credential.
    internal static async Task<IdentityMailPayload> MailPayload(PoseidonDbContext db, LocalCredential credential, string? link, string? code, CancellationToken ct)
    {
        var profile = await db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == credential.AccountId)
            .Select(p => new { p.Language, p.DisplayName }).SingleOrDefaultAsync(ct);
        return new IdentityMailPayload(credential.Email, profile?.Language ?? DefaultMailLanguage, link, code, profile?.DisplayName);
    }

    internal static async Task Mail(HttpContext h, PoseidonDbContext db, LocalCredential credential, string kind, string? link, string? code, DateTimeOffset now) =>
        IdentityMailOutbox.Enqueue(db, Service<IdentitySecrets>(h), credential.TenantId, credential.AccountId, kind,
            await MailPayload(db, credential, link, code, h.RequestAborted), now);

    // A failed password or second factor: count it, lock at the policy threshold (doubling), mail the holder on lockout.
    private static async Task<bool> RegisterFailure(HttpContext h, PoseidonDbContext db, LocalCredential credential, IdentityPolicySettings policy, DateTimeOffset now)
    {
        var (failures, lockout, count) = LocalIdentityPolicy.RegisterFailure(credential.FailedAttempts, credential.LockoutCount, policy, now);
        credential.FailedAttempts = failures;
        credential.LockoutCount = count;
        if (lockout != null)
        {
            credential.LockoutEndsAt = lockout;
            await Mail(h, db, credential, "AccountLocked", null, null, now);
        }
        await db.SaveChangesAsync(h.RequestAborted);
        if (lockout != null) await Audit(h, "AccountLockout", "account_locked", credential.TenantId, credential.AccountId);
        return lockout != null;
    }

    private static bool Usable(LocalCredential credential, DateTimeOffset now) =>
        credential.Status == "Active" && !LocalIdentityPolicy.IsLockedOut(credential.LockoutEndsAt, now);

    private static async Task<IResult> PasswordSignIn(HttpContext h)
    {
        if (await Prelude(h, "PasswordSignIn") is { } refused) return refused;
        var command = await IdentityHttp.Body<PasswordSignInCommand>(h);
        if (command is not { Login.Length: > 0 and <= 254, Password.Length: > 0 and <= 256 } || command.Org is { Length: > 64 })
        {
            await Audit(h, "PasswordSignIn", "invalid_request");
            return IdentityHttp.Problem(h, 400, "invalid_request");
        }
        var login = LocalIdentityPolicy.NormalizeLogin(command.Login);
        if (await Throttled(h, await Service<LoginRateLimiter>(h).AcquireAsync(h.Connection.RemoteIpAddress, h.RequestAborted), "PasswordSignIn") is { } ip) return ip;
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).PasswordAsync(h, login), "PasswordSignIn") is { } limited) return limited;
        var hashing = Service<PasswordHashing>(h);
        var now = Now(h);
        LocalCredential? located;
        await using (var locator = Service<IdentityDatabase>(h).Locator(h.TraceIdentifier))
            located = await locator.LocalCredentials.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(c => c.LoginName == login, h.RequestAborted);
        if (located?.PasswordHash == null)
        {
            hashing.VerifyDummy(command.Password);
            await Audit(h, "PasswordSignIn", "sign_in_failed");
            return Failed(h);
        }
        await using var db = Service<IdentityDatabase>(h).ForTenant(located.TenantId, h.TraceIdentifier);
        var credential = await db.LocalCredentials.SingleAsync(c => c.AccountId == located.AccountId, h.RequestAborted);
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        var verdict = credential.PasswordHash == null ? hashing.VerifyDummy(command.Password) : hashing.Verify(credential.PasswordHash, command.Password!);
        string? refusal = null;
        if (command.Org is { Length: > 0 } org && !await db.Tenants.AnyAsync(t => t.Code == org, h.RequestAborted)) refusal = "sign_in_failed";
        else if (credential.Status != "Active") refusal = "account_disabled";
        else if (LocalIdentityPolicy.IsLockedOut(credential.LockoutEndsAt, now)) refusal = "account_locked";
        else if (!policy.AllowPasswordSignIn) refusal = "sign_in_failed";
        if (refusal != null)
        {
            await Audit(h, "PasswordSignIn", refusal, credential.TenantId, credential.AccountId);
            return Failed(h);
        }
        if (verdict == PasswordVerificationResult.Failed)
        {
            await RegisterFailure(h, db, credential, policy, now);
            await Audit(h, "PasswordSignIn", "sign_in_failed", credential.TenantId, credential.AccountId);
            return Failed(h);
        }
        if (verdict == PasswordVerificationResult.SuccessRehashNeeded)
        {
            try { credential.PasswordHash = hashing.Hash(command.Password!, PasswordHashing.AbsoluteMinimumLength); }
            catch (ArgumentException) { } // Kept as is; the next policy change forces a new password.
        }
        credential.FailedAttempts = 0; credential.LockoutCount = 0; credential.LockoutEndsAt = null;
        await db.SaveChangesAsync(h.RequestAborted);
        if (policy.RequireVerifiedEmail && credential.EmailVerifiedAt == null)
        {
            await Audit(h, "PasswordSignIn", "email_unverified", credential.TenantId, credential.AccountId);
            return IdentityHttp.Problem(h, 403, "email_unverified");
        }
        return await Continue(h, db, credential, policy, passwordStage: true);
    }

    // After a correct password (or an accepted invitation): forced change, second factor or the session itself.
    internal static async Task<IResult> Continue(HttpContext h, PoseidonDbContext db, LocalCredential credential, IdentityPolicySettings policy, bool passwordStage)
    {
        var authority = await Service<LocalAccountAuthority>(h).ResolveAsync(credential.TenantId, credential.AccountId, h.TraceIdentifier, h.RequestAborted);
        if (authority == null)
        {
            await Audit(h, "PasswordSignIn", "membership_inactive", credential.TenantId, credential.AccountId);
            return Failed(h);
        }
        var facts = new LocalSignInFlow.Facts(credential.MustChangePassword, credential.PasswordChangedAt, credential.TotpEnabledAt != null, credential.EmailOtpEnabled,
            credential.EmailVerifiedAt != null, await db.RecoveryCodes.AnyAsync(r => r.AccountId == credential.AccountId && r.UsedAt == null, h.RequestAborted),
            LocalIdentityPolicy.IsAdministrator(authority.Permissions));
        var step = passwordStage ? LocalSignInFlow.Next(policy, facts, Now(h)) : LocalSignInFlow.SecondFactor(policy, facts);
        switch (step.Next)
        {
            case LocalSignInFlow.Done:
                return await Issue(h, credential, null);
            case PendingSignInCookie.StageChangePassword or PendingSignInCookie.StageMfa or PendingSignInCookie.StageEnroll:
                PendingSignInCookie.Write(h, Service<IdentitySecrets>(h), new PendingSignIn(credential.AccountId, credential.TenantId, step.Next, step.Methods, 0));
                await Audit(h, "PasswordSignIn", step.Next switch
                {
                    PendingSignInCookie.StageChangePassword => "password_expired",
                    PendingSignInCookie.StageEnroll => "mfa_enrollment_required",
                    _ => "mfa_required"
                }, credential.TenantId, credential.AccountId);
                return Results.Ok(new SignInStepDto(step.Next, step.Methods));
            default:
                await Audit(h, "PasswordSignIn", "mfa_required", credential.TenantId, credential.AccountId);
                return Failed(h);
        }
    }

    private static async Task<IResult> Issue(HttpContext h, LocalCredential credential, string? mfaMethod, string[]? recoveryCodes = null,
        string method = "Password", Guid? providerId = null)
    {
        var outcome = await Service<SessionIssuer>(h).IssueAsync(h, new SignInGrant(credential.TenantId, credential.AccountId, method, mfaMethod, providerId));
        PendingSignInCookie.Clear(h);
        if (outcome != SignInOutcome.SignedIn)
        {
            await Audit(h, "PasswordSignIn", "membership_inactive", credential.TenantId, credential.AccountId);
            return Failed(h);
        }
        return Results.Ok(new SignInStepDto(LocalSignInFlow.Done, RecoveryCodes: recoveryCodes));
    }

    // External sign-in (OIDC/LDAP) whose IdP did not assert MFA while the policy requires it: the same pending second-factor
    // step as a password sign-in, remembering the sign-in method and provider for the session that follows. Never issues a
    // session unless the policy turns out not to require a second factor for this account.
    internal static async Task<IResult> BeginExternalSecondFactor(HttpContext h, Guid tenantId, Guid accountId, string method, Guid? providerId)
    {
        var browser = HttpMethods.IsGet(h.Request.Method);
        IResult Refuse() => browser ? Results.Redirect("/app/sign-in?error=mfa_required") : IdentityHttp.Problem(h, 401, "mfa_required");
        await using var db = Service<IdentityDatabase>(h).ForTenant(tenantId, h.TraceIdentifier);
        var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == accountId, h.RequestAborted);
        if (credential == null || !Usable(credential, Now(h))) return Refuse();
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        var authority = await Service<LocalAccountAuthority>(h).ResolveAsync(tenantId, accountId, h.TraceIdentifier, h.RequestAborted);
        if (authority == null) return Refuse();
        var facts = new LocalSignInFlow.Facts(false, credential.PasswordChangedAt, credential.TotpEnabledAt != null, credential.EmailOtpEnabled,
            credential.EmailVerifiedAt != null, await db.RecoveryCodes.AnyAsync(r => r.AccountId == accountId && r.UsedAt == null, h.RequestAborted),
            LocalIdentityPolicy.IsAdministrator(authority.Permissions));
        var step = LocalSignInFlow.SecondFactor(policy, facts);
        if (step.Next is not (PendingSignInCookie.StageMfa or PendingSignInCookie.StageEnroll)) return Refuse();
        PendingSignInCookie.Write(h, Service<IdentitySecrets>(h),
            new PendingSignIn(accountId, tenantId, step.Next, step.Methods, 0, Method: method, ProviderId: providerId));
        await Audit(h, "ExternalSignIn", step.Next == PendingSignInCookie.StageEnroll ? "mfa_enrollment_required" : "mfa_required", tenantId, accountId);
        return browser
            ? Results.Redirect($"/app/sign-in?step={step.Next}&methods={string.Join(',', step.Methods)}")
            : Results.Ok(new SignInStepDto(step.Next, step.Methods));
    }

    private sealed record PendingContext(PendingSignIn State, PoseidonDbContext Db, LocalCredential Credential, IdentityPolicySettings Policy) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    // A pending sign-in of the given stage whose credential is still usable; otherwise the pending cookie is removed.
    private static async Task<PendingContext?> Pending(HttpContext h, string stage)
    {
        if (PendingSignInCookie.Read(h, Service<IdentitySecrets>(h)) is not { } state || state.Stage != stage) { PendingSignInCookie.Clear(h); return null; }
        var db = Service<IdentityDatabase>(h).ForTenant(state.TenantId, h.TraceIdentifier);
        var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == state.AccountId, h.RequestAborted);
        if (credential == null || !Usable(credential, Now(h)))
        {
            await db.DisposeAsync();
            PendingSignInCookie.Clear(h);
            return null;
        }
        return new PendingContext(state, db, credential, await IdentityPolicyReader.ReadAsync(db, h.RequestAborted));
    }

    // A wrong second factor: counted against the account (lockout) and the pending state (5 tries, then sign in again).
    private static async Task<IResult> SecondFactorFailed(HttpContext h, PendingContext pending, string action)
    {
        var locked = await RegisterFailure(h, pending.Db, pending.Credential, pending.Policy, Now(h));
        var next = pending.State with { Attempts = pending.State.Attempts + 1 };
        if (locked || next.Attempts >= PendingSignInCookie.MaxAttempts) PendingSignInCookie.Clear(h);
        else PendingSignInCookie.Write(h, Service<IdentitySecrets>(h), next);
        await Audit(h, action, "mfa_failed", pending.Credential.TenantId, pending.Credential.AccountId);
        return IdentityHttp.Problem(h, 401, "mfa_failed");
    }

    private static async Task<IResult> SendEmailCode(HttpContext h)
    {
        if (await Prelude(h, "MfaChallenge") is { } refused) return refused;
        await using var pending = await Pending(h, PendingSignInCookie.StageMfa);
        if (pending == null || !pending.State.Methods.Contains("EmailOtp") || pending.Credential.EmailVerifiedAt == null) return Failed(h);
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).EmailCodeAsync(h, pending.Credential.AccountId), "MfaChallenge") is { } limited) return limited;
        var now = Now(h);
        await IssueEmailCode(h, pending.Db, pending.Credential, now);
        await pending.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaChallenge", "Attempted", pending.Credential.TenantId, pending.Credential.AccountId);
        return Results.StatusCode(202);
    }

    // A new code replaces every open one (single valid code per account).
    internal static async Task IssueEmailCode(HttpContext h, PoseidonDbContext db, LocalCredential credential, DateTimeOffset now)
    {
        foreach (var open in await db.IdentityTokens.Where(t => t.AccountId == credential.AccountId && t.Purpose == LocalIdentityPolicy.PurposeEmailOtp && t.ConsumedAt == null)
            .ToArrayAsync(h.RequestAborted)) open.ConsumedAt = now;
        var code = LocalIdentityPolicy.NewNumericCode();
        var id = Guid.NewGuid();
        // Salted with the token id: a 6-digit code repeats over time, the stored hash (unique index) never does.
        db.IdentityTokens.Add(new IdentityToken { TenantId = credential.TenantId, Id = id, AccountId = credential.AccountId,
            Purpose = LocalIdentityPolicy.PurposeEmailOtp, TokenHash = EmailCodeHash(credential.AccountId, id, code),
            CreatedAt = now, ExpiresAt = now.AddMinutes(LocalIdentityPolicy.EmailOtpMinutes) });
        await Mail(h, db, credential, "EmailOtp", null, code, now);
    }

    internal static string EmailCodeHash(Guid account, Guid tokenId, string code) =>
        LocalIdentityPolicy.HashCode(account, LocalIdentityPolicy.PurposeEmailOtp, code.Trim() + "|" + tokenId.ToString("N"));

    private static async Task<IResult> VerifySecondFactor(HttpContext h)
    {
        if (await Prelude(h, "MfaChallenge") is { } refused) return refused;
        var command = await IdentityHttp.Body<MfaVerifyCommand>(h);
        if (command is not { Method: "Totp" or "EmailOtp" or "RecoveryCode", Code.Length: > 0 and <= 32 }) return IdentityHttp.Problem(h, 400, "invalid_request");
        await using var pending = await Pending(h, PendingSignInCookie.StageMfa);
        if (pending == null || !pending.State.Methods.Contains(command.Method)) return Failed(h);
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).SecondFactorAsync(h, pending.Credential.AccountId), "MfaChallenge") is { } limited) return limited;
        var credential = pending.Credential;
        var now = Now(h);
        var ok = false;
        switch (command.Method)
        {
            case "Totp":
                if (credential.TotpEnabledAt != null && Service<IdentitySecrets>(h).UnprotectTotp(credential.TotpSecret) is { } secret &&
                    Totp.Verify(secret, command.Code, now, credential.TotpLastStep) is { } step)
                { credential.TotpLastStep = step; ok = true; }
                break;
            case "EmailOtp":
                var token = await pending.Db.IdentityTokens.Where(t => t.AccountId == credential.AccountId && t.Purpose == LocalIdentityPolicy.PurposeEmailOtp &&
                    t.ConsumedAt == null && t.ExpiresAt > now).OrderByDescending(t => t.CreatedAt).FirstOrDefaultAsync(h.RequestAborted);
                if (token != null && token.Attempts < LocalIdentityPolicy.EmailOtpMaxAttempts)
                {
                    var digits = new string(command.Code!.Where(char.IsDigit).ToArray());
                    if (LocalIdentityPolicy.FixedTimeEquals(token.TokenHash, EmailCodeHash(credential.AccountId, token.Id, digits)))
                    { token.ConsumedAt = now; ok = true; }
                    else token.Attempts += 1;
                }
                break;
            case "RecoveryCode":
                var hash = LocalIdentityPolicy.HashRecoveryCode(credential.AccountId, command.Code!);
                var code = await pending.Db.RecoveryCodes.FirstOrDefaultAsync(r => r.AccountId == credential.AccountId && r.UsedAt == null && r.CodeHash == hash, h.RequestAborted);
                if (code != null) { code.UsedAt = now; ok = true; }
                break;
        }
        if (!ok) return await SecondFactorFailed(h, pending, "MfaChallenge");
        credential.FailedAttempts = 0;
        try { await pending.Db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { return IdentityHttp.Problem(h, 401, "mfa_failed"); } // The same code used concurrently: one wins.
        await Audit(h, "MfaChallenge", "Success", credential.TenantId, credential.AccountId);
        return await Issue(h, credential, command.Method, method: pending.State.Method, providerId: pending.State.ProviderId);
    }

    private static async Task<IResult> EnrollTotp(HttpContext h)
    {
        if (await Prelude(h, "MfaEnrollment") is { } refused) return refused;
        await using var pending = await Pending(h, PendingSignInCookie.StageEnroll);
        if (pending == null || pending.Credential.TotpEnabledAt != null || !pending.Policy.AllowTotp) return Failed(h);
        var setup = StartTotp(h, pending.Credential);
        await pending.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaEnrollment", "Attempted", pending.Credential.TenantId, pending.Credential.AccountId);
        return Results.Ok(setup);
    }

    internal static TotpSetupDto StartTotp(HttpContext h, LocalCredential credential)
    {
        var secret = Totp.NewSecret();
        credential.TotpSecret = Service<IdentitySecrets>(h).ProtectTotp(secret);
        credential.TotpEnabledAt = null;
        credential.TotpLastStep = null;
        return new TotpSetupDto(Totp.OtpAuthUri(TotpIssuer, credential.Email, secret), Totp.Base32(secret));
    }

    // Confirms an unconfirmed authenticator with a current code; returns the matched step or null.
    internal static long? ConfirmTotp(HttpContext h, LocalCredential credential, string? code, DateTimeOffset now)
    {
        if (credential.TotpEnabledAt != null || Service<IdentitySecrets>(h).UnprotectTotp(credential.TotpSecret) is not { } secret) return null;
        if (Totp.Verify(secret, code, now, null) is not { } step) return null;
        credential.TotpEnabledAt = now;
        credential.TotpLastStep = step;
        return step;
    }

    // Replaces every recovery code of the account; the plain codes are returned once and only their hashes are stored.
    internal static async Task<string[]> NewRecoveryCodes(PoseidonDbContext db, LocalCredential credential, DateTimeOffset now, CancellationToken ct)
    {
        db.RecoveryCodes.RemoveRange(await db.RecoveryCodes.Where(r => r.AccountId == credential.AccountId).ToArrayAsync(ct));
        var codes = LocalIdentityPolicy.NewRecoveryCodes();
        foreach (var code in codes)
            db.RecoveryCodes.Add(new RecoveryCode { TenantId = credential.TenantId, AccountId = credential.AccountId, Id = Guid.NewGuid(),
                CodeHash = LocalIdentityPolicy.HashRecoveryCode(credential.AccountId, code), CreatedAt = now });
        return codes;
    }

    private static async Task<IResult> ConfirmEnrollTotp(HttpContext h)
    {
        if (await Prelude(h, "MfaEnrollment") is { } refused) return refused;
        var command = await IdentityHttp.Body<IdentityCodeCommand>(h);
        if (command is not { Code.Length: > 0 and <= 32 }) return IdentityHttp.Problem(h, 400, "invalid_request");
        await using var pending = await Pending(h, PendingSignInCookie.StageEnroll);
        if (pending == null) return Failed(h);
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).SecondFactorAsync(h, pending.Credential.AccountId), "MfaEnrollment") is { } limited) return limited;
        var now = Now(h);
        if (ConfirmTotp(h, pending.Credential, command.Code, now) == null) return await SecondFactorFailed(h, pending, "MfaEnrollment");
        var codes = await NewRecoveryCodes(pending.Db, pending.Credential, now, h.RequestAborted);
        pending.Credential.FailedAttempts = 0;
        await pending.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "MfaEnrollment", "Success", pending.Credential.TenantId, pending.Credential.AccountId);
        return await Issue(h, pending.Credential, "Totp", codes, pending.State.Method, pending.State.ProviderId);
    }

    private static async Task<IResult> ChangeRequiredPassword(HttpContext h)
    {
        if (await Prelude(h, "PasswordChange") is { } refused) return refused;
        var command = await IdentityHttp.Body<NewPasswordCommand>(h);
        if (command is not { NewPassword.Length: > 0 and <= 512 }) return IdentityHttp.Problem(h, 400, "invalid_request");
        await using var pending = await Pending(h, PendingSignInCookie.StageChangePassword);
        if (pending == null) return Failed(h);
        var passwords = Service<LocalPasswords>(h);
        var now = Now(h);
        var displayName = await pending.Db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == pending.Credential.AccountId).Select(p => p.DisplayName).SingleOrDefaultAsync(h.RequestAborted);
        var errors = await passwords.RefusalAsync(pending.Db, pending.Credential, pending.Policy, command.NewPassword, displayName, h.RequestAborted);
        if (errors.Length > 0) return await PolicyRefusal(h, "PasswordChange", errors, pending.Credential);
        passwords.Apply(pending.Db, pending.Credential, pending.Policy, command.NewPassword!, now);
        await LocalSessions.RevokeAsync(pending.Db, pending.Credential.AccountId, "PasswordChanged", pending.Credential.AccountId.ToString("D"), now, null, h.RequestAborted);
        await Mail(h, pending.Db, pending.Credential, "PasswordChanged", null, null, now);
        await pending.Db.SaveChangesAsync(h.RequestAborted);
        await Audit(h, "PasswordChange", "Success", pending.Credential.TenantId, pending.Credential.AccountId);
        return await Continue(h, pending.Db, pending.Credential, pending.Policy, passwordStage: false);
    }

    internal static async Task<IResult> PolicyRefusal(HttpContext h, string action, string[] errors, LocalCredential? credential)
    {
        var code = errors.Contains("password_reused") ? "password_reused" : "password_policy";
        await Audit(h, action, code, credential?.TenantId, credential?.AccountId);
        return IdentityHttp.Problem(h, 400, code, new() { ["newPassword"] = errors });
    }

    private static async Task<IResult> ForgotPassword(HttpContext h)
    {
        if (await Prelude(h, "PasswordReset") is { } refused) return refused;
        var command = await IdentityHttp.Body<ForgotPasswordCommand>(h);
        if (command is not { Login.Length: > 0 and <= 254 } || command.Org is { Length: > 64 }) return IdentityHttp.Problem(h, 400, "invalid_request");
        var login = LocalIdentityPolicy.NormalizeLogin(command.Login);
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).RecoveryAsync(h, login), "PasswordReset") is { } limited) return limited;
        LocalCredential? located;
        await using (var locator = Service<IdentityDatabase>(h).Locator(h.TraceIdentifier))
            located = await locator.LocalCredentials.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(c => c.LoginName == login, h.RequestAborted);
        if (located == null || located.Status != "Active")
        {
            await Audit(h, "PasswordReset", "Attempted");
            return Results.StatusCode(202);
        }
        await using var db = Service<IdentityDatabase>(h).ForTenant(located.TenantId, h.TraceIdentifier);
        if (command.Org is { Length: > 0 } org && !await db.Tenants.AnyAsync(t => t.Code == org, h.RequestAborted))
        {
            await Audit(h, "PasswordReset", "Attempted");
            return Results.StatusCode(202);
        }
        var credential = await db.LocalCredentials.SingleAsync(c => c.AccountId == located.AccountId, h.RequestAborted);
        var issued = await QueueReset(h, db, credential, Now(h));
        await Audit(h, "PasswordReset", issued ? "Attempted" : "Unavailable", credential.TenantId, credential.AccountId);
        return Results.StatusCode(202);
    }

    // Single valid reset token per account; the link is mailed, never returned or shown to anyone.
    internal static async Task<bool> QueueReset(HttpContext h, PoseidonDbContext db, LocalCredential credential, DateTimeOffset now)
    {
        var token = LocalIdentityPolicy.NewUrlToken();
        var link = IdentityHttp.Link(h, "/app/reset-password", token);
        if (link == null) return false;
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        foreach (var open in await db.IdentityTokens.Where(t => t.AccountId == credential.AccountId && t.Purpose == LocalIdentityPolicy.PurposePasswordReset && t.ConsumedAt == null)
            .ToArrayAsync(h.RequestAborted)) open.ConsumedAt = now;
        db.IdentityTokens.Add(new IdentityToken { TenantId = credential.TenantId, Id = Guid.NewGuid(), AccountId = credential.AccountId,
            Purpose = LocalIdentityPolicy.PurposePasswordReset, TokenHash = LocalIdentityPolicy.Hash(token), CreatedAt = now,
            ExpiresAt = now.AddMinutes(Math.Clamp(policy.ResetTokenMinutes, 5, 1440)) });
        await Mail(h, db, credential, "PasswordReset", link, null, now);
        await db.SaveChangesAsync(h.RequestAborted);
        return true;
    }

    // Verification link for the credential's e-mail (single valid token per account).
    internal static async Task<bool> QueueVerification(HttpContext h, PoseidonDbContext db, LocalCredential credential, IdentityPolicySettings policy, DateTimeOffset now)
    {
        var token = LocalIdentityPolicy.NewUrlToken();
        var link = IdentityHttp.Link(h, "/app/verify-email", token);
        if (link == null) return false;
        foreach (var open in await db.IdentityTokens.Where(t => t.AccountId == credential.AccountId && t.Purpose == LocalIdentityPolicy.PurposeEmailVerification && t.ConsumedAt == null)
            .ToArrayAsync(h.RequestAborted)) open.ConsumedAt = now;
        db.IdentityTokens.Add(new IdentityToken { TenantId = credential.TenantId, Id = Guid.NewGuid(), AccountId = credential.AccountId,
            Purpose = LocalIdentityPolicy.PurposeEmailVerification, TokenHash = LocalIdentityPolicy.Hash(token), CreatedAt = now,
            ExpiresAt = now.AddHours(Math.Clamp(policy.VerificationTokenHours, 1, 168)) });
        await Mail(h, db, credential, "EmailVerification", link, null, now);
        return true;
    }

    // Token lookup keyed only by the SHA-256 of the presented token (the one cross-tenant read), then the tenant context.
    private static async Task<(PoseidonDbContext Db, IdentityToken Token, LocalCredential Credential)?> LocateToken(HttpContext h, string token, string purpose)
    {
        var hash = LocalIdentityPolicy.Hash(token);
        var now = Now(h);
        IdentityToken? located;
        await using (var locator = Service<IdentityDatabase>(h).Locator(h.TraceIdentifier))
            located = await locator.IdentityTokens.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash && t.Purpose == purpose, h.RequestAborted);
        if (located == null || located.ConsumedAt != null || located.ExpiresAt <= now) return null;
        var db = Service<IdentityDatabase>(h).ForTenant(located.TenantId, h.TraceIdentifier);
        var tracked = await db.IdentityTokens.SingleAsync(t => t.Id == located.Id, h.RequestAborted);
        var credential = await db.LocalCredentials.SingleOrDefaultAsync(c => c.AccountId == tracked.AccountId, h.RequestAborted);
        if (credential == null || credential.Status != "Active" || tracked.ConsumedAt != null) { await db.DisposeAsync(); return null; }
        return (db, tracked, credential);
    }

    private static async Task<IResult> ResetPassword(HttpContext h)
    {
        if (await Prelude(h, "PasswordReset") is { } refused) return refused;
        var command = await IdentityHttp.Body<ResetPasswordCommand>(h);
        if (command is not { NewPassword.Length: > 0 and <= 512 } || !ValidToken(command.Token)) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).TokenAsync(h), "PasswordReset") is { } limited) return limited;
        if (await LocateToken(h, command.Token!, LocalIdentityPolicy.PurposePasswordReset) is not { } found)
        {
            await Audit(h, "PasswordReset", "token_invalid");
            return IdentityHttp.Problem(h, 400, "token_invalid");
        }
        await using var db = found.Db;
        var credential = found.Credential;
        var policy = await IdentityPolicyReader.ReadAsync(db, h.RequestAborted);
        var passwords = Service<LocalPasswords>(h);
        var displayName = await db.AccountProfiles.AsNoTracking().Where(p => p.AccountId == credential.AccountId).Select(p => p.DisplayName).SingleOrDefaultAsync(h.RequestAborted);
        var errors = await passwords.RefusalAsync(db, credential, policy, command.NewPassword, displayName, h.RequestAborted);
        if (errors.Length > 0) return await PolicyRefusal(h, "PasswordReset", errors, credential);
        var now = Now(h);
        found.Token.ConsumedAt = now;
        passwords.Apply(db, credential, policy, command.NewPassword!, now);
        credential.LockoutCount = 0;
        credential.EmailVerifiedAt ??= now; // The reset link proved control of the mailbox.
        await LocalSessions.RevokeAsync(db, credential.AccountId, "PasswordReset", IdentityDatabase.Actor, now, null, h.RequestAborted);
        await Mail(h, db, credential, "PasswordChanged", null, null, now);
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException)
        {
            await Audit(h, "PasswordReset", "token_invalid", credential.TenantId, credential.AccountId);
            return IdentityHttp.Problem(h, 400, "token_invalid");
        }
        await Audit(h, "PasswordReset", "Success", credential.TenantId, credential.AccountId);
        return Results.Ok(new SignInStepDto("sign_in"));
    }

    private static async Task<IResult> VerifyEmail(HttpContext h)
    {
        if (await Prelude(h, "EmailVerification") is { } refused) return refused;
        var command = await IdentityHttp.Body<IdentityTokenCommand>(h);
        if (command == null || !ValidToken(command.Token)) return IdentityHttp.Problem(h, 400, "invalid_request");
        if (await Throttled(h, await Service<IdentityRateLimiter>(h).TokenAsync(h), "EmailVerification") is { } limited) return limited;
        if (await LocateToken(h, command.Token!, LocalIdentityPolicy.PurposeEmailVerification) is not { } found)
        {
            await Audit(h, "EmailVerification", "token_invalid");
            return IdentityHttp.Problem(h, 400, "token_invalid");
        }
        await using var db = found.Db;
        var now = Now(h);
        found.Token.ConsumedAt = now;
        found.Credential.EmailVerifiedAt ??= now;
        try { await db.SaveChangesAsync(h.RequestAborted); }
        catch (DbUpdateConcurrencyException) { return IdentityHttp.Problem(h, 400, "token_invalid"); }
        await Audit(h, "EmailVerification", "Success", found.Credential.TenantId, found.Credential.AccountId);
        return Results.Ok(new { verified = true });
    }

    private static async Task<IResult> EndImpersonation(HttpContext h)
    {
        if (await Prelude(h, "Impersonation") is { } refused) return refused;
        var actor = Service<ActorResolver>(h).Resolve(h.User);
        if (actor?.ImpersonatorId is not { } impersonator || IdentityHttp.ImpersonationId(h.User) is not { } impersonationId || IdentityHttp.SessionId(h.User) is not { } sessionId)
        {
            await Audit(h, "Impersonation", "invalid_state");
            return IdentityHttp.Problem(h, 409, "invalid_state");
        }
        var now = Now(h);
        Guid origin;
        await using (var db = Service<IdentityDatabase>(h).As(actor.TenantId, IdentityHttp.UserActor(h, actor, "Impersonation")))
        {
            var record = await db.Impersonations.SingleOrDefaultAsync(i => i.Id == impersonationId, h.RequestAborted);
            if (record == null || record.ImpersonatorAccountId != impersonator) return IdentityHttp.Problem(h, 409, "invalid_state");
            origin = record.OriginSessionId;
            if (record.EndedAt == null) { record.EndedAt = now; record.EndReason = "Ended"; }
            var session = await db.UserSessions.SingleOrDefaultAsync(s => s.Id == sessionId, h.RequestAborted);
            if (session is { RevokedAt: null }) { session.RevokedAt = now; session.RevokedBy = impersonator.ToString("D"); session.RevocationReason = "ImpersonationEnded"; }
            await db.SaveChangesAsync(h.RequestAborted);
        }
        await Audit(h, "Impersonation", "Ended", actor.TenantId, impersonationId);
        var outcome = await Service<SessionIssuer>(h).IssueAsync(h, new SignInGrant(actor.TenantId, impersonator, "Password", ResumeSessionId: origin));
        if (outcome == SignInOutcome.SignedIn) return Results.Ok(new SignInStepDto(LocalSignInFlow.Done));
        await h.SignOutAsync(FoundationIdentity.Cookie);
        return Results.Ok(new SignInStepDto("sign_in"));
    }
}
