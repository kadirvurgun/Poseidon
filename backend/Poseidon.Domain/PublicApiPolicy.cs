using System.Security.Cryptography;

namespace Poseidon.Domain;

// NP-08 (docs/analysis/nozzle-parity-plan-20261215.md, "API anahtarı (yalnız özet saklanır, kapsamlı, süreli, iptal edilir), yalnız okuma genel
// API"). A company system (ERP, BI) reads a few POSEIDON lists with a key an integration administrator issued. The key is shown once; only the
// SHA-256 hash of its secret part is kept, with a six-character hint to recognise it in the grid. A key names its tenant, optionally one company,
// one or more read scopes and an end date; it can be revoked at any time. It never writes and never stands in for a person.
public static class PublicApiPolicy
{
    public const string TokenPrefix = "psk";
    public const string VesselsRead = "vessels.read", PurchaseOrdersRead = "purchase-orders.read";
    public static readonly string[] Scopes = [VesselsRead, PurchaseOrdersRead];
    public const string Active = "ACTIVE", Expired = "EXPIRED", Revoked = "REVOKED";
    public static readonly string[] States = [Active, Expired, Revoked];
    public const int HintLength = 6, SecretLength = 43, NameMin = 2, NameMax = 120;
    // Closed audit results of a public API request.
    public const string KeyInvalid = "api_key_invalid", ScopeDenied = "scope_denied";
    public static readonly string[] AuditCodes = [KeyInvalid, ScopeDenied];

    public static (string Token, string Hash, string Hint) NewKey(Guid tenant)
    {
        if (tenant == Guid.Empty) throw new ArgumentException("tenant", nameof(tenant));
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return ($"{TokenPrefix}.{tenant:N}.{secret}", Hash(secret), secret[..HintLength]);
    }
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    // psk.<tenant N>.<43 base64url>; anything else is no key (one neutral refusal, never a hint which part was wrong).
    public static bool TryParse(string? token, out Guid tenant, out string secret)
    {
        tenant = Guid.Empty; secret = "";
        if (token is not { Length: > 40 and <= 120 }) return false;
        var parts = token.Split('.');
        if (parts.Length != 3 || parts[0] != TokenPrefix || !Guid.TryParseExact(parts[1], "N", out tenant) || tenant == Guid.Empty ||
            parts[2].Length != SecretLength || !parts[2].All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')) { tenant = Guid.Empty; return false; }
        secret = parts[2]; return true;
    }

    // "Authorization: Bearer psk...." only; a key is never read from the address (it would reach logs and Referer headers).
    public static string? Bearer(string? header) =>
        header is { Length: > 7 and <= 200 } && header.StartsWith("Bearer ", StringComparison.Ordinal) ? header[7..].Trim() : null;

    public static string[] Normalized(IEnumerable<string>? scopes) => [.. (scopes ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    public static Dictionary<string, string[]> Validate(string? name, string[]? scopes, int days, int maxDays)
    {
        var e = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed)) e["name"] = ["required"];
        else if (trimmed.Length is < NameMin or > NameMax || trimmed.Any(char.IsControl)) e["name"] = ["length"];
        else if (SecretText.Looks(trimmed)) e["name"] = ["secret_material_not_allowed"];
        if (scopes is not { Length: > 0 } || scopes.Any(s => s == null || !Scopes.Contains(s)) || scopes.Distinct(StringComparer.Ordinal).Count() != scopes.Length) e["scopes"] = [scopes is { Length: > 0 } ? "invalid" : "required"];
        if (days < 1 || days > maxDays) e["days"] = ["out_of_range"];
        return e;
    }

    public static string State(DateTimeOffset expiresAt, DateTimeOffset? revokedAt, DateTimeOffset now) =>
        revokedAt != null ? Revoked : now >= expiresAt ? Expired : Active;
    public static bool Usable(DateTimeOffset expiresAt, DateTimeOffset? revokedAt, DateTimeOffset now) => State(expiresAt, revokedAt, now) == Active;
    public static bool Grants(IEnumerable<string> scopes, string scope) => scopes.Contains(scope, StringComparer.Ordinal);
}
