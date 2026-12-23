using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Poseidon.Domain;

// IDENTITY-LOCAL-01 (docs/tasks/IDENTITY-LOCAL-01.md). POSEIDON is its own identity provider. 52.02 Rev3 "Parola ve MFA"
// requires an identity policy before a local password engine exists: IdentityPolicySettings is that policy (tenant revision,
// maker-checker). Defaults follow NIST SP 800-63B rev4: length over composition, a block list, no periodic expiry, rate
// limiting / lockout, a second factor available to every account.
public sealed record IdentityPolicySettings
{
    public int PasswordMinLength { get; init; } = 12;
    public int PasswordMaxLength { get; init; } = 128;
    public bool RequireUppercase { get; init; }
    public bool RequireLowercase { get; init; }
    public bool RequireDigit { get; init; }
    public bool RequireSymbol { get; init; }
    // Number of earlier passwords that cannot be reused (0 = off).
    public int PasswordHistory { get; init; } = 5;
    // Days after which a password must be changed (0 = never, the NIST default).
    public int PasswordMaxAgeDays { get; init; }
    public int LockoutThreshold { get; init; } = 5;
    public int LockoutMinutes { get; init; } = 15;
    public int ResetTokenMinutes { get; init; } = 30;
    public int VerificationTokenHours { get; init; } = 48;
    public bool RequireVerifiedEmail { get; init; } = true;
    // Off: no second factor asked; Optional: asked when the user enrolled one; Required: every sign-in; RequiredForAdmins:
    // required for accounts holding identity administration permissions.
    public string MfaMode { get; init; } = LocalIdentityPolicy.MfaOptional;
    public bool AllowTotp { get; init; } = true;
    public bool AllowEmailOtp { get; init; } = true;
    public int SessionMinutes { get; init; } = 30;
    public bool ImpersonationEnabled { get; init; }
    public int ImpersonationMaxMinutes { get; init; } = 30;
    public bool AllowPasswordSignIn { get; init; } = true;
    // SYSADMIN-02 (PO request 13.12.2026): the tenant lets its system administrator approve/publish its own administrative configuration
    // (SystemAdministratorSelfApproval lists the covered commands). Off by default: maker != approver (54.02 Rev4) stays the default.
    public bool SystemAdministratorSelfApproval { get; init; }
}

public static class LocalIdentityPolicy
{
    // Issuer stamped into every session POSEIDON issues itself. Subject is the account id ("D" format).
    public const string LocalIssuer = "urn:poseidon:local";
    public const string MfaOff = "Off";
    public const string MfaOptional = "Optional";
    public const string MfaRequired = "Required";
    public const string MfaRequiredForAdmins = "RequiredForAdmins";
    public static readonly string[] MfaModes = [MfaOff, MfaOptional, MfaRequired, MfaRequiredForAdmins];

    public static readonly IdentityPolicySettings Defaults = new();

    // Permissions that make an account an identity administrator (MFA "RequiredForAdmins", never impersonable).
    public static readonly string[] AdministratorPermissions =
        ["membership.manage", "membership.security.suspend", "identity.policy.manage", "identity.provider.manage", "identity.impersonate",
         "identity.account.manage", "role.publish", "platform.tenant.manage"];

    public static bool IsAdministrator(IEnumerable<string> permissions) => permissions.Any(p => AdministratorPermissions.Contains(p, StringComparer.Ordinal));

    // Closed policy validation. Weakening below these floors is refused even by an approved revision.
    public static string[] ValidateSettings(IdentityPolicySettings s)
    {
        var errors = new List<string>();
        if (s.PasswordMinLength is < 8 or > 64) errors.Add("password_min_length_range");
        if (s.PasswordMaxLength is < 64 or > 256 || s.PasswordMaxLength < s.PasswordMinLength) errors.Add("password_max_length_range");
        if (s.PasswordHistory is < 0 or > 24) errors.Add("password_history_range");
        if (s.PasswordMaxAgeDays is < 0 or > 730) errors.Add("password_max_age_range");
        if (s.LockoutThreshold is < 3 or > 20) errors.Add("lockout_threshold_range");
        if (s.LockoutMinutes is < 1 or > 1440) errors.Add("lockout_minutes_range");
        if (s.ResetTokenMinutes is < 5 or > 1440) errors.Add("reset_token_minutes_range");
        if (s.VerificationTokenHours is < 1 or > 168) errors.Add("verification_token_hours_range");
        if (!MfaModes.Contains(s.MfaMode, StringComparer.Ordinal)) errors.Add("mfa_mode_unknown");
        if (s.MfaMode != MfaOff && !s.AllowTotp && !s.AllowEmailOtp) errors.Add("mfa_method_required");
        if (s.SessionMinutes is < 5 or > 720) errors.Add("session_minutes_range");
        if (s.ImpersonationMaxMinutes is < 5 or > 240) errors.Add("impersonation_minutes_range");
        return [.. errors];
    }

