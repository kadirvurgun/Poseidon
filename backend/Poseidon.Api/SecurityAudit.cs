using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed class SecurityAudit(IConfiguration configuration, ActorResolver actors, ILogger<SecurityAudit> logger, IHostEnvironment environment)
{
    // attributedTenant/attributedActor (USER-ADMIN-02): server-derived attribution for a caller who has no trusted actor yet
    // (an invitation accepted by its identity holder). Used only when the principal resolves to no actor; never request input.
    public async Task WriteAsync(HttpContext http, string action, string result, ClaimsPrincipal? principal = null, Guid? resourceId = null,
        Guid? attributedTenant = null, string? attributedActor = null, string? identityReference = null, Guid? unverifiedTenant = null)
    {
        var connection = OperatorSecretReferences.Database(configuration, environment);
        if (string.IsNullOrWhiteSpace(connection)) { AuditTelemetry.Record(false, TimeSpan.Zero); throw new AuditUnavailableException(); }
        var actor = actors.Resolve(principal ?? http.User);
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
            http.Items["diag"] = (http.Items["diag"] as string) + $" audit:{action}:{System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}ms@{System.Diagnostics.Stopwatch.GetElapsedTime((long)(http.Items["diagStart"] ?? 0L)).TotalMilliseconds:F0}";
        }
        catch (Exception e) { throw new AuditUnavailableException("DIAG audit " + AuditUnavailableException.Chain(e) + " elapsedMs=" + System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds.ToString("F0")); }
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

public sealed class AuditUnavailableException : Exception
{
    public AuditUnavailableException() { }
    public AuditUnavailableException(string diag) : base(diag) { }
    // DIAG ONLY (diag/foundation-race-20261206, never merged): exception type chain and SQL state, no provider messages.
    public static string Chain(Exception? e)
    {
        var parts = new List<string>();
        for (; e != null; e = e.InnerException)
            parts.Add(e.GetType().Name + (e is Npgsql.PostgresException p ? "(" + p.SqlState + ")" : "") + (e is AuditUnavailableException && e.Message.StartsWith("DIAG", StringComparison.Ordinal) ? "[" + e.Message + "]" : ""));
        return string.Join(" <- ", parts);
    }
}
