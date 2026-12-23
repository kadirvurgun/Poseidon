using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-15 AIS position and map. Operator settings (section "Ais"): Provider "" (none, the default) or "HttpJson"; BaseUrl (https) of the provider or of
// the company's adapter in front of it; SecretReference: the NAME of the environment entry holding the provider token (never the token). Map: external
// tiles are OFF by default (privacy: a tile server learns which sea areas a user looks at); TileUrlTemplate/Attribution only when the operator turns
// them on. Without a provider every answer is NOT_CONFIGURED and no position is produced. AIS is shown as "AIS gözlemi" only and replaces no human
// record (noon report, deck log).
public sealed class AisMapSettings
{
    public bool TilesEnabled { get; set; }
    public string? TileUrlTemplate { get; set; }
    public string? Attribution { get; set; }
    public int MaxZoom { get; set; } = 12;
}

public sealed partial class AisSettings
{
    public const string HttpJson = "HttpJson";
    public string? Provider { get; set; }
    public string? BaseUrl { get; set; }
    public string? SecretReference { get; set; }
    public int TimeoutSeconds { get; set; } = 10;
    public AisMapSettings Map { get; set; } = new();

    public bool Configured => Provider == HttpJson;
    public void Validate()
    {
        if (!string.IsNullOrEmpty(Provider) && Provider != HttpJson) throw new InvalidOperationException("Ais:Provider must be empty or HttpJson.");
        if (Configured && (BaseUrl == null || !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query)))
            throw new InvalidOperationException("Ais:BaseUrl must be an https address without user or query.");
        // NP-15 QA: no loopback, link-local or private literal address (a misconfiguration would point the server at itself or its network).
        if (Configured && Internal(new Uri(BaseUrl!))) throw new InvalidOperationException("Ais:BaseUrl must not be a loopback, link-local or private address.");
        if (TimeoutSeconds is < 1 or > 30) throw new InvalidOperationException("Ais:TimeoutSeconds must be between 1 and 30.");
        if (Map.MaxZoom is < 1 or > 19) throw new InvalidOperationException("Ais:Map:MaxZoom must be between 1 and 19.");
        if (Map.TilesEnabled && (Map.TileUrlTemplate is not { Length: > 0 and <= 300 } t || !t.StartsWith("https://", StringComparison.Ordinal) || !t.Contains("{z}") || !t.Contains("{x}") || !t.Contains("{y}") || string.IsNullOrWhiteSpace(Map.Attribution)))
            throw new InvalidOperationException("Ais:Map:TilesEnabled needs an https TileUrlTemplate with {z}/{x}/{y} and an Attribution.");
    }
}

public sealed partial class AisSettings
{
    internal static bool Internal(Uri uri)
    {
        if (uri.IsLoopback || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)) return true;
        if (!System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip)) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6UniqueLocal || ip.Equals(System.Net.IPAddress.Any) || ip.Equals(System.Net.IPAddress.IPv6Any)) return true;
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 127 || b[0] == 0 || b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] >= 16 && b[1] <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 100 && b[1] >= 64 && b[1] <= 127);
    }
}

// NP-15 QA: page loads must not spend the paid provider quota. The same MMSI set is answered from memory for 60 s (positions are the provider's
// public broadcast data, not tenant data); at most 256 sets are kept. Only OK answers are kept, so a failure is retried on the next request.
public sealed class CachingAisProvider(IAisProvider inner, TimeProvider time) : IAisProvider
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private const int MaxEntries = 256;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTimeOffset At, AisFetchResult Result)> cache = new(StringComparer.Ordinal);
    public string? Name => inner.Name;
    public string State => inner.State;
    public async Task<AisFetchResult> FetchAsync(IReadOnlyList<string> mmsi, CancellationToken ct)
    {
        var key = string.Join(",", mmsi.Order(StringComparer.Ordinal)); var now = time.GetUtcNow();
        if (cache.TryGetValue(key, out var hit) && now - hit.At < Lifetime) return hit.Result;
        var result = await inner.FetchAsync(mmsi, ct);
        if (result.State == AisPolicy.Ok)
        {
            if (cache.Count >= MaxEntries) foreach (var old in cache.Where(e => now - e.Value.At >= Lifetime).Select(e => e.Key).ToArray()) cache.TryRemove(old, out _);
            if (cache.Count < MaxEntries) cache[key] = (now, result);
        }
        return result;
    }
}

