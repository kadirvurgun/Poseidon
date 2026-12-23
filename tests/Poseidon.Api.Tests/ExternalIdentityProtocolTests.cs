using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// IDENTITY-LOCAL-01 WP-C unit tests (no database, no network): PKCE/state, Microsoft multi-tenant issuer, stable subjects,
// ID-token validation with locally generated RSA keys and a fake discovery/JWKS/token endpoint, LDAP filter escaping,
// domain restriction and provider settings validation.
public sealed class ExternalIdentityProtocolTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Value { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Value;
    }

    // ---- PKCE / state ----------------------------------------------------------------------------------------------
    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Pkce_challenge_matches_the_rfc7636_appendix_b_vector_and_values_are_random()
    {
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", ExternalIdentityProtocol.CodeChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
        var a = ExternalIdentityProtocol.NewRandomValue();
        var b = ExternalIdentityProtocol.NewRandomValue();
        Assert.Equal(43, a.Length);
        Assert.NotEqual(a, b);
        Assert.DoesNotContain('=', a); Assert.DoesNotContain('+', a); Assert.DoesNotContain('/', a);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Authorization_url_carries_s256_challenge_state_and_nonce_escaped()
    {
        var url = ExternalIdentityProtocol.AuthorizationUrl("https://idp.example/authorize", "client id", "https://app.example/api/v1/auth/external/callback",
            "openid email", "st", "nn", "ch", LocalIdentityPolicy.ProviderMicrosoft);
        Assert.StartsWith("https://idp.example/authorize?response_type=code&client_id=client%20id&", url);
        Assert.Contains("code_challenge=ch&code_challenge_method=S256", url);
        Assert.Contains("redirect_uri=https%3A%2F%2Fapp.example%2Fapi%2Fv1%2Fauth%2Fexternal%2Fcallback", url);
        Assert.Contains("state=st", url); Assert.Contains("nonce=nn", url); Assert.Contains("prompt=select_account", url);
        Assert.Contains("?a=1&response_type=code", ExternalIdentityProtocol.AuthorizationUrl("https://idp.example/authorize?a=1", "c", "r", "openid", "s", "n", "x", "Oidc"));
    }

    private static (IdentitySecrets Secrets, ITimeLimitedDataProtector Protector) Protector()
    {
        var secrets = new IdentitySecrets(new EphemeralDataProtectionProvider());
        return (secrets, ExternalIdentityProtocol.FlowProtector(secrets));
    }

    private static ExternalIdentityProtocol.FlowState Flow(string purpose = ExternalIdentityProtocol.PurposeSignIn, Guid? account = null, DateTimeOffset? issued = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "state-value", "nonce-value", "verifier-value", "/app/work", purpose, account, null, issued ?? Now);

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Flow_state_round_trips_and_rejects_tampering_foreign_purpose_expiry_and_incomplete_link()
    {
        var (secrets, protector) = Protector();
        var flow = Flow();
        var value = ExternalIdentityProtocol.ProtectFlow(protector, flow, Now.AddMinutes(10).AddYears(50));
        Assert.Equal(flow, ExternalIdentityProtocol.UnprotectFlow(protector, value, Now.AddMinutes(5)));
        // Older than the 10-minute flow lifetime by the injected clock.
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, value, Now.AddMinutes(11)));
        // Tampered payload.
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, value[..^4] + (value[^4] == 'A' ? "BBBB" : "AAAA"), Now));
        // Protected for another purpose (the pending MFA protector is not interchangeable).
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, secrets.Pending.Protect(JsonSerializer.Serialize(flow), Now.AddYears(50)), Now));
        // Protector expiry already passed.
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, ExternalIdentityProtocol.ProtectFlow(protector, flow, DateTimeOffset.UnixEpoch.AddYears(10)), Now));
        // A link flow must carry the account it links to.
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, ExternalIdentityProtocol.ProtectFlow(protector, Flow(ExternalIdentityProtocol.PurposeLink), Now.AddYears(50)), Now));
        Assert.NotNull(ExternalIdentityProtocol.UnprotectFlow(protector, ExternalIdentityProtocol.ProtectFlow(protector, Flow(ExternalIdentityProtocol.PurposeLink, Guid.NewGuid()), Now.AddYears(50)), Now));
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, null, Now));
        Assert.Null(ExternalIdentityProtocol.UnprotectFlow(protector, "not-protected", Now));
        Assert.False(ExternalIdentityProtocol.SameValue("state-value", "state-valuE"));
        Assert.False(ExternalIdentityProtocol.SameValue("state-value", null));
        Assert.True(ExternalIdentityProtocol.SameValue("state-value", "state-value"));
    }

    // ---- Issuer and subject ----------------------------------------------------------------------------------------
    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Microsoft_multi_tenant_issuer_substitutes_the_tokens_own_tid()
    {
        const string template = "https://login.microsoftonline.com/{tenantid}/v2.0";
        var tid = Guid.NewGuid().ToString("D");
        Assert.True(ExternalIdentityProtocol.IssuerMatches("Microsoft", template, $"https://login.microsoftonline.com/{tid}/v2.0", tid));
        // iss of one directory with tid of another, a non-GUID tid, a missing tid or a different host never pass.
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Microsoft", template, $"https://login.microsoftonline.com/{tid}/v2.0", Guid.NewGuid().ToString("D")));
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Microsoft", template, "https://login.microsoftonline.com/evil/v2.0", "evil"));
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Microsoft", template, $"https://login.microsoftonline.com/{tid}/v2.0", null));
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Microsoft", template, $"https://attacker.example/{tid}/v2.0", tid));
        // A single-tenant authority publishes a concrete issuer: exact match only.
        var concrete = $"https://login.microsoftonline.com/{tid}/v2.0";
        Assert.True(ExternalIdentityProtocol.IssuerMatches("Microsoft", concrete, concrete, tid));
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Microsoft", concrete, $"https://login.microsoftonline.com/{Guid.NewGuid():D}/v2.0", null));
        // Template substitution is a Microsoft rule only.
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Oidc", template, $"https://login.microsoftonline.com/{tid}/v2.0", tid));
        Assert.True(ExternalIdentityProtocol.IssuerMatches("Google", "https://accounts.google.com", "https://accounts.google.com", null));
        Assert.False(ExternalIdentityProtocol.IssuerMatches("Google", "https://accounts.google.com", "accounts.google.com", null));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Stable_subject_is_tid_oid_for_microsoft_and_sub_otherwise()
    {
        var tid = Guid.NewGuid(); var oid = Guid.NewGuid();
        Assert.Equal($"{tid:D}:{oid:D}", ExternalIdentityProtocol.StableSubject("Microsoft", "pairwise-sub", oid.ToString("D"), tid.ToString("D")));
        Assert.Null(ExternalIdentityProtocol.StableSubject("Microsoft", "pairwise-sub", null, tid.ToString("D")));
        Assert.Null(ExternalIdentityProtocol.StableSubject("Microsoft", "pairwise-sub", oid.ToString("D"), "contoso"));
        Assert.Equal("10769150350006150715113082367", ExternalIdentityProtocol.StableSubject("Google", "10769150350006150715113082367", null, null));
        Assert.Null(ExternalIdentityProtocol.StableSubject("Oidc", "", null, null));
        Assert.Null(ExternalIdentityProtocol.StableSubject("Oidc", new string('a', 256), null, null));
        Assert.True(ExternalIdentityProtocol.MfaAsserted(["pwd", "mfa"]));
        Assert.True(ExternalIdentityProtocol.MfaAsserted(["ngcmfa"]));
        Assert.False(ExternalIdentityProtocol.MfaAsserted(["pwd", "otp-pending"]));
        Assert.False(ExternalIdentityProtocol.MfaAsserted([]));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Domain_restriction_applies_to_a_present_email_and_refuses_an_unverified_one()
    {
        Assert.True(LocalIdentityPolicy.AllowedDomain("a@fleet.example", "fleet.example, other.example"));
        Assert.False(LocalIdentityPolicy.AllowedDomain("a@evilfleet.example", "fleet.example"));
        Assert.False(LocalIdentityPolicy.AllowedDomain("a@fleet.example.evil", "fleet.example"));
        Assert.True(ExternalIdentityProtocol.DomainAllowed("a@FLEET.example", true, "fleet.example"));
        Assert.False(ExternalIdentityProtocol.DomainAllowed("a@fleet.example", false, "fleet.example"));
        Assert.False(ExternalIdentityProtocol.DomainAllowed("a@other.example", null, "fleet.example"));
        Assert.True(ExternalIdentityProtocol.DomainAllowed(null, null, "fleet.example"));
        Assert.True(ExternalIdentityProtocol.DomainAllowed("a@any.example", null, null));
        Assert.Equal("fleet.example,other.example", ExternalIdentityProtocol.NormalizeDomains("@Fleet.example; other.example fleet.example", out var ok));
        Assert.True(ok);
        ExternalIdentityProtocol.NormalizeDomains("not a domain!", out ok);
        Assert.False(ok);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Lifetime_requires_expiry_and_honours_skew_against_the_injected_clock()
    {
        var skew = TimeSpan.FromMinutes(2);
        Assert.True(ExternalIdentityProtocol.LifetimeValid(Now.UtcDateTime.AddMinutes(-1), Now.UtcDateTime.AddMinutes(5), Now, skew));
        Assert.False(ExternalIdentityProtocol.LifetimeValid(null, null, Now, skew));
        Assert.False(ExternalIdentityProtocol.LifetimeValid(null, Now.UtcDateTime.AddMinutes(-3), Now, skew));
        Assert.True(ExternalIdentityProtocol.LifetimeValid(null, Now.UtcDateTime.AddMinutes(-1), Now, skew));
        Assert.False(ExternalIdentityProtocol.LifetimeValid(Now.UtcDateTime.AddMinutes(3), Now.UtcDateTime.AddMinutes(10), Now, skew));
    }

    // ---- Return URLs -----------------------------------------------------------------------------------------------
    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Result_redirects_stay_local()
    {
        Assert.Equal("/app/sign-in?error=external_unlinked", ExternalIdentityProtocol.WithQuery("/app/sign-in", "error", "external_unlinked"));
        Assert.Equal("/app/account?tab=security&external=linked", ExternalIdentityProtocol.WithQuery("/app/account?tab=security#x", "external", "linked"));
        Assert.Equal("/app?error=x", ExternalIdentityProtocol.WithQuery("https://evil.example/app", "error", "x"));
        Assert.Equal("https://app.example/api/v1/auth/external/callback", ExternalIdentityProtocol.CallbackUri("https://app.example/ignored/path"));
        Assert.Null(ExternalIdentityProtocol.CallbackUri("http://app.example"));
        Assert.Null(ExternalIdentityProtocol.CallbackUri(null));
    }

    // ---- LDAP ------------------------------------------------------------------------------------------------------
    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Ldap_filter_values_are_escaped_per_rfc4515()
    {
        Assert.Equal(@"a\2ab\28c\29\5cd\00", ExternalIdentityProtocol.EscapeLdapFilterValue("a*b(c)\\d\0"));
        Assert.Equal("j.doe@fleet.example", ExternalIdentityProtocol.EscapeLdapFilterValue("j.doe@fleet.example"));
        Assert.Equal("şükrü", ExternalIdentityProtocol.EscapeLdapFilterValue("şükrü"));
        // Filter injection attempt stays one literal value.
        var filter = ExternalIdentityProtocol.LdapUserFilter(null, "*)(uid=*))(|(uid=*");
        Assert.Equal(ExternalIdentityProtocol.DefaultLdapFilter.Replace("{0}", @"\2a\29\28uid=\2a\29\29\28|\28uid=\2a"), filter);
        Assert.Equal(@"(uid=x\2a)", ExternalIdentityProtocol.LdapUserFilter("(uid={0})", "x*"));
        Assert.True(ExternalIdentityProtocol.ValidLdapFilterTemplate(ExternalIdentityProtocol.DefaultLdapFilter));
        Assert.True(ExternalIdentityProtocol.ValidLdapFilterTemplate("(uid={0})"));
        Assert.False(ExternalIdentityProtocol.ValidLdapFilterTemplate("(uid=admin)"));
        Assert.False(ExternalIdentityProtocol.ValidLdapFilterTemplate("(uid={0}"));
        Assert.False(ExternalIdentityProtocol.ValidLdapFilterTemplate("(uid={0}))("));
        Assert.False(ExternalIdentityProtocol.ValidLdapFilterTemplate("(uid={1})(cn={0})"));
        Assert.False(ExternalIdentityProtocol.ValidLdapUsername(" padded"));
        Assert.False(ExternalIdentityProtocol.ValidLdapUsername(""));
        Assert.False(ExternalIdentityProtocol.ValidLdapUsername("a\nb"));
        Assert.True(ExternalIdentityProtocol.ValidLdapUsername("j.doe"));
    }

    // ---- Provider settings -----------------------------------------------------------------------------------------
    private static IdentityProviderCommand Command(string kind, string? authority = null, string? directory = null, string? clientId = "client",
        string? host = null, string? baseDn = null, string? filter = null, string? bindDn = null, string? bindPassword = null, string? scopes = null) =>
        new(kind, "MAIN", "Main provider", true, authority, directory, kind == "Ldap" ? null : clientId, null, null, scopes, null, host, null, null, baseDn, bindDn,
            bindPassword, filter, null);

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Provider_settings_default_authorities_and_require_https()
    {
        var (google, _) = IdentityProviderRules.Validate(Command("Google"), null);
        Assert.Equal("https://accounts.google.com", google!.Authority);
        Assert.Equal("openid email profile", google.Scopes);
        var (common, _) = IdentityProviderRules.Validate(Command("Microsoft"), null);
        Assert.Equal("https://login.microsoftonline.com/common/v2.0", common!.Authority);
        var tenant = Guid.NewGuid().ToString("D");
        var (single, _) = IdentityProviderRules.Validate(Command("Microsoft", directory: tenant), null);
        Assert.Equal($"https://login.microsoftonline.com/{tenant}/v2.0", single!.Authority);
        Assert.Contains("directoryTenant", IdentityProviderRules.Validate(Command("Microsoft", directory: "bad/tenant"), null).Errors.Keys);
        Assert.Contains("authority", IdentityProviderRules.Validate(Command("Oidc"), null).Errors.Keys);
        Assert.Contains("authority", IdentityProviderRules.Validate(Command("Oidc", authority: "http://idp.example"), null).Errors.Keys);
        Assert.Contains("authority", IdentityProviderRules.Validate(Command("Oidc", authority: "https://user:pw@idp.example"), null).Errors.Keys);
        Assert.Equal("https://idp.example/realms/x", IdentityProviderRules.Validate(Command("Oidc", authority: "https://idp.example/realms/x/"), null).Values!.Authority);
        Assert.Contains("scopes", IdentityProviderRules.Validate(Command("Oidc", authority: "https://idp.example", scopes: "email profile"), null).Errors.Keys);
        Assert.Contains("clientId", IdentityProviderRules.Validate(Command("Google", clientId: null), null).Errors.Keys);
        Assert.Contains("kind", IdentityProviderRules.Validate(Command("Saml"), null).Errors.Keys);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void Ldap_provider_settings_are_validated_and_kind_code_and_namespace_are_protected()
    {
        var (ldap, errors) = IdentityProviderRules.Validate(Command("Ldap", host: "DC1.Fleet.example", baseDn: "DC=fleet,DC=example"), null);
        Assert.Empty(errors);
        Assert.Equal(("dc1.fleet.example", 636, true), (ldap!.LdapHost, ldap.LdapPort, ldap.LdapUseSsl));
        Assert.Equal(ExternalIdentityProtocol.DefaultLdapFilter, ldap.LdapUserFilter);
        Assert.Contains("ldapUserFilter", IdentityProviderRules.Validate(Command("Ldap", host: "dc1", baseDn: "DC=x", filter: "(uid=admin)"), null).Errors.Keys);
        Assert.Contains("ldapHost", IdentityProviderRules.Validate(Command("Ldap", host: "ldap://dc1", baseDn: "DC=x"), null).Errors.Keys);
        Assert.Contains("ldapBindPassword", IdentityProviderRules.Validate(Command("Ldap", host: "dc1", baseDn: "DC=x", bindDn: "CN=svc,DC=x"), null).Errors.Keys);
        Assert.Empty(IdentityProviderRules.Validate(Command("Ldap", host: "dc1", baseDn: "DC=x", bindDn: "CN=svc,DC=x", bindPassword: "s3cret"), null).Errors);

        var existing = new IdentityProvider { TenantId = Guid.NewGuid(), Id = Guid.NewGuid(), Kind = "Oidc", Code = "MAIN", DisplayName = "Main", Authority = "https://idp.example",
            ClientId = "client", CreatedBy = "x", UpdatedBy = "x" };
        Assert.Contains("kind", IdentityProviderRules.Validate(Command("Google"), existing).Errors.Keys);
        Assert.Contains("code", IdentityProviderRules.Validate(Command("Oidc", authority: "https://idp.example") with { Code = "OTHER" }, existing).Errors.Keys);
        var same = IdentityProviderRules.Validate(Command("Oidc", authority: "https://idp.example"), existing).Values!;
        Assert.False(IdentityProviderRules.ChangesSubjectNamespace(existing, same));
        var moved = IdentityProviderRules.Validate(Command("Oidc", authority: "https://other-idp.example"), existing).Values!;
        Assert.True(IdentityProviderRules.ChangesSubjectNamespace(existing, moved));
    }

    // ---- ID token validation with a fake IdP -----------------------------------------------------------------------
    internal sealed class FakeIdp : HttpMessageHandler
    {
        public RSA Key { get; } = RSA.Create(2048);
        public string KeyId { get; } = "k1";
        public string Issuer { get; set; } = "https://idp.test";
        public string? IdToken { get; set; }
        public string? LastTokenRequest { get; private set; }
        public int TokenCalls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host != "idp.test") return new HttpResponseMessage(HttpStatusCode.NotFound);
            var path = request.RequestUri.AbsolutePath;
            if (path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal))
                return Json(new Dictionary<string, object>
                {
                    ["issuer"] = Issuer, ["authorization_endpoint"] = "https://idp.test/authorize", ["token_endpoint"] = "https://idp.test/token",
                    ["jwks_uri"] = "https://idp.test/jwks", ["token_endpoint_auth_methods_supported"] = new[] { "client_secret_post" },
                    ["id_token_signing_alg_values_supported"] = new[] { "RS256" }, ["response_types_supported"] = new[] { "code" }, ["subject_types_supported"] = new[] { "public" }
                });
            if (path == "/jwks")
            {
                var p = Key.ExportParameters(false);
                return Json(new { keys = new[] { new { kty = "RSA", use = "sig", kid = KeyId, alg = "RS256", n = Base64UrlEncoder.Encode(p.Modulus), e = Base64UrlEncoder.Encode(p.Exponent) } } });
            }
            if (path == "/token" && request.Method == HttpMethod.Post)
            {
                TokenCalls++;
                LastTokenRequest = await request.Content!.ReadAsStringAsync(cancellationToken);
                return IdToken == null ? new HttpResponseMessage(HttpStatusCode.BadRequest) : Json(new { id_token = IdToken, token_type = "Bearer" });
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(object value) =>
            new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };

        public string Token(Dictionary<string, object> claims, string? issuer = null, string audience = "client-1", DateTimeOffset? now = null, RSA? key = null)
        {
            var at = (now ?? Now).UtcDateTime;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = issuer ?? Issuer, Audience = audience, IssuedAt = at, NotBefore = at, Expires = at.AddMinutes(5), Claims = claims,
                SigningCredentials = new SigningCredentials(new RsaSecurityKey(key ?? Key) { KeyId = KeyId }, SecurityAlgorithms.RsaSha256)
            });
        }
    }

    private static (FakeIdp Idp, ExternalOidcClient Client, FixedClock Clock) Oidc(string issuer = "https://idp.test")
    {
        var idp = new FakeIdp { Issuer = issuer };
        var clock = new FixedClock(Now);
        return (idp, new ExternalOidcClient(new ExternalIdentityBackchannel(idp, TimeSpan.FromSeconds(5)), clock), clock);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Generic_oidc_token_is_validated_for_signature_issuer_audience_lifetime_and_nonce()
    {
        var (idp, client, clock) = Oidc();
        var config = await client.DiscoverAsync("https://idp.test", Ct);
        Assert.NotNull(config);
        Assert.Equal("ok", await client.TestAsync("Oidc", "https://idp.test", Ct));
        Dictionary<string, object> Claims(string nonce = "n-1") => new() { ["sub"] = "user-42", ["nonce"] = nonce, ["email"] = "u@fleet.example", ["email_verified"] = true };
        var identity = await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", idp.Token(Claims()), "n-1", Ct);
        Assert.Equal(new ExternalIdentity("user-42", "u@fleet.example", true, false), identity);
        Assert.Null(await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", idp.Token(Claims("other")), "n-1", Ct));
        Assert.Null(await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", idp.Token(Claims(), audience: "client-2"), "n-1", Ct));
        Assert.Null(await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", idp.Token(Claims(), issuer: "https://evil.test"), "n-1", Ct));
        using var foreign = RSA.Create(2048);
        Assert.Null(await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", idp.Token(Claims(), key: foreign), "n-1", Ct));
        var token = idp.Token(Claims());
        clock.Value = Now.AddMinutes(8); // past exp (5 min) + skew (2 min)
        Assert.Null(await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", token, "n-1", Ct));
        // An unsigned token is never accepted.
        clock.Value = Now;
        var unsigned = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Issuer = idp.Issuer, Audience = "client-1", Expires = Now.UtcDateTime.AddMinutes(5),
            NotBefore = Now.UtcDateTime, IssuedAt = Now.UtcDateTime, Claims = Claims() });
        Assert.Null(await client.ValidateAsync("Oidc", "https://idp.test", config!, "client-1", unsigned, "n-1", Ct));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Microsoft_common_authority_accepts_the_tid_specific_issuer_and_uses_tid_oid()
    {
        var (idp, client, _) = Oidc("https://login.microsoftonline.com/{tenantid}/v2.0");
        var config = (await client.DiscoverAsync("https://idp.test/common/v2.0", Ct))!;
        var tid = Guid.NewGuid().ToString("D"); var oid = Guid.NewGuid().ToString("D");
        var claims = new Dictionary<string, object> { ["sub"] = "pairwise", ["oid"] = oid, ["tid"] = tid, ["nonce"] = "n", ["amr"] = new[] { "pwd", "mfa" } };
        var ok = await client.ValidateAsync("Microsoft", "https://idp.test/common/v2.0", config, "client-1",
            idp.Token(claims, issuer: $"https://login.microsoftonline.com/{tid}/v2.0"), "n", Ct);
        Assert.Equal($"{tid}:{oid}", ok!.Subject);
        Assert.True(ok.MfaAsserted);
        // Issuer of another directory than the token's tid.
        Assert.Null(await client.ValidateAsync("Microsoft", "https://idp.test/common/v2.0", config, "client-1",
            idp.Token(claims, issuer: $"https://login.microsoftonline.com/{Guid.NewGuid():D}/v2.0"), "n", Ct));
        // The template is not an issuer by itself.
        Assert.Null(await client.ValidateAsync("Microsoft", "https://idp.test/common/v2.0", config, "client-1",
            idp.Token(claims, issuer: "https://login.microsoftonline.com/{tenantid}/v2.0"), "n", Ct));
        Assert.Equal("ok", await client.TestAsync("Microsoft", "https://idp.test/common/v2.0", Ct));
        Assert.Equal("issuer_mismatch", await client.TestAsync("Oidc", "https://idp.test/common/v2.0", Ct));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Code_exchange_sends_the_pkce_verifier_and_client_secret_and_returns_only_the_id_token()
    {
        var (idp, client, _) = Oidc();
        var config = (await client.DiscoverAsync("https://idp.test", Ct))!;
        idp.IdToken = "header.payload.signature";
        Assert.Equal("header.payload.signature", await client.ExchangeAsync(config, "client-1", "s3cret", "the-code", "the-verifier", "https://app.example/api/v1/auth/external/callback", Ct));
        Assert.Contains("grant_type=authorization_code", idp.LastTokenRequest);
        Assert.Contains("code=the-code", idp.LastTokenRequest);
        Assert.Contains("code_verifier=the-verifier", idp.LastTokenRequest);
        Assert.Contains("client_secret=s3cret", idp.LastTokenRequest);
        idp.IdToken = null;
        Assert.Null(await client.ExchangeAsync(config, "client-1", null, "the-code", "v", "https://app.example/cb", Ct));
        Assert.Null(await client.DiscoverAsync("https://unknown.test/missing", Ct));
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public async Task Default_second_factor_hand_off_refuses_without_issuing_a_session()
    {
        var get = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        get.Request.Method = "GET";
        var redirect = await new RefusingPendingSecondFactor().BeginAsync(get, Guid.NewGuid(), Guid.NewGuid(), "Oidc", Guid.NewGuid());
        Assert.Equal("/app/sign-in?error=mfa_required", Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.RedirectHttpResult>(redirect).Url);
        var post = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        post.Request.Method = "POST";
        var problem = await new RefusingPendingSecondFactor().BeginAsync(post, Guid.NewGuid(), Guid.NewGuid(), "Ldap", Guid.NewGuid());
        Assert.Equal(401, Assert.IsType<Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult>(problem).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "IDENTITY-LOCAL-01")]
    public void New_audit_codes_are_in_the_closed_security_event_contract()
    {
        foreach (var result in new[] { "external_unlinked", "external_already_linked", "external_link_exists", "external_domain_not_allowed", "last_sign_in_method",
                     "provider_disabled", "provider_unavailable", "token_invalid", "mfa_required", "Started" })
            Assert.True(SecurityEventCodes.Allows("ExternalSignIn", result) && SecurityEventCodes.Allows("ExternalLink", result), result);
        Assert.True(SecurityEventCodes.Allows("IdentityProviderAdministration", "resource_in_use"));
    }
}