    // ---- Passwords ----------------------------------------------------------------------------------------------------
    // A short block list of the most common breached passwords (lower-case). Matching is exact or by normalized stem.
    private static readonly HashSet<string> Blocked = new(StringComparer.Ordinal)
    {
        "123456", "123456789", "12345678", "password", "qwerty123", "qwerty", "1q2w3e4r", "11111111", "000000", "iloveyou",
        "admin", "administrator", "welcome", "letmein", "monkey", "dragon", "sunshine", "princess", "football", "baseball",
        "abc123", "passw0rd", "password1", "password123", "qwertyuiop", "asdfghjkl", "zxcvbnm", "1234567890", "987654321",
        "superman", "batman", "trustno1", "changeme", "default", "secret", "master", "poseidon", "parola", "sifre", "şifre",
        "deneme", "deneme123", "galatasaray", "fenerbahce", "besiktas", "trabzonspor", "istanbul", "ankara", "turkiye", "türkiye",
        "qazwsx", "1qaz2wsx", "aa123456", "q1w2e3r4", "qwe123", "123qwe", "123123", "654321", "666666", "777777", "888888",
        "121212", "112233", "123321", "aaaaaa", "mustafa", "mehmet", "ahmet", "captain", "kaptan", "vessel", "gemi", "denizci",
    };

    public static string NormalizeLogin(string? value) => (value ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormC);

    public static bool IsValidLogin(string? value)
    {
        var login = NormalizeLogin(value);
        if (login.Length is < 3 or > 254 || login.Any(char.IsWhiteSpace) || login.Any(char.IsControl)) return false;
        var at = login.IndexOf('@');
        return at > 0 && at == login.LastIndexOf('@') && login.IndexOf('.', at) > at + 1 && !login.EndsWith('.');
    }