public sealed record AisFetchResult(string State, IReadOnlyList<AisObservation> Observations)
{
    public static AisFetchResult Of(string state) => new(state, []);
}

// The provider contract: positions for a set of MMSI numbers. An implementation never invents a position; on any failure it answers a closed state.
public interface IAisProvider
{
    string? Name { get; }
    string State { get; }
    Task<AisFetchResult> FetchAsync(IReadOnlyList<string> mmsi, CancellationToken ct);
}

public sealed class NotConfiguredAisProvider : IAisProvider
{
    public string? Name => null;
    public string State => AisPolicy.NotConfigured;
    public Task<AisFetchResult> FetchAsync(IReadOnlyList<string> mmsi, CancellationToken ct) => Task.FromResult(AisFetchResult.Of(AisPolicy.NotConfigured));
}

// The POSEIDON AIS adapter contract (a provider or a company adapter implements it): GET {BaseUrl}?mmsi=a,b,c with "Authorization: Bearer <token>",
// answer { "positions": [ { "mmsi", "latitude", "longitude", "speedKnots"?, "courseDegrees"?, "headingDegrees"?, "navigationalStatus"?, "observedAt" } ] }.
// No redirect, bounded body (1 MB) and time; any other answer is UNAVAILABLE. The token is read from the operator reference for each call and never logged.
public sealed class HttpJsonAisProvider(AisSettings settings, HttpMessageHandler handler, Func<string, string?>? read = null) : IAisProvider
{
    private const int MaxBody = 1 << 20;
    private readonly Func<string, string?> read = read ?? Environment.GetEnvironmentVariable;
    public string? Name => AisSettings.HttpJson;
    public string State => Secret() == null ? AisPolicy.SecretUnavailable : AisPolicy.Configured;
    private string? Secret() { try { return OperatorSecretReferences.Resolve(settings.SecretReference, read); } catch (InvalidOperationException) { return null; } }

    private sealed record Position(string? Mmsi, double? Latitude, double? Longitude, double? SpeedKnots, double? CourseDegrees, double? HeadingDegrees, string? NavigationalStatus, DateTimeOffset? ObservedAt);
    private sealed record Answer(Position[]? Positions);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 8, NumberHandling = JsonNumberHandling.Strict };

    public async Task<AisFetchResult> FetchAsync(IReadOnlyList<string> mmsi, CancellationToken ct)
    {
        if (mmsi.Count == 0) return AisFetchResult.Of(AisPolicy.Ok);
        var secret = Secret(); if (secret == null) return AisFetchResult.Of(AisPolicy.SecretUnavailable);
        using var client = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(settings.TimeoutSeconds) };
        using var request = new HttpRequestMessage(HttpMethod.Get, settings.BaseUrl + "?mmsi=" + string.Join(",", mmsi.Where(AisPolicy.IsMmsi)));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBody) return AisFetchResult.Of(AisPolicy.Unavailable);
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream(); var chunk = new byte[16384]; int count;
            while ((count = await stream.ReadAsync(chunk, ct)) > 0) { if (buffer.Length + count > MaxBody) return AisFetchResult.Of(AisPolicy.Unavailable); buffer.Write(chunk, 0, count); }
            var answer = JsonSerializer.Deserialize<Answer>(buffer.ToArray(), Json);
            var list = (answer?.Positions ?? []).Where(p => p is { Mmsi: not null, Latitude: not null, Longitude: not null, ObservedAt: not null })
                .Select(p => new AisObservation(p.Mmsi!, p.Latitude!.Value, p.Longitude!.Value, p.SpeedKnots, p.CourseDegrees, p.HeadingDegrees, p.NavigationalStatus, p.ObservedAt!.Value)).ToArray();
            return new(AisPolicy.Ok, list);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or NotSupportedException) { return AisFetchResult.Of(AisPolicy.Unavailable); }
    }
}

public sealed record AisMapDto(bool TilesEnabled, string? TileUrlTemplate, string? Attribution, int MaxZoom);
public sealed record AisStatusDto(string SchemaVersion, string State, string? Provider, AisMapDto Map);
public sealed record AisPositionDto(Guid VesselId, string VesselCode, string VesselName, string? Mmsi, string State, double? Latitude, double? Longitude, double? SpeedKnots, double? CourseDegrees,
    double? HeadingDegrees, string? NavigationalStatus, DateTimeOffset? ObservedAt, string Source);
