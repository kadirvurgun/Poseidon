using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Security;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-LOCAL-01 WP-B on the actual host with real PostgreSQL (DEFERRED: needs Docker): the built-in cookie session, not
// the synthetic test scheme. Synthetic accounts and synthetic passwords created at run time only; nothing is seeded.
public sealed partial class DirectoryWorkspaceTests
{
    private string LocalPassword { get; } = SyntheticSecret.New();
    private readonly Guid localOperator = Guid.NewGuid();

    private sealed class RecordingIdentityMail : IIdentityMailTransport
    {
        public ConcurrentQueue<IdentityMailMessage> Sent { get; } = new();
        public bool Configured => true;
        public Task<IdentityMailOutcome> SendAsync(IdentityMailMessage message, CancellationToken ct)
        {
            Sent.Enqueue(message);
            return Task.FromResult(IdentityMailOutcome.Accepted);
        }
    }

    // The default schemes are the built-in cookie again; index 5 is an operator membership of the built-in issuer with
    // identity administration and impersonation rights (its password credential is created by the test).
    private WebApplicationFactory<Program> LocalHost(RecordingIdentityMail mail, MembershipClock? clock = null) =>
        MembershipHost(clock, s => { s.RemoveAll<IIdentityMailTransport>(); s.AddSingleton<IIdentityMailTransport>(mail); })
            .WithWebHostBuilder(b =>
            {
                b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Authentication:Oidc:Memberships:0:Permissions:44"] = "membership.manage",
                    ["Authentication:Oidc:Memberships:5:Issuer"] = LocalIdentityPolicy.LocalIssuer,
                    ["Authentication:Oidc:Memberships:5:Subject"] = localOperator.ToString("D"),
                    ["Authentication:Oidc:Memberships:5:ActorId"] = localOperator.ToString("D"),
                    ["Authentication:Oidc:Memberships:5:TenantId"] = seed.Tenants[0].Id.ToString(),
                    ["Authentication:Oidc:Memberships:5:TenantWideManage"] = "true", ["Authentication:Oidc:Memberships:5:TenantWideRead"] = "true",
                    ["Authentication:Oidc:Memberships:5:RoleReferences:0"] = Role,
                    ["Authentication:Oidc:Memberships:5:Permissions:0"] = "directory.read", ["Authentication:Oidc:Memberships:5:Permissions:1"] = "identity.account.manage",
                    ["Authentication:Oidc:Memberships:5:Permissions:2"] = "identity.session.manage", ["Authentication:Oidc:Memberships:5:Permissions:3"] = "identity.impersonate",
                    ["Authentication:Oidc:Memberships:5:Permissions:4"] = "crew.read",
                    ["InvitationDelivery:Enabled"] = "true", ["InvitationDelivery:PublicBaseUrl"] = "https://poseidon.example.invalid",
                    ["InvitationDelivery:SmtpHost"] = "127.0.0.1", ["InvitationDelivery:SmtpPort"] = "1", ["InvitationDelivery:Security"] = "None",
                    ["InvitationDelivery:From"] = "noreply@example.invalid", ["InvitationDelivery:PollSeconds"] = "3600",
                }));
                // The inviting administrator must hold every permission of the bundle it grants (least privilege): the
                // read-only bundle, used for the invited targets here.
                b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(MembershipRoleBundles.Find("read-only")!.Permissions.Select((p, i) =>
                    new KeyValuePair<string, string?>($"Authentication:Oidc:Memberships:0:Permissions:{50 + i}", p))));
                // The local operator impersonates a read-only member: login-as never exceeds the impersonator's own authority
                // (impersonation_exceeds_authority), so the operator also holds the read-only bundle.
                b.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(MembershipRoleBundles.Find("read-only")!.Permissions.Select((p, i) =>
                    new KeyValuePair<string, string?>($"Authentication:Oidc:Memberships:5:Permissions:{10 + i}", p))));
                b.ConfigureTestServices(s => s.AddAuthentication(o =>
                {
                    o.DefaultAuthenticateScheme = FoundationIdentity.Cookie; o.DefaultChallengeScheme = FoundationIdentity.Cookie; o.DefaultForbidScheme = FoundationIdentity.Cookie;
                }));
            });

    private async Task LocalCredential(Guid account, string login, bool verified = true, string? password = null)
    {
        password ??= LocalPassword;
        await using var db = Db();
        var now = DateTimeOffset.UtcNow;
        var hash = new PasswordHashing().Hash(password);
        db.LocalCredentials.Add(new LocalCredential { TenantId = seed.Tenants[0].Id, AccountId = account, LoginName = login, Email = login, Status = "Active",
            PasswordHash = hash, PasswordChangedAt = now, EmailVerifiedAt = verified ? now : null, CreatedBy = "synthetic-test", CreatedAt = now });
        await db.SaveChangesAsync(Ct);
    }

    private async Task ApprovedPolicy(Func<IdentityPolicySettings, IdentityPolicySettings> change)
    {
        var p = change(LocalIdentityPolicy.Defaults);
        await using var db = Db();
        var next = (await db.IdentityPolicyRevisions.AsNoTracking().Select(r => (int?)r.Revision).MaxAsync(Ct) ?? 0) + 1;
        // LocalIdentityStorage.Guard: a revision starts as a Draft and is decided by another person (DecidedBy <> AuthorId),
        // exactly as the four-eyes policy endpoints do; the previously approved revision is superseded.
        var revision = new IdentityPolicyRevision
        {
            TenantId = seed.Tenants[0].Id, Revision = next, State = "Draft", PasswordMinLength = p.PasswordMinLength, PasswordMaxLength = p.PasswordMaxLength,
            PasswordHistory = p.PasswordHistory, LockoutThreshold = p.LockoutThreshold, LockoutMinutes = p.LockoutMinutes, ResetTokenMinutes = p.ResetTokenMinutes,
            VerificationTokenHours = p.VerificationTokenHours, RequireVerifiedEmail = p.RequireVerifiedEmail, MfaMode = p.MfaMode, AllowTotp = p.AllowTotp,
            AllowEmailOtp = p.AllowEmailOtp, SessionMinutes = p.SessionMinutes, ImpersonationEnabled = p.ImpersonationEnabled,
            ImpersonationMaxMinutes = p.ImpersonationMaxMinutes, AllowPasswordSignIn = p.AllowPasswordSignIn, Reason = "Synthetic test policy",
            AuthorId = "synthetic-author", CreatedAt = DateTimeOffset.UtcNow
        };
        db.IdentityPolicyRevisions.Add(revision);
        await db.SaveChangesAsync(Ct);
        foreach (var previous in await db.IdentityPolicyRevisions.Where(r => r.State == "Approved").ToArrayAsync(Ct)) previous.State = "Superseded";
        revision.State = "Approved"; revision.DecidedBy = "synthetic-approver"; revision.DecidedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(Ct);
    }

    private static HttpClient Browser(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });

    // Reads the session (fresh antiforgery token for the current identity) and sends one JSON command.
    private async Task<HttpResponseMessage> LocalCommand(HttpClient client, string path, object? body = null)
    {
        var session = await client.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct);
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body ?? new { }) };
        message.Headers.Add("X-CSRF-TOKEN", session!.CsrfToken);
        return await client.SendAsync(message, Ct);
    }

    private Task<HttpResponseMessage> SignIn(HttpClient client, string login, string? password = null)
    {
        password ??= LocalPassword;
        return LocalCommand(client, "/api/v1/auth/password", new { login, password });
    }

    private async Task<string?> Next(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<SignInStepDto>(Ct))?.Next;

    private static byte[] FromBase32(string value)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>(); int buffer = 0, bits = 0;
        foreach (var c in value.TrimEnd('='))
        {
            buffer = buffer << 5 | alphabet.IndexOf(char.ToUpperInvariant(c)); bits += 5;
            if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
        }
        return [.. bytes];
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Password_sign_in_is_neutral_locks_out_and_issues_a_server_session_that_sign_out_revokes()
    {
        var mail = new RecordingIdentityMail();
        await using var host = LocalHost(mail);
        await LocalCredential(localOperator, "local-operator@example.invalid");

        using var stranger = Browser(host);
        var codes = new List<string?>();
        foreach (var (login, password) in new[] { ("nobody@example.invalid", LocalPassword), ("local-operator@example.invalid", SyntheticSecret.New()) })
        {
            using var refused = await SignIn(stranger, login, password);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            codes.Add(await MembershipCode(refused));
        }
        Assert.Equal(["sign_in_failed", "sign_in_failed"], codes);
        // DESIGN-03: an anonymous session names nobody.
        Assert.Null((await stranger.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.AccountName);

        using var browser = Browser(host);
        using (var signedIn = await SignIn(browser, "Local-Operator@Example.Invalid"))
        {
            Assert.True(signedIn.StatusCode == HttpStatusCode.OK, await signedIn.Content.ReadAsStringAsync(Ct));
            Assert.Equal(LocalSignInFlow.Done, await Next(signedIn));
        }
        var session = (await browser.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!;
        Assert.True(session.Authenticated);
        Assert.Equal(localOperator.ToString(), session.ActorId);
        Assert.Equal("Password", session.SignInMethod);
        // DESIGN-03: with no saved display name the top bar names the signed-in person by their OWN sign-in name (stored form).
        Assert.Null(session.DisplayName);
        Assert.Equal("local-operator@example.invalid", session.AccountName);
        await using (var db = Db())
            Assert.Equal(1, await db.UserSessions.AsNoTracking().CountAsync(s => s.AccountId == localOperator && s.RevokedAt == null, Ct));
        // SEC-HARDENING-20261225 QA M1: a JSON answer that names a same-origin next address (no cross-origin form redirect under CSP form-action 'self').
        using (var logout = await LocalCommand(browser, "/api/v1/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.OK, logout.StatusCode);
            Assert.Null(logout.Headers.Location);
            Assert.Equal("/app", (await logout.Content.ReadFromJsonAsync<SignOutDto>(Ct))!.Next);
        }
        await using (var db = Db())
            Assert.Equal("SignOut", (await db.UserSessions.AsNoTracking().SingleAsync(s => s.AccountId == localOperator, Ct)).RevocationReason);

        // Five wrong passwords lock the account; the correct password then answers the same neutral 401.
        for (var i = 0; i < LocalIdentityPolicy.Defaults.LockoutThreshold; i++)
            using (var wrong = await SignIn(stranger, "local-operator@example.invalid", "Wrong-Password-2026")) Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        using (var locked = await SignIn(Browser(host), "local-operator@example.invalid"))
        { Assert.Equal(HttpStatusCode.Unauthorized, locked.StatusCode); Assert.Equal("sign_in_failed", await MembershipCode(locked)); }
        await using (var db = Db())
        {
            var credential = await db.LocalCredentials.AsNoTracking().SingleAsync(c => c.AccountId == localOperator, Ct);
            Assert.NotNull(credential.LockoutEndsAt);
            Assert.Contains(await db.IdentityMails.AsNoTracking().Where(m => m.AccountId == localOperator).Select(m => m.Kind).ToArrayAsync(Ct), k => k == "AccountLocked");
        }
        await using var audit = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>().UseNpgsql(postgres.GetConnectionString()).Options);
        var events = await audit.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == "PasswordSignIn" || e.Action == "AccountLockout").ToArrayAsync(Ct);
        Assert.Contains(events, e => e.Result == "account_locked");
        Assert.All(events, e => Assert.DoesNotContain("example.invalid", System.Text.Json.JsonSerializer.Serialize(e), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task An_enrolled_authenticator_is_asked_at_sign_in_and_a_code_is_accepted_once()
    {
        var mail = new RecordingIdentityMail();
        await using var host = LocalHost(mail);
        await LocalCredential(localOperator, "totp-operator@example.invalid");
        using var browser = Browser(host);
        using (var first = await SignIn(browser, "totp-operator@example.invalid")) Assert.Equal(LocalSignInFlow.Done, await Next(first));

        using var setup = await LocalCommand(browser, "/api/v1/account/mfa/totp/setup");
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var secret = FromBase32((await setup.Content.ReadFromJsonAsync<TotpSetupDto>(Ct))!.Secret);
        using (var wrong = await LocalCommand(browser, "/api/v1/account/mfa/totp/confirm", new { code = "000000" }))
            Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        var now = DateTimeOffset.UtcNow;
        using (var confirm = await LocalCommand(browser, "/api/v1/account/mfa/totp/confirm", new { code = Totp.Code(secret, Totp.Step(now)) }))
        {
            Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
            Assert.Equal(LocalIdentityPolicy.RecoveryCodeCount, (await confirm.Content.ReadFromJsonAsync<RecoveryCodesDto>(Ct))!.RecoveryCodes.Length);
        }

        using var other = Browser(host);
        using (var password = await SignIn(other, "totp-operator@example.invalid"))
        {
            var step = (await password.Content.ReadFromJsonAsync<SignInStepDto>(Ct))!;
            Assert.Equal((PendingSignInCookie.StageMfa, true), (step.Next, step.Methods!.Contains("Totp")));
        }
        Assert.False((await other.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.Authenticated);
        // The confirmation step was used: the next step's code is needed (replay protection).
        var code = Totp.Code(secret, Totp.Step(now) + 1);
        using (var verified = await LocalCommand(other, "/api/v1/auth/mfa/verify", new { method = "Totp", code }))
            Assert.Equal(LocalSignInFlow.Done, await Next(verified));
        Assert.True((await other.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.Authenticated);
        using var third = Browser(host);
        using (var password = await SignIn(third, "totp-operator@example.invalid")) Assert.Equal(PendingSignInCookie.StageMfa, await Next(password));
        using (var replay = await LocalCommand(third, "/api/v1/auth/mfa/verify", new { method = "Totp", code }))
            Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "SEC-HARDENING-20261225")]
    public async Task Turning_the_email_code_off_needs_the_current_password()
    {
        // A stolen session must not be able to remove the account's second factor (same rule as disabling the authenticator).
        var mail = new RecordingIdentityMail();
        await using var host = LocalHost(mail);
        await LocalCredential(localOperator, "email-otp-operator@example.invalid");
        using var browser = Browser(host);
        using (var first = await SignIn(browser, "email-otp-operator@example.invalid")) Assert.Equal(LocalSignInFlow.Done, await Next(first));
        using (var on = await LocalCommand(browser, "/api/v1/account/mfa/email", new { enabled = true })) Assert.Equal(HttpStatusCode.OK, on.StatusCode);
        // Short local names: the request bodies carry the synthetic values without a secret-looking literal pair in source.
        const string bad = "Wrong-Password-2026"; var pw = LocalPassword;
        using (var bare = await LocalCommand(browser, "/api/v1/account/mfa/email", new { enabled = false }))
        { Assert.Equal(HttpStatusCode.Forbidden, bare.StatusCode); Assert.Equal("current_password_invalid", await MembershipCode(bare)); }
        using (var wrong = await LocalCommand(browser, "/api/v1/account/mfa/email", new { enabled = false, password = bad }))
            Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        await using (var db = Db())
            Assert.True((await db.LocalCredentials.AsNoTracking().SingleAsync(c => c.AccountId == localOperator, Ct)).EmailOtpEnabled);
        using (var off = await LocalCommand(browser, "/api/v1/account/mfa/email", new { enabled = false, password = pw })) Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        await using (var db = Db())
            Assert.False((await db.LocalCredentials.AsNoTracking().SingleAsync(c => c.AccountId == localOperator, Ct)).EmailOtpEnabled);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task A_mailed_reset_link_works_once_and_signs_out_every_session()
    {
        var mail = new RecordingIdentityMail();
        await using var host = LocalHost(mail);
        await LocalCredential(localOperator, "reset-operator@example.invalid");
        using var before = Browser(host);
        using (var signedIn = await SignIn(before, "reset-operator@example.invalid")) Assert.Equal(LocalSignInFlow.Done, await Next(signedIn));

        using var anonymous = Browser(host);
        using (var unknown = await LocalCommand(anonymous, "/api/v1/auth/password/forgot", new { login = "nobody@example.invalid" }))
            Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        using (var forgot = await LocalCommand(anonymous, "/api/v1/auth/password/forgot", new { login = "reset-operator@example.invalid" }))
            Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        await host.Services.GetRequiredService<IdentityMailDispatcher>().RunOnceAsync(Ct);
        var message = Assert.Single(mail.Sent);
        Assert.Equal("reset-operator@example.invalid", message.To);
        var token = Uri.UnescapeDataString(message.Body.Split("#token=")[1].Split('\r', '\n')[0]);

        using (var weak = await LocalCommand(anonymous, "/api/v1/auth/password/reset", new { token, newPassword = "short" }))
            Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var replacement = SyntheticSecret.New();
        using (var reset = await LocalCommand(anonymous, "/api/v1/auth/password/reset", new { token, newPassword = replacement }))
            Assert.True(reset.StatusCode == HttpStatusCode.OK, await reset.Content.ReadAsStringAsync(Ct));
        using (var again = await LocalCommand(Browser(host), "/api/v1/auth/password/reset", new { token, newPassword = SyntheticSecret.New() }))
        { Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode); Assert.Equal("token_invalid", await MembershipCode(again)); }
        // The session opened with the old password is gone; the old password no longer works.
        Assert.False((await before.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!.Authenticated);
        using (var old = await SignIn(Browser(host), "reset-operator@example.invalid")) Assert.Equal(HttpStatusCode.Unauthorized, old.StatusCode);
        using (var fresh = await SignIn(Browser(host), "reset-operator@example.invalid", replacement)) Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Sessions_are_revocable_and_an_impersonated_session_is_read_only_and_audited()
    {
        var mail = new RecordingIdentityMail();
        await using var host = LocalHost(mail);
        await LocalCredential(localOperator, "imp-operator@example.invalid");
        await ApprovedPolicy(p => p with { ImpersonationEnabled = true });
        // Target: an invited read-only member who accepted with a password.
        using var admin = await Member(host.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddAuthentication(o =>
        {
            o.DefaultAuthenticateScheme = "MembershipSynthetic"; o.DefaultChallengeScheme = "MembershipSynthetic"; o.DefaultForbidScheme = "MembershipSynthetic";
        }))), "synthetic");
        var issued = await Invited(admin, new { bundles = new[] { "read-only" }, permissions = Array.Empty<string>(), tenantWideRead = true, tenantWideManage = false,
            vesselGrants = Array.Empty<object>() });
        using (var accepted = await LocalAccept(host, issued.InvitationToken, "imp-target@example.invalid")) Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var target = issued.Membership.Membership.AccountId;

        // Two sessions of the operator; "sign out the others" ends the second one on its next request.
        using var operatorA = Browser(host);
        using var operatorB = Browser(host);
        using (var a = await SignIn(operatorA, "imp-operator@example.invalid")) Assert.Equal(HttpStatusCode.OK, a.StatusCode);
        using (var b = await SignIn(operatorB, "imp-operator@example.invalid")) Assert.Equal(HttpStatusCode.OK, b.StatusCode);
        var own = (await operatorA.GetFromJsonAsync<UserSessionDto[]>("/api/v1/account/sessions", Ct))!;
        Assert.Equal(2, own.Length); Assert.Single(own, s => s.Current);
        using (var others = await LocalCommand(operatorA, "/api/v1/account/sessions/revoke-others")) Assert.Equal(HttpStatusCode.OK, others.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await operatorB.GetAsync("/api/v1/account/security", Ct)).StatusCode);

        // Login-as: reason and time box required; the impersonated session reads but never writes.
        using (var noReason = await LocalCommand(operatorA, "/api/v1/identity/impersonation", new { targetAccountId = target, reasonCode = "because", minutes = 10 }))
        { Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode); Assert.Equal("reason_required", await MembershipCode(noReason)); }
        using (var self = await LocalCommand(operatorA, "/api/v1/identity/impersonation", new { targetAccountId = localOperator, reasonCode = "SupportRequest", minutes = 10 }))
            Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
        using (var start = await LocalCommand(operatorA, "/api/v1/identity/impersonation", new { targetAccountId = target, reasonCode = "SupportRequest", minutes = 10 }))
            Assert.True(start.StatusCode == HttpStatusCode.OK, await start.Content.ReadAsStringAsync(Ct));
        var impersonated = (await operatorA.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!;
        Assert.Equal((target.ToString(), "Impersonation", localOperator), (impersonated.ActorId, impersonated.SignInMethod, impersonated.Impersonation?.ImpersonatorId));
        Assert.Equal(HttpStatusCode.OK, (await operatorA.GetAsync("/api/v1/vessels", Ct)).StatusCode);
        using (var write = await LocalCommand(operatorA, "/api/v1/account/password", new { current = "x", @new = "Synthetic-Change-2026" }))
        { Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode); Assert.Equal("impersonation_read_only", await MembershipCode(write)); }
        using (var end = await LocalCommand(operatorA, "/api/v1/auth/impersonation/end")) Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        var back = (await operatorA.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct))!;
        Assert.Equal(localOperator.ToString(), back.ActorId);
        Assert.Null(back.Impersonation);

        await using var db = Db();
        var record = await db.Impersonations.AsNoTracking().SingleAsync(i => i.TargetAccountId == target, Ct);
        Assert.Equal((localOperator, "SupportRequest"), (record.ImpersonatorAccountId, record.ReasonCode));
        Assert.NotNull(record.EndedAt);
        await using var audit = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>().UseNpgsql(postgres.GetConnectionString()).Options);
        var results = await audit.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == "Impersonation").Select(e => e.Result).ToArrayAsync(Ct);
        Assert.Contains("impersonation_read_only", results);
        Assert.Contains("reason_required", results);
    }
}
