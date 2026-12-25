using System.Net;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// SEC-H02-01 (SSRF): an OIDC authority and an LDAP host are typed by a tenant identity administrator. The identity back-channel connects only to
// addresses that pass the address rule after its own name lookup. No test opens a connection: names end in ".invalid", the resolver is replaced,
// and every refused case fails before a socket is created.
[Trait("Requirement", "SEC-H02-01")]
public sealed class ExternalIdentityBackchannelAddressTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Authority = "https://idp.example.invalid";

    private static (ExternalOidcClient Client, List<string> Asked) Oidc(bool allowPrivate, params string[] resolved)
    {
        var asked = new List<string>();
        var handler = ExternalIdentityAddress.Handler(new ExternalIdentitySettings { TimeoutSeconds = 5, AllowPrivateAddresses = allowPrivate },
            (host, _) => { lock (asked) asked.Add(host); return Task.FromResult(resolved.Select(IPAddress.Parse).ToArray()); });
        return (new ExternalOidcClient(new ExternalIdentityBackchannel(handler, TimeSpan.FromSeconds(5)), TimeProvider.System), asked);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.10")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("0.0.0.0")]
    [InlineData("::ffff:127.0.0.1")]
    public async Task Discovery_of_an_authority_that_resolves_to_a_private_loopback_or_metadata_address_is_refused(string address)
    {
        var (client, asked) = Oidc(false, address);
        Assert.Equal("discovery_failed", await client.TestAsync(LocalIdentityPolicy.ProviderOidc, Authority, Ct));
        Assert.Contains("idp.example.invalid", asked);
        // A public address next to a refused one does not open the name either.
        var (mixed, _) = Oidc(false, "8.8.8.8", address);
        Assert.Null(await mixed.DiscoverAsync(Authority + "/mixed", Ct));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("fe80::1")]
    [InlineData("224.0.0.1")]
    public async Task The_machine_itself_and_cloud_metadata_stay_refused_even_when_company_networks_are_allowed(string address)
    {
        var (client, _) = Oidc(true, address);
        Assert.Null(await client.DiscoverAsync(Authority, Ct));
    }

    [Fact]
    public async Task A_name_that_does_not_resolve_is_refused()
    {
        var (client, _) = Oidc(false);
        Assert.Null(await client.DiscoverAsync(Authority, Ct));
    }

    [Theory]
    [InlineData("8.8.8.8", false, true)]
    [InlineData("2001:4860:4860::8888", false, true)]
    [InlineData("10.0.0.5", false, false)]
    [InlineData("10.0.0.5", true, true)]
    [InlineData("172.20.1.1", true, true)]
    [InlineData("fd00::5", true, true)]
    [InlineData("127.0.0.1", true, false)]
    [InlineData("169.254.169.254", true, false)]
    [InlineData("::1", true, false)]
    public void The_address_rule_opens_company_networks_only_by_operator_choice(string address, bool allowPrivate, bool allowed)
    {
        Assert.Equal(allowed, ExternalIdentityAddress.AllAllowed([IPAddress.Parse(address)], allowPrivate));
        Assert.False(ExternalIdentityAddress.AllAllowed([], allowPrivate));
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.169.254", true)]
    [InlineData("10.1.2.3", false)]
    [InlineData("::1", true)]
    public async Task An_ldap_host_on_a_refused_address_is_never_contacted(string address, bool allowPrivate)
    {
        var asked = new List<string>();
        var directory = new LdapDirectory(new ExternalIdentitySettings { TimeoutSeconds = 2, AllowPrivateAddresses = allowPrivate }, host => { asked.Add(host); return [IPAddress.Parse(address)]; });
        Assert.False(directory.HostAllowed("ldap.example.invalid"));
        var settings = new LdapProviderSettings("ldap.example.invalid", 636, true, "dc=example,dc=invalid", null, null, null, null);
        Assert.Equal("connect_failed", await directory.TestAsync(settings, Ct));
        Assert.Equal(LdapOutcome.Unavailable, (await directory.AuthenticateAsync(settings, "fictional.user", string.Join('-', "invented", "value"), Ct)).Outcome);
        Assert.All(asked, h => Assert.Equal("ldap.example.invalid", h));
    }

    [Fact]
    public void An_ldap_host_on_a_company_network_is_allowed_only_when_the_operator_allows_it()
    {
        Assert.True(new LdapDirectory(new ExternalIdentitySettings { AllowPrivateAddresses = true }, _ => [IPAddress.Parse("10.1.2.3")]).HostAllowed("ldap.example.invalid"));
        Assert.False(new LdapDirectory(new ExternalIdentitySettings(), _ => [IPAddress.Parse("10.1.2.3")]).HostAllowed("ldap.example.invalid"));
        Assert.True(new LdapDirectory(new ExternalIdentitySettings(), _ => [IPAddress.Parse("8.8.8.8")]).HostAllowed("ldap.example.invalid"));
        Assert.False(new LdapDirectory(new ExternalIdentitySettings(), _ => throw new System.Net.Sockets.SocketException()).HostAllowed("ldap.example.invalid"));
    }
}
