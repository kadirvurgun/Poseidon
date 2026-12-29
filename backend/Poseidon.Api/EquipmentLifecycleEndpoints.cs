using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// MD-04 "Ekipman yaşam döngüsü": Draft → Active (identity fields present) and Active ⇄ Inactive (with a reason).
// Equipment is never deleted here: references to an asset are spread over plans, observations, measurement points,
// defects, work orders, spares, permits, tug readiness, cyber assets and their revision history (several without a
// foreign key), so "unused" cannot be decided reliably; a record that is not needed is deactivated instead.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EquipmentStatusCommand(string? TargetStatus, string? Reason, uint? ExpectedVersion);

public static class EquipmentLifecycleEndpoints
{
    private const string CommandAction = "EquipmentStatusChange";

    public static void MapEquipmentLifecycle(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/v1/equipment-hierarchy/{vessel:guid}/{id:guid}/status", (Guid vessel, Guid id, HttpContext http,
                [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => ChangeStatus(http, vessel, id))
            .RequireAuthorization("DirectoryRead").WithName("ChangeEquipmentStatus").WithSummary("ChangeEquipmentStatus")
            .WithDescription("Activate a draft (code and name required ⇒ otherwise 422 required_fields_missing), deactivate an active record or " +
                "reactivate an inactive one (reason of 3–500 characters). Equipment write right on the vessel; antiforgery, a 16–80 character " +
                "Idempotency-Key and expectedVersion required (stale ⇒ 409 version_conflict; same state ⇒ 409 status_unchanged; a step outside " +
                "Draft→Active, Active⇄Inactive ⇒ 409 transition_not_allowed). Equipment is never deleted; it is deactivated.")
            .Accepts<EquipmentStatusCommand>("application/json").Produces<Asset>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).ProducesProblem(422).Produces(401).Produces(503);

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;

    internal static async Task<bool> WriteHoldsBeforeCommit(HttpContext http, PoseidonDbContext db, TrustedActor actor, Guid vessel)
    {
        var live = http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User);
        return live != null && live.Id == actor.Id && live.TenantId == actor.TenantId && db.TenantId == live.TenantId &&
            TechnicalEndpoints.Write(live, vessel, "equipment") && await live.Scope(db.Vessels.AsNoTracking()).AnyAsync(x => x.Id == vessel, http.RequestAborted);
    }

    private static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    private static async Task<IResult> ChangeStatus(HttpContext http, Guid vessel, Guid id)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, CommandAction, code, resourceId: id);
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, CommandAction, "Attempted", resourceId: id);
        // The same write right as the equipment save (module equipment.write, write attribution, edit grant on this vessel).
        if (!TechnicalEndpoints.Write(actor, vessel, "equipment")) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 4096) return await Fail(400, "invalid_request");
        EquipmentStatusCommand body;
        try
        {
            // Bound even chunked requests; JSON has no mass assignment path to persistence entities.
            using var buffer = new MemoryStream();
            var bytes = new byte[1024]; int read;
            while ((read = await http.Request.Body.ReadAsync(bytes, http.RequestAborted)) > 0)
            {
                if (buffer.Length + read > 4096) return await Fail(400, "invalid_request");
                buffer.Write(bytes, 0, read);
            }
            body = JsonSerializer.Deserialize<EquipmentStatusCommand>(buffer.ToArray(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { MaxDepth = 4 })
                ?? throw new JsonException();
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        var errors = EquipmentLifecyclePolicy.ValidateCommand(body.TargetStatus, body.Reason, body.ExpectedVersion);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        var target = body.TargetStatus!; var reason = EquipmentLifecyclePolicy.NormalizeReason(body.Reason); var version = body.ExpectedVersion!.Value;
        var keys = http.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        if (key is null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { action = CommandAction, vessel, id, target, reason, version }))));
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        // Fresh object authorization (live vessel scope) precedes receipt reads, including retries after revocation.
        if (!await actor.Scope(db.Vessels).AnyAsync(x => x.Id == vessel, http.RequestAborted)) return await Fail(404, "resource_not_found");
        var asset = await db.Assets.SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vessel, http.RequestAborted);
        if (asset == null) return await Fail(404, "resource_not_found");

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != CommandAction || receipt.Fingerprint != fingerprint || receipt.ResourceId != id) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            // The fresh authorized representation; receipts hold no business body or snapshot.
            var fresh = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vessel, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (asset.Version != version) return await Fail(409, "version_conflict");
        var decision = EquipmentLifecyclePolicy.Evaluate(asset.Status, target, reason, asset.Code, asset.Name);
        switch (decision.Outcome)
        {
            case EquipmentTransitionOutcome.Unchanged: return await Fail(409, "status_unchanged");
            case EquipmentTransitionOutcome.NotAllowed: return await Fail(409, "transition_not_allowed");
            case EquipmentTransitionOutcome.ReasonRequired: return await Fail(400, "validation_failed", new() { ["reason"] = ["reason_required"] });
            case EquipmentTransitionOutcome.MissingFields:
                return await Fail(422, "required_fields_missing", decision.MissingFields.ToDictionary(f => f, _ => new[] { "required" }));
        }
        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            asset.Status = target; asset.StatusChangedAt = http.UtcNow(); asset.StatusReason = reason;
            asset.Revision = checked(asset.Revision + 1);
            db.Entry(asset).Property(x => x.Version).OriginalValue = version;
            db.AssetRevisions.Add(asset.Snapshot(http.UtcNow()));
            await db.SaveChangesAsync(http.RequestAborted);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = CommandAction,
                Fingerprint = fingerprint, ResourceId = id, RegisterRevision = asset.Revision, RegisterVersion = asset.Version, CommittedAt = http.UtcNow() });
            await db.SaveChangesAsync(http.RequestAborted);
            // Fresh-rights fence: the write right and the vessel scope are re-resolved from the CURRENT membership immediately
            // before commit, as in the other vessel commands; a right revoked during the request rolls back change, history and receipt.
            if (!await WriteHoldsBeforeCommit(http, db, actor, vessel))
            {
                if (transaction != null) { await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); }
                return await Fail(403, "permission_denied");
            }
            if (transaction != null) await transaction.CommitAsync(http.RequestAborted);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent status change appended the same revision first.
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        // No independent HTTP Success before commit and no fallible audit write after it; the row is re-read.
        db.ChangeTracker.Clear();
        var row = await db.Assets.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vessel, http.RequestAborted);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }
}
