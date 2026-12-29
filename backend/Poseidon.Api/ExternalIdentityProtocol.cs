using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Poseidon.Domain;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-C: pure protocol rules for external sign-in (OIDC authorization code + PKCE, Microsoft Entra
// multi-tenant issuer, stable subjects, LDAP filter escaping, provider settings validation). No I/O; unit tested.
// 52.02 ACC01: an external identity is identified by (provider, validated subject) only, never by e-mail.
public static partial class ExternalIdentityProtocol
{
    public const string FlowCookie = "__Host-poseidon-ext";
    public static readonly TimeSpan FlowLifetime = TimeSpan.FromMinutes(10);
    public const string PurposeSignIn = "SignIn";
    public const string PurposeLink = "Link";
    public const string DefaultScopes = "openid email profile";
    public const string DefaultLdapFilter = "(&(objectClass=person)(|(sAMAccountName={0})(uid={0})(mail={0})))";
    public const string DefaultLdapEmailAttribute = "mail";
    public const string CallbackPath = "/api/v1/auth/external/callback";
    public const string SignInPage = "/app/sign-in";
    public const string AccountPage = "/app/account";

    // ---- PKCE / state (RFC 7636, OIDC Core 3.1.2.1) ----------------------------------------------------------------
    // 256-bit random values, base64url without padding (43 characters, within the RFC 7636 43..128 verifier range).
    public static string NewRandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));

    // S256: BASE64URL(SHA256(ASCII(code_verifier))).
    public static string CodeChallenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string Base64Url(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static bool SameValue(string? expected, string? actual) =>
        expected is { Length: > 0 } && actual is { Length: > 0 } && LocalIdentityPolicy.FixedTimeEquals(expected, actual);

    // SEC-HARDENING-20261225 (old AUTH-L03): RP-initiated logout (OpenID Connect RP-Initiated Logout 1.0) so signing out of
    // POSEIDON also ends the provider session on a shared workstation. Only an https end_session_endpoint from the provider's
    // validated discovery is used; post_logout_redirect_uri is omitted (it must be pre-registered at each provider, and the
    // provider then shows its own signed-out page). Null when the provider cannot end its session this way.
    public const string IdTokenHintItem = "poseidon:idt";
    public const int MaxIdTokenHintLength = 4096;

    public static string? EndSessionUrl(string? endSessionEndpoint, string? idTokenHint, string? clientId)
    {
        if (string.IsNullOrEmpty(idTokenHint) || idTokenHint.Length > MaxIdTokenHintLength || string.IsNullOrEmpty(clientId) ||
            !Uri.TryCreate(endSessionEndpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.Fragment))
            return null;
        var separator = endSessionEndpoint!.Contains('?') ? '&' : '?';
        return endSessionEndpoint + separator + "id_token_hint=" + Uri.EscapeDataString(idTokenHint) + "&client_id=" + Uri.EscapeDataString(clientId);
    }

    public static string AuthorizationUrl(string authorizationEndpoint, string clientId, string redirectUri, string scopes, string state, string nonce,
        string challenge, string kind)
    {
        var query = new List<KeyValuePair<string, string>>
        {
            new("response_type", "code"), new("client_id", clientId), new("redirect_uri", redirectUri), new("scope", scopes),
            new("state", state), new("nonce", nonce), new("code_challenge", challenge), new("code_challenge_method", "S256")
        };
        // Always show the account chooser so a shared browser does not silently reuse another person's IdP session.
        if (kind is LocalIdentityPolicy.ProviderGoogle or LocalIdentityPolicy.ProviderMicrosoft) query.Add(new("prompt", "select_account"));
        var separator = authorizationEndpoint.Contains('?') ? '&' : '?';
        return authorizationEndpoint + separator + string.Join('&', query.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
    }

    // ---- Flow state cookie -------------------------------------------------------------------------------------------
    public sealed record FlowState(Guid ProviderId, Guid TenantId, string State, string Nonce, string Verifier, string ReturnUrl, string Purpose,
        Guid? LinkAccountId, string? LinkSessionId, DateTimeOffset IssuedAt);

    private const string FlowProtectorPurpose = "Poseidon.Identity.ExternalFlow.v1";

    public static ITimeLimitedDataProtector FlowProtector(IdentitySecrets secrets) => secrets.Pending.CreateProtector(FlowProtectorPurpose);

    public static string ProtectFlow(ITimeLimitedDataProtector protector, FlowState state, DateTimeOffset expires) =>
        protector.Protect(JsonSerializer.Serialize(state), expires);

    // Null for a tampered, foreign-purpose, expired (protector expiry or IssuedAt older than FlowLifetime) or malformed value.
    public static FlowState? UnprotectFlow(ITimeLimitedDataProtector protector, string? value, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 4096) return null;
        try
        {
            var state = JsonSerializer.Deserialize<FlowState>(protector.Unprotect(value, out _));
            if (state == null || state.ProviderId == Guid.Empty || state.TenantId == Guid.Empty || string.IsNullOrEmpty(state.State) ||
                string.IsNullOrEmpty(state.Nonce) || string.IsNullOrEmpty(state.Verifier) || state.Purpose is not (PurposeSignIn or PurposeLink) ||
                state.Purpose == PurposeLink && state.LinkAccountId is null || state.IssuedAt > now.AddMinutes(1) || now - state.IssuedAt > FlowLifetime)
                return null;
            return state;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { return null; }
    }

    // ---- Issuer and subject ------------------------------------------------------------------------------------------
    // Microsoft Entra multi-tenant authorities (common / organizations) publish the issuer template
    // https://login.microsoftonline.com/{tenantid}/v2.0; the token's issuer must equal the template with {tenantid}
    // replaced by the token's own tid (a GUID). Every other issuer must equal the discovered issuer exactly.
    public static bool IssuerMatches(string kind, string? discoveredIssuer, string? tokenIssuer, string? tid)
    {
        if (string.IsNullOrEmpty(discoveredIssuer) || string.IsNullOrEmpty(tokenIssuer)) return false;
        if (kind == LocalIdentityPolicy.ProviderMicrosoft && discoveredIssuer.Contains("{tenantid}", StringComparison.Ordinal))
        {
            if (!Guid.TryParseExact(tid, "D", out var tenant) || tenant == Guid.Empty) return false;
            return string.Equals(discoveredIssuer.Replace("{tenantid}", tenant.ToString("D"), StringComparison.Ordinal), tokenIssuer, StringComparison.Ordinal);
        }
        return string.Equals(discoveredIssuer, tokenIssuer, StringComparison.Ordinal);
    }

    // Microsoft: "tid:oid" (object id is stable across applications; sub is pairwise per application). Others: sub.
    public static string? StableSubject(string kind, string? sub, string? oid, string? tid)
    {
        if (kind == LocalIdentityPolicy.ProviderMicrosoft)
            return Guid.TryParseExact(tid, "D", out var t) && Guid.TryParseExact(oid, "D", out var o) && t != Guid.Empty && o != Guid.Empty
                ? t.ToString("D") + ":" + o.ToString("D") : null;
        return sub is { Length: > 0 and <= 255 } && !sub.Any(char.IsControl) ? sub : null;
    }

    // The IdP asserted a second factor (RFC 8176 "mfa"; Entra also reports e.g. "ngcmfa" for Windows Hello / passkey).
    public static bool MfaAsserted(IEnumerable<string> amr) =>
        amr.Any(v => string.Equals(v, "mfa", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "ngcmfa", StringComparison.OrdinalIgnoreCase));

    // Domain restriction applies only when the IdP supplied an e-mail; an e-mail explicitly marked unverified never passes
    // a configured restriction.
    public static bool DomainAllowed(string? email, bool? emailVerified, string? allowedDomains)
    {
        if (string.IsNullOrWhiteSpace(allowedDomains) || string.IsNullOrWhiteSpace(email)) return true;
        return emailVerified != false && LocalIdentityPolicy.AllowedDomain(email, allowedDomains);
    }

    // ID token lifetime: an expiry is required; not-before / expiry are honoured with the given skew.
    public static bool LifetimeValid(DateTime? notBefore, DateTime? expires, DateTimeOffset now, TimeSpan skew)
    {
        if (expires is not { } exp) return false;
        var utcNow = now.UtcDateTime;
        if (notBefore is { } nbf && nbf.ToUniversalTime() > utcNow + skew) return false;
        return exp.ToUniversalTime() >= utcNow - skew;
    }

    // ---- Return URLs -------------------------------------------------------------------------------------------------
    public static string WithQuery(string localPath, string key, string value)
    {
        var path = FoundationIdentity.LocalReturn(localPath);
        var hash = path.IndexOf('#');
        if (hash >= 0) path = path[..hash];
        return path + (path.Contains('?') ? '&' : '?') + key + "=" + Uri.EscapeDataString(value);
    }

    // ---- LDAP (RFC 4515) ---------------------------------------------------------------------------------------------
    public static string EscapeLdapFilterValue(string value)
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var c in value)
            sb.Append(c switch { '\\' => @"\5c", '*' => @"\2a", '(' => @"\28", ')' => @"\29", '\0' => @"\00", _ => c.ToString() });
        return sb.ToString();
    }

    public static string LdapUserFilter(string? template, string username) =>
        (string.IsNullOrWhiteSpace(template) ? DefaultLdapFilter : template).Replace("{0}", EscapeLdapFilterValue(username), StringComparison.Ordinal);

    public static bool ValidLdapFilterTemplate(string? template)
    {
        if (template is not { Length: >= 7 and <= 512 } || template[0] != '(' || template[^1] != ')' || !template.Contains("{0}", StringComparison.Ordinal) ||
            template.Any(char.IsControl)) return false;
        var depth = 0;
        foreach (var c in template)
        {
            if (c == '(') depth++;
            else if (c == ')' && --depth < 0) return false;
        }
        // Only the {0} placeholder; any other brace would be a formatting mistake.
        return depth == 0 && template.Replace("{0}", "", StringComparison.Ordinal).IndexOfAny(['{', '}']) < 0;
    }

    public static bool ValidLdapUsername(string? username) =>
        username is { Length: >= 1 and <= 256 } && !username.Any(char.IsControl) && username.Trim().Length == username.Length;

    // ---- Provider settings -------------------------------------------------------------------------------------------
    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?(\.[a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?)+$")]
    private static partial Regex DomainName();
    [GeneratedRegex(@"^[A-Za-z0-9_.:/-]{1,64}$")]
    private static partial Regex ScopeToken();
    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9-]{0,63}$")]
    private static partial Regex AttributeName();
    [GeneratedRegex(@"^[A-Za-z0-9]([A-Za-z0-9.-]{0,253}[A-Za-z0-9])?$")]
    private static partial Regex HostName();
    [GeneratedRegex(@"^[a-z0-9]([a-z0-9.-]{0,62}[a-z0-9])?$")]
    private static partial Regex MicrosoftDirectory();

    // Normalized comma list or null for "no restriction"; "invalid" sentinel handled by caller via out errors.
    public static string? NormalizeDomains(string? value, out bool valid)
    {
        valid = true;
        if (string.IsNullOrWhiteSpace(value)) return null;
        var items = value.Split([',', ';', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim().TrimStart('@').ToLowerInvariant()).Distinct().ToArray();
        if (items.Length is 0 or > 20 || items.Any(d => d.Length > 253 || !DomainName().IsMatch(d))) { valid = false; return null; }
        var joined = string.Join(',', items);
        if (joined.Length > 512) { valid = false; return null; }
        return joined;
    }

    public static string? NormalizeScopes(string? value, out bool valid)
    {
        valid = true;
        if (string.IsNullOrWhiteSpace(value)) return DefaultScopes;
        var items = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal).ToArray();
        if (!items.Contains("openid", StringComparer.Ordinal) || items.Length > 16 || items.Any(s => !ScopeToken().IsMatch(s))) { valid = false; return null; }
        var joined = string.Join(' ', items);
        if (joined.Length > 256) { valid = false; return null; }
        return joined;
    }

    // An https authority without user info, query or fragment, normalized without the trailing slash.
    public static string? NormalizeAuthority(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 512 || !Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || uri.HostNameType == UriHostNameType.Unknown)
            return null;
        return uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
    }

    // Microsoft directory hint: a tenant GUID, a verified domain name, or common / organizations / consumers.
    public static bool ValidMicrosoftDirectory(string? hint) =>
        hint is null || Guid.TryParseExact(hint, "D", out _) || MicrosoftDirectory().IsMatch(hint);

    public static bool ValidLdapHost(string? host) => host is { Length: >= 1 and <= 255 } && HostName().IsMatch(host);
    public static bool ValidAttribute(string? name) => name != null && AttributeName().IsMatch(name);

    public static bool ValidDistinguishedName(string? dn) => dn is { Length: >= 3 and <= 512 } && dn.Contains('=') && !dn.Any(char.IsControl);

    // Redirect URI registered at the IdP: the configured public origin + the fixed callback path. Never the Host header.
    public static string? CallbackUri(string? publicBaseUrl) =>
        Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.UserInfo)
            ? uri.GetLeftPart(UriPartial.Authority) + CallbackPath : null;
}
