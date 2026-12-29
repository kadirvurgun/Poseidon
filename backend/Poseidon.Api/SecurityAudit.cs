using System.Diagnostics.Metrics;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

// SEC-HARDENING-20261225 (old AUTH-M01): an anonymous caller must not be able to turn every 401/403/CSRF refusal into a database
// insert and connection. Events of a caller WITHOUT any trusted or server-derived attribution pass AnonymousAuditThrottle
// first; past its budget one marker row (AccessDenied / request_limit) records that throttling started for that client network
// and further rows of the window are counted in metrics only. Attributed events (an actor, or a tenant/actor derived by the
// server from a credential, token or invitation row) are never throttled.
public sealed class SecurityAudit(IConfiguration configuration, ActorResolver actors, ILogger<SecurityAudit> logger, IHostEnvironment environment,
    AnonymousAuditThrottle? throttle = null)
{
    // attributedTenant/attributedActor (USER-ADMIN-02): server-derived attribution for a caller who has no trusted actor yet
    // (an invitation accepted by its identity holder). Used only when the principal resolves to no actor; never request input.
    public async Task WriteAsync(HttpContext http, string action, string result, ClaimsPrincipal? principal = null, Guid? resourceId = null,
        Guid? attributedTenant = null, string? attributedActor = null, string? identityReference = null, Guid? unverifiedTenant = null)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        if (string.IsNullOrWhiteSpace(connection)) { AuditTelemetry.Record(false, TimeSpan.Zero); throw new AuditUnavailableException(); }
        var actor = actors.Resolve(principal ?? http.User);
        if (actor == null && attributedTenant == null && attributedActor == null && throttle != null)
        {
            switch (throttle.Decide(LoginRateLimiter.Network(http.Connection.RemoteIpAddress)))
            {
                case AnonymousAuditDecision.Suppress:
                    AnonymousAuditThrottle.ObserveSuppressed();
                    return;
                case AnonymousAuditDecision.Marker:
                    // Fixed codes only: the throttled request's own action/result/resource are not recorded in the marker.
                    logger.LogWarning("Anonymous security events throttled for one client network; correlation {CorrelationId}", http.TraceIdentifier);
                    action = "AccessDenied"; result = "request_limit"; resourceId = null; identityReference = null; unverifiedTenant = null;
                    break;
            }
        }
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var persisted = false;
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var writer = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>().UseNpgsql(connection).Options);
            await writer.AppendAsync(new SecurityEvent
            {
                Id = Guid.NewGuid(), TenantId = actor?.TenantId ?? attributedTenant, ActorId = actor?.Id.ToString() ?? attributedActor,
                IdentityReference = actor == null && attributedActor == null ? identityReference : null,
                UnverifiedTenantId = actor == null && attributedTenant == null ? unverifiedTenant : null,
                ResourceId = resourceId,
                Action = action, Result = result, CorrelationId = http.TraceIdentifier, OccurredAt = PoseidonDbContext.AuditRecordingClock.GetUtcNow()
            }, deadline.Token);
            persisted = true;
        }
        catch (Exception ex)
        {
            // Value-free evidence for a 503 (CI race on FoundationApiTests:96, 06.12.2026): type chain and SQL state only.
            logger.LogWarning("Security event write failed: {ExceptionTypes}; SQL state {SqlState}; correlation {CorrelationId}",
                DatabaseFailureObservation.TypeChain(ex), DatabaseFailureObservation.Describe(ex).SqlState, http.TraceIdentifier);
            throw new AuditUnavailableException();
        }
        finally { AuditTelemetry.Record(persisted, System.Diagnostics.Stopwatch.GetElapsedTime(started), actor?.TenantId); }
    }

    public async Task TryWriteAsync(HttpContext http, string action, string result)
    {
        try { await WriteAsync(http, action, result); }
        catch (AuditUnavailableException)
        {
            // Fixed message only: never include DB errors, request URL or identity data.
            logger.LogError("Security event persistence unavailable. Correlation {CorrelationId}", http.TraceIdentifier);
        }
    }
}

