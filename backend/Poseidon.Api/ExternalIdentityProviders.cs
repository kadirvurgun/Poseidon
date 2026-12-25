using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// IDENTITY-LOCAL-01 WP-C services: OIDC discovery/token exchange/ID-token validation, LDAP bind, tenancy resolution for the
// public sign-in page and the second-factor hand-off contract. Registered by AddExternalIdentity (one line in Startup).

// Hand-off to the pending second-factor step (WP-B). The coordinator replaces the default with WP-B's implementation:
// it must issue its short pending-MFA state for (tenant, account, method, provider) and return the response that sends the
// browser (GET callback) or the SPA (POST LDAP) to the second-factor step. It must never issue a session by itself.
public interface IPendingSecondFactor
{
    Task<IResult> BeginAsync(HttpContext http, Guid tenantId, Guid accountId, string method, Guid? providerId);
}

// Default until WP-B is integrated: refuses (no session without the required second factor, IDN-03).
public sealed class RefusingPendingSecondFactor : IPendingSecondFactor
{
    public Task<IResult> BeginAsync(HttpContext http, Guid tenantId, Guid accountId, string method, Guid? providerId) =>
        Task.FromResult(HttpMethods.IsGet(http.Request.Method)
            ? Results.Redirect(ExternalIdentityProtocol.WithQuery(ExternalIdentityProtocol.SignInPage, "error", "mfa_required"))
            : Results.Problem(statusCode: 401, title: "mfa_required", extensions: new Dictionary<string, object?>
                { ["code"] = "mfa_required", ["errors"] = new Dictionary<string, string[]>(), ["correlationId"] = http.TraceIdentifier }));
}

// IDENTITY-LOCAL-01 integration: the WP-B pending second-factor step (LocalIdentityEndpoints.BeginExternalSecondFactor).
public sealed class LocalPendingSecondFactor : IPendingSecondFactor
{
    public Task<IResult> BeginAsync(HttpContext http, Guid tenantId, Guid accountId, string method, Guid? providerId) =>
        LocalIdentityEndpoints.BeginExternalSecondFactor(http, tenantId, accountId, method, providerId);
}

public sealed class ExternalIdentitySettings
{
    // Origin registered at the IdPs (https://host[:port]); the redirect URI is <origin>/api/v1/auth/external/callback.
    // Falls back to InvitationDelivery:PublicBaseUrl. Never derived from the request Host header.
    public string? PublicBaseUrl { get; set; }
    // Back-channel timeout for discovery, JWKS, token and LDAP calls (seconds, 2-60).
    public int TimeoutSeconds { get; set; } = 10;
    // SEC-H02-01: an OIDC authority or an LDAP host is typed by a tenant identity administrator. By default only public unicast addresses are
    // reached; true also lets the server reach a company network (10/8, 172.16/12, 192.168/16, 100.64/10, fc00::/7) when POSEIDON runs inside it.
    // Loopback, link-local (cloud metadata 169.254.169.254), multicast and documentation ranges stay refused whatever is set.
    public bool AllowPrivateAddresses { get; set; }
}

// SEC-H02-01 (SSRF): every identity back-channel connection resolves the name itself and connects only to a checked result, so a second lookup cannot
// change the target (DNS rebinding). The discovery document names the JWKS and token addresses, so they pass the same check. No proxy (the check would
// see the proxy, not the target), no redirect, no cookie.
public static class ExternalIdentityAddress
{
    public const string NotAllowed = "identity_provider_address_not_allowed";
    internal static bool AllAllowed(IReadOnlyCollection<IPAddress> found, bool allowPrivate) => found.Count > 0 && found.All(a => ProfileAddress.Allowed(a, allowPrivate));

    public static SocketsHttpHandler Handler(ExternalIdentitySettings settings, Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
    {
        resolve ??= (host, ct) => Dns.GetHostAddressesAsync(host, ct);
        var allowPrivate = settings.AllowPrivateAddresses;
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10), ConnectTimeout = TimeSpan.FromSeconds(settings.TimeoutSeconds),
            ConnectCallback = async (context, ct) =>
            {
                IPAddress[] found;
                try { found = await resolve(context.DnsEndPoint.Host, ct); } catch (SocketException) { found = []; }
                if (!AllAllowed(found, allowPrivate)) throw new HttpRequestException(NotAllowed);
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try { await socket.ConnectAsync(found, context.DnsEndPoint.Port, ct); return new NetworkStream(socket, true); }
                catch { socket.Dispose(); throw; }
            }
        };
    }
}