    // Returns closed error codes; empty means acceptable. context: login name, display name and other personal words.
    public static string[] ValidatePassword(string? password, IdentityPolicySettings policy, params string?[] context)
    {
        if (string.IsNullOrEmpty(password)) return ["password_required"];
        var errors = new List<string>();
        var length = new StringInfo(password).LengthInTextElements;
        if (length < policy.PasswordMinLength) errors.Add("password_too_short");
        if (length > policy.PasswordMaxLength) errors.Add("password_too_long");
        if (password.Any(char.IsControl)) errors.Add("password_control_character");
        if (policy.RequireUppercase && !password.Any(char.IsUpper)) errors.Add("password_uppercase_required");
        if (policy.RequireLowercase && !password.Any(char.IsLower)) errors.Add("password_lowercase_required");
        if (policy.RequireDigit && !password.Any(char.IsDigit)) errors.Add("password_digit_required");
        if (policy.RequireSymbol && password.All(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c))) errors.Add("password_symbol_required");
        var lower = password.ToLowerInvariant();
        var stem = new string(lower.Where(char.IsLetterOrDigit).ToArray()).TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        if (Blocked.Contains(lower) || stem.Length > 0 && Blocked.Contains(stem) || lower.Distinct().Count() <= 2 || IsSequence(lower))
            errors.Add("password_common");
        foreach (var word in context.Where(c => !string.IsNullOrWhiteSpace(c)).SelectMany(c => c!.ToLowerInvariant().Split(['@', '.', ' ', '-', '_'], StringSplitOptions.RemoveEmptyEntries)))
            if (word.Length >= 4 && lower.Contains(word, StringComparison.Ordinal)) { errors.Add("password_contains_personal"); break; }
        return [.. errors.Distinct()];
    }

    private static bool IsSequence(string value)
    {
        if (value.Length < 6) return false;
        var up = true; var down = true;
        for (var i = 1; i < value.Length; i++)
        {
            if (value[i] != value[i - 1] + 1) up = false;
            if (value[i] != value[i - 1] - 1) down = false;
        }
        return up || down;
    }

    public static bool PasswordExpired(DateTimeOffset? changedAt, IdentityPolicySettings policy, DateTimeOffset now) =>
        policy.PasswordMaxAgeDays > 0 && changedAt is { } changed && changed.AddDays(policy.PasswordMaxAgeDays) <= now;

    // ---- Lockout ------------------------------------------------------------------------------------------------------
    public static bool IsLockedOut(DateTimeOffset? lockoutEndsAt, DateTimeOffset now) => lockoutEndsAt is { } end && end > now;

    // After a failed attempt: the new failure count and, when the threshold is reached, the lockout end (counter resets).
    // Each consecutive lockout doubles the duration (capped at 24 h) so a slow brute force cannot continue at full speed.
    public static (int Failures, DateTimeOffset? LockoutEndsAt, int LockoutCount) RegisterFailure(int failures, int lockoutCount,
        IdentityPolicySettings policy, DateTimeOffset now)
    {
        var next = failures + 1;
        if (next < policy.LockoutThreshold) return (next, null, lockoutCount);
        var minutes = Math.Min(1440d, policy.LockoutMinutes * Math.Pow(2, Math.Min(lockoutCount, 10)));
        return (0, now.AddMinutes(minutes), lockoutCount + 1);
    }

    // ---- Tokens (verification, reset, e-mail OTP, invitation password) ------------------------------------------------
    public const string PurposeEmailVerification = "EmailVerification";
    public const string PurposePasswordReset = "PasswordReset";
    public const string PurposeEmailOtp = "EmailOtp";
    public static readonly string[] TokenPurposes = [PurposeEmailVerification, PurposePasswordReset, PurposeEmailOtp];
    public const int EmailOtpMinutes = 10;
    public const int EmailOtpMaxAttempts = 5;

    // 256-bit URL-safe token; only its SHA-256 is stored.
    public static string NewUrlToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string NewNumericCode(int digits = 6) =>
        RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, digits)).ToString(new string('0', digits), CultureInfo.InvariantCulture);

    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // Hash bound to its account so the same numeric code never collides across accounts.
    public static string HashCode(Guid accountId, string purpose, string code) => Hash(accountId.ToString("D") + "|" + purpose + "|" + code.Trim());

    public static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // ---- Recovery codes -----------------------------------------------------------------------------------------------
    public const int RecoveryCodeCount = 10;
    private const string RecoveryAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    public static string[] NewRecoveryCodes() => [.. Enumerable.Range(0, RecoveryCodeCount).Select(_ =>
        new string(Enumerable.Range(0, 10).Select(_ => RecoveryAlphabet[RandomNumberGenerator.GetInt32(RecoveryAlphabet.Length)]).ToArray()).Insert(5, "-"))];

    public static string NormalizeRecoveryCode(string? code) => new string((code ?? "").Trim().ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static string HashRecoveryCode(Guid accountId, string code) => Hash(accountId.ToString("D") + "|recovery|" + NormalizeRecoveryCode(code));

    // ---- Avatar -------------------------------------------------------------------------------------------------------
    public const int AvatarMaxBytes = 512 * 1024;

    // Content type from magic bytes only (never from the client header or file name).
    public static string? AvatarContentType(ReadOnlySpan<byte> data)
    {
        if (data.Length is < 12 or > AvatarMaxBytes) return null;
        if (data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return "image/jpeg";
        if (data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    // ---- Preferences --------------------------------------------------------------------------------------------------
    public static readonly string[] Languages = ["tr", "en", "de", "fr", "es", "it", "pt", "nl", "el", "ru", "uk", "pl", "ro", "bg", "ar", "zh", "ja"];

    public static bool IsValidTimeZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 64) return false;
        try { TimeZoneInfo.FindSystemTimeZoneById(id); return true; }
        catch (TimeZoneNotFoundException) { return false; }
        catch (InvalidTimeZoneException) { return false; }
    }

    // ---- Impersonation (login-as) -------------------------------------------------------------------------------------
    public static readonly string[] ImpersonationReasons = ["SupportRequest", "Troubleshooting", "AccessReview", "Training"];

    // 52.02 §9: off by default; separate permission, reason, time box. The target must not be an identity administrator,
    // must be another active account of the same tenant and must not hold any permission the impersonator lacks.
    public static string? ImpersonationViolation(IdentityPolicySettings policy, bool hasPermission, Guid impersonator, Guid target,
        bool sameTenant, bool targetActive, IReadOnlyCollection<string> impersonatorPermissions, IReadOnlyCollection<string> targetPermissions,
        string? reasonCode, int minutes, bool alreadyImpersonating)
    {
        if (!policy.ImpersonationEnabled) return "impersonation_disabled";
        if (!hasPermission) return "permission_denied";
        if (alreadyImpersonating) return "impersonation_nested";
        if (impersonator == target) return "impersonation_self";
        if (!sameTenant || !targetActive) return "impersonation_target_unavailable";
        if (reasonCode == null || !ImpersonationReasons.Contains(reasonCode, StringComparer.Ordinal)) return "reason_required";
        if (minutes < 1 || minutes > policy.ImpersonationMaxMinutes) return "impersonation_duration";
        if (IsAdministrator(targetPermissions)) return "impersonation_target_privileged";
        if (targetPermissions.Any(p => !impersonatorPermissions.Contains(p))) return "impersonation_exceeds_authority";
        return null;
    }

    // ---- Sessions -----------------------------------------------------------------------------------------------------
    public static readonly string[] SignInMethods = ["Password", "Oidc", "Ldap", "Impersonation"];
    public static readonly string[] MfaMethods = ["Totp", "EmailOtp", "RecoveryCode"];
    public static readonly string[] SessionRevocationReasons = ["SignOut", "UserRevoked", "AdminRevoked", "PasswordChanged", "PasswordReset",
        "MfaChanged", "AccountDisabled", "ImpersonationEnded", "Expired"];

    public static bool RequiresMfa(IdentityPolicySettings policy, bool enrolled, bool administrator) => policy.MfaMode switch
    {
        MfaRequired => true,
        MfaRequiredForAdmins => administrator || enrolled,
        MfaOptional => enrolled,
        _ => false
    };

    // ---- External providers -------------------------------------------------------------------------------------------
    public const string ProviderGoogle = "Google";
    public const string ProviderMicrosoft = "Microsoft";
    public const string ProviderOidc = "Oidc";
    public const string ProviderLdap = "Ldap";
    public static readonly string[] ProviderKinds = [ProviderGoogle, ProviderMicrosoft, ProviderOidc, ProviderLdap];

    public static string? DefaultAuthority(string kind, string? tenantHint = null) => kind switch
    {
        ProviderGoogle => "https://accounts.google.com",
        ProviderMicrosoft => $"https://login.microsoftonline.com/{(string.IsNullOrWhiteSpace(tenantHint) ? "common" : tenantHint)}/v2.0",
        _ => null
    };

    public static bool AllowedDomain(string? email, string? allowedDomains)
    {
        if (string.IsNullOrWhiteSpace(allowedDomains)) return true;
        var at = email?.LastIndexOf('@') ?? -1;
        if (at < 0) return false;
        var domain = email![(at + 1)..].ToLowerInvariant();
        return allowedDomains.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries).Any(d => string.Equals(d.Trim().TrimStart('@'), domain, StringComparison.OrdinalIgnoreCase));
    }

    // ---- Codes --------------------------------------------------------------------------------------------------------
    public static bool IsCatalogCode(string? code) => code is { Length: >= 2 and <= 40 } && code.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-') && char.IsAsciiLetterUpper(code[0]);
}

