using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Poseidon.Api;
using Poseidon.Domain;
using Xunit;

namespace Poseidon.Api.Tests;

// UXF-05: what the profile connection test and the webhook delivery refuse before a byte leaves the server. No test opens a connection:
// every name is ".invalid" and the resolver is replaced; secret values are invented.
[Trait("Requirement", "UXF-05")]
public sealed class IntegrationProfileTransportTests
{
    private const string Address = "https://hooks.example.invalid/poseidon";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string Invented = string.Join('-', "fictional", "signing", "value");
    private static ProfileCall Call(string auth = IntegrationProfilePolicy.NoAuth, string? secret = null, byte[]? body = null, string address = Address) =>
        new(address, auth, secret, body, IntegrationProfilePolicy.ProfileTest, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
    private static IntegrationProfileTransport Transport(bool allowPrivate, params string[] resolved) => new(new IntegrationProfileSettings { AllowPrivateAddresses = allowPrivate },
        NullLogger<IntegrationProfileTransport>.Instance, (_, _) => Task.FromResult(resolved.Select(IPAddress.Parse).ToArray()));
    private static void Refused(ProfileCallResult result, string code) { Assert.False(result.Ok); Assert.Equal(code, result.ErrorCode); Assert.Null(result.StatusCode); }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.10")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("0.0.0.0")]
    public async Task A_name_that_leads_to_a_private_or_metadata_address_is_refused_also_next_to_a_public_one(string address)
    {
        Refused(await Transport(false, address).SendAsync(Call(), Ct), "ADDRESS_NOT_PUBLIC");
        Refused(await Transport(false, "8.8.8.8", address).SendAsync(Call(body: [1]), Ct), "ADDRESS_NOT_PUBLIC");
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("fe80::1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.20.1.1", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("fd00::5", true)]
    [InlineData("8.8.8.8", true)]
    public void The_operator_may_open_company_networks_but_never_the_machine_itself_or_cloud_metadata(string address, bool allowed)
    {
        Assert.Equal(allowed, ProfileAddress.Allowed(IPAddress.Parse(address), true));
        Assert.Equal(address == "8.8.8.8", ProfileAddress.Allowed(IPAddress.Parse(address), false));
        // An IPv4 address written as IPv6 is judged as itself.
        Assert.Equal(allowed, ProfileAddress.Allowed(IPAddress.Parse(address).AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? IPAddress.Parse(address).MapToIPv6() : IPAddress.Parse(address), true));
    }

    [Fact]
    public async Task Everything_that_is_not_a_plain_https_address_or_lacks_its_secret_is_refused_without_a_connection()
    {
        var never = new IntegrationProfileTransport(new IntegrationProfileSettings(), NullLogger<IntegrationProfileTransport>.Instance, (_, _) => throw new InvalidOperationException("no name may be asked"));
        foreach (var address in new[] { "http://hooks.example.invalid/x", "https://user@hooks.example.invalid/x", "https://127.0.0.1/x", "https://localhost/x", "https://hooks.example.invalid/x?y=1" })
            Refused(await never.SendAsync(Call(address: address), Ct), "NOT_CONFIGURED");
        Refused(await never.SendAsync(Call(IntegrationProfilePolicy.Bearer), Ct), "SECRET_UNAVAILABLE");
        Refused(await never.SendAsync(Call(IntegrationProfilePolicy.Bearer, "has space"), Ct), "SECRET_UNAVAILABLE");
        Refused(await never.SendAsync(Call(IntegrationProfilePolicy.Basic, "no-colon"), Ct), "SECRET_UNAVAILABLE");
        Refused(await never.SendAsync(Call(IntegrationProfilePolicy.Hmac, Invented), Ct), "SECRET_UNAVAILABLE");
        Refused(await never.SendAsync(Call("MTLS", Invented), Ct), "NOT_CONFIGURED");
        Refused(await Transport(false).SendAsync(Call(), Ct), "ADDRESS_NOT_RESOLVED");
    }

    [Theory]
    [InlineData(200, null)]
    [InlineData(204, null)]
    [InlineData(301, "REDIRECT_REFUSED")]
    [InlineData(302, "REDIRECT_REFUSED")]
    [InlineData(401, "ACCESS_REFUSED")]
    [InlineData(403, "ACCESS_REFUSED")]
    [InlineData(404, "REQUEST_REFUSED")]
    [InlineData(429, "SOURCE_UNAVAILABLE")]
    [InlineData(503, "SOURCE_UNAVAILABLE")]
    public void An_answer_becomes_one_closed_code(int status, string? code)
    {
        Assert.Equal(code, IntegrationProfileTransport.Refusal(status));
        Assert.True(code == null || IntegrationProfilePolicy.ResultCodes.Contains(code));
    }

    [Fact]
    public void The_webhook_signature_is_hmac_sha256_over_timestamp_and_body()
    {
        var body = Encoding.UTF8.GetBytes("{\"id\":\"x\"}");
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Invented), Encoding.UTF8.GetBytes("1700000000.{\"id\":\"x\"}")));
        Assert.Equal(expected, IntegrationProfileTransport.Signature(Invented, "1700000000", body));
        Assert.NotEqual(expected, IntegrationProfileTransport.Signature(Invented, "1700000001", body));
    }

    [Fact]
    public void A_profile_answer_has_no_field_for_a_secret_value_and_the_secret_reference_only_names_an_entry()
    {
        var names = typeof(IntegrationProfileDto).GetProperties().Select(p => p.Name).ToArray();
        Assert.Contains("SecretId", names); Assert.Contains("SecretAvailable", names);
        Assert.DoesNotContain(names, n => n is "Secret" or "SecretValue" or "Password" or "Token" or "ApiKey");
        Assert.DoesNotContain(typeof(IntegrationProfileCommand).GetProperties().Select(p => p.Name), n => n is "Secret" or "SecretValue" or "Password" or "Token" or "ApiKey");
        // A call never shows its secret when written out (logs, exceptions).
        Assert.DoesNotContain(Invented, Call(IntegrationProfilePolicy.Bearer, Invented).ToString());
        // The webhook envelope carries the event, never a secret.
        var envelope = Encoding.UTF8.GetString(IntegrationProfileDeliveryWorker.Envelope(Guid.Empty, IntegrationProfilePolicy.RunFinished, DateTimeOffset.UnixEpoch, new { runId = Guid.Empty }));
        using var json = JsonDocument.Parse(envelope);
        Assert.Equal(IntegrationProfilePolicy.RunFinished, json.RootElement.GetProperty("type").GetString());
        Assert.Equal("POSEIDON", json.RootElement.GetProperty("source").GetString());
    }

    [Fact]
    public void A_pasted_secret_in_the_command_is_refused_with_a_code_and_not_echoed()
    {
        var pasted = "ghp_" + new string('Z', 4) + "fictionalValue123456";
        var errors = IntegrationProfilePolicy.Validate(IntegrationProfileEndpoints.Input(new IntegrationProfileCommand("KURGUSAL", Guid.NewGuid(), IntegrationProfilePolicy.RestApi,
            IntegrationProfilePolicy.Inbound, "https://erp.example.invalid/api", IntegrationProfilePolicy.Bearer, pasted, "v1", [], "DAILY", null, "api_key=" + pasted, 1)), 1, true);
        Assert.Equal(["secret_reference_invalid"], errors["secretId"]); Assert.Equal(["secret_material_not_allowed"], errors["notes"]);
        Assert.DoesNotContain(errors.Values.SelectMany(v => v), v => v.Contains(pasted, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(5, true)]
    [InlineData(0, false)]
    [InlineData(4000, false)]
    public void The_delivery_worker_runs_only_in_a_sensible_interval(int seconds, bool on) => Assert.Equal(on, new IntegrationProfileSettings { DeliveryPollSeconds = seconds }.DeliveryOn);

    // QA PR #82 (63.02 §5): the stored secret is keyed by tenant/company/entry, not by host. A test that signs in reads it only for an
    // operator allow-list address of the profile's company; any other address gets ENDPOINT_NOT_ALLOWED and nothing is sent.
    private sealed class Recorder : IIntegrationProfileTransport
    {
        public List<ProfileCall> Calls { get; } = [];
        public Task<ProfileCallResult> SendAsync(ProfileCall call, CancellationToken ct) { Calls.Add(call); return Task.FromResult(new ProfileCallResult(true, 200, 1, null)); }
    }

    [Fact]
    public async Task A_signed_in_test_call_reads_the_secret_only_for_an_allow_listed_address_of_the_company()
    {
        Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(), other = Guid.NewGuid();
        var recorder = new Recorder();
        var services = new ServiceCollection()
            .AddSingleton(new IntegrationEndpointPolicies([new(tenant, company, "HOOKS", "https://hooks.example.invalid")]))
            .AddSingleton(new IntegrationSecrets([new(tenant, company, "fictional/webhook-signing", "v1", "POSEIDON_FICTIONAL_SIGNING")], _ => Invented))
            .AddSingleton<IIntegrationProfileTransport>(recorder).BuildServiceProvider();
        Poseidon.Persistence.IntegrationProfile Profile(string url, string auth, Guid owner) => new()
        {
            TenantId = tenant, Id = Guid.NewGuid(), CompanyId = owner, Name = "KURGUSAL", ConnectorType = IntegrationProfilePolicy.Webhook, Direction = IntegrationProfilePolicy.Outbound,
            EndpointUrl = url, AuthType = auth, SecretId = auth == IntegrationProfilePolicy.NoAuth ? null : "fictional/webhook-signing", SecretVersion = auth == IntegrationProfilePolicy.NoAuth ? null : "v1",
            EventsJson = "[]", Status = IntegrationProfilePolicy.Draft, CreatedAt = DateTimeOffset.UnixEpoch, UpdatedAt = DateTimeOffset.UnixEpoch
        };
        Refused(await IntegrationProfileEndpoints.Call(services, Profile("https://attacker.example.invalid/collect", IntegrationProfilePolicy.Hmac, company), DateTimeOffset.UnixEpoch, Ct), "ENDPOINT_NOT_ALLOWED");
        // The same address is not listed for another company of the tenant.
        Refused(await IntegrationProfileEndpoints.Call(services, Profile(Address, IntegrationProfilePolicy.Hmac, other), DateTimeOffset.UnixEpoch, Ct), "ENDPOINT_NOT_ALLOWED");
        Assert.Empty(recorder.Calls);
        Assert.True((await IntegrationProfileEndpoints.Call(services, Profile(Address, IntegrationProfilePolicy.Hmac, company), DateTimeOffset.UnixEpoch, Ct)).Ok);
        Assert.Equal(Invented, Assert.Single(recorder.Calls).Secret);
        // Without sign-in nothing secret leaves the server: the test may go to any public https address.
        Assert.True((await IntegrationProfileEndpoints.Call(services, Profile("https://elsewhere.example.invalid/ping", IntegrationProfilePolicy.NoAuth, company), DateTimeOffset.UnixEpoch, Ct)).Ok);
        Assert.Null(recorder.Calls[^1].Secret);
        Assert.True(new IntegrationEndpointPolicies([new(tenant, company, "HOOKS", "https://hooks.example.invalid")]).Lists(tenant, company, Address));
        Assert.False(new IntegrationEndpointPolicies([new(tenant, company, "HOOKS", "https://hooks.example.invalid")]).Lists(Guid.NewGuid(), company, Address));
    }
}