public sealed record AisPositionsDto(string SchemaVersion, string State, string? Provider, DateTimeOffset? RetrievedAt, AisPositionDto[] Items);

public static class AisEndpoints
{
    private const string Read = "AisRead";

    public static void MapAis(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/ais").RequireAuthorization("DirectoryRead");
        g.MapGet("/status", Status).WithName("AisStatus")
            .WithDescription("NP-15: whether an AIS provider is configured (NOT_CONFIGURED by default) and the map settings (external tiles off unless the operator turns them on).")
            .Produces<AisStatusDto>().Produces(400).Produces(401).Produces(403);
        g.MapGet("/positions", Positions).WithName("AisPositions")
            .WithDescription("NP-15: latest AIS observation per vessel the caller may see (optional vesselId). NOT_CONFIGURED without a provider; never an invented position. An AIS observation replaces no human record.")
            .Produces<AisPositionsDto>().Produces(400).Produces(401).Produces(403).Produces(404);
    }

    private static AisMapDto Map(AisSettings s) => new(s.Map.TilesEnabled, s.Map.TilesEnabled ? s.Map.TileUrlTemplate : null, s.Map.TilesEnabled ? s.Map.Attribution : null, s.Map.MaxZoom);

    private static async Task<IResult> Status(HttpContext h, AisSettings settings, IAisProvider provider)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (a?.CanRead != true) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        return await SupplyAccess.Ok(h, Read, new AisStatusDto("ais-status.v1", provider.State, provider.Name, Map(settings)));
    }

    private static async Task<IResult> Positions(HttpContext h, PoseidonDbContext db, IAisProvider provider)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Any(q => q.Key != "vesselId" || q.Value.Count != 1)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        Guid? only = null;
        if (h.Request.Query.ContainsKey("vesselId")) { if (!Guid.TryParseExact(h.Request.Query["vesselId"], "D", out var v) || v == Guid.Empty) return await RiskCommands.Fail(h, Read, 400, "invalid_query"); only = v; }
        var a = RiskCommands.Actor(h); if (a?.CanRead != true || db.TenantId != a.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        if (provider.State == AisPolicy.NotConfigured) return await SupplyAccess.Ok(h, Read, new AisPositionsDto("ais-positions.v1", AisPolicy.NotConfigured, null, null, []));
        var vessels = await a.Scope(db.Vessels.AsNoTracking()).Where(v => only == null || v.Id == only).Where(v => a.ActiveCompanyId == null || v.CompanyId == a.ActiveCompanyId)
            .OrderBy(v => v.Code).ThenBy(v => v.Id).Take(AisPolicy.MaxVessels).Select(v => new { v.Id, v.Code, v.Name, v.Mmsi }).ToArrayAsync(ct);
        if (only != null && vessels.Length == 0) return await RiskCommands.Fail(h, Read, 404, "resource_not_found");
        var numbers = vessels.Select(v => v.Mmsi).Where(AisPolicy.IsMmsi).Select(m => m!).Distinct().ToArray();
        var fetched = await provider.FetchAsync(numbers, ct);
        var now = RiskCommands.Now(h);
        var latest = fetched.State == AisPolicy.Ok ? AisPolicy.Latest(fetched.Observations.Where(o => numbers.Contains(o.Mmsi)), now) : new Dictionary<string, AisObservation>();
        var items = vessels.Select(v =>
        {
            if (!AisPolicy.IsMmsi(v.Mmsi)) return new AisPositionDto(v.Id, v.Code, v.Name, v.Mmsi, AisPolicy.NoMmsi, null, null, null, null, null, null, null, AisPolicy.Source);
            if (!latest.TryGetValue(v.Mmsi!, out var o)) return new AisPositionDto(v.Id, v.Code, v.Name, v.Mmsi, AisPolicy.NoObservation, null, null, null, null, null, null, null, AisPolicy.Source);
            return new AisPositionDto(v.Id, v.Code, v.Name, v.Mmsi, AisPolicy.Observed, o.Latitude, o.Longitude, o.SpeedKnots, o.CourseDegrees, o.HeadingDegrees, o.NavigationalStatus, o.ObservedAt, AisPolicy.Source);
        }).ToArray();
        return await SupplyAccess.Ok(h, Read, new AisPositionsDto("ais-positions.v1", fetched.State, provider.Name, fetched.State == AisPolicy.Ok ? now : null, items));
    }
}