// RFC 6238 TOTP (HMAC-SHA1, 30-second step, 6 digits), compatible with Google Authenticator, Microsoft Authenticator,
// Authy and other authenticator apps. The secret is generated here and stored protected by the API (Data Protection).
public static class Totp
{
    public const int Digits = 6;
    public const int StepSeconds = 30;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);

    public static long Step(DateTimeOffset now) => now.ToUnixTimeSeconds() / StepSeconds;

    public static string Code(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        for (var i = 7; i >= 0; i--) { counter[i] = (byte)(step & 0xFF); step >>= 8; }
        var hash = HMACSHA1.HashData(secret, counter);
        var offset = hash[^1] & 0x0F;
        var binary = (hash[offset] & 0x7F) << 24 | hash[offset + 1] << 16 | hash[offset + 2] << 8 | hash[offset + 3];
        return (binary % 1_000_000).ToString("000000", CultureInfo.InvariantCulture);
    }

    // Accepts the current step ±1 (clock drift). Returns the matched step, which must be greater than the last used step
    // so a code is never accepted twice (replay).
    public static long? Verify(byte[] secret, string? code, DateTimeOffset now, long? lastUsedStep)
    {
        var digits = new string((code ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length != Digits) return null;
        var current = Step(now);
        long? matched = null;
        for (var s = current - 1; s <= current + 1; s++)
            if (LocalIdentityPolicy.FixedTimeEquals(Code(secret, s), digits) && (lastUsedStep is null || s > lastUsedStep)) matched = s;
        return matched;
    }

    public static string Base32(byte[] data)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in data)
        {
            buffer = buffer << 8 | b; bits += 8;
            while (bits >= 5) { sb.Append(Base32Alphabet[buffer >> (bits - 5) & 31]); bits -= 5; }
        }
        if (bits > 0) sb.Append(Base32Alphabet[buffer << (5 - bits) & 31]);
        return sb.ToString();
    }

    public static string OtpAuthUri(string issuer, string account, byte[] secret) =>
        $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(account)}?secret={Base32(secret)}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits={Digits}&period={StepSeconds}";
}
