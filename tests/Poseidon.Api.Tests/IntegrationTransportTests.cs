using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// 63.02 §5 and §9: what the server refuses before a byte leaves it. No test opens a connection; names are .invalid and values are invented.
[Trait("Requirement", "OPEN-AUTOMATION")]
public sealed class IntegrationTransportTests
{
    private const string Address = "https://erp.example.invalid/v1", TokenAddress = "https://login.example.invalid/token";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string Invented = string.Join(':', "fictional-client", "fictional-value");
    private static IntegrationRequest Ask(string auth = "OAUTH2_CLIENT", string? secret = null, byte[]? body = null, string address = Address, string? token = TokenAddress) => new(address, token, auth, () => secret, body, Guid.NewGuid(), Guid.NewGuid());
    private static IntegrationTransport Transport(params string[] resolved) => new(false, NullLogger<IntegrationTransport>.Instance, (_, _) => Task.FromResult(resolved.Select(IPAddress.Parse).ToArray()));
    private static void Is(IntegrationAnswer answer, string kind, string? code) { Assert.Equal((kind, code), (answer.Kind, answer.Code)); Assert.Empty(answer.Body); }
    private static IConfiguration Config(params (string Key, string? Value)[] entries) => new ConfigurationBuilder().AddInMemoryCollection(entries.Select(e => new KeyValuePair<string, string?>(e.Key, e.Value))).Build();

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("10.0.0.5")]
    [InlineData("::1")]
    public async Task A_name_that_leads_to_a_private_address_is_refused_also_next_to_a_public_one(string address)
    {
        Is(await Transport(address).SendAsync(Ask(secret: Invented), Ct), "PERMANENT", "ADDRESS_NOT_PUBLIC");
        Is(await Transport("8.8.8.8", address).SendAsync(Ask(secret: Invented), Ct), "PERMANENT", "ADDRESS_NOT_PUBLIC");
        // The same for an export: nothing was sent, so the result is known.
        Is(await Transport(address).SendAsync(Ask(secret: Invented, body: [1]), Ct), "PERMANENT", "ADDRESS_NOT_PUBLIC");
    }

    [Fact]
    public async Task An_unknown_name_is_tried_again_and_everything_unprepared_is_refused_at_once()
    {
        Is(await Transport().SendAsync(Ask(secret: Invented), Ct), "TRANSIENT", "ADDRESS_NOT_RESOLVED");
        Is(await Transport("8.8.8.8").SendAsync(Ask(), Ct), "PERMANENT", "SECRET_UNAVAILABLE"); Is(await Transport("8.8.8.8").SendAsync(Ask(secret: "fictional-without-colon"), Ct), "PERMANENT", "SECRET_UNAVAILABLE");
        Is(await Transport("8.8.8.8").SendAsync(Ask(secret: Invented, token: null), Ct), "PERMANENT", "SECRET_UNAVAILABLE"); Is(await Transport("8.8.8.8").SendAsync(Ask("MTLS", "not a certificate"), Ct), "PERMANENT", "SECRET_UNAVAILABLE");
        Is(await Transport("8.8.8.8").SendAsync(Ask("NONE", Invented), Ct), "PERMANENT", "NOT_CONFIGURED");
        foreach (var address in new[] { "http://erp.example.invalid/v1", "https://user@erp.example.invalid", "https://127.0.0.1/v1", "https://localhost/v1", "https://erp.example.invalid/v1?next=1" }) Is(await Transport("8.8.8.8").SendAsync(Ask(secret: Invented, address: address), Ct), "PERMANENT", "NOT_CONFIGURED");
        Is(await Transport("8.8.8.8").SendAsync(Ask(secret: Invented, token: "http://login.example.invalid"), Ct), "PERMANENT", "NOT_CONFIGURED");
    }

    [Theory]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(500)]
    [InlineData(408)]
    public async Task An_answer_that_says_nothing_about_the_arrival_is_an_unknown_result_for_an_export_and_a_new_attempt_for_a_source(int status)
    {
        var export = IntegrationTransport.Refusal(status, true)!; Is(export, "UNKNOWN", "RESULT_UNKNOWN"); Assert.Equal(status, export.Status); Is(IntegrationTransport.Refusal(status, false)!, "TRANSIENT", "SOURCE_UNAVAILABLE");
        Is(IntegrationTransport.Refusal(422, true)!, "PERMANENT", "REQUEST_REFUSED"); Is(IntegrationTransport.Refusal(403, true)!, "PERMANENT", "ACCESS_REFUSED"); Assert.Null(IntegrationTransport.Refusal(202, true));
        var partner = new IntegrationTransport(true, NullLogger<IntegrationTransport>.Instance, (_, _) => throw new InvalidOperationException("no name may be asked")); Is(await partner.SendAsync(Ask(address: IntegrationTestPartner.DownAddress, body: [1]), Ct), "UNKNOWN", "RESULT_UNKNOWN");
    }

    [Fact]
    public void Runs_of_paused_connections_do_not_hold_up_the_others_and_an_expired_request_is_always_reached()
    {
        var now = DateTimeOffset.UnixEpoch.AddDays(1); var tenant = Guid.NewGuid(); Poseidon.Persistence.IntegrationActivation Use(string state) => new() { TenantId = tenant, Id = Guid.NewGuid(), State = state };
        var active = Use(IntegrationRuntime.Active); var paused = Use(IntegrationRuntime.Paused);
        Poseidon.Persistence.IntegrationRun Run(Poseidon.Persistence.IntegrationActivation a, string state, DateTimeOffset? next = null, DateTimeOffset? lease = null) => new() { TenantId = tenant, Id = Guid.NewGuid(), ActivationId = a.Id, State = state, NextAttemptAt = next, LeaseUntil = lease };
        var waiting = Run(active, IntegrationRuntime.Queued, now); var lost = Run(paused, IntegrationRuntime.Running, lease: now.AddMinutes(-1));
        Poseidon.Persistence.IntegrationRun[] runs = [.. Enumerable.Range(0, 20).Select(_ => Run(paused, IntegrationRuntime.RetryWait, now.AddHours(-1))), Run(active, IntegrationRuntime.Queued, now.AddMinutes(1)), Run(active, IntegrationRuntime.Running, lease: now.AddMinutes(1)), waiting, lost];
        Assert.Same(waiting, Assert.Single(IntegrationRunWorker.Due(runs.AsQueryable(), new[] { active, paused }.AsQueryable(), now))); Assert.Same(lost, Assert.Single(IntegrationRunWorker.Lost(runs.AsQueryable(), now)));
    }

    [Fact]
    public async Task The_fictional_partner_answers_only_when_the_operator_switched_it_on()
    {
        var off = Transport("8.8.8.8"); Is(await off.SendAsync(Ask(address: IntegrationTestPartner.Address), Ct), "PERMANENT", "NOT_CONFIGURED");
        var on = new IntegrationTransport(true, NullLogger<IntegrationTransport>.Instance, (_, _) => throw new InvalidOperationException("no name may be asked"));
        var request = Ask(address: IntegrationTestPartner.Address); var answer = await on.SendAsync(request, Ct); Assert.Equal("OK", answer.Kind); var text = Encoding.UTF8.GetString(answer.Body); Assert.Contains("FICTIONAL", text); Assert.DoesNotContain(request.Vessel.ToString(), text);
        Is(await on.SendAsync(Ask(address: IntegrationTestPartner.DownAddress), Ct), "TRANSIENT", "SOURCE_UNAVAILABLE"); Is(await on.SendAsync(Ask(address: IntegrationTestPartner.Address, body: [1]), Ct), "OK", null);
        // The samples of the seed command name the same partner.
        Assert.Equal((IntegrationTestPartner.Code, IntegrationTestPartner.Address, IntegrationTestPartner.Secret), (IntegrationFixtures.PartnerCode, IntegrationFixtures.PartnerAddress, new SecretReference(IntegrationFixtures.PartnerSecret, IntegrationFixtures.PartnerSecretVersion)));
    }

    [Fact]
    public void The_fictional_partner_stops_a_production_start_and_is_off_by_default()
    {
        static HostingEnvironment In(string name) => new() { EnvironmentName = name }; var on = Config(("Integration:TestPartner:Enabled", "true"));
        Assert.Equal("integration_test_partner_not_allowed", Assert.Throws<InvalidOperationException>(() => IntegrationTestPartner.Enabled(on, In(Environments.Production))).Message);
        Assert.True(IntegrationTestPartner.Enabled(on, In(Environments.Staging))); Assert.False(IntegrationTestPartner.Enabled(Config(), In(Environments.Staging)));
        Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(); Assert.Equal([IntegrationTestPartner.Code, IntegrationTestPartner.DownCode], new IntegrationEndpointPolicies([], true).For(tenant, company).Select(e => e.Code)); Assert.Empty(new IntegrationEndpointPolicies([]).For(tenant, company));
    }

    [Fact]
    public void A_secret_is_found_only_by_its_company_name_and_version_and_never_shown()
    {
        Guid tenant = Guid.NewGuid(), company = Guid.NewGuid(); (string, string?)[] entry = [("Integration:Secrets:0:TenantId", tenant.ToString()), ("Integration:Secrets:0:CompanyId", company.ToString()), ("Integration:Secrets:0:SecretId", "vault/erp"), ("Integration:Secrets:0:VersionRef", "1"), ("Integration:Secrets:0:Reference", "FICTIONAL_ERP")];
        var loaded = IntegrationSecrets.Load(Config(entry)); SecretReference known = new("vault/erp", "1"); Assert.False(loaded.Available(tenant, company, known));
        var store = new IntegrationSecrets([new(tenant, company, "vault/erp", "1", "FICTIONAL_ERP")], name => name == "FICTIONAL_ERP" ? Invented : null);
        Assert.Equal(Invented, store.Value(tenant, company, known)); Assert.Null(store.Value(tenant, Guid.NewGuid(), known)); Assert.Null(store.Value(Guid.NewGuid(), company, known)); Assert.Null(store.Value(tenant, company, known with { VersionRef = "2" })); Assert.Null(store.Value(tenant, company, null));
        Assert.False(new IntegrationSecrets([new(tenant, company, "vault/erp", "1", "FICTIONAL_ERP")], _ => throw new InvalidOperationException(Invented)).Available(tenant, company, known));
        Assert.DoesNotContain("FICTIONAL_ERP", new IntegrationSecrets.Entry(tenant, company, "vault/erp", "1", "FICTIONAL_ERP").ToString()); Assert.DoesNotContain(Invented, Ask(secret: Invented).ToString());
        Assert.Equal("integration_secret_entry_invalid", Assert.Throws<InvalidOperationException>(() => IntegrationSecrets.Load(Config([.. entry[..4], ("Integration:Secrets:0:Reference", "not a name")]))).Message);
        Assert.Equal("integration_secret_entry_duplicate", Assert.Throws<InvalidOperationException>(() => IntegrationSecrets.Load(Config([.. entry, .. entry.Select(e => (e.Item1.Replace(":0:", ":1:"), e.Item2))]))).Message);
    }

    [Theory]
    [InlineData(15, true)]
    [InlineData(5, true)]
    [InlineData(4, false)]
    [InlineData(0, false)]
    [InlineData(3601, false)]
    public void The_worker_runs_only_in_a_sensible_interval(int seconds, bool on) => Assert.Equal(on, new IntegrationRuntimeSettings { PollSeconds = seconds }.WorkerOn);

    // Everybody who can receive the sample must get rows that the equipment template accepts.
    [Fact]
    public void The_sample_file_fits_the_mapping_of_the_samples_and_belongs_to_one_vessel()
    {
        MappingEntry Copy(string target, string path) => new(target, [path], null, null, [new("TRIM", null, null, null)], null, "REJECT_ROW", null);
        MappingContent mapping = new("equipment", [new("/id", "STRING", true), new("/number", "STRING", false), new("/title", "STRING", false), new("/kind", "STRING", false), new("/maker", "STRING", false)],
            [Copy("record_key", "/id"), Copy("code", "/number"), Copy("name", "/title"), Copy("level", "/kind"), Copy("maker", "/maker")], ["/id"]);
        var target = ImportTemplates.Definition("equipment")!; Assert.Null(IntegrationPolicy.CheckMapping(mapping, target)); Assert.Empty(IntegrationPolicy.MappingMissing(mapping, target));
        StagedResult Of(Guid vessel) { var (records, failure) = IntegrationRuntime.ReadJson(IntegrationTestPartner.Sample(vessel), mapping); Assert.Null(failure); return IntegrationRuntime.Map(mapping, target, records!); }
        Guid one = Guid.NewGuid(), two = Guid.NewGuid(); var first = Of(one); Assert.Null(first.Failure); Assert.Equal(3, first.Table.Rows.Length); Assert.All(first.Rows, r => Assert.Equal("MAPPED", r.Outcome));
        Assert.Equal(first.Table.Rows.Select(r => r[0]), Of(one).Table.Rows.Select(r => r[0])); Assert.Empty(first.Table.Rows.Select(r => r[0]).Intersect(Of(two).Table.Rows.Select(r => r[0])));
    }
}
