using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-08 / NP-15 without a database: the AIS adapter (fake handler, invented MMSI numbers and a FICTIONAL token), settings validation and the
// audit before/after projection of an API key issue and revocation (projection-only EF tracking, no connection opens).
[Trait("Requirement", "NP-15")]
public sealed class AisProviderTests
{
    private const string Fictional = "FICTIONAL-AIS-TOKEN";
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Seen { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Seen.Add(request); return Task.FromResult(answer(request)); }
    }
    private static AisSettings Settings() => new() { Provider = AisSettings.HttpJson, BaseUrl = "https://ais.fictional-provider.invalid/v1/positions", SecretReference = "POSEIDON_AIS_TOKEN" };
    private static HttpResponseMessage Json(string body, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task Without_a_provider_the_state_is_not_configured_and_no_position_is_invented()
    {
        var provider = new NotConfiguredAisProvider();
        var result = await provider.FetchAsync(["271000001"], TestContext.Current.CancellationToken);
        Assert.Equal((AisPolicy.NotConfigured, 0), (result.State, result.Observations.Count));
        Assert.Equal(AisPolicy.NotConfigured, provider.State);
    }

    [Fact]
    public async Task The_adapter_sends_the_token_from_the_operator_reference_and_reads_positions()
    {
        var handler = new Handler(_ => Json("""{"positions":[{"mmsi":"271000001","latitude":41.01,"longitude":28.97,"speedKnots":8.2,"courseDegrees":90,"observedAt":"2026-12-23T08:55:00Z"},{"mmsi":"271000002","latitude":null,"longitude":29,"observedAt":"2026-12-23T08:55:00Z"}]}"""));
        var provider = new HttpJsonAisProvider(Settings(), handler, name => name == "POSEIDON_AIS_TOKEN" ? Fictional : null);
        Assert.Equal(AisPolicy.Configured, provider.State);
        var result = await provider.FetchAsync(["271000001", "271000002", "bad"], TestContext.Current.CancellationToken);
        Assert.Equal(AisPolicy.Ok, result.State);
        var only = Assert.Single(result.Observations);
        Assert.Equal(("271000001", 41.01, 28.97), (only.Mmsi, only.Latitude, only.Longitude));
        var request = Assert.Single(handler.Seen);
        Assert.Equal(("Bearer", Fictional), (request.Headers.Authorization!.Scheme, request.Headers.Authorization.Parameter));
        Assert.Equal("?mmsi=271000001,271000002", request.RequestUri!.Query);
    }

    [Fact]
    public async Task A_missing_secret_an_error_answer_or_a_bad_body_never_becomes_positions()
    {
        var ct = TestContext.Current.CancellationToken;
        var noSecret = new HttpJsonAisProvider(Settings(), new Handler(_ => Json("{}")), _ => null);
        Assert.Equal(AisPolicy.SecretUnavailable, noSecret.State);
        Assert.Equal(AisPolicy.SecretUnavailable, (await noSecret.FetchAsync(["271000001"], ct)).State);
        foreach (var answer in new[] { Json("{}", HttpStatusCode.BadGateway), Json("not json"), Json("""{"positions":[{"mmsi":"271000001","latitude":"41"}]}"""), Json(new string(' ', (1 << 20) + 10)) })
        {
            var result = await new HttpJsonAisProvider(Settings(), new Handler(_ => answer), _ => Fictional).FetchAsync(["271000001"], ct);
            Assert.Equal((AisPolicy.Unavailable, 0), (result.State, result.Observations.Count));
        }
        Assert.Equal(AisPolicy.Ok, (await new HttpJsonAisProvider(Settings(), new Handler(_ => throw new InvalidOperationException("not called")), _ => Fictional).FetchAsync([], ct)).State);
    }

    [Theory]
    [InlineData("https://localhost/ais")]
    [InlineData("https://127.0.0.1/ais")]
    [InlineData("https://10.1.2.3/ais")]
    [InlineData("https://192.168.0.10/ais")]
    [InlineData("https://169.254.169.254/latest")]
    [InlineData("https://[::1]/ais")]
    [InlineData("https://[fd00::1]/ais")]
    public void The_provider_address_may_not_point_inside(string address) =>
        Assert.Throws<InvalidOperationException>(() => new AisSettings { Provider = AisSettings.HttpJson, BaseUrl = address, SecretReference = "POSEIDON_AIS_TOKEN" }.Validate());

    private sealed class Clock(DateTimeOffset now) : TimeProvider { public DateTimeOffset Now { get; set; } = now; public override DateTimeOffset GetUtcNow() => Now; }
    private sealed class Counting(string state) : IAisProvider
    {
        public int Calls { get; private set; }
        public string? Name => AisSettings.HttpJson; public string State => AisPolicy.Configured;
        public Task<AisFetchResult> FetchAsync(IReadOnlyList<string> mmsi, CancellationToken ct) { Calls++; return Task.FromResult(new AisFetchResult(state, [])); }
    }

    [Fact]
    public async Task The_same_vessels_are_answered_from_memory_for_a_minute_and_failures_are_not_kept()
    {
        var ct = TestContext.Current.CancellationToken; var clock = new Clock(T0); var inner = new Counting(AisPolicy.Ok); var cached = new CachingAisProvider(inner, clock);
        await cached.FetchAsync(["271000002", "271000001"], ct); await cached.FetchAsync(["271000001", "271000002"], ct);
        Assert.Equal(1, inner.Calls);
        clock.Now = T0.Add(CachingAisProvider.Lifetime); await cached.FetchAsync(["271000001", "271000002"], ct);
        Assert.Equal(2, inner.Calls);
        var failing = new Counting(AisPolicy.Unavailable); var cachedFailing = new CachingAisProvider(failing, clock);
        await cachedFailing.FetchAsync(["271000001"], ct); await cachedFailing.FetchAsync(["271000001"], ct);
        Assert.Equal(2, failing.Calls);
    }

    [Fact]
    public void Settings_refuse_plain_http_unknown_providers_and_tiles_without_attribution_and_tiles_are_off_by_default()
    {
        Assert.False(new AisSettings().Map.TilesEnabled);
        new AisSettings().Validate(); Settings().Validate();
        Assert.Throws<InvalidOperationException>(() => new AisSettings { Provider = "MarineFake" }.Validate());
        Assert.Throws<InvalidOperationException>(() => new AisSettings { Provider = AisSettings.HttpJson, BaseUrl = "http://ais.fictional-provider.invalid" }.Validate());
        Assert.Throws<InvalidOperationException>(() => new AisSettings { Map = new() { TilesEnabled = true, TileUrlTemplate = "https://tiles.fictional.invalid/{z}/{x}/{y}.png" } }.Validate());
        new AisSettings { Map = new() { TilesEnabled = true, TileUrlTemplate = "https://tiles.fictional.invalid/{z}/{x}/{y}.png", Attribution = "FICTIONAL tiles" } }.Validate();
    }
}