// One HttpClient for every IdP back-channel call (discovery, JWKS, token endpoint). Tests replace the handler.
public sealed class ExternalIdentityBackchannel(HttpMessageHandler handler, TimeSpan timeout)
{
    public HttpClient Client { get; } = new(handler, disposeHandler: false) { Timeout = timeout, MaxResponseContentBufferSize = 1024 * 1024 };
}

public sealed record ExternalIdentity(string Subject, string? Email, bool? EmailVerified, bool MfaAsserted);

public sealed class ExternalOidcClient(ExternalIdentityBackchannel backchannel, TimeProvider clock)
{
    private readonly ConcurrentDictionary<string, ConfigurationManager<OpenIdConnectConfiguration>> managers = new(StringComparer.Ordinal);

    private ConfigurationManager<OpenIdConnectConfiguration> Manager(string authority) => managers.GetOrAdd(authority, a =>
        new ConfigurationManager<OpenIdConnectConfiguration>(a + "/.well-known/openid-configuration", new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(backchannel.Client) { RequireHttps = true }));

    // Discovery cached per authority (ConfigurationManager refresh rules). Null when unreachable or not usable.
    public async Task<OpenIdConnectConfiguration?> DiscoverAsync(string authority, CancellationToken ct)
    {
        try
        {
            var config = await Manager(authority).GetConfigurationAsync(ct);
            return Usable(config) ? config : null;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException or TaskCanceledException or ArgumentException or JsonException) { return null; }
    }

    private static bool Usable(OpenIdConnectConfiguration c) => !string.IsNullOrEmpty(c.Issuer) &&
        Uri.TryCreate(c.AuthorizationEndpoint, UriKind.Absolute, out var a) && a.Scheme == Uri.UriSchemeHttps &&
        Uri.TryCreate(c.TokenEndpoint, UriKind.Absolute, out var t) && t.Scheme == Uri.UriSchemeHttps;

    // Closed result of a provider connectivity test.
    public async Task<string> TestAsync(string kind, string authority, CancellationToken ct)
    {
        var config = await DiscoverAsync(authority, ct);
        if (config == null) return "discovery_failed";
        // OIDC Discovery 4.3: the issuer equals the authority. Entra publishes a tenant-specific / templated issuer instead.
        if (kind != LocalIdentityPolicy.ProviderMicrosoft && !string.Equals(config.Issuer.TrimEnd('/'), authority, StringComparison.Ordinal)) return "issuer_mismatch";
        return config.SigningKeys.Count == 0 ? "signing_keys_missing" : "ok";
    }