public sealed class AuditUnavailableException : Exception;

public enum AnonymousAuditDecision { Write, Marker, Suppress }

// Operator configuration "SecurityAudit:Anonymous". Enabled defaults to true outside Development/Test (where many test hosts
// deliberately send hundreds of anonymous probes from one address and assert one row each) and can be set explicitly anywhere.
public sealed class AnonymousAuditSettings
{
    public bool? Enabled { get; set; }
    // Unattributed security events written per client network (IPv4 address or IPv6 /64) per minute.
    public int? PerNetworkPerMinute { get; set; }
    // Unattributed security events written per minute across all networks (bounds a distributed or rotating-address flood).
    public int? GlobalPerMinute { get; set; }

    internal int PerNetwork => Checked(PerNetworkPerMinute, AnonymousAuditThrottle.DefaultPerNetwork, 5, 100_000);
    internal int Global => Checked(GlobalPerMinute, AnonymousAuditThrottle.DefaultGlobal, 10, 1_000_000);

    private static int Checked(int? value, int fallback, int min, int max) =>
        value is null ? fallback : value >= min && value <= max ? value.Value : throw new InvalidOperationException("SecurityAudit:Anonymous setting out of range.");

    internal bool IsEnabled(IHostEnvironment environment) => Enabled ?? !(environment.IsDevelopment() || environment.IsEnvironment("Test"));
}

// In-process fixed one-minute windows (a technical abuse guard, not an approved quota). Partitions are the client network label
// (never stored or logged); the table is bounded and resets every window. Markers are capped per window as well, so the
// worst case is PerNetwork x networks bounded by Global, plus at most MaxMarkersPerWindow marker rows, per minute.
public sealed class AnonymousAuditThrottle(TimeProvider clock, int perNetwork, int global, bool enabled = true)
{
    public const int DefaultPerNetwork = 30;
    public const int DefaultGlobal = 600;
    public const int MaxMarkersPerWindow = 20;
    internal const int Capacity = 10_000;
    private const string Overflow = "overflow";
    private static readonly Meter Meter = new("Poseidon.Audit.AnonymousThrottle", "1.0.0");
    private static readonly Counter<long> Suppressed = Meter.CreateCounter<long>("poseidon.audit.security.anonymous_suppressed", "events");

    private readonly Dictionary<string, int> counts = new(StringComparer.Ordinal);
    private readonly HashSet<string> marked = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private long window = long.MinValue;
    private int total;
    private bool globalMarked;

    public static AnonymousAuditThrottle From(AnonymousAuditSettings settings, IHostEnvironment environment, TimeProvider clock) =>
        new(clock, settings.PerNetwork, settings.Global, settings.IsEnabled(environment));

    public bool Enabled => enabled;

    public AnonymousAuditDecision Decide(string network)
    {
        if (!enabled) return AnonymousAuditDecision.Write;
        var now = clock.GetUtcNow().ToUnixTimeSeconds() / 60;
        lock (gate)
        {
            if (now != window) { window = now; counts.Clear(); marked.Clear(); total = 0; globalMarked = false; }
            var key = counts.ContainsKey(network) || counts.Count < Capacity ? network : Overflow;
            var count = counts[key] = counts.GetValueOrDefault(key) + 1;
            total++;
            if (count <= perNetwork && total <= global) return AnonymousAuditDecision.Write;
            if (marked.Count >= MaxMarkersPerWindow) return AnonymousAuditDecision.Suppress;
            // One marker per network that exceeded its budget, and one when the global budget is first exceeded.
            if (count > perNetwork ? marked.Add(key) : !globalMarked && (globalMarked = marked.Add("global"))) return AnonymousAuditDecision.Marker;
            return AnonymousAuditDecision.Suppress;
        }
    }

    internal static void ObserveSuppressed()
    {
        try { Suppressed.Add(1); } catch { /* A listener failure never changes the decision. */ }
    }
}