[Trait("Requirement", "NP-08")]
public sealed class PublicApiKeyAuditBeforeAfterTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly DateTimeOffset T0 = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);
    private static PoseidonDbContext Db()
    {
        var options = new DbContextOptionsBuilder<PoseidonDbContext>(); options.UseNpgsql(_ => { });
        return new PoseidonDbContext(options.Options, Tenant, new("synthetic-projection", "System", "synthetic-projection"));
    }
    private static (AuditEvent Row, Dictionary<string, JsonElement> Fields) Row(EntityEntry entry, string command)
    {
        var type = typeof(PoseidonDbContext).Assembly.GetType("Poseidon.Persistence.AuditMetadata", throwOnError: true)!;
        var projection = type.GetMethod("From", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [entry, null, new AuditCommandContext(command, "PREPARATION_COMMAND"), true])!;
        T? Get<T>(string name) => (T?)type.GetProperty(name)!.GetValue(projection);
        var row = new AuditEvent
        {
            Id = Guid.NewGuid(), TenantId = Tenant, ActorId = "synthetic", ActorType = "User", Action = entry.State.ToString(), EntityType = entry.Metadata.ClrType.Name, EntityId = "synthetic",
            CorrelationId = "synthetic-api-key-correlation", ResourceId = Get<Guid?>("ResourceId"), VesselId = Get<Guid?>("VesselId"),
            BeforeVersion = entry.State == EntityState.Modified ? (uint?)entry.Property("Version").OriginalValue : null,
            BeforeRevision = Get<long?>("BeforeRevision"), AfterRevision = Get<long?>("AfterRevision"), ChangeSummary = Get<string>("Summary")
        };
        using var summary = JsonDocument.Parse(row.ChangeSummary!);
        return (row, summary.RootElement.EnumerateArray().ToDictionary(x => x.GetProperty("field").GetString()!, x => x.Clone(), StringComparer.Ordinal));
    }
    private static PublicApiKey Key(long revision = 1) => new()
    {
        TenantId = Tenant, Id = Guid.NewGuid(), Name = "FICTIONAL ERP reader", SecretHash = new string('a', 64), Hint = "AbCdEf", ScopesJson = "[\"vessels.read\"]",
        ExpiresAt = T0.AddDays(30), CreatedBy = Guid.NewGuid(), CreatedAt = T0, Revision = revision
    };

    [Fact]
    public void Issue_and_revoke_prove_before_and_after_and_the_secret_hash_never_reaches_the_audit_text()
    {
        using var db = Db();
        var issued = db.Entry(Key()); issued.State = EntityState.Added;
        var (row, fields) = Row(issued, "ApiKeyIssue");
        Assert.Equal(((long?)null, (long?)1L), (row.BeforeRevision, row.AfterRevision));
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields));
        Assert.DoesNotContain(new string('a', 64), row.ChangeSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("AbCdEf", row.ChangeSummary, StringComparison.Ordinal);

        var stored = Key(); stored.Version = 9; var entry = db.Attach(stored);
        stored.RevokedAt = T0.AddDays(1); stored.RevokedBy = Guid.NewGuid(); stored.RevokeReason = "FICTIONAL reason"; stored.Revision = 2; entry.DetectChanges();
        (row, fields) = Row(entry, "ApiKeyRevoke");
        Assert.Equal((1L, 2L), (row.BeforeRevision, row.AfterRevision));
        Assert.True(CriticalWriteCoverageCapture.BeforeAfter(row, new HashSet<(string, Guid, Guid?)>(), fields));
        Assert.DoesNotContain(new string('a', 64), row.ChangeSummary, StringComparison.Ordinal);
    }
}