    // Authorization code + PKCE exchange. Returns the raw ID token or null (no error detail is kept: it may echo values).
    public async Task<string?> ExchangeAsync(OpenIdConnectConfiguration config, string clientId, string? clientSecret, string code, string verifier,
        string redirectUri, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri, ["code_verifier"] = verifier, ["client_id"] = clientId
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, config.TokenEndpoint);
        var methods = config.TokenEndpointAuthMethodsSupported;
        if (clientSecret != null)
        {
            if (methods.Count == 0 || methods.Contains("client_secret_post")) form["client_secret"] = clientSecret;
            else request.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Uri.EscapeDataString(clientId) + ":" + Uri.EscapeDataString(clientSecret))));
        }
        request.Content = new FormUrlEncodedContent(form);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            using var response = await backchannel.Client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return null;
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct), new JsonDocumentOptions { MaxDepth = 8 });
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("id_token", out var token) &&
                token.ValueKind == JsonValueKind.String && token.GetString() is { Length: > 0 and <= 16384 } value ? value : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException) { return null; }
    }

    // Signature (discovered JWKS, one refresh on unknown key), issuer (Microsoft tid substitution), audience = client id,
    // lifetime (injected clock), nonce. Returns null for any failure.
    public async Task<ExternalIdentity?> ValidateAsync(string kind, string authority, OpenIdConnectConfiguration config, string clientId, string idToken,
        string nonce, CancellationToken ct)
    {
        var handler = new JsonWebTokenHandler { MapInboundClaims = false };
        TokenValidationParameters Parameters(OpenIdConnectConfiguration c) => new()
        {
            ValidateAudience = true, ValidAudience = clientId,
            ValidateIssuer = true,
            IssuerValidator = (issuer, token, _) =>
            {
                string? tid = null;
                if (token is JsonWebToken jwt && jwt.TryGetPayloadValue<string>("tid", out var t)) tid = t;
                return ExternalIdentityProtocol.IssuerMatches(kind, c.Issuer, issuer, tid) ? issuer : throw new SecurityTokenInvalidIssuerException("Issuer not accepted.");
            },
            IssuerSigningKeys = c.SigningKeys, ValidateIssuerSigningKey = true, RequireSignedTokens = true,
            RequireExpirationTime = true, ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(2),
            // Lifetime against the injected clock (request-path clock rule), 2 minutes skew.
            LifetimeValidator = (notBefore, expires, _, p) => ExternalIdentityProtocol.LifetimeValid(notBefore, expires, clock.GetUtcNow(), p.ClockSkew),
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSha384, SecurityAlgorithms.RsaSha512,
                SecurityAlgorithms.RsaSsaPssSha256, SecurityAlgorithms.EcdsaSha256, SecurityAlgorithms.EcdsaSha384]
        };
        var result = await handler.ValidateTokenAsync(idToken, Parameters(config));
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            // Key rotation: refresh discovery/JWKS once and retry.
            var manager = Manager(authority);
            manager.RequestRefresh();
            try { config = await manager.GetConfigurationAsync(ct); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or HttpRequestException or TaskCanceledException) { return null; }
            result = await handler.ValidateTokenAsync(idToken, Parameters(config));
        }
        if (!result.IsValid || result.SecurityToken is not JsonWebToken token) return null;
        string? Claim(string name) => token.TryGetPayloadValue<string>(name, out var v) ? v : null;
        if (!ExternalIdentityProtocol.SameValue(nonce, Claim("nonce"))) return null;
        var subject = ExternalIdentityProtocol.StableSubject(kind, Claim("sub"), Claim("oid"), Claim("tid"));
        if (subject == null) return null;
        bool? verified = token.TryGetPayloadValue<bool>("email_verified", out var b) ? b
            : token.TryGetPayloadValue<string>("email_verified", out var s) && bool.TryParse(s, out var sb) ? sb : null;
        var amr = result.ClaimsIdentity.FindAll("amr").Select(x => x.Value).ToArray();
        var email = Claim("email");
        return new ExternalIdentity(subject, email is { Length: <= 254 } ? email : null, verified, ExternalIdentityProtocol.MfaAsserted(amr));
    }
}

// ---- LDAP -----------------------------------------------------------------------------------------------------------
public enum LdapOutcome { Success, InvalidCredentials, Unavailable }
public sealed record LdapResult(LdapOutcome Outcome, string? Subject = null, string? Email = null);
public sealed record LdapProviderSettings(string Host, int Port, bool UseSsl, string BaseDn, string? BindDn, string? BindSecret, string? UserFilter, string? EmailAttribute);

public interface ILdapDirectory
{
    Task<LdapResult> AuthenticateAsync(LdapProviderSettings settings, string username, string password, CancellationToken ct);
    // Connect + (service or anonymous) bind only. Closed result: ok | connect_failed | bind_failed.
    Task<string> TestAsync(LdapProviderSettings settings, CancellationToken ct);
}

public static class LdapProviderSettingsFactory
{
    public static LdapProviderSettings From(IdentityProvider p, string? secret) => new(p.LdapHost!, p.LdapPort ?? (p.LdapUseSsl ? 636 : 389), p.LdapUseSsl,
        p.LdapBaseDn!, p.LdapBindDn, secret, p.LdapUserFilter, p.LdapEmailAttribute);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Interoperability", "CA1416", Justification = "System.DirectoryServices.Protocols supports Windows and Linux (libldap).")]
public sealed class LdapDirectory(ExternalIdentitySettings settings, Func<string, IPAddress[]>? resolve = null) : ILdapDirectory
{
    // SEC-H02-01: the host is checked before any connection (same address rule as the OIDC back-channel). The LDAP library resolves the name again, so a
    // rebinding between the two lookups is not excluded here; LDAPS/StartTLS with the OS trust store still has to succeed against the typed host name.
    internal bool HostAllowed(string host)
    {
        IPAddress[] found;
        try { found = (resolve ?? Dns.GetHostAddresses)(host); } catch (Exception ex) when (ex is SocketException or ArgumentException) { found = []; }
        return ExternalIdentityAddress.AllAllowed(found, settings.AllowPrivateAddresses);
    }

