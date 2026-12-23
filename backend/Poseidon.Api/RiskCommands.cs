using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record RiskFailure(string Code, string[] Missing, string CorrelationId);
internal sealed record RiskOutcome(int Status, string? Code, Guid ResourceId, long Revision, string[]? Missing = null, Dictionary<string, string[]>? Errors = null)
{
    internal static RiskOutcome Ok(Guid id, long revision) => new(200, null, id, revision);
    internal static RiskOutcome Fail(int status, string code, string[]? missing = null) => new(status, code, Guid.Empty, 0, missing);
    // Field-path refusal (`errors: {path:[code]}`), the shared shape of ReferenceText.Refusal.
    internal static RiskOutcome Invalid(Dictionary<string, string[]> errors, int status = 400, string code = "validation_failed") => new(status, code, Guid.Empty, 0, null, errors);
}
internal sealed record RiskContext<T>(TrustedActor Actor, Guid? Vessel, Guid? RouteId, Guid? SubId, T Command, DateTimeOffset Now, PoseidonDbContext Db, CancellationToken Ct);

// Shared closed command transport for DEV-105/DEV-106 (NATIVE-COMMAND-1): server
// authorization, exact vessel scope, CSRF, Idempotency-Key receipt, bounded strict JSON,
// one SERIALIZABLE transaction and attributed audit. Replays re-read the committed
// resource under current authorization; they never repeat the business effect.
internal static class RiskCommands
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { PropertyNameCaseInsensitive = false, MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private const int MaxBody = 262144;

    internal static TrustedActor? Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
    internal static DateTimeOffset Now(HttpContext h) => h.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
    internal static Task Audit(HttpContext h, string action, string result, Guid? id = null) =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, result, resourceId: id);
    internal static async Task<IResult> Fail(HttpContext h, string action, int status, string code, Guid? id = null, string[]? missing = null)
    {
        h.Response.Headers.CacheControl = "no-store";
        await Audit(h, action, code, id);
        return missing == null ? Results.Json(new { code, correlationId = h.TraceIdentifier }, statusCode: status)
            : Results.Json(new RiskFailure(code, missing, h.TraceIdentifier), statusCode: status);
    }

    // Exactly ?vesselId=<guid> for vessel-scoped routes, no query for tenant routes;
    // extra names (tenant, role, actor hints) are rejected.
    internal static bool Query(HttpContext h, bool vesselScoped, out Guid vessel, string[]? extra = null)
    {
        vessel = Guid.Empty; var allowed = extra ?? [];
        if (h.Request.Query.Any(q => q.Value.Count != 1 || q.Key != "vesselId" && !allowed.Contains(q.Key))) return false;
        if (!vesselScoped) return !h.Request.Query.ContainsKey("vesselId");
        return Guid.TryParseExact(h.Request.Query["vesselId"], "D", out vessel) && vessel != Guid.Empty;
    }
    internal static IQueryable<Vessel> Vessels(PoseidonDbContext db, TrustedActor actor, Guid vessel) =>
        actor.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == vessel);

    // One strict JSON object of the expected shape; null for anything else.
    internal static async Task<T?> Body<T>(HttpContext h, CancellationToken ct) where T : class
    {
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
            return document.RootElement.Deserialize<T>(Json) ?? throw new JsonException();
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or InvalidOperationException or FormatException or NotSupportedException) { return null; }
    }

    internal static async Task<IResult> Run<T>(HttpContext h, PoseidonDbContext db, string operation, string auditAction, bool vesselScoped,
        Guid? routeId, Guid? subId, Func<TrustedActor, Guid?, bool> allowed, Func<T, Guid?> resourceOf,
        Func<RiskContext<T>, Task<RiskOutcome>> apply, Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> read,
        // The one way past the vessel scope: the record is the own record of the person. apply and read decide again what this person may do with it.
        Func<TrustedActor, Guid, CancellationToken, Task<bool>>? own = null) where T : class
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!Query(h, vesselScoped, out var parsed)) return await Fail(h, auditAction, 400, "invalid_query");
        Guid? vessel = vesselScoped ? parsed : null;
        var actor = Actor(h);
        if (actor == null || !actor.HasWriteAttribution || db.TenantId != actor.TenantId || !allowed(actor, vessel)) return await Fail(h, auditAction, 403, "permission_denied", routeId);
        if (vessel != null && !await Vessels(db, actor, vessel.Value).AnyAsync(ct) && (own == null || !await own(actor, vessel.Value, ct))) return await Fail(h, auditAction, 404, "resource_not_found", routeId);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, auditAction, 403, "csrf_invalid", routeId); }
        var keys = h.Request.Headers["Idempotency-Key"];
        if (keys.Count != 1 || !Guid.TryParseExact(keys[0], "D", out var parsedKey) || parsedKey == Guid.Empty) return await Fail(h, auditAction, 400, "invalid_idempotency_key", routeId);
        var key = parsedKey.ToString("D");
        if (await Body<T>(h, ct) is not { } command) return await Fail(h, auditAction, 400, "invalid_request", routeId);
        var resource = resourceOf(command) ?? routeId ?? Guid.Empty;
        if (resource == Guid.Empty) return await Fail(h, auditAction, 400, "invalid_request");
        var fingerprint = RegisterStorage.Hash(JsonSerializer.Serialize(new { operation, vessel, routeId, subId, command }, Json));
        async Task<IResult> Fresh(Guid id)
        {
            var live = Actor(h);
            if (live == null || !allowed(live, vessel)) return await Fail(h, auditAction, 403, "permission_denied", id);
            db.ChangeTracker.Clear();
            var value = await read(db, live, vessel, id, ct);
            if (value == null) return await Fail(h, auditAction, 503, "command_outcome_withheld", id);
            await Audit(h, auditAction, "Success", id);
            return Results.Json(value, Json);
        }
        await Audit(h, auditAction, "Attempted", resource);
        Guid? committed = null; RiskOutcome? failure = null;
        await using (var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct))
        {
            // PostgreSQL may report a conflict only at the commit. The transaction is over then; rolling it back would throw and hide the conflict.
            var ending = false;
            async Task Undo() { if (!ending) await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); }
            try
            {
                var receipt = await db.RiskCommandReceipts.AsNoTracking().SingleOrDefaultAsync(r => r.ActorId == actor.Id && r.Key == key, ct);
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
                    db.RiskCommandReceipts.Add(new() { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = operation, Fingerprint = fingerprint,
                        VesselId = vessel, ResourceId = outcome.ResourceId, Revision = Math.Max(1, outcome.Revision), SavedAt = Now(h) });
                    await db.SaveChangesAsync(ct);
                    // Fresh rights fence: membership and permission must still exist when the work is committed.
                    if (Actor(h) is { HasWriteAttribution: true } live && live.Id == actor.Id && live.TenantId == actor.TenantId && allowed(live, vessel)) { ending = true; await tx.CommitAsync(ct); committed = outcome.ResourceId; }
                    else { await tx.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); failure = RiskOutcome.Fail(403, "permission_denied"); }
                }
            }
            catch (DbUpdateConcurrencyException)
            { await Undo(); failure = RiskOutcome.Fail(409, "version_conflict"); }
            catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
            {
                // Only serialization/deadlock (40001/40P01) and unique races (23505) are conflicts.
                await Undo();
                failure = PostgresFailure.IsConflict(ex) ? RiskOutcome.Fail(409, "version_conflict") : RiskOutcome.Fail(503, "service_unavailable");
            }
        }
        if (failure is { Errors: { } errors })
        {
            await Audit(h, auditAction, failure.Code!, resource);
            return Results.Json(new { code = failure.Code, errors, correlationId = h.TraceIdentifier }, statusCode: failure.Status);
        }
        if (failure != null) return await Fail(h, auditAction, failure.Status, failure.Code!, resource, failure.Missing);
        await SystemAdministration.AuditCommittedAsync(h, auditAction, committed);
        try { return await Fresh(committed!.Value); }
        catch (Exception ex) when (ex is AuditUnavailableException || PostgresFailure.IsDatabase(ex))
        { return Results.Json(new { code = "command_outcome_withheld", correlationId = h.TraceIdentifier }, statusCode: 503); }
    }

    internal static Guid[] AuthorIds(string json) => JsonSerializer.Deserialize<Guid[]>(json, Json) ?? [];
    internal static string WithAuthor(string json, Guid actor) =>
        JsonSerializer.Serialize(AuthorIds(json).Append(actor).Distinct().Order().ToArray(), Json);
}

