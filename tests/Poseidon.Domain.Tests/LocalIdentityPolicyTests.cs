using System.Text;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// IDENTITY-LOCAL-01 WP-B: the built-in identity provider's pure rules (52.02 Rev3 "Parola ve MFA", NIST SP 800-63B rev4,
// RFC 6238). No host, clock or database.
[Trait("Requirement", "IDENTITY-LOCAL-01")]
public sealed class LocalIdentityPolicyTests
{
    private static readonly byte[] RfcSecret = Encoding.ASCII.GetBytes("12345678901234567890");
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    // RFC 6238 Appendix B (SHA-1): 94287082 at T=59 and 07081804 at T=1111111109; the 6-digit codes are their last 6 digits.
    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    public void Totp_matches_the_rfc_6238_vectors(long unixSeconds, string expected)
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        Assert.Equal(expected, Totp.Code(RfcSecret, Totp.Step(at)));
        Assert.Equal(Totp.Step(at), Totp.Verify(RfcSecret, expected, at, null));
    }

    [Fact]
    public void Totp_accepts_one_step_of_drift_and_never_the_same_step_twice()
    {
        var at = DateTimeOffset.FromUnixTimeSeconds(1111111109);
        var step = Totp.Step(at);
        var previous = Totp.Code(RfcSecret, step - 1);
        Assert.Equal(step - 1, Totp.Verify(RfcSecret, previous, at, null));
        Assert.Null(Totp.Verify(RfcSecret, Totp.Code(RfcSecret, step - 2), at, null));
        Assert.Null(Totp.Verify(RfcSecret, Totp.Code(RfcSecret, step), at, lastUsedStep: step)); // replay
        Assert.Equal(step, Totp.Verify(RfcSecret, "081 804", at, step - 1)); // spaces from the app display are ignored
        Assert.Null(Totp.Verify(RfcSecret, "08180", at, null));
        Assert.Null(Totp.Verify(RfcSecret, null, at, null));
    }

    [Fact]
    public void Totp_secret_and_otpauth_uri_follow_the_authenticator_format()
    {
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Totp.Base32(RfcSecret));
        var uri = Totp.OtpAuthUri("POSEIDON", "holder@example.invalid", RfcSecret);
        Assert.StartsWith("otpauth://totp/POSEIDON:holder%40example.invalid?secret=GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", uri);
        Assert.Contains("&digits=6&period=30", uri);
        Assert.Equal(20, Totp.NewSecret().Length);
    }

    [Fact]
    public void Password_rules_prefer_length_and_refuse_common_or_personal_passwords()
    {
        var policy = LocalIdentityPolicy.Defaults;
        Assert.Empty(LocalIdentityPolicy.ValidatePassword("correct horse battery staple", policy));
        Assert.Equal(["password_required"], LocalIdentityPolicy.ValidatePassword(null, policy));
        Assert.Contains("password_too_short", LocalIdentityPolicy.ValidatePassword("Short-1!", policy));
        Assert.Contains("password_common", LocalIdentityPolicy.ValidatePassword("aaaaaaaaaaaaaa", policy));
        Assert.Contains("password_common", LocalIdentityPolicy.ValidatePassword("abcdefghijklmn", policy));
        Assert.Contains("password_contains_personal", LocalIdentityPolicy.ValidatePassword("kaptan-ahmet-river-2026", policy, "ahmet.kaptan@example.invalid"));
        Assert.Contains("password_control_character", LocalIdentityPolicy.ValidatePassword("long enough pass\u0001word", policy));
        var strict = policy with { RequireDigit = true, RequireSymbol = true, RequireUppercase = true };
        Assert.Equal(["password_uppercase_required", "password_digit_required", "password_symbol_required"],
            LocalIdentityPolicy.ValidatePassword("only lowercase words here", strict));
    }

    [Fact]
    public void Lockout_starts_at_the_threshold_and_doubles_for_consecutive_lockouts()
    {
        var policy = LocalIdentityPolicy.Defaults; // 5 attempts, 15 minutes
        Assert.Equal((4, (DateTimeOffset?)null, 0), LocalIdentityPolicy.RegisterFailure(3, 0, policy, Now));
        Assert.Equal((0, (DateTimeOffset?)Now.AddMinutes(15), 1), LocalIdentityPolicy.RegisterFailure(4, 0, policy, Now));
        Assert.Equal(Now.AddMinutes(30), LocalIdentityPolicy.RegisterFailure(4, 1, policy, Now).LockoutEndsAt);
        Assert.Equal(Now.AddHours(24), LocalIdentityPolicy.RegisterFailure(4, 30, policy, Now).LockoutEndsAt);
        Assert.True(LocalIdentityPolicy.IsLockedOut(Now.AddMinutes(1), Now));
        Assert.False(LocalIdentityPolicy.IsLockedOut(Now, Now));
        Assert.False(LocalIdentityPolicy.IsLockedOut(null, Now));
    }

    [Fact]
    public void Codes_and_tokens_are_bound_hashed_and_never_stored_in_clear()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.NotEqual(LocalIdentityPolicy.HashCode(a, LocalIdentityPolicy.PurposeEmailOtp, "123456"), LocalIdentityPolicy.HashCode(b, LocalIdentityPolicy.PurposeEmailOtp, "123456"));
        Assert.Equal(64, LocalIdentityPolicy.Hash(LocalIdentityPolicy.NewUrlToken()).Length);
        Assert.Matches("^[0-9]{6}$", LocalIdentityPolicy.NewNumericCode());
        var codes = LocalIdentityPolicy.NewRecoveryCodes();
        Assert.Equal(LocalIdentityPolicy.RecoveryCodeCount, codes.Distinct().Count());
        Assert.All(codes, c => Assert.Matches("^[a-z2-9]{5}-[a-z2-9]{5}$", c));
        Assert.Equal(LocalIdentityPolicy.HashRecoveryCode(a, codes[0]), LocalIdentityPolicy.HashRecoveryCode(a, " " + codes[0].ToUpperInvariant().Replace("-", "") + " "));
    }

    [Theory]
    [InlineData(LocalIdentityPolicy.MfaOff, false, true, false)]
    [InlineData(LocalIdentityPolicy.MfaOptional, false, true, false)]
    [InlineData(LocalIdentityPolicy.MfaOptional, true, false, true)]
    [InlineData(LocalIdentityPolicy.MfaRequired, false, false, true)]
    [InlineData(LocalIdentityPolicy.MfaRequiredForAdmins, false, true, true)]
    [InlineData(LocalIdentityPolicy.MfaRequiredForAdmins, false, false, false)]
    public void Second_factor_requirement_follows_the_policy_mode(string mode, bool enrolled, bool administrator, bool required) =>
        Assert.Equal(required, LocalIdentityPolicy.RequiresMfa(LocalIdentityPolicy.Defaults with { MfaMode = mode }, enrolled, administrator));

    [Fact]
    public void Impersonation_is_off_by_default_time_boxed_and_never_reaches_administrators_or_wider_authority()
    {
        var actor = Guid.NewGuid(); var target = Guid.NewGuid();
        string[] mine = ["directory.read", "crew.read", "identity.impersonate"];
        string? Check(IdentityPolicySettings p, Guid t, string[] targetPermissions, string? reason = "SupportRequest", int minutes = 15, bool nested = false,
            bool permission = true, bool sameTenant = true, bool active = true) =>
            LocalIdentityPolicy.ImpersonationViolation(p, permission, actor, t, sameTenant, active, mine, targetPermissions, reason, minutes, nested);
        var on = LocalIdentityPolicy.Defaults with { ImpersonationEnabled = true };
        Assert.Equal("impersonation_disabled", Check(LocalIdentityPolicy.Defaults, target, ["directory.read"]));
        Assert.Equal("permission_denied", Check(on, target, ["directory.read"], permission: false));
        Assert.Equal("impersonation_nested", Check(on, target, ["directory.read"], nested: true));
        Assert.Equal("impersonation_self", Check(on, actor, ["directory.read"]));
        Assert.Equal("impersonation_target_unavailable", Check(on, target, ["directory.read"], sameTenant: false));
        Assert.Equal("impersonation_target_unavailable", Check(on, target, ["directory.read"], active: false));
        Assert.Equal("reason_required", Check(on, target, ["directory.read"], reason: "free text"));
        Assert.Equal("impersonation_duration", Check(on, target, ["directory.read"], minutes: 31));
        Assert.Equal("impersonation_duration", Check(on, target, ["directory.read"], minutes: 0));
        Assert.Equal("impersonation_target_privileged", Check(on, target, ["directory.read", "membership.manage"]));
        Assert.Equal("impersonation_exceeds_authority", Check(on, target, ["directory.read", "departure.decide"]));
        Assert.Null(Check(on, target, ["directory.read", "crew.read"]));
    }

    [Theory]
    [InlineData("Holder@Example.Invalid", true)]
    [InlineData("a@b", false)]
    [InlineData("no-at-sign.example", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Login_is_a_normalised_e_mail_address(string? value, bool valid)
    {
        Assert.Equal(valid, LocalIdentityPolicy.IsValidLogin(value));
        if (valid) Assert.Equal("holder@example.invalid", LocalIdentityPolicy.NormalizeLogin(value));
    }
}
