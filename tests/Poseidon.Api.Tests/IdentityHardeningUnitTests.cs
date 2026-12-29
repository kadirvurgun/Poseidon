using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-HARDENING-20261225 identity/authentication hardening, pure units (no host, database or IdP):
// anonymous audit throttle (old AUTH-M01), grantor bound for reissue/delegation (old AUTH-M02), provider secret pass-back,
// API browser isolation headers (old AUTH-L01) and RP-initiated logout URL (old AUTH-L03).
[Trait("Requirement", "SEC-HARDENING-20261225")]
public sealed class IdentityHardeningUnitTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Poseidon.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static readonly DateTimeOffset Start = new(2026, 12, 25, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Anonymous_audit_writes_are_bounded_per_network_with_one_marker_then_suppression()
    {
        var clock = new Clock(Start);
        var throttle = new AnonymousAuditThrottle(clock, perNetwork: 3, global: 100);
        Assert.All(Enumerable.Range(0, 3), _ => Assert.Equal(AnonymousAuditDecision.Write, throttle.Decide("203.0.113.7")));
        Assert.Equal(AnonymousAuditDecision.Marker, throttle.Decide("203.0.113.7"));
        Assert.Equal(AnonymousAuditDecision.Suppress, throttle.Decide("203.0.113.7"));
        Assert.Equal(AnonymousAuditDecision.Suppress, throttle.Decide("203.0.113.7"));
        // Another network keeps its own budget; the security signal from other clients is not lost.
        Assert.Equal(AnonymousAuditDecision.Write, throttle.Decide("198.51.100.0/64"));
        // The next one-minute window starts fresh.
        clock.Now = Start.AddMinutes(1);
        Assert.Equal(AnonymousAuditDecision.Write, throttle.Decide("203.0.113.7"));
    }

    [Fact]
    public void A_distributed_flood_is_bounded_by_the_global_budget_and_markers_are_capped()
    {
        var throttle = new AnonymousAuditThrottle(new Clock(Start), perNetwork: 1000, global: 10);
        var decisions = Enumerable.Range(0, 200).Select(i => throttle.Decide("192.0.2." + i)).ToArray();
        Assert.Equal(10, decisions.Count(d => d == AnonymousAuditDecision.Write));
        Assert.Equal(1, decisions.Count(d => d == AnonymousAuditDecision.Marker));
        Assert.Equal(189, decisions.Count(d => d == AnonymousAuditDecision.Suppress));

        var perNetwork = new AnonymousAuditThrottle(new Clock(Start), perNetwork: 1, global: 1_000_000);
        var markers = 0;
        for (var i = 0; i < 100; i++) { perNetwork.Decide("n" + i); if (perNetwork.Decide("n" + i) == AnonymousAuditDecision.Marker) markers++; }
        Assert.Equal(AnonymousAuditThrottle.MaxMarkersPerWindow, markers);
    }

    [Fact]
    public void Anonymous_throttle_is_on_by_default_outside_development_and_test_and_rejects_bad_settings()
    {
        var clock = new Clock(Start);
        Assert.True(AnonymousAuditThrottle.From(new AnonymousAuditSettings(), new Env("Production"), clock).Enabled);
        Assert.True(AnonymousAuditThrottle.From(new AnonymousAuditSettings(), new Env("Staging"), clock).Enabled);
        Assert.False(AnonymousAuditThrottle.From(new AnonymousAuditSettings(), new Env("Development"), clock).Enabled);
        Assert.False(AnonymousAuditThrottle.From(new AnonymousAuditSettings(), new Env("Test"), clock).Enabled);
        Assert.True(AnonymousAuditThrottle.From(new AnonymousAuditSettings { Enabled = true }, new Env("Test"), clock).Enabled);
        var disabled = AnonymousAuditThrottle.From(new AnonymousAuditSettings(), new Env("Test"), clock);
        Assert.All(Enumerable.Range(0, 500), _ => Assert.Equal(AnonymousAuditDecision.Write, disabled.Decide("203.0.113.7")));
        Assert.Throws<InvalidOperationException>(() => AnonymousAuditThrottle.From(new AnonymousAuditSettings { PerNetworkPerMinute = 0 }, new Env("Production"), clock));
        Assert.Throws<InvalidOperationException>(() => AnonymousAuditThrottle.From(new AnonymousAuditSettings { GlobalPerMinute = -1 }, new Env("Production"), clock));
    }

    [Fact]
    public void Reissued_or_delegated_authority_must_lie_within_the_grantor()
    {
        var grantor = new Grantor(Guid.NewGuid(), new HashSet<string>(["directory.read", "crew.read"], StringComparer.Ordinal), true, false);
        Assert.True(MembershipGrantPolicy.WithinGrantor(["crew.read"], false, false, grantor));
        Assert.True(MembershipGrantPolicy.WithinGrantor(["directory.read"], true, false, grantor));
        Assert.False(MembershipGrantPolicy.WithinGrantor(["crew.read", "membership.manage"], false, false, grantor));
        Assert.False(MembershipGrantPolicy.WithinGrantor(["crew.read"], false, true, grantor));
        var readOnly = grantor with { TenantWideRead = false };
        Assert.False(MembershipGrantPolicy.WithinGrantor(["crew.read"], true, false, readOnly));
        Assert.True(MembershipGrantPolicy.WithinGrantor(["crew.read"], true, false, readOnly with { TenantWideManage = true }));
    }

    private static IdentityProvider Oidc() => new()
    {
        Kind = LocalIdentityPolicy.ProviderOidc, Code = "FICTIONAL-OIDC", DisplayName = "Fictional OIDC", Authority = "https://idp.example.invalid",
        ClientId = "poseidon", ProtectedSecret = "protected-placeholder", CreatedBy = "test", UpdatedBy = "test"
    };

    private static IdentityProvider Ldap() => new()
    {
        Kind = LocalIdentityPolicy.ProviderLdap, Code = "FICTIONAL-LDAP", DisplayName = "Fictional LDAP", LdapHost = "ldap.example.invalid", LdapPort = 636,
        LdapUseSsl = true, LdapBaseDn = "dc=example,dc=invalid", LdapBindDn = "cn=svc,dc=example,dc=invalid", ProtectedSecret = "protected-placeholder",
        CreatedBy = "test", UpdatedBy = "test"
    };

    private static IdentityProviderCommand OidcCommand(string authority, string? secret = null, bool? clear = null) =>
        new(null, null, "Fictional OIDC", true, authority, null, "poseidon", secret, clear, null, null, null, null, null, null, null, null, null, null);

    private static IdentityProviderCommand LdapCommand(string host, int port, string? password = null) =>
        new(null, null, "Fictional LDAP", true, null, null, null, null, null, null, null, host, port, true, "dc=example,dc=invalid",
            "cn=svc,dc=example,dc=invalid", password, null, null);

    [Fact]
    public void A_stored_provider_secret_is_not_carried_to_a_new_endpoint_without_being_entered_again()
    {
        var oidc = Oidc();
        var (_, moved) = IdentityProviderRules.Validate(OidcCommand("https://attacker.example.invalid"), oidc);
        Assert.Equal(["required"], moved["clientSecret"]);
        Assert.Empty(IdentityProviderRules.Validate(OidcCommand("https://attacker.example.invalid", secret: "fresh-fictional-secret"), oidc).Errors);
        Assert.Empty(IdentityProviderRules.Validate(OidcCommand("https://attacker.example.invalid", clear: true), oidc).Errors);
        Assert.Empty(IdentityProviderRules.Validate(OidcCommand("https://idp.example.invalid"), oidc).Errors); // same endpoint keeps it

        var ldap = Ldap();
        Assert.Equal(["required"], IdentityProviderRules.Validate(LdapCommand("ldap.attacker.invalid", 636), ldap).Errors["ldapBindPassword"]);
        Assert.Equal(["required"], IdentityProviderRules.Validate(LdapCommand("ldap.example.invalid", 3269), ldap).Errors["ldapBindPassword"]);
        Assert.Empty(IdentityProviderRules.Validate(LdapCommand("ldap.attacker.invalid", 636, "fresh-fictional-password"), ldap).Errors);
        Assert.Empty(IdentityProviderRules.Validate(LdapCommand("ldap.example.invalid", 636), ldap).Errors);
    }

    [Fact]
    public void Api_responses_carry_browser_isolation_headers()
    {
        var headers = new HeaderDictionary();
        SecurityHeaders.ApplyApi(headers);
        Assert.Equal("default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'", headers["Content-Security-Policy"].ToString());
        Assert.Equal("same-origin", headers["Cross-Origin-Opener-Policy"].ToString());
        Assert.Equal("same-origin", headers["Cross-Origin-Resource-Policy"].ToString());
        Assert.Contains("camera=()", headers["Permissions-Policy"].ToString());
        Assert.Equal("DENY", headers["X-Frame-Options"].ToString());
    }

    [Fact]
    public void Rp_initiated_logout_uses_only_an_https_end_session_endpoint_with_the_id_token_hint()
    {
        Assert.Equal("https://idp.example.invalid/logout?id_token_hint=a.b.c&client_id=poseidon%20app",
            ExternalIdentityProtocol.EndSessionUrl("https://idp.example.invalid/logout", "a.b.c", "poseidon app"));
        Assert.Equal("https://idp.example.invalid/logout?x=1&id_token_hint=a.b.c&client_id=c",
            ExternalIdentityProtocol.EndSessionUrl("https://idp.example.invalid/logout?x=1", "a.b.c", "c"));
        Assert.Null(ExternalIdentityProtocol.EndSessionUrl("http://idp.example.invalid/logout", "a.b.c", "c"));
        Assert.Null(ExternalIdentityProtocol.EndSessionUrl("javascript:alert(1)", "a.b.c", "c"));
        Assert.Null(ExternalIdentityProtocol.EndSessionUrl(null, "a.b.c", "c"));
        Assert.Null(ExternalIdentityProtocol.EndSessionUrl("https://idp.example.invalid/logout", null, "c"));
        Assert.Null(ExternalIdentityProtocol.EndSessionUrl("https://idp.example.invalid/logout", new string('a', ExternalIdentityProtocol.MaxIdTokenHintLength + 1), "c"));
        Assert.Null(ExternalIdentityProtocol.EndSessionUrl("https://idp.example.invalid/logout", "a.b.c", null));
    }
}