public sealed record RiskLinkRequest(string Kind, Guid Id);
public sealed record RiskLinkPin(string Kind, Guid Id, long Revision);
public sealed record RiskLinkDto(string Kind, Guid Id, long Revision, string Currency);

// Traceable references to tug job / work order / defect / operational event (downtime).
// The server pins the exact current revision visible to the actor in the same vessel; a
// later change of the target shows STALE and never silently re-pins.
internal static class RiskLinkReader
{
    private static bool Visible(TrustedActor actor, string kind) => kind switch
    {
        "TugJob" => actor.CanReadTug,
        "WorkOrder" => WorkOrderEndpoints.CanRead(actor),
        "Defect" => DefectAssetContextReader.CanRead(actor),
        "OperationalEvent" => OperationalDowntimeEndpoints.CanRead(actor),
        "Evidence" => ControlEvidenceEndpoints.Read(actor),
        _ => false
    };
    // The field of the form a link belongs to: refusals and blockers name it.
    internal static string Field(string kind) => kind switch { "TugJob" => "tug_job", "WorkOrder" => "work_order", "Defect" => "defect", "Evidence" => "evidence_ref", _ => "operational_event" };
    // What one person may see of a record: an evidence record is restricted row by row, not only by its module.
    private static Task<long?> Seen(PoseidonDbContext db, TrustedActor actor, string kind, Guid vessel, Guid id, CancellationToken ct) => !Visible(actor, kind) ? Task.FromResult<long?>(null) : kind == "Evidence" ?
        ControlEvidenceEndpoints.Visible(db, vessel, actor).Where(r => r.Kind == "Evidence" && r.Id == id && db.ControlEvidenceHeads.Any(x => x.VesselId == r.VesselId && x.Kind == r.Kind && x.Id == r.Id && x.Revision == r.Revision)).Select(r => (long?)r.Revision).SingleOrDefaultAsync(ct) :
        Head(db, kind, vessel, id, ct);
    private static Task<long?> Head(PoseidonDbContext db, string kind, Guid vessel, Guid id, CancellationToken ct) => kind switch
    {
        "TugJob" => db.TugJobs.AsNoTracking().Where(j => j.VesselId == vessel && j.Id == id).Select(j => (long?)j.Revision).SingleOrDefaultAsync(ct),
        "WorkOrder" => db.WorkOrders.AsNoTracking().Kept(db).Where(j => j.VesselId == vessel && j.Id == id).Select(j => (long?)j.Revision).SingleOrDefaultAsync(ct),
        "Defect" => db.Defects.AsNoTracking().Kept(db).Where(j => j.VesselId == vessel && j.Id == id).Select(j => (long?)j.Revision).SingleOrDefaultAsync(ct),
        "OperationalEvent" => db.Downtimes.AsNoTracking().Kept(db).Where(j => j.VesselId == vessel && j.Id == id).Select(j => (long?)j.Revision).SingleOrDefaultAsync(ct),
        "Evidence" => db.ControlEvidenceHeads.AsNoTracking().Where(j => j.VesselId == vessel && j.Kind == "Evidence" && j.Id == id).Select(j => (long?)j.Revision).SingleOrDefaultAsync(ct),
        _ => Task.FromResult<long?>(null)
    };
    // Pins null: the request is refused; Refused then names the fields of the links that cannot be used.
    internal static async Task<(RiskLinkPin[]? Pins, string[]? Refused)> Pin(PoseidonDbContext db, TrustedActor actor, Guid vessel, RiskLinkRequest[]? requests, RiskLinkPin[] existing, CancellationToken ct)
    {
        if (requests == null || requests.Length > RiskPolicy.MaxLinks || requests.Any(r => r == null || r.Id == Guid.Empty || !RiskPolicy.LinkKinds.Contains(r.Kind)) ||
            requests.Select(r => (r.Kind, r.Id)).Distinct().Count() != requests.Length) return (null, null);
        var pins = new List<RiskLinkPin>(); var refused = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var r in requests)
        {
            var kept = existing.SingleOrDefault(p => p.Kind == r.Kind && p.Id == r.Id);
            if (kept != null) { pins.Add(kept); continue; }
            if (await Seen(db, actor, r.Kind, vessel, r.Id, ct) is { } revision and > 0 && new RiskLinkPin(r.Kind, r.Id, revision) is var pin && !await Broken(db, vessel, pin, ct)) pins.Add(pin);
            else refused.Add(Field(r.Kind));
        }
        return refused.Count > 0 ? (null, [.. refused]) : ([.. pins], null);
    }
    // A link whose record is gone, was cancelled or was withdrawn by its author. A newer revision of the record is no reason to refuse.
    private static async Task<bool> Broken(PoseidonDbContext db, Guid vessel, RiskLinkPin pin, CancellationToken ct) => await Head(db, pin.Kind, vessel, pin.Id, ct) is not { } head || head < pin.Revision ||
        pin.Kind == "TugJob" && await db.TugJobs.AsNoTracking().AnyAsync(j => j.VesselId == vessel && j.Id == pin.Id && j.Status == TugJobLifecycle.Cancelled, ct) ||
        // A cancelled work order, defect or downtime has no head here (Kept). A finished or closed one is still the record the assessment was made for.
        pin.Kind == "Evidence" && await db.ControlEvidenceHeads.AsNoTracking().AnyAsync(j => j.VesselId == vessel && j.Kind == "Evidence" && j.Id == pin.Id && (j.ControlState == "RETIRED" || j.WithdrawnAt != null), ct);
    // The refused links by field. A reader learns this only about the modules that person may read; the final steps check every link.
    internal static async Task<string[]> Blockers(PoseidonDbContext db, TrustedActor? reader, Guid vessel, RiskLinkPin[] pins, CancellationToken ct)
    {
        var blockers = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var pin in pins) if ((reader == null || Visible(reader, pin.Kind)) && await Broken(db, vessel, pin, ct)) blockers.Add("link_" + Field(pin.Kind));
        return [.. blockers];
    }
    internal static async Task<RiskLinkDto[]> Describe(PoseidonDbContext db, TrustedActor actor, Guid vessel, RiskLinkPin[] pins, CancellationToken ct)
    {
        var result = new List<RiskLinkDto>();
        foreach (var p in pins)
        {
            var head = await Seen(db, actor, p.Kind, vessel, p.Id, ct);
            result.Add(new(p.Kind, p.Id, p.Revision, head == null ? "UNAVAILABLE" : head == p.Revision ? "CURRENT" : "STALE"));
        }
        return [.. result];
    }
}