    private System.DirectoryServices.Protocols.LdapConnection Connect(LdapProviderSettings s)
    {
        if (!HostAllowed(s.Host)) throw new InvalidOperationException(ExternalIdentityAddress.NotAllowed);
        var connection = new System.DirectoryServices.Protocols.LdapConnection(new System.DirectoryServices.Protocols.LdapDirectoryIdentifier(s.Host, s.Port, false, false))
        {
            AuthType = System.DirectoryServices.Protocols.AuthType.Basic,
            Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 2, 60))
        };
        connection.SessionOptions.ProtocolVersion = 3;
        connection.SessionOptions.ReferralChasing = System.DirectoryServices.Protocols.ReferralChasingOptions.None;
        // Always encrypted: LDAPS (default, port 636) or mandatory StartTLS. Server certificates use the OS trust store.
        if (s.UseSsl) connection.SessionOptions.SecureSocketLayer = true;
        else connection.SessionOptions.StartTransportLayerSecurity(null);
        return connection;
    }

    private static void ServiceBind(System.DirectoryServices.Protocols.LdapConnection connection, LdapProviderSettings s)
    {
        if (!string.IsNullOrEmpty(s.BindDn) && !string.IsNullOrEmpty(s.BindSecret))
            connection.Bind(new System.Net.NetworkCredential(s.BindDn, s.BindSecret));
        else
        {
            connection.AuthType = System.DirectoryServices.Protocols.AuthType.Anonymous;
            connection.Bind();
        }
    }

    public Task<LdapResult> AuthenticateAsync(LdapProviderSettings s, string username, string password, CancellationToken ct) => Task.Run(() =>
    {
        // An empty password would be an unauthenticated (anonymous) simple bind that many servers accept (RFC 4513 5.1.2).
        if (string.IsNullOrEmpty(password) || !ExternalIdentityProtocol.ValidLdapUsername(username)) return new LdapResult(LdapOutcome.InvalidCredentials);
        var emailAttribute = string.IsNullOrEmpty(s.EmailAttribute) ? ExternalIdentityProtocol.DefaultLdapEmailAttribute : s.EmailAttribute;
        string dn; string subject; string? email;
        try
        {
            using var search = Connect(s);
            ServiceBind(search, s);
            var request = new System.DirectoryServices.Protocols.SearchRequest(s.BaseDn, ExternalIdentityProtocol.LdapUserFilter(s.UserFilter, username),
                System.DirectoryServices.Protocols.SearchScope.Subtree, "objectGUID", "entryUUID", emailAttribute) { SizeLimit = 2 };
            var response = (System.DirectoryServices.Protocols.SearchResponse)search.SendRequest(request);
            if (response.Entries.Count != 1) return new LdapResult(LdapOutcome.InvalidCredentials);
            var entry = response.Entries[0];
            dn = entry.DistinguishedName;
            subject = Subject(entry) ?? "";
            email = entry.Attributes[emailAttribute] is { Count: > 0 } m && m[0] is string e ? e : null;
        }
        catch (System.DirectoryServices.Protocols.DirectoryOperationException ex) when (ex.Response?.ResultCode == System.DirectoryServices.Protocols.ResultCode.SizeLimitExceeded)
        { return new LdapResult(LdapOutcome.InvalidCredentials); }
        catch (Exception ex) when (ex is System.DirectoryServices.Protocols.LdapException or System.DirectoryServices.Protocols.DirectoryOperationException or InvalidOperationException or PlatformNotSupportedException or DllNotFoundException)
        { return new LdapResult(LdapOutcome.Unavailable); }
        if (string.IsNullOrEmpty(dn) || subject.Length == 0) return new LdapResult(LdapOutcome.InvalidCredentials);
        try
        {
            using var user = Connect(s);
            user.Bind(new System.Net.NetworkCredential(dn, password));
            return new LdapResult(LdapOutcome.Success, subject, email is { Length: <= 254 } ? email : null);
        }
        catch (System.DirectoryServices.Protocols.LdapException ex) when (ex.ErrorCode == 49) { return new LdapResult(LdapOutcome.InvalidCredentials); }
        catch (Exception ex) when (ex is System.DirectoryServices.Protocols.LdapException or System.DirectoryServices.Protocols.DirectoryOperationException or InvalidOperationException)
        { return new LdapResult(LdapOutcome.Unavailable); }
    }, ct);

    public Task<string> TestAsync(LdapProviderSettings s, CancellationToken ct) => Task.Run(() =>
    {
        System.DirectoryServices.Protocols.LdapConnection connection;
        try { connection = Connect(s); }
        catch (Exception ex) when (ex is System.DirectoryServices.Protocols.LdapException or InvalidOperationException or PlatformNotSupportedException or DllNotFoundException) { return "connect_failed"; }
        using (connection)
        {
            try { ServiceBind(connection, s); return "ok"; }
            catch (System.DirectoryServices.Protocols.LdapException ex) when (ex.ErrorCode == 49) { return "bind_failed"; }
            catch (Exception ex) when (ex is System.DirectoryServices.Protocols.LdapException or System.DirectoryServices.Protocols.DirectoryOperationException or InvalidOperationException) { return "connect_failed"; }
        }
    }, ct);

    // objectGUID (Active Directory) / entryUUID (OpenLDAP, RFC 4530) are stable across renames; otherwise a hash of the DN.
    private static string? Subject(System.DirectoryServices.Protocols.SearchResultEntry entry)
    {
        if (entry.Attributes["objectGUID"] is { Count: > 0 } g && g[0] is byte[] { Length: 16 } bytes) return "guid:" + new Guid(bytes).ToString("D");
        if (entry.Attributes["entryUUID"] is { Count: > 0 } u && u[0] is string uuid && Guid.TryParse(uuid, out var parsed)) return "uuid:" + parsed.ToString("D");
        return string.IsNullOrEmpty(entry.DistinguishedName) ? null : "dn:" + LocalIdentityPolicy.Hash(entry.DistinguishedName.ToLowerInvariant());
    }
}

