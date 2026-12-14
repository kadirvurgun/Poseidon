using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-LOCAL-01 WP-B unit coverage: sign-in step decision, the impersonation read-only rule, the pending second-factor
// cookie and the identity mail templates. No host, IdP or database.
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class LocalIdentityUnitTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static LocalSignInFlow.Facts Facts(bool mustChange = false, DateTimeOffset? changed = null, bool totp = false, bool emailOtp = false,
        bool verified = true, bool recovery = false, bool admin = false) => new(mustChange, changed ?? Now, totp, emailOtp, verified, recovery, admin);

    [Fact]
    public void A_forced_or_expired_password_change_comes_before_the_second_factor()
    {
        var policy = LocalIdentityPolicy.Defaults with { MfaMode = LocalIdentityPolicy.MfaRequired };
        Assert.Equal(PendingSignInCookie.StageChangeCredential, LocalSignInFlow.Next(policy, Facts(mustChange: true, totp: true), Now).Next);
        var aging = policy with { PasswordMaxAgeDays = 90 };
        Assert.Equal(PendingSignInCookie.StageChangeCredential, LocalSignInFlow.Next(aging, Facts(changed: Now.AddDays(-90), totp: true), Now).Next);
        Assert.Equal(PendingSignInCookie.StageMfa, LocalSignInFlow.Next(aging, Facts(changed: Now.AddDays(-89), totp: true), Now).Next);
    }

    [Fact]
    public void Optional_mfa_asks_only_enrolled_factors_and_recovery_codes_back_up_the_authenticator()
    {
        var policy = LocalIdentityPolicy.Defaults; // Optional
        Assert.Equal(LocalSignInFlow.Done, LocalSignInFlow.Next(policy, Facts(), Now).Next);
        var step = LocalSignInFlow.Next(policy, Facts(totp: true, emailOtp: true, recovery: true), Now);
        Assert.Equal(PendingSignInCookie.StageMfa, step.Next);
        Assert.Equal(["Totp", "EmailOtp", "RecoveryCode"], step.Methods);
        // An e-mail code needs a verified address; a policy that disallows a factor does not offer it.
        Assert.Equal(LocalSignInFlow.Done, LocalSignInFlow.Next(policy, Facts(emailOtp: true, verified: false), Now).Next);
        Assert.Equal(["Totp"], LocalSignInFlow.Next(policy with { AllowEmailOtp = false }, Facts(totp: true, emailOtp: true), Now).Methods);
    }

    [Fact]
    public void Required_mfa_without_enrolment_uses_the_verified_email_or_forces_authenticator_enrolment()
    {
        var required = LocalIdentityPolicy.Defaults with { MfaMode = LocalIdentityPolicy.MfaRequired };
        Assert.Equal(PendingSignInCookie.StageMfa + ":EmailOtp", Text(LocalSignInFlow.Next(required, Facts(), Now)));
        Assert.Equal(PendingSignInCookie.StageEnroll + ":Totp", Text(LocalSignInFlow.Next(required, Facts(verified: false), Now)));
        Assert.Equal("unavailable", LocalSignInFlow.Next(required with { AllowTotp = false }, Facts(verified: false), Now).Next);
        var admins = LocalIdentityPolicy.Defaults with { MfaMode = LocalIdentityPolicy.MfaRequiredForAdmins };
        Assert.Equal(LocalSignInFlow.Done, LocalSignInFlow.Next(admins, Facts(), Now).Next);
        Assert.Equal(PendingSignInCookie.StageMfa, LocalSignInFlow.Next(admins, Facts(admin: true), Now).Next);
        Assert.Equal(LocalSignInFlow.Done, LocalSignInFlow.Next(LocalIdentityPolicy.Defaults with { MfaMode = LocalIdentityPolicy.MfaOff }, Facts(totp: true), Now).Next);
    }

    private static string Text(LocalSignInFlow.Step step) => step.Next + ":" + string.Join(',', step.Methods);

    [Theory]
    [InlineData("GET", "/api/v1/vessels", true)]
    [InlineData("HEAD", "/api/v1/vessels", true)]
    [InlineData("OPTIONS", "/api/v1/vessels", true)]
    [InlineData("GET", "/app/crew", true)]
    [InlineData("POST", "/api/v1/auth/impersonation/end", true)]
    [InlineData("POST", "/api/v1/auth/logout", true)]
    [InlineData("POST", "/api/v1/vessels", false)]
    [InlineData("PUT", "/api/v1/crew/1", false)]
    [InlineData("DELETE", "/api/v1/crew/1", false)]
    [InlineData("POST", "/api/v1/account/password", false)]
    [InlineData("POST", "/api/v1/identity/impersonation", false)]
    [InlineData("POST", "/api/v1/auth/impersonation/end/extra", false)]
    public void An_impersonated_session_is_read_only(string method, string path, bool allowed) =>
        Assert.Equal(allowed, UserSessionGate.AllowedWhileImpersonating(method, new PathString(path)));

    private static IdentitySecrets Secrets() => new(new EphemeralDataProtectionProvider());

    private static DefaultHttpContext WithCookie(string value)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{PendingSignInCookie.Name}={value}";
        return context;
    }

    [Fact]
    public void The_pending_second_factor_cookie_is_protected_bounded_and_secure()
    {
        var secrets = Secrets();
        var writer = new DefaultHttpContext();
        var state = new PendingSignIn(Guid.NewGuid(), Guid.NewGuid(), PendingSignInCookie.StageMfa, ["Totp"], 0);
        PendingSignInCookie.Write(writer, secrets, state);
        var header = writer.Response.Headers.SetCookie.ToString();
        Assert.StartsWith(PendingSignInCookie.Name + "=", header);
        Assert.Contains("secure", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(state.AccountId.ToString(), header);
        var value = header[(PendingSignInCookie.Name.Length + 1)..].Split(';')[0];

        var read = PendingSignInCookie.Read(WithCookie(value), secrets);
        Assert.NotNull(read);
        Assert.Equal((state.AccountId, state.TenantId, state.Stage), (read.AccountId, read.TenantId, read.Stage));
        // Another key ring, a tampered value or an exhausted attempt counter is no pending sign-in.
        Assert.Null(PendingSignInCookie.Read(WithCookie(value), Secrets()));
        Assert.Null(PendingSignInCookie.Read(WithCookie(value[..^2] + "AA"), secrets));
        var exhausted = new DefaultHttpContext();
        PendingSignInCookie.Write(exhausted, secrets, state with { Attempts = PendingSignInCookie.MaxAttempts });
        var spent = exhausted.Response.Headers.SetCookie.ToString()[(PendingSignInCookie.Name.Length + 1)..].Split(';')[0];
        Assert.Null(PendingSignInCookie.Read(WithCookie(spent), secrets));
        Assert.Null(PendingSignInCookie.Read(new DefaultHttpContext(), secrets));
    }

    [Theory]
    [InlineData("EmailVerification", "tr", "doğrulayın")]
    [InlineData("EmailVerification", "en", "Verify")]
    [InlineData("PasswordReset", "en", "password reset")]
    [InlineData("Invitation", "tr", "daveti")]
    public void Link_templates_carry_the_link_and_render_in_the_account_language(string kind, string language, string subjectPart)
    {
        var message = IdentityMailTemplates.Render(kind, new IdentityMailPayload("holder@example.invalid", language, "https://poseidon.example/app/x?token=abc", null, "Deniz"))!;
        Assert.Equal("holder@example.invalid", message.To);
        Assert.Contains(subjectPart, message.Subject);
        Assert.Contains("https://poseidon.example/app/x?token=abc", message.Body);
        Assert.Contains("Deniz", message.Body);
    }

    [Fact]
    public void Templates_need_their_secret_part_and_never_render_an_unknown_kind()
    {
        Assert.Null(IdentityMailTemplates.Render("PasswordReset", new IdentityMailPayload("a@example.invalid", "en", null, null, null)));
        Assert.Null(IdentityMailTemplates.Render("EmailOtp", new IdentityMailPayload("a@example.invalid", "en", null, null, null)));
        Assert.Null(IdentityMailTemplates.Render("Unknown", new IdentityMailPayload("a@example.invalid", "en", "https://x.example", "123456", null)));
        var otp = IdentityMailTemplates.Render("EmailOtp", new IdentityMailPayload("a@example.invalid", "en", null, "123456", "Name\r\nBcc: x@evil.example"))!;
        Assert.Contains("123456", otp.Body);
        Assert.DoesNotContain("\r\nBcc:", otp.Body); // display names are folded to one line
        Assert.NotNull(IdentityMailTemplates.Render("PasswordChanged", new IdentityMailPayload("a@example.invalid", "tr", null, null, null)));
        Assert.NotNull(IdentityMailTemplates.Render("AccountLocked", new IdentityMailPayload("a@example.invalid", "en", null, null, null)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 5)]
    [InlineData(3, 15)]
    [InlineData(4, 60)]
    [InlineData(9, 60)]
    public void Identity_mail_retries_back_off(int attempt, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), IdentityMailDispatcher.Delay(attempt));

    [Fact]
    public void Email_codes_are_salted_per_token()
    {
        var account = Guid.NewGuid();
        var a = LocalIdentityEndpoints.EmailCodeHash(account, Guid.NewGuid(), "123456");
        var b = LocalIdentityEndpoints.EmailCodeHash(account, Guid.NewGuid(), "123456");
        Assert.NotEqual(a, b);
        Assert.Equal(64, a.Length);
    }
}
