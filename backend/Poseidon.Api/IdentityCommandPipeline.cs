using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// DEF-GRID-20261215: the delete of an unused definition carries only the version the caller saw.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record DefinitionDeleteCommand(long? ExpectedVersion);
public sealed record DeletedRecordDto(Guid Id);

// IDENTITY-LOCAL-01 WP-D shared command pipeline for identity administration (job titles, account profiles, user groups,
// identity policy, tenancy): attempt audit -> current authority (write attribution) -> antiforgery -> Idempotency-Key ->
// bounded closed JSON -> SERIALIZABLE transaction -> receipt replay -> domain change -> audited SaveChanges -> receipt ->
// fresh rights fence -> commit. Problem bodies carry closed codes only; request values never reach audit summaries or logs.
internal static class IdentityCommands
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { MaxDepth = 6, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    internal sealed record Ctx(HttpContext Http, TrustedActor Actor, PoseidonDbContext Db, DateTimeOffset Now, CancellationToken Ct);

    // ResourceId null => refusal (Status/Code/Errors); otherwise the committed resource.
    internal sealed record Outcome(Guid? ResourceId, int Status = 200, string? Code = null, Dictionary<string, string[]>? Errors = null)
    {
        public static Outcome Done(Guid id) => new(id);
        public static Outcome Refuse(int status, string code, Dictionary<string, string[]>? errors = null) => new(null, status, code, errors);
        public static Outcome Invalid(Dictionary<string, string[]> errors) => new(null, 400, "validation_failed", errors);
    }

    // What a delete answers (and replays): the row itself is gone.
    internal static Task<object?> Deleted(Ctx ctx, Guid id) => Task.FromResult<object?>(new DeletedRecordDto(id));

    internal static TrustedActor? Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);

    internal static IResult Problem(HttpContext h, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
            { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = h.TraceIdentifier });

    internal static async Task<IResult> Fail(HttpContext h, string auditAction, int status, string code, Guid? resource = null, Dictionary<string, string[]>? errors = null)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, auditAction, AuditResult(code), resourceId: resource);
        return Problem(h, status, code, errors);
    }

    // HTTP codes that have no own security event result map to the closed generic one; the HTTP body keeps the precise code.
    internal static string AuditResult(string code) => SecurityEventCodes.Results.Contains(code) ? code : "validation_failed";

    // Tenant-wide reader/manager predicates (same shape as membership administration).
    internal static bool Reads(TrustedActor a, params string[] permissions) =>
        a.CanRead && (a.TenantWideRead || a.TenantWideManage) && permissions.Any(a.Permissions.Contains);

    internal static bool Manages(TrustedActor a, string permission) =>
        a.HasWriteAttribution && a.CanRead && a.TenantWideManage && a.Permissions.Contains(permission);

    internal static async Task<bool> CsrfValid(HttpContext h)
    {
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }

    internal static string? IdempotencyKey(HttpContext h)
    {
        var keys = h.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        return key is null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-') ? null : key;
    }

    // Closed JSON object of at most maxBytes; duplicate or unknown members are refused.
    internal static async Task<T?> ReadJson<T>(HttpContext h, int maxBytes) where T : class
    {
        if (h.Request.Query.Count != 0 || !h.Request.HasJsonContentType() || h.Request.ContentLength > maxBytes) return null;
        try
        {
            using var buffer = new MemoryStream();
            await SecureFilePolicy.CopyAsync(h.Request.Body, buffer, maxBytes, h.RequestAborted);
            using var document = JsonDocument.Parse(buffer.ToArray(), new JsonDocumentOptions { MaxDepth = 6 });
            if (document.RootElement.ValueKind != JsonValueKind.Object || !UniqueMembers(document.RootElement)) return null;
            return document.RootElement.Deserialize<T>(Json);
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or NotSupportedException) { return null; }
    }

    private static bool UniqueMembers(JsonElement value) => value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().All(UniqueMembers) :
        value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == value.EnumerateObject().Count() &&
            value.EnumerateObject().All(p => UniqueMembers(p.Value));

    internal static string Fingerprint(string action, Guid? routeId, string? routeKey, object command) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(action + "|" + routeId?.ToString("D") + "|" + routeKey + "|" +
            JsonSerializer.Serialize(command, command.GetType(), Json))));

    internal sealed record Prelude<TCommand>(TrustedActor Actor, string Key, TCommand Command);

    // The checks of RunAsync before any business read, for commands that write outside the caller's tenant context.
    internal static async Task<(Prelude<TCommand>? Value, IResult? Failure)> BeginAsync<TCommand>(HttpContext h, string auditAction,
        Func<TrustedActor, bool> authorized, Guid? routeId, int maxBytes = 8192) where TCommand : class
    {
        var actor = Actor(h);
        if (actor == null) return (null, await Fail(h, auditAction, 403, "permission_denied", routeId));
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, auditAction, "Attempted", resourceId: routeId);
        if (!authorized(actor)) return (null, await Fail(h, auditAction, 403, "permission_denied", routeId));
        if (!await CsrfValid(h)) return (null, await Fail(h, auditAction, 403, "csrf_invalid", routeId));
        if (IdempotencyKey(h) is not { } key) return (null, await Fail(h, auditAction, 400, "invalid_idempotency_key", routeId));
        if (await ReadJson<TCommand>(h, maxBytes) is not { } command) return (null, await Fail(h, auditAction, 400, "invalid_request", routeId));
        return (new(actor, key, command), null);
    }

    // The full admin command pipeline. authorized is re-evaluated against the live actor before commit.
    internal static async Task<IResult> RunAsync<TCommand>(HttpContext h, string auditAction, string receiptAction, Func<TrustedActor, bool> authorized,
        Guid? routeId, string? routeKey, Func<Ctx, TCommand, Task<Outcome>> execute, Func<Ctx, Guid, Task<object?>> represent, int maxBytes = 8192)
        where TCommand : class
    {
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>();
        var actor = Actor(h);
        if (actor == null) return await Fail(h, auditAction, 403, "permission_denied", routeId);
        await audit.WriteAsync(h, auditAction, "Attempted", resourceId: routeId);
        if (!authorized(actor)) return await Fail(h, auditAction, 403, "permission_denied", routeId);
        if (!await CsrfValid(h)) return await Fail(h, auditAction, 403, "csrf_invalid", routeId);
        if (IdempotencyKey(h) is not { } key) return await Fail(h, auditAction, 400, "invalid_idempotency_key", routeId);
        if (await ReadJson<TCommand>(h, maxBytes) is not { } command) return await Fail(h, auditAction, 400, "invalid_request", routeId);
        var fingerprint = Fingerprint(receiptAction, routeId, routeKey, command);
        var db = h.RequestServices.GetRequiredService<PoseidonDbContext>();
        var ctx = new Ctx(h, actor, db, h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow(), h.RequestAborted);

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, ctx.Ct);
            if (receipt == null) return null;
            if (receipt.Action != receiptAction || receipt.Fingerprint != fingerprint) return await Fail(h, auditAction, 409, "idempotency_key_reused", routeId);
            var fresh = await represent(ctx, receipt.ResourceId);
            if (fresh == null) return await Fail(h, auditAction, 404, "resource_not_found", routeId);
            h.Response.Headers["Idempotency-Replayed"] = "true";
            return Results.Ok(fresh);
        }

        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ctx.Ct);
            var replay = await Replay();
            if (replay != null) { await Rollback(tx); return replay; }
            var outcome = await execute(ctx, command);
            if (outcome.ResourceId is not { } resource)
            {
                await Rollback(tx); db.ChangeTracker.Clear();
                return await Fail(h, auditAction, outcome.Status, outcome.Code!, routeId, outcome.Errors);
            }
            await db.SaveChangesAsync(ctx.Ct);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = receiptAction,
                Fingerprint = fingerprint, ResourceId = resource, CommittedAt = ctx.Now });
            await db.SaveChangesAsync(ctx.Ct);
            // Fresh rights fence: the editor's own authority must still hold when the change commits.
            if (Actor(h) is not { } live || live.Id != actor.Id || live.TenantId != actor.TenantId || !authorized(live))
            {
                await Rollback(tx); db.ChangeTracker.Clear();
                return await Fail(h, auditAction, 403, "permission_denied", routeId);
            }
            await tx.CommitAsync(ctx.Ct);
            await SystemAdministration.AuditCommittedAsync(h, auditAction, resource == Guid.Empty ? routeId : resource);
            return Results.Ok(await represent(ctx, resource));
        }
        catch (Exception error) when (error is DbUpdateConcurrencyException || PostgresFailure.IsDatabase(error))
        {
            db.ChangeTracker.Clear();
            if (error is DbUpdateConcurrencyException) return await Fail(h, auditAction, 409, "version_conflict", routeId);
            var state = PostgresFailure.Provider(error)?.SqlState;
            if (PostgresFailure.IsSerialization(error) || state == "23505")
            {
                // A concurrent identical command may have committed first.
                try { if (await Replay() is { } replayed) return replayed; }
                catch (Exception replayError) when (PostgresFailure.IsDatabase(replayError)) { return await Fail(h, auditAction, 503, "service_unavailable", routeId); }
                return await Fail(h, auditAction, 409, state == "23505" ? "duplicate_code" : "conflict_changed", routeId);
            }
            // A record took this definition between the reference check and the delete: the RESTRICT foreign key keeps it.
            if (state == "23503" && receiptAction.EndsWith("Delete", StringComparison.Ordinal)) return await Fail(h, auditAction, 409, "resource_in_use", routeId);
            if (PostgresFailure.IsStateRule(error)) return await Fail(h, auditAction, 409, "invalid_state", routeId);
            return await Fail(h, auditAction, 503, "service_unavailable", routeId);
        }
    }

    // A failed COMMIT already completed the transaction; a second rollback would throw.
    private static async Task Rollback(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx)
    {
        try { await tx.RollbackAsync(CancellationToken.None); }
        catch (InvalidOperationException) { }
    }

    // Applies a body expectedVersion to a tracked row so a concurrent change raises DbUpdateConcurrencyException (xmin CAS).
    internal static bool Expect(PoseidonDbContext db, object entity, long? expected)
    {
        var entry = db.Entry(entity);
        var current = (uint)entry.Property("Version").CurrentValue!;
        if (expected is not { } value || value != current) return false;
        entry.Property("Version").OriginalValue = (uint)value;
        return true;
    }

    internal static void RouteCommand(RouteHandlerBuilder route, string name, string summary) =>
        route.RequireAuthorization("DirectoryRead").WithName(name).WithSummary(name).WithDescription(summary)
            .ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
}
