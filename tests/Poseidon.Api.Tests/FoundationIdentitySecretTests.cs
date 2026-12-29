using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Hosting;
using Poseidon.Api;
using Xunit;

namespace Poseidon.Api.Tests;

public sealed class FoundationIdentitySecretTests
{
    // IDENTITY-LOCAL-01: no OIDC handler is registered any more; the operator secret reference still keys the invitation
    // identity reference/fingerprint, so its resolution guards are kept.
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Registered_secret_uses_only_the_explicit_operator_reference(string environment)
    {
        using var secret = new SyntheticReference();
        var first = string.Concat("synthetic", "-registered-first-value");
        secret.Set(first);
        var configuration = Configuration(secret.Reference);
        using var provider = Register(configuration, environment).BuildServiceProvider();
        Assert.Equal(first, provider.GetRequiredService<FederationSettings>().ClientSecret);

        // A startup snapshot; a deliberate new registration consumes an operator rotation.
        var replacement = string.Concat("synthetic", "-registered-replacement-value");
        secret.Set(replacement);
        Assert.Equal(first, provider.GetRequiredService<FederationSettings>().ClientSecret);
        using var rotated = Register(configuration, environment).BuildServiceProvider();
        Assert.Equal(replacement, rotated.GetRequiredService<FederationSettings>().ClientSecret);
        secret.Set(null);
        var error = Assert.Throws<InvalidOperationException>(() => Register(configuration, environment));
        Assert.Equal("Required operator secret is unavailable.", error.Message);
        Assert.DoesNotContain(secret.Reference, error.ToString());
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void Registration_rejects_production_literals_even_when_federation_is_not_configured(string environment)
    {
        var synthetic = string.Concat("synthetic", "-registration-literal");
        foreach (var configured in new[] { false, true })
        {
            var configuration = Configuration(literal: synthetic, configured: configured);
            var error = Assert.Throws<InvalidOperationException>(() => Register(configuration, environment));
            Assert.Equal("OIDC client secrets require an operator reference.", error.Message);
            Assert.DoesNotContain(synthetic, error.ToString());
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Test")]
    public void Isolated_fixture_registration_retains_explicit_legacy_literal_support(string environment)
    {
        var synthetic = string.Concat("synthetic", "-fixture-client-value");
        using var provider = Register(Configuration(literal: synthetic), environment).BuildServiceProvider();
        Assert.Equal(synthetic, provider.GetRequiredService<FederationSettings>().ClientSecret);
    }

    [Fact]
    public async Task Legacy_oidc_keys_register_no_external_scheme()
    {
        foreach (var configured in new[] { true, false })
        {
            using var provider = Register(Configuration(configured: configured), "Production").BuildServiceProvider();
            Assert.Null(provider.GetRequiredService<FederationSettings>().ClientSecret);
            var schemes = await provider.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync();
            // NP-08: besides the cookie only the local API-key scheme of /api/v1/public exists; it is no external sign-in scheme.
            Assert.Equal(new[] { FoundationIdentity.Cookie, PublicApiAuthentication.Scheme }.Order(StringComparer.Ordinal), schemes.Select(s => s.Name).Order(StringComparer.Ordinal).ToArray());
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("../private")]
    [InlineData("lowercase")]
    public void Registration_rejects_malformed_references_in_every_environment(string reference)
    {
        foreach (var environment in new[] { "Production", "Development", "Test" })
        {
            var error = Assert.Throws<InvalidOperationException>(() => Register(Configuration(reference), environment));
            Assert.Equal("Invalid operator secret reference.", error.Message);
        }
    }

    [Fact]
    public void Registration_rejects_missing_and_ambiguous_references_without_exposing_configuration()
    {
        using var secret = new SyntheticReference();
        var missing = Assert.Throws<InvalidOperationException>(() => Register(Configuration(secret.Reference), "Production"));
        Assert.Equal("Required operator secret is unavailable.", missing.Message);
        var synthetic = string.Concat("synthetic", "-ambiguous-client-value");
        secret.Set(synthetic);
        foreach (var environment in new[] { "Production", "Development", "Test" })
        {
            var error = Assert.Throws<InvalidOperationException>(() => Register(Configuration(secret.Reference, synthetic), environment));
            Assert.Equal("Ambiguous operator secret configuration.", error.Message);
            Assert.DoesNotContain(secret.Reference, error.ToString());
            Assert.DoesNotContain(synthetic, error.ToString());
        }
    }

    // UAT-DEPLOY-01: the source text is the one infra/uat/manage.py writes; scripts/test_uat_deploy.py checks the same marker there.
    [Theory]
    [InlineData("Production", "DepartureAuthorities", "Master")]
    [InlineData("Production", "CrewCatalogAuthorities", null)]
    [InlineData("production", "DataOwnerAuthorities", "DataOwner")]
    [InlineData("Unknown", "TugOperationsAuthorities", "TugMaster")]
    public void A_fictional_appointment_stops_the_start_outside_the_synthetic_environments(string environment, string list, string? duty)
    {
        var configuration = Appointed(list, duty, "KURGUSAL UAT gorevlendirmesi");
        var error = Assert.Throws<InvalidOperationException>(() => Register(configuration, environment));
        Assert.Equal("fictional_appointment_not_allowed", error.Message);
        foreach (var synthetic in new[] { "Development", "Test" }) Assert.NotEmpty(Register(configuration, synthetic));
        // OE-04: Staging alone is not proof of a UAT host; it also needs the exact UAT switch.
        Assert.Equal("fictional_appointment_not_allowed", Assert.Throws<InvalidOperationException>(() => Register(configuration, "Staging")).Message);
        Assert.NotEmpty(Register(UatSwitch(configuration), "Staging"));
        Assert.Equal("fictional_appointment_not_allowed", Assert.Throws<InvalidOperationException>(() => Register(UatSwitch(configuration, "Synthetic-Only"), "Staging")).Message);
        Assert.NotEmpty(Register(Appointed(list, duty, "synthetic-appointment-letter-1"), environment));
    }

    // IDENTITY-ADOPT follow-up: the appointments overlay of an adopted approval user is guarded like an operator membership, and it
    // can carry duty data only (any grant member does not bind, so the start stops instead of honouring it).
    [Fact]
    public void An_appointments_overlay_is_guarded_at_start()
    {
        var fictional = Overlay("KURGUSAL UAT gorevlendirmesi");
        Assert.Equal("fictional_appointment_not_allowed", Assert.Throws<InvalidOperationException>(() => Register(fictional, "Production")).Message);
        Assert.Equal("fictional_appointment_not_allowed", Assert.Throws<InvalidOperationException>(() => Register(fictional, "Staging")).Message);
        Assert.NotEmpty(Register(UatSwitch(fictional), "Staging"));
        Assert.NotEmpty(Register(Overlay("synthetic-appointment-letter-1"), "Production"));
        foreach (var (key, value) in new[] { ("Permissions:0", "directory.read"), ("TenantWideManage", "true"), ("SystemAdministrator", "true"),
                     ("RoleReferences:0", "00000000-0000-0000-0000-000000000001"), ("ActiveCompanyId", "00000000-0000-0000-0000-000000000001"),
                     ("VesselGrants:0:VesselId", "00000000-0000-0000-0000-000000000001") })
            Assert.ThrowsAny<InvalidOperationException>(() => Register(Overlay("synthetic-appointment-letter-1", (key, value)), "Staging"));
        Assert.Equal("appointment_overlay_not_human",
            Assert.Throws<InvalidOperationException>(() => Register(Overlay("synthetic-appointment-letter-1", ("ActorKind", "Service")), "Staging")).Message);
    }

    private static IConfiguration UatSwitch(IConfiguration configuration, string value = "synthetic-only") => new ConfigurationBuilder().AddConfiguration(configuration)
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Uat:FictionalAppointments"] = value }).Build();

    private static IConfiguration Overlay(string source, params (string Key, string Value)[] extra)
    {
        const string id = "00000000-0000-0000-0000-0000000000a1", one = "00000000-0000-0000-0000-000000000001";
        var values = new Dictionary<string, string?> { ["Issuer"] = "urn:poseidon:local", ["Subject"] = id, ["ActorId"] = id, ["TenantId"] = one, ["ActorKind"] = "Human",
            ["DepartureAuthorities:0:Id"] = one, ["DepartureAuthorities:0:VesselId"] = one, ["DepartureAuthorities:0:RoleId"] = one,
            ["DepartureAuthorities:0:Duty"] = "Master", ["DepartureAuthorities:0:AppointmentSource"] = source,
            ["DepartureAuthorities:0:ValidFrom"] = "2026-12-01T00:00:00+00:00", ["DepartureAuthorities:0:ValidUntil"] = "2027-06-01T00:00:00+00:00" };
        foreach (var (key, value) in extra) values[key] = value;
        return new ConfigurationBuilder().AddConfiguration(Configuration())
            .AddInMemoryCollection(values.ToDictionary(x => $"Authentication:Oidc:AppointmentOverlays:0:{x.Key}", x => x.Value)).Build();
    }

    private static IConfiguration Appointed(string list, string? duty, string source)
    {
        const string id = "00000000-0000-0000-0000-000000000001", from = "2026-12-01T00:00:00+00:00", until = "2027-06-01T00:00:00+00:00";
        var row = new Dictionary<string, string?> { ["Id"] = id, ["VesselId"] = id, ["RoleId"] = id };
        foreach (var (key, value) in duty == null
            ? new[] { ("SourceReference", source), ("Actions:0", "draft"), ("From", from), ("Until", until) }
            : [("Duty", duty), ("AppointmentSource", source), ("ValidFrom", from), ("ValidUntil", until)]) row[key] = value;
        return new ConfigurationBuilder().AddConfiguration(Configuration())
            .AddInMemoryCollection(row.ToDictionary(x => $"Authentication:Oidc:Memberships:0:{list}:0:{x.Key}", x => x.Value)).Build();
    }

    private static ServiceCollection Register(IConfiguration configuration, string environment)
    {
        var services = new ServiceCollection();
        var host = new HostingEnvironment { EnvironmentName = environment };
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(host);
        services.AddLogging();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddFoundationIdentity(configuration, host);
        return services;
    }

    private static IConfiguration Configuration(string? reference = null, string? literal = null, bool configured = true) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Oidc:Authority"] = configured ? "https://synthetic.example" : null,
            ["Authentication:Oidc:Issuer"] = configured ? "https://synthetic.example" : null,
            ["Authentication:Oidc:ClientId"] = configured ? "synthetic-public-client" : null,
            ["Authentication:Oidc:ClientSecretReference"] = reference,
            ["Authentication:Oidc:ClientSecret"] = literal
        }).Build();

    // Unique per test: parallel cases cannot replace each other's process environment references.
    private sealed class SyntheticReference : IDisposable
    {
        public string Reference { get; } = "POSEIDON_TEST_OIDC_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        private readonly string? original;
        public SyntheticReference() { original = Environment.GetEnvironmentVariable(Reference); }
        public void Set(string? value) => Environment.SetEnvironmentVariable(Reference, value);
        public void Dispose() => Environment.SetEnvironmentVariable(Reference, original);
    }
}
