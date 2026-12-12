using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record TechnicalRecordFailure(string Code, string[] Missing, string CorrelationId);
internal sealed record TechnicalOutcome(int Status, string? Code, Guid ResourceId, long Revision, string[]? Missing = null, string? Field = null)
{
    internal static TechnicalOutcome Ok(Guid id, long revision) => new(200, null, id, revision);
    internal static TechnicalOutcome Fail(int status, string code, string[]? missing = null, string? field = null) => new(status, code, Guid.Empty, 0, missing, field);
}
internal sealed record TechnicalContext<T>(TrustedActor Actor, Guid Vessel, Guid? RouteId, Guid? SubId, T Command, DateTimeOffset Now, PoseidonDbContext Db, CancellationToken Ct);

// Closed vessel-scoped command transport for DEV-055 lifecycle records and DEV-103 service reports
// (NATIVE-COMMAND-1): server authorization, exact ?vesselId scope, CSRF, Idempotency-Key receipt,
// bounded strict JSON, one SERIALIZABLE transaction and attributed audit. A replay re-reads the
// committed resource under current authorization; it never repeats the business effect.
internal static class TechnicalRecordCommands
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { PropertyNameCaseInsensitive = false, MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private const int MaxBody = 262144;

    internal static TrustedActor? Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
    internal static DateTimeOffset Now(HttpContext h) => h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
    internal static Task Audit(HttpContext h, string action, string result, Guid? id = null) =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, result, resourceId: id);
    internal static async Task<IResult> Fail(HttpContext h, string action, int status, string code, Guid? id = null, string[]? missing = null, string? field = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        await Audit(h, action, code, id);
        if (field != null) return Results.Json(new { code, errors = new Dictionary<string, string[]> { [field] = [code] }, correlationId = h.TraceIdentifier }, statusCode: status);
        return missing == null ? Results.Json(new { code, correlationId = h.TraceIdentifier }, statusCode: status)
            : Results.Json(new TechnicalRecordFailure(code, missing, h.TraceIdentifier), statusCode: status);
    }

    // Exactly ?vesselId=<guid> plus explicitly allowed names; tenant/role/actor hints are rejected.
    internal static bool Query(HttpContext h, out Guid vessel, params string[] extra)
    {
        vessel = Guid.Empty;
        if (h.Request.Query.Any(q => q.Value.Count != 1 || q.Key != "vesselId" && !extra.Contains(q.Key))) return false;
        return Guid.TryParseExact(h.Request.Query["vesselId"], "D", out vessel) && vessel != Guid.Empty;
    }
    internal static IQueryable<Vessel> Vessels(PoseidonDbContext db, TrustedActor actor, Guid vessel) =>
        actor.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == vessel);

    internal static async Task<IResult> Run<T>(HttpContext h, PoseidonDbContext db, string operation, string auditAction,
        Guid? routeId, Guid? subId, Func<TrustedActor, Guid, bool> allowed, Func<T, Guid?> resourceOf,
        Func<TechnicalContext<T>, Task<TechnicalOutcome>> apply, Func<PoseidonDbContext, TrustedActor, Guid, Guid, DateTimeOffset, CancellationToken, Task<object?>> read, bool humanOnly = false) where T : class
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!Query(h, out var vessel)) return await Fail(h, auditAction, 400, "invalid_query");
        var actor = Actor(h);
        if (actor == null || !actor.HasWriteAttribution || db.TenantId != actor.TenantId || !allowed(actor, vessel)) return await Fail(h, auditAction, 403, "permission_denied", routeId);
        // Approval / verification / closure are human records: AI, automation, service and unspecified principals are denied
        // from the trusted server-provisioned membership (never a request field), before any business effect.
        if (humanOnly && !CertificateRenewalEndpoints.Human(h, actor)) return await Fail(h, auditAction, 403, "human_actor_required", routeId);
        if (!await Vessels(db, actor, vessel).AnyAsync(ct)) return await Fail(h, auditAction, 404, "resource_not_found", routeId);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, auditAction, 403, "csrf_invalid", routeId); }
        var keys = h.Request.Headers["Idempotency-Key"];
        if (keys.Count != 1 || !Guid.TryParseExact(keys[0], "D", out var parsedKey) || parsedKey == Guid.Empty) return await Fail(h, auditAction, 400, "invalid_idempotency_key", routeId);
        var key = parsedKey.ToString("D");
        T command;
        try
        {
            if (!h.Request.HasJsonContentType() || h.Request.ContentLength > MaxBody) throw new JsonException();
            using var buffer = new MemoryStream(); var chunk = new byte[8192]; int count;
            while ((count = await h.Request.Body.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + count > MaxBody) throw new JsonException();
                buffer.Write(chunk, 0, count);
            }
            using var document = JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = 16 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
            ApplicabilityEngine.RejectDuplicateKeys(document.RootElement);
            command = document.RootElement.Deserialize<T>(Json) ?? throw new JsonException();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or FormatException or NotSupportedException)
        { return await Fail(h, auditAction, 400, "invalid_request", routeId); }
        var resource = resourceOf(command) ?? routeId ?? Guid.Empty;
        if (resource == Guid.Empty) return await Fail(h, auditAction, 400, "invalid_request");
        var fingerprint = RegisterStorage.Hash(JsonSerializer.Serialize(new { operation, vessel, routeId, subId, command }, Json));
        async Task<IResult> Fresh(Guid id)
        {
            var live = Actor(h);
            if (live == null || !allowed(live, vessel)) return await Fail(h, auditAction, 403, "permission_denied", id);
            db.ChangeTracker.Clear();
            var value = await read(db, live, vessel, id, Now(h), ct);
            if (value == null) return await Fail(h, auditAction, 503, "command_outcome_withheld", id);
            await Audit(h, auditAction, "Success", id);
            return Results.Json(value, Json);
        }
        await Audit(h, auditAction, "Attempted", resource);
        Guid? committed = null; TechnicalOutcome? failure = null;
        await using (var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct))
        {
            try
            {
                var receipt = await db.TechnicalRecordReceipts.AsNoTracking().SingleOrDefaultAsync(r => r.ActorId == actor.Id && r.Key == key, ct);
                if (receipt != null)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    if (receipt.Action != operation || receipt.Fingerprint != fingerprint || receipt.VesselId != vessel)
                        return await Fail(h, auditAction, 409, "idempotency_key_reused", resource);
                    return await Fresh(receipt.ResourceId);
                }
                var outcome = await apply(new(actor, vessel, routeId, subId, command, Now(h), db, ct));
                if (outcome.Status != 200) { failure = outcome; await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); }
                else
                {
                    db.TechnicalRecordReceipts.Add(new() { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = operation, Fingerprint = fingerprint,
                        VesselId = vessel, ResourceId = outcome.ResourceId, Revision = Math.Max(1, outcome.Revision), SavedAt = Now(h) });
                    await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); committed = outcome.ResourceId;
                }
            }
            catch (DbUpdateConcurrencyException)
            { await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); failure = TechnicalOutcome.Fail(409, "version_conflict"); }
            catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
            {
                // Only serialization/deadlock (40001/40P01) and unique races (23505) are conflicts.
                await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
                failure = PostgresFailure.IsConflict(ex) ? TechnicalOutcome.Fail(409, "version_conflict") : TechnicalOutcome.Fail(503, "service_unavailable");
            }
        }
        if (failure != null) return await Fail(h, auditAction, failure.Status, failure.Code!, resource, failure.Missing, failure.Field);
        try { return await Fresh(committed!.Value); }
        catch (Exception ex) when (ex is AuditUnavailableException || PostgresFailure.IsDatabase(ex))
        { return Results.Json(new { code = "command_outcome_withheld", correlationId = h.TraceIdentifier }, statusCode: 503); }
    }

    internal static async Task<(TrustedActor? Actor, Guid Vessel, IResult? Failure)> ReadGate(HttpContext h, PoseidonDbContext db, string action,
        Func<TrustedActor?, bool> canRead, params string[] extra)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!Query(h, out var vessel, extra)) return (null, Guid.Empty, await Fail(h, action, 400, "invalid_query"));
        var actor = Actor(h);
        if (!canRead(actor) || db.TenantId != actor!.TenantId) return (null, vessel, await Fail(h, action, 403, "permission_denied"));
        if (!await Vessels(db, actor, vessel).AnyAsync(h.RequestAborted)) return (null, vessel, await Fail(h, action, 404, "resource_not_found"));
        return (actor, vessel, null);
    }

    // OP-02: the list form of ReadGate. vesselId is optional; given, the answers are those of ReadGate in the same order (400, 403, 404),
    // an unknown and a foreign vessel being the same 404. Absent, every vessel in the reader's tenant and vessel scope is read.
    internal static async Task<(TrustedActor? Actor, OperationVesselReach? Reach, IResult? Failure)> ListGate(HttpContext h, PoseidonDbContext db, string action,
        Func<TrustedActor?, bool> canRead, params string[] extra)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!OperationVesselList.KnownKeys(h.Request.Query, extra) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter))
            return (null, null, await Fail(h, action, 400, "invalid_query"));
        var actor = Actor(h);
        if (!canRead(actor) || db.TenantId != actor!.TenantId) return (null, null, await Fail(h, action, 403, "permission_denied"));
        var reach = await OperationVesselList.Reach(db, actor, filter, h.RequestAborted);
        if (reach == null) return (null, null, await Fail(h, action, 404, "resource_not_found"));
        return (actor, reach, null);
    }

    internal static Guid[] AuthorIds(string json) => JsonSerializer.Deserialize<Guid[]>(json, Json) ?? [];
    internal static string WithAuthor(string json, Guid actor) =>
        JsonSerializer.Serialize(AuthorIds(json).Append(actor).Distinct().Order().ToArray(), Json);
}