// LDAP password attempts per client network + provider + username (keyed-HMAC partition; the username is never stored).
public sealed class LdapSignInRateLimiter(SharedRateLimiter limiter)
{
    public static readonly RateLimitPolicy Policy = new("auth.ldap", 10, TimeSpan.FromMinutes(5));

    public Task<RateLimitDecision> AcquireAsync(System.Net.IPAddress? remote, Guid provider, string username, CancellationToken ct) =>
        limiter.AcquireAsync(Policy, [LoginRateLimiter.Network(remote), provider.ToString("D"), LocalIdentityPolicy.NormalizeLogin(username)], ct);
}

// ---- Tenancy for the public sign-in page ------------------------------------------------------------------------------
public sealed record SignInTenant(string TenancyMode, Guid? TenantId, string? TenantName);


public static class ExternalIdentityRegistration
{
    public static void AddExternalIdentity(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection("Identity:External").Get<ExternalIdentitySettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new();
        if (settings.TimeoutSeconds is < 2 or > 60) throw new InvalidOperationException("Identity:External:TimeoutSeconds is out of range.");
        if (string.IsNullOrWhiteSpace(settings.PublicBaseUrl)) settings.PublicBaseUrl = configuration["InvitationDelivery:PublicBaseUrl"];
        if (!string.IsNullOrWhiteSpace(settings.PublicBaseUrl) && ExternalIdentityProtocol.CallbackUri(settings.PublicBaseUrl) == null)
            throw new InvalidOperationException("Identity:External:PublicBaseUrl must be an https origin.");
        services.AddSingleton(settings);
        services.AddSingleton(_ => new ExternalIdentityBackchannel(ExternalIdentityAddress.Handler(settings), TimeSpan.FromSeconds(settings.TimeoutSeconds)));
        services.AddSingleton<ExternalOidcClient>();
        services.AddSingleton<ILdapDirectory>(sp => new LdapDirectory(sp.GetRequiredService<ExternalIdentitySettings>()));
        services.AddSingleton<LdapSignInRateLimiter>();
        services.AddScoped<IPendingSecondFactor, LocalPendingSecondFactor>();
    }
}
