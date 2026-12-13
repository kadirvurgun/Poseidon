using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record PermitToWorkOfflineContextDto(Guid Id, Guid TenantId, Guid ActorId, Guid VesselId, Guid DeviceId, Guid KeyId, string Challenge, string PolicyVersion,
    string PolicyDigest, string AuthorityDigest, string SourceVersion, string[] Operations, string[] AllowedParts, DateTimeOffset ServerTime, DateTimeOffset ExpiresAt,
    DateTimeOffset RetainUntil, int MaxRecords, int MaxEncryptedBytes, int MaxDeviceRecords, int MaxDeviceEncryptedBytes)
{ public override string ToString() => nameof(PermitToWorkOfflineContextDto); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitToWorkOfflineGas([property: JsonRequired] Guid Id, [property: JsonRequired] DateTimeOffset MeasuredAt, [property: JsonRequired] string Location,
    decimal? O2, decimal? Lel, decimal? H2s, decimal? Co, [property: JsonRequired] string Device, DateOnly? CalibrationDueOn)
{ public override string ToString() => nameof(PermitToWorkOfflineGas); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitToWorkOfflineIsolation([property: JsonRequired] Guid PointId, [property: JsonRequired] string Description, [property: JsonRequired] string Method, Guid? AssetId)
{ public override string ToString() => nameof(PermitToWorkOfflineIsolation); }
// BaseVersion/BaseRevision = the permit head the device last read (0/0 for a create). A resolution (ParentCommandId) carries no
// values: the captured values are taken from the recorded conflict, never re-sent. PredecessorCommandId chains several offline
// captures of one permit made against the same read: the later capture's base is the committed outcome of its predecessor
// (409 offline_predecessor_pending until that predecessor is recorded; a conflicted predecessor makes this one a conflict too).
// QA OFF-06 #8 (analogue of OFF-06 #1/#2): a chained draft EDIT replaces the whole content, so it stands on its predecessor only
// when it declares PredecessorDigest (the X-Offline-Hash of the predecessor's signed body, i.e. it was edited from that queued
// content); otherwise it is judged against its own read and a moved head conflicts. A gas reading or isolation point adds a row
// and never replaces content, so it keeps standing on its predecessor. A predecessor not newer than the capture's own read is
// ignored (OfflineChainRules).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PermitToWorkOfflineCapture(Guid CommandId, Guid PermitId, Guid KeyId, Guid DeviceId, string PolicyVersion, string PolicyDigest, string SourceVersion,
    string Operation, uint BaseVersion, long BaseRevision, DateTimeOffset CapturedAt, int OffsetMinutes, string? PermitNo = null, PermitContent? Content = null,
    PermitToWorkOfflineGas? Gas = null, PermitToWorkOfflineIsolation? Isolation = null, Guid? ParentCommandId = null, uint? ExpectedServerVersion = null,
    string? Choice = null, string? ReasonCode = null, Guid? PredecessorCommandId = null, string? PredecessorDigest = null)
{ public override string ToString() => nameof(PermitToWorkOfflineCapture); }
// State = the permit workflow state after the replay (never changed by it; DRAFT for a created permit).
public sealed record PermitToWorkOfflineResult(Guid CommandId, string Operation, string Result, Guid PermitId, uint BaseVersion, uint ServerVersion, long Revision, string State,
    Guid? ParentCommandId, DateTimeOffset ReceivedAt);
internal sealed record PermitToWorkOfflinePrivate(string Operation, long BaseRevision, PermitContent? Base = null, PermitContent? Local = null, PermitContent? Server = null,
    PermitToWorkOfflineGas? Gas = null, PermitToWorkOfflineIsolation? Isolation = null, string? ReasonCode = null)
{ public override string ToString() => nameof(PermitToWorkOfflinePrivate); }
public sealed record PermitToWorkOfflineConflictDto(Guid CommandId, Guid EnrollmentId, Guid PermitId, string Operation, uint CurrentVersion, long CurrentRevision, string State,
    PermitContent? Base, PermitContent? Captured, PermitContent? Server, PermitToWorkOfflineGas? Gas, PermitToWorkOfflineIsolation? Isolation, string[] Choices,
    PermitToWorkOfflineResult? Resolved);

// OFF-05 (RAD-001-AC2): /api/v1/permit-to-work-offline?vesselId=. Same enrollment / P-256 key proof / signed idempotent replay
// protocol as the shared offline application (DEV-033..035) and the safety-event / certificate-renewal namespaces. A replay
// re-checks tenant, vessel, current PTW write authority (403 offline_authority_withdrawn), human actor, policy fingerprint and
// the issued lease window of the claimed capture time (409 offline_capture_outside_lease) on the server. The same command key
// and digest returns the immutable first outcome; the same key with another body is 409 offline_command_reused. A capture
// against a permit that changed since its base version is a MaterialConflict listed in the conflict center and resolved only
// by a reasoned human command (keepServer / useCaptured). A replay never moves a permit to any approval/issued/active state.
internal sealed class OfflineReplayInvariantException() : Exception("An offline permit replay broke a replay invariant.");

public static class PermitToWorkOfflineEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = false, MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private const string Read = "PermitToWorkOfflineRead", Request = "PermitToWorkOfflineRequest";
    // Allowlisted grant codes; together they are exactly ReplayRights for one vessel.
    internal static readonly string[] RequiredGrants = [PermitToWorkPolicy.ReadPermission, PermitToWorkPolicy.WritePermission, "read", "vessel.edit", "write.attribution"];

    public static void MapPermitToWorkOffline(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/permit-to-work-offline").RequireAuthorization("DirectoryRead");
        g.MapGet("", Inventory).WithName("PermitToWorkOfflineInventory");
        g.MapPost("", Enroll).WithName("PermitToWorkOfflineEnroll").Produces<PermitToWorkOfflineContextDto>();
        g.MapPost("/{enrollment:guid}/{action}", Action).WithName("PermitToWorkOfflineAction");
        g.MapGet("/{enrollment:guid}/history", History).WithName("PermitToWorkOfflineHistory");
        g.MapGet("/{enrollment:guid}/conflicts/{command:guid}", Conflict).WithName("PermitToWorkOfflineConflict").Produces<PermitToWorkOfflineConflictDto>();
    }
    private static TrustedActor? Actor(HttpContext h) => RiskCommands.Actor(h);
    private static DateTimeOffset Now(HttpContext h) { var now = RiskCommands.Now(h).ToUniversalTime(); return now.AddTicks(-(now.Ticks % 10)); }
    private static PermitToWorkOfflinePolicy? Policy(HttpContext h, Guid vessel) => Actor(h) is { } a ? OfflineTenantPolicy.Apply(h, a.TenantId, OfflinePolicySettingsPolicy.PermitToWork, h.RequestServices.GetRequiredService<PermitToWorkOfflineSettings>().For(a.TenantId, a.Id, vessel, Now(h))) : null;
    // Shared with the sync reconciliation: identical ordinary PTW write rights for the vessel (visibility checked separately).
    internal static bool ReplayRights(TrustedActor? a, Guid vessel) => PermitToWorkEndpoints.CanWrite(a, vessel);
    internal static string[] Grants(TrustedActor? a, Guid vessel)
    {
        if (a == null) return [];
        var grants = new List<string>();
        if (a.CanRead) grants.Add("read");
        if (a.HasWriteAttribution) grants.Add("write.attribution");
        if (a.Permissions.Contains(PermitToWorkPolicy.ReadPermission)) grants.Add(PermitToWorkPolicy.ReadPermission);
        if (a.Permissions.Contains(PermitToWorkPolicy.WritePermission)) grants.Add(PermitToWorkPolicy.WritePermission);
        if (a.CanEditVessel(vessel)) grants.Add("vessel.edit");
        return [.. grants.Order(StringComparer.Ordinal)];
    }
    private static string Authority(TrustedActor a, Guid vessel) => RegisterStorage.Hash(string.Join(',', Grants(a, vessel)));
    // Navigation/capability projection only: CONFIGURED_UNVERIFIED never means a pilot-approved offline mode.
    internal static string Capability(HttpContext h, TrustedActor a, Guid vessel) => ReplayRights(a, vessel) && Policy(h, vessel) != null ? "CONFIGURED_UNVERIFIED" : "UNAVAILABLE_POLICY";
    private static async Task<IResult> Fail(HttpContext h, int status, string code)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Request, code); return Results.Json(new { code }, statusCode: status);
    }
    private static bool Query(HttpContext h, bool paging, out Guid vessel, out int offset)
    {
        vessel = Guid.Empty; offset = 0;
        return h.Request.Query.All(q => q.Value.Count == 1 && (q.Key == "vesselId" || paging && q.Key == "offset")) && Guid.TryParseExact(h.Request.Query["vesselId"], "D", out vessel) && vessel != Guid.Empty &&
            (!h.Request.Query.ContainsKey("offset") || int.TryParse(h.Request.Query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) && offset <= 100000);
    }
    // write=false: the ordinary PTW read right and vessel scope only. Replay deliberately passes this read gate so that a
    // withdrawn write authority is reported as offline_authority_withdrawn (data retained on the device), not as a 404.
    private static async Task<(TrustedActor? Actor, Guid Vessel)> Gate(HttpContext h, PoseidonDbContext db, bool write, bool paging = false)
    {
        if (!Query(h, paging, out var vessel, out _)) return (null, Guid.Empty);
        var a = Actor(h); if (!PermitToWorkEndpoints.CanRead(a) || write && !ReplayRights(a, vessel) || db.TenantId != a!.TenantId) return (null, Guid.Empty);
        if (!await a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, h.RequestAborted)) return (null, Guid.Empty);
        return (a, vessel);
    }
    private static bool Human(HttpContext h, PermitToWorkOfflineEnrollment e) => Actor(h) is { } a && a.Id == e.ActorId && a.TenantId == e.TenantId && CertificateRenewalEndpoints.Human(h, a);
    private static bool PolicyMatches(PermitToWorkOfflineEnrollment e, PermitToWorkOfflinePolicy? p, DateTimeOffset now) => p != null && e.RevokedAt == null && now < e.RetainUntil &&
        e.PolicyVersion == p.Version && e.PolicyDigest == p.Fingerprint() && e.SourceVersion == p.SourceVersion;
    private static bool Matches(HttpContext h, PermitToWorkOfflineEnrollment e, PermitToWorkOfflinePolicy? p, DateTimeOffset now) => PolicyMatches(e, p, now) &&
        Actor(h) is { } a && a.Id == e.ActorId && a.TenantId == e.TenantId && ReplayRights(a, e.VesselId) && e.AuthorityDigest == Authority(a, e.VesselId);
    internal static bool EnrollmentCurrent(HttpContext h, PermitToWorkOfflineEnrollment e) => Matches(h, e, Policy(h, e.VesselId), Now(h));
    // Revocation/key binding observed in a NEW trusted tenant context together with vessel visibility.
    private static async Task<bool> Fresh(HttpContext h, PermitToWorkOfflineEnrollment expected, string? publicKey, bool privateAccess = true, bool captureLease = false)
    {
        await using var scope = h.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<ActorResolver>(); var a = resolver.Resolve(h.User);
        if (a == null || a.Id != expected.ActorId || a.TenantId != expected.TenantId || !ReplayRights(a, expected.VesselId) || Authority(a, expected.VesselId) != expected.AuthorityDigest) return false;
        PoseidonDbContext db; try { db = scope.ServiceProvider.GetRequiredService<PoseidonDbContext>(); } catch (UnauthorizedAccessException) { return false; }
        if (db.TenantId != expected.TenantId) return false;
        var vessels = a.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == expected.VesselId);
        var fresh = await db.PermitToWorkOfflineEnrollments.AsNoTracking().Where(e => e.Id == expected.Id && e.ActorId == expected.ActorId && e.VesselId == expected.VesselId && vessels.Any())
            .SingleOrDefaultAsync(h.RequestAborted);
        if (fresh == null || fresh.DeviceId != expected.DeviceId || fresh.KeyId != expected.KeyId || fresh.PublicKey != publicKey || fresh.Challenge != expected.Challenge ||
            fresh.PolicyVersion != expected.PolicyVersion || fresh.PolicyDigest != expected.PolicyDigest || fresh.AuthorityDigest != expected.AuthorityDigest ||
            fresh.SourceVersion != expected.SourceVersion || fresh.CreatedAt != expected.CreatedAt || fresh.RetainUntil != expected.RetainUntil) return false;
        var live = resolver.Resolve(h.User);
        return live != null && live.Id == expected.ActorId && ReplayRights(live, expected.VesselId) && Authority(live, expected.VesselId) == expected.AuthorityDigest &&
            (!privateAccess || Matches(h, fresh, Policy(h, expected.VesselId), Now(h)) && (!captureLease || Now(h) < fresh.ExpiresAt));
    }
    private static async Task<IResult> Committed(HttpContext h, PermitToWorkOfflineEnrollment e, Func<IResult> response, bool privateAccess = true, bool captureLease = false,
        bool human = false, bool audit = false, Guid? resource = null)
    {
        try
        {
            if (audit) await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Request, "Success", resourceId: resource ?? e.Id);
            if (!await Fresh(h, e, e.PublicKey, privateAccess, captureLease) || human && !Human(h, e)) return await Fail(h, 503, "command_outcome_withheld");
            return response();
        }
        catch (Exception ex) when (ex is AuditUnavailableException || PostgresFailure.IsDatabase(ex)) { return Results.Json(new { code = "command_outcome_withheld" }, statusCode: 503); }
    }
    private static async Task<bool> Csrf(HttpContext h)
    {
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); return true; } catch (AntiforgeryValidationException) { return false; }
    }
    private static IDataProtector Protector(HttpContext h, PermitToWorkOfflineEnrollment e) => h.RequestServices.GetRequiredService<IDataProtectionProvider>()
        .CreateProtector("Poseidon.PermitToWorkOffline.Private.v1", e.TenantId.ToString("D"), e.ActorId.ToString("D"), e.VesselId.ToString("D"), e.Id.ToString("D"),
            e.PolicyDigest, e.AuthorityDigest, e.SourceVersion);
    private static string Protect(HttpContext h, PermitToWorkOfflineEnrollment e, PermitToWorkOfflinePrivate value) => Protector(h, e).Protect(JsonSerializer.Serialize(value, Json));
    private static PermitToWorkOfflinePrivate Private(HttpContext h, PermitToWorkOfflineEnrollment e, string value) => JsonSerializer.Deserialize<PermitToWorkOfflinePrivate>(Protector(h, e).Unprotect(value), Json)!;
    private static IQueryable<PermitToWorkOfflineEnrollment> Enrollments(PoseidonDbContext db, Guid actor, Guid vessel) => db.PermitToWorkOfflineEnrollments.Where(e => e.ActorId == actor && e.VesselId == vessel);
    private static IQueryable<PermitToWorkOfflineOutcome> Outcomes(PoseidonDbContext db, PermitToWorkOfflineEnrollment e) =>
        db.PermitToWorkOfflineOutcomes.Where(o => o.ActorId == e.ActorId && o.EnrollmentId == e.Id && o.VesselId == e.VesselId);
    private static void Event(PoseidonDbContext db, PermitToWorkOfflineEnrollment e, string action, DateTimeOffset now) => db.PermitToWorkOfflineLifecycles.Add(new() {
        TenantId = e.TenantId, Id = Guid.NewGuid(), EnrollmentId = e.Id, ActorId = e.ActorId, VesselId = e.VesselId, Action = action, RecordedAt = now });
    // Lease window with its issued authority snapshot (same audited SaveChanges as the lifecycle event).
    private static void IssueWindow(PoseidonDbContext db, PermitToWorkOfflineEnrollment e, TrustedActor a, DateTimeOffset now) =>
        OfflineLeaseLedger.Issue(db, OfflineLeaseLedger.PermitToWork, e.TenantId, e.Id, e.ActorId, e.VesselId, now, e.ExpiresAt, e.AuthorityDigest, Grants(a, e.VesselId));
    private static PermitToWorkOfflineContextDto Context(HttpContext h, PermitToWorkOfflineEnrollment e, PermitToWorkOfflinePolicy p) => new(e.Id, e.TenantId, e.ActorId, e.VesselId,
        e.DeviceId, e.KeyId, e.Challenge, e.PolicyVersion, e.PolicyDigest, e.AuthorityDigest, e.SourceVersion, PermitToWorkOfflineRules.Operations, p.Fields.Select(f => f.Key).ToArray(),
        Now(h), e.ExpiresAt, e.RetainUntil, p.MaxRecords, p.MaxEncryptedBytes, p.MaxDeviceRecords, p.MaxDeviceEncryptedBytes);

    private static async Task<IResult> Inventory(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var gate = await Gate(h, db, true); if (gate.Actor == null) return await Fail(h, 404, "resource_unavailable");
        var rows = await Enrollments(db, gate.Actor.Id, gate.Vessel).AsNoTracking().OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id).Take(32)
            .Select(e => new { e.Id, e.ExpiresAt, e.RetainUntil, e.RevokedAt, e.PolicyVersion }).ToArrayAsync(h.RequestAborted);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Read, "Success", resourceId: gate.Vessel);
        if (!ReplayRights(Actor(h), gate.Vessel)) return await Fail(h, 403, "permission_denied");
        return Results.Ok(new { items = rows });
    }
    private static async Task<IResult> Failure(HttpContext h, Exception error) => await Fail(h,
        error is DbUpdateConcurrencyException || PostgresFailure.IsSerialization(error) || PostgresFailure.Provider(error)?.SqlState == "23505" ? 409 : 503, "offline_retry");
    private static async Task<IResult> Enroll(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var gate = await Gate(h, db, true); if (gate.Actor == null) return await Fail(h, 403, "permission_denied");
        if (!await Csrf(h)) return await Fail(h, 403, "csrf_invalid");
        if (!CertificateRenewalEndpoints.Human(h, gate.Actor)) return await Fail(h, 403, "human_authority_required");
        var p = Policy(h, gate.Vessel); if (p == null) return await Fail(h, 403, "offline_policy_denied");
        IDbContextTransaction? tx = null; PermitToWorkOfflineEnrollment? committed = null;
        try
        {
            tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, h.RequestAborted);
            if (await Enrollments(db, gate.Actor.Id, gate.Vessel).CountAsync(e => e.RevokedAt == null, h.RequestAborted) >= p.MaxEnrollments) return await Fail(h, 409, "enrollment_limit");
            var now = Now(h); var e = new PermitToWorkOfflineEnrollment { TenantId = gate.Actor.TenantId, ActorId = gate.Actor.Id, VesselId = gate.Vessel, Id = Guid.NewGuid(),
                DeviceId = Guid.NewGuid(), KeyId = Guid.NewGuid(), Challenge = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), PolicyVersion = p.Version, PolicyDigest = p.Fingerprint(),
                AuthorityDigest = Authority(gate.Actor, gate.Vessel), SourceVersion = p.SourceVersion, CreatedAt = now, ExpiresAt = new[] { now.AddSeconds(p.LeaseSeconds), p.ExpiresAt }.Min(),
                RetainUntil = now.AddSeconds(p.RetentionSeconds) };
            db.PermitToWorkOfflineEnrollments.Add(e); Event(db, e, "Enrolled", now); IssueWindow(db, e, gate.Actor, now);
            await db.SaveChangesAsync(h.RequestAborted);
            if (!Matches(h, e, Policy(h, gate.Vessel), Now(h))) return await Fail(h, 403, "permission_denied");
            await tx.CommitAsync(h.RequestAborted); committed = e;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || PostgresFailure.IsDatabase(ex)) { return await Failure(h, ex); }
        finally { if (tx != null) await tx.DisposeAsync(); }
        var context = Context(h, committed!, p);
        return await Committed(h, committed!, () => Results.Ok(context), captureLease: true);
    }
    private static async Task<byte[]> Body(HttpContext h, int maximum)
    {
        if (!h.Request.HasJsonContentType()) throw new JsonException(); using var stream = new MemoryStream(); await SecureFilePolicy.CopyAsync(h.Request.Body, stream, maximum, h.RequestAborted);
        using var document = JsonDocument.Parse(stream.ToArray(), new() { MaxDepth = 16 }); ApplicabilityEngine.RejectDuplicateKeys(document.RootElement); return stream.ToArray();
    }
    private static async Task<IResult> Action(Guid enrollment, string action, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        var replay = action == "replay";
        var gate = await Gate(h, db, write: !replay && action is not ("revoke" or "lost" or "cleanup")); if (gate.Actor == null) return await Fail(h, 403, "permission_denied");
        if (!await Csrf(h)) return await Fail(h, 403, "csrf_invalid");
        if (action is not ("renew" or "key" or "revoke" or "lost" or "cleanup" or "replay")) return await Fail(h, 404, "resource_unavailable");
        IDbContextTransaction? tx = null; PermitToWorkOfflineEnrollment? committed = null; PermitToWorkOfflinePolicy? committedPolicy = null;
        try
        {
            tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, h.RequestAborted);
            var e = await Enrollments(db, gate.Actor.Id, gate.Vessel).SingleOrDefaultAsync(x => x.Id == enrollment, h.RequestAborted);
            if (e == null) return await Fail(h, 404, "resource_unavailable"); var now = Now(h); var p = Policy(h, gate.Vessel); var originalKey = e.PublicKey;
            if (action is "revoke" or "lost" or "cleanup")
            {
                if (action == "cleanup") Event(db, e, "CleanupAllowed", now);
                else if (e.RevokedAt == null) { e.RevokedAt = now; Event(db, e, action == "lost" ? "KeyLost" : "Revoked", now); }
                else Event(db, e, action == "lost" ? "KeyLost" : "Revoked", now);
            }
            else if (replay)
            {
                if (!PolicyMatches(e, p, now)) return await Fail(h, 403, "offline_policy_denied");
                return await Replay(h, db, tx, e);
            }
            else
            {
                if (!Matches(h, e, p, now)) return await Fail(h, 403, "offline_policy_denied");
                if (action == "renew")
                {
                    await OfflineLeaseLedger.PreserveLegacyWindow(db, OfflineLeaseLedger.PermitToWork, e.TenantId, e.Id, e.ActorId, e.VesselId, e.ExpiresAt, e.AuthorityDigest, h.RequestAborted);
                    e.ExpiresAt = new[] { now.AddSeconds(p!.LeaseSeconds), p.ExpiresAt, e.RetainUntil }.Min(); Event(db, e, "Renewed", now); IssueWindow(db, e, gate.Actor, now);
                }
                else
                {
                    if (e.ExpiresAt <= now) return await Fail(h, 403, "reauthorization_required");
                    var key = JsonSerializer.Deserialize<OfflineKeyEnrollment>(await Body(h, 1024), Json);
                    if (key == null || !OfflineApplicationEndpoints.VerifyKey(key.PublicKey, key.Proof, $"permit-to-work/{e.VesselId:D}/{e.Id:D}/{e.KeyId:D}/{e.Challenge}") || e.PublicKey != null && e.PublicKey != key.PublicKey)
                        return await Fail(h, 403, "invalid_key_enrollment");
                    if (e.PublicKey == null) { e.PublicKey = key.PublicKey; Event(db, e, "KeyEnrolled", now); }
                }
            }
            await db.SaveChangesAsync(h.RequestAborted);
            if (action is "renew" or "key" && !await Fresh(h, e, originalKey, privateAccess: true, captureLease: action == "key")) return await Fail(h, 403, "permission_denied");
            await tx.CommitAsync(h.RequestAborted); committed = e; committedPolicy = p;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException) { return await Fail(h, 400, "invalid_request"); }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || PostgresFailure.IsDatabase(ex)) { return await Failure(h, ex); }
        // QA OFF-05 #4: a broken replay invariant (workflow state moved, unsupported operation) or a storage guard refusal
        // (append-only / never-rewritten rows) rolls the transaction back (no commit) and answers a closed, audited code
        // instead of an unhandled 500. The device keeps its record; nothing was applied.
        catch (Exception ex) when (ex is OfflineReplayInvariantException or InvalidOperationException or CryptographicException) { return await Fail(h, 500, "offline_replay_invariant"); }
        finally { if (tx != null) await tx.DisposeAsync(); }
        var saved = committed!;
        if (action is "revoke" or "lost" or "cleanup")
        {
            // Revocation and cleanup stay possible after the write authority is gone (data protection, not a write grant).
            await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Request, "Success", resourceId: saved.Id);
            return action == "cleanup" ? Results.Ok(new { saved.Id, saved.TenantId, saved.ActorId, saved.VesselId, saved.DeviceId, saved.KeyId, saved.PolicyVersion, saved.PolicyDigest, saved.AuthorityDigest, saved.SourceVersion })
                : Results.Ok(new { state = "Revoked" });
        }
        var context = action == "renew" ? Context(h, saved, committedPolicy!) : null;
        return await Committed(h, saved, () => action == "renew" ? Results.Ok(context) : Results.Ok(new { state = "KeyEnrolled" }), captureLease: action == "renew");
    }

    private static bool Exactly(PermitToWorkOfflineCapture c, bool permitNo, bool content, bool gas, bool isolation) =>
        (c.PermitNo != null) == permitNo && (c.Content != null) == content && (c.Gas != null) == gas && (c.Isolation != null) == isolation;
    // The closed shape of each offline operation; a resolution carries no values.
    private static bool ValidShape(PermitToWorkOfflineCapture c)
    {
        if (c.PredecessorCommandId != null && (c.ParentCommandId != null || c.Operation == PermitToWorkOfflineRules.Create || c.PredecessorCommandId == Guid.Empty ||
            c.PredecessorCommandId == c.CommandId)) return false;
        if (c.PredecessorDigest != null && (c.PredecessorCommandId == null || !OfflineChainRules.ValidDigest(c.PredecessorDigest))) return false;
        if (c.ParentCommandId != null)
            return c.Operation != PermitToWorkOfflineRules.Create && Exactly(c, false, false, false, false) && c.ExpectedServerVersion is > 0 && c.BaseVersion == c.ExpectedServerVersion &&
                PermitToWorkOfflineRules.ValidChoice(c.Choice, c.ReasonCode);
        if (c.ExpectedServerVersion != null || c.Choice != null || c.ReasonCode != null) return false;
        return c.Operation switch
        {
            PermitToWorkOfflineRules.Create => c.BaseVersion == 0 && c.BaseRevision == 0 && Exactly(c, true, true, false, false) && RiskPolicy.TextShort(c.PermitNo) && c.PermitNo!.Length <= 50 &&
                PermitToWorkPolicy.ValidDraft(c.Content),
            PermitToWorkOfflineRules.Edit => c.BaseVersion > 0 && c.BaseRevision > 0 && Exactly(c, false, true, false, false) && PermitToWorkPolicy.ValidDraft(c.Content),
            PermitToWorkOfflineRules.Gas => c.BaseVersion > 0 && c.BaseRevision > 0 && Exactly(c, false, false, true, false) && c.Gas!.Id != Guid.Empty,
            PermitToWorkOfflineRules.Isolation => c.BaseVersion > 0 && c.BaseRevision > 0 && Exactly(c, false, false, false, true) && c.Isolation!.PointId != Guid.Empty &&
                RiskPolicy.TextShort(c.Isolation.Description) && RiskPolicy.TextShort(c.Isolation.Method) && c.Isolation.AssetId != Guid.Empty,
            _ => false,
        };
    }
    // The business effect through the ordinary PTW command functions (same validation, links, lookups and audited SaveChanges).
    private static Task<RiskOutcome> Apply(HttpContext h, PoseidonDbContext db, TrustedActor writer, Guid vessel, Guid permit, string operation, uint version,
        PermitToWorkOfflinePrivate values, string? permitNo, DateTimeOffset capturedAt, DateTimeOffset now, CancellationToken ct) => operation switch
    {
        PermitToWorkOfflineRules.Create => PermitToWorkEndpoints.Create(h, new(writer, vessel, null, null, new PermitCreateCommand(permit, permitNo!, values.Local!), now, db, ct)),
        PermitToWorkOfflineRules.Edit => PermitToWorkEndpoints.Update(h, new(writer, vessel, permit, null, new PermitUpdateCommand(version, values.Local!), now, db, ct)),
        PermitToWorkOfflineRules.Gas => PermitToWorkEndpoints.Gas(new(writer, vessel, permit, null, new PermitGasCommand(version, values.Gas!.Id, values.Gas.MeasuredAt, values.Gas.Location,
            values.Gas.O2, values.Gas.Lel, values.Gas.H2s, values.Gas.Co, values.Gas.Device, values.Gas.CalibrationDueOn), now, db, ct), capturedAt),
        PermitToWorkOfflineRules.Isolation => PermitToWorkEndpoints.Isolation(new(writer, vessel, permit, null, new PermitIsolationCommand(version, values.Isolation!.PointId, "ADD",
            values.Isolation.Description, values.Isolation.Method, values.Isolation.AssetId), now, db, ct), capturedOffline: true),
        _ => throw new OfflineReplayInvariantException(),
    };
    private static async Task<IResult> Replay(HttpContext h, PoseidonDbContext db, IDbContextTransaction tx, PermitToWorkOfflineEnrollment e)
    {
        var bytes = await Body(h, 262144); var capture = JsonSerializer.Deserialize<PermitToWorkOfflineCapture>(bytes, Json); var now = Now(h); var ct = h.RequestAborted;
        using var parsed = JsonDocument.Parse(bytes, new() { MaxDepth = 16 });
        var capturedText = parsed.RootElement.TryGetProperty("capturedAt", out var at) && at.ValueKind == JsonValueKind.String ? at.GetString() : null;
        if (capture == null || capture.CommandId == Guid.Empty || capture.PermitId == Guid.Empty || capture.ParentCommandId == capture.CommandId || capture.KeyId != e.KeyId ||
            capture.DeviceId != e.DeviceId || capture.PolicyVersion != e.PolicyVersion || capture.PolicyDigest != e.PolicyDigest || capture.SourceVersion != e.SourceVersion ||
            !PermitToWorkOfflineRules.IsOfflineOperation(capture.Operation) || capturedText == null || !(capturedText.EndsWith('Z') || capturedText.EndsWith("+00:00", StringComparison.Ordinal)) ||
            !ValidShape(capture))
            return await Fail(h, 400, "invalid_offline_command");
        var idempotency = h.Request.Headers["Idempotency-Key"]; if (idempotency.Count != 1 || idempotency[0] != capture.CommandId.ToString("D")) return await Fail(h, 400, "invalid_idempotency_key");
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        if (h.Request.Headers["X-Offline-Hash"].Count != 1 || !string.Equals(h.Request.Headers["X-Offline-Hash"], digest, StringComparison.Ordinal)) return await Fail(h, 400, "offline_hash_mismatch");
        if (h.Request.Headers["X-Offline-Signature"].Count != 1 || !OfflineApplicationEndpoints.VerifyKey(e.PublicKey, h.Request.Headers["X-Offline-Signature"], digest)) return await Fail(h, 403, "offline_key_proof_denied");
        // Current PTW write authority on this vessel precedes even receipt recovery (§6): a withdrawn grant is refused, data stays on the device.
        if (Actor(h) is not { } writer || writer.Id != e.ActorId || writer.TenantId != e.TenantId) return await Fail(h, 403, "permission_denied");
        var current = Grants(writer, e.VesselId);
        if (!OfflineLeaseWindows.Allows(current, RequiredGrants) || Authority(writer, e.VesselId) != e.AuthorityDigest) return await Fail(h, 403, "offline_authority_withdrawn");
        if (!CertificateRenewalEndpoints.Human(h, writer)) return await Fail(h, 403, "human_authority_required");
        // Idempotent reconnect: the same key and digest returns the immutable first outcome (no second effect).
        var old = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.CommandId == capture.CommandId, ct);
        if (old != null)
        {
            if (old.Digest != digest) return await Fail(h, 409, "offline_command_reused");
            if (!await Fresh(h, e, e.PublicKey)) return await Fail(h, 403, "permission_denied");
            return await Committed(h, e, () => Results.Content(old.OutcomeJson, "application/json"), human: true, audit: true, resource: old.PermitId);
        }
        if (e.ExpiresAt <= now) return await Fail(h, 409, "offline_recovery_required");
        // OFF-01: the claimed capture time is judged against the issued lease-window history and both authority copies.
        switch (await OfflineLeaseLedger.Judge(db, OfflineLeaseLedger.PermitToWork, e.Id, e.ActorId, e.ExpiresAt, capture.CapturedAt, capture.OffsetMinutes, now, ct,
            RequiredGrants, current, legacyGrants: RequiredGrants))
        {
            case OfflineLeaseJudgement.Inside: break;
            case OfflineLeaseJudgement.OutsideWindow: return await Fail(h, 409, "offline_capture_outside_lease");
            case OfflineLeaseJudgement.AuthorityWithdrawn: return await Fail(h, 403, "offline_authority_withdrawn");
            default: return await Fail(h, 409, "offline_recovery_required");
        }
        var head = await db.WorkPermits.SingleOrDefaultAsync(r => r.Id == capture.PermitId && r.VesselId == e.VesselId, ct);
        PermitToWorkOfflinePrivate values; PermitToWorkOfflineOutcome? parent = null; var operation = capture.Operation;
        uint baseVersion = capture.BaseVersion; var baseRevision = capture.BaseRevision;
        if (capture.Operation == PermitToWorkOfflineRules.Create)
        {
            // A create never conflicts: an existing id is refused (the device keeps its capture for an explicit decision).
            if (head != null || await db.WorkPermits.AnyAsync(r => r.Id == capture.PermitId, ct)) return await Fail(h, 409, "offline_permit_exists");
            values = new(operation, 0, null, capture.Content, null);
        }
        else
        {
            if (head == null) return await Fail(h, 404, "resource_unavailable");
            if (capture.ParentCommandId == null)
            {
                // The base the device edited: its own read (BaseRevision), or for a chained capture what its predecessor left (QA OFF-05 #6).
                var effectiveRevision = capture.BaseRevision; PermitContent? chainedBase = null; var chainedOnConflict = false;
                if (capture.PredecessorCommandId is { } prior)
                {
                    // Chained capture: its effective base is what its predecessor left on the server.
                    var prev = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.CommandId == prior, ct);
                    if (prev == null) return await Fail(h, 409, "offline_predecessor_pending");
                    if (prev.PermitId != capture.PermitId || prev.CapturedAt > capture.CapturedAt.ToUniversalTime()) return await Fail(h, 400, "invalid_offline_command");
                    var chain = OfflineChainRules.Base(prev.Result == PermitToWorkOfflineRules.Committed, prev.ServerVersion, prev.Digest,
                        capture.Operation == PermitToWorkOfflineRules.Edit ? capture.PredecessorDigest : prev.Digest, capture.BaseVersion);
                    if (chain != OfflineChainBase.OwnRead && prev.Operation != PermitToWorkOfflineRules.Create && prev.BaseVersion != capture.BaseVersion)
                        return await Fail(h, 400, "invalid_offline_command");
                    if (chain == OfflineChainBase.PredecessorCommitted) (baseVersion, baseRevision, effectiveRevision) = (prev.ServerVersion, prev.Revision, prev.Revision);
                    else if (chain == OfflineChainBase.PredecessorUnapplied)
                    {
                        // The predecessor left nothing on the server (conflict): this capture conflicts too, and the base it was
                        // built on is the predecessor's own captured content (what the person saw on the device), not the old read.
                        baseVersion = 0; chainedOnConflict = true;
                        var pv = Private(h, e, prev.ProtectedContext); chainedBase = pv.Local ?? pv.Base;
                    }
                }
                // The base revision must be a real revision of this permit (its content is kept for the conflict view).
                var baseRow = await db.WorkPermitEvents.AsNoTracking().Where(x => x.PermitId == head.Id && x.VesselId == e.VesselId && x.Revision == effectiveRevision)
                    .Select(x => x.ContentJson).SingleOrDefaultAsync(ct);
                if (baseRow == null || effectiveRevision > head.Revision || head.Version == baseVersion && head.Revision != baseRevision) return await Fail(h, 409, "offline_conflict_changed");
                values = new(operation, effectiveRevision, chainedOnConflict ? chainedBase : PermitToWorkEndpoints.Content(baseRow), capture.Content,
                    PermitToWorkEndpoints.Content(head.ContentJson), capture.Gas, capture.Isolation);
            }
            else
            {
                parent = await Outcomes(db, e).SingleOrDefaultAsync(o => o.CommandId == capture.ParentCommandId && o.Result == PermitToWorkOfflineRules.MaterialConflict, ct);
                if (parent == null || parent.PermitId != capture.PermitId || parent.Operation != capture.Operation || capture.ExpectedServerVersion != head.Version)
                    return await Fail(h, 409, "offline_conflict_changed");
                if (await Outcomes(db, e).AnyAsync(o => o.ParentCommandId == parent.CommandId, ct)) return await Fail(h, 409, "offline_resolution_exists");
                var retained = Private(h, e, parent.ProtectedContext);
                values = retained with { Server = PermitToWorkEndpoints.Content(head.ContentJson), ReasonCode = capture.ReasonCode };
            }
        }
        var before = head?.State;
        var result = operation == PermitToWorkOfflineRules.Create ? PermitToWorkOfflineRules.Committed
            : PermitToWorkOfflineRules.Result(capture.ParentCommandId != null, capture.Choice, baseVersion, head!.Version);
        uint serverVersion = head?.Version ?? 0; long revision = head?.Revision ?? 0; var state = before ?? PermitToWorkPolicy.Draft;
        if (result == PermitToWorkOfflineRules.Committed)
        {
            if (!PermitToWorkOfflineRules.StateAllows(operation, before)) return await Fail(h, 409, "permit_state_locked");
            if (!ReplayRights(writer, e.VesselId) || operation == PermitToWorkOfflineRules.Gas && !PermitToWorkEndpoints.CanRecordGas(writer, e.VesselId))
                return await Fail(h, 403, "offline_authority_withdrawn");
            var applied = await Apply(h, db, writer, e.VesselId, capture.PermitId, operation, head?.Version ?? 0, values, capture.PermitNo,
                (parent?.CapturedAt ?? capture.CapturedAt).ToUniversalTime(), now, ct);
            if (applied.Status != 200) return await Fail(h, applied.Status, applied.Code ?? "invalid_request");
            var after = await db.WorkPermits.SingleAsync(r => r.Id == capture.PermitId && r.VesselId == e.VesselId, ct);
            // Defense in depth: an offline replay never changes the workflow state (never ISSUED/ACTIVE/approval).
            if (after.State != PermitToWorkOfflineRules.StateAfter(operation, before)) throw new OfflineReplayInvariantException();
            serverVersion = after.Version; revision = after.Revision; state = after.State;
        }
        var outcome = new PermitToWorkOfflineResult(capture.CommandId, operation, result, capture.PermitId, capture.BaseVersion, serverVersion, revision, state, capture.ParentCommandId, now);
        var outcomeJson = JsonSerializer.Serialize(outcome, Json);
        db.PermitToWorkOfflineOutcomes.Add(new() { TenantId = e.TenantId, ActorId = e.ActorId, CommandId = capture.CommandId, EnrollmentId = e.Id, VesselId = e.VesselId,
            PermitId = capture.PermitId, Operation = operation, ParentCommandId = capture.ParentCommandId, Digest = digest, Result = result, BaseVersion = capture.BaseVersion,
            ServerVersion = serverVersion, Revision = revision, OutcomeJson = outcomeJson, ProtectedContext = Protect(h, e, values),
            CapturedAt = capture.CapturedAt.ToUniversalTime(), ReceivedAt = now });
        await db.SaveChangesAsync(ct);
        if (!await Fresh(h, e, e.PublicKey, captureLease: true) || !Human(h, e)) return await Fail(h, 403, "permission_denied");
        await tx.CommitAsync(ct);
        return await Committed(h, e, () => Results.Content(outcomeJson, "application/json"), human: true, audit: true, resource: capture.PermitId);
    }
    private static async Task<IResult> History(Guid enrollment, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var gate = await Gate(h, db, true, true); if (gate.Actor == null) return await Fail(h, 404, "resource_unavailable");
        var e = await Enrollments(db, gate.Actor.Id, gate.Vessel).AsNoTracking().SingleOrDefaultAsync(x => x.Id == enrollment, h.RequestAborted);
        if (e == null || !Matches(h, e, Policy(h, gate.Vessel), Now(h))) return await Fail(h, 403, "offline_policy_denied");
        Query(h, true, out _, out var offset);
        var rows = await Outcomes(db, e).AsNoTracking().OrderByDescending(o => o.ReceivedAt).ThenBy(o => o.CommandId).Skip(offset).Take(26).Select(o => o.OutcomeJson).ToArrayAsync(h.RequestAborted);
        if (!await Fresh(h, e, e.PublicKey)) return await Fail(h, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Read, "Success", resourceId: e.Id);
        return Results.Ok(new { items = rows.Take(25).Select(s => JsonSerializer.Deserialize<PermitToWorkOfflineResult>(s, Json)), offset, hasMore = rows.Length > 25 });
    }
    private static async Task<IResult> Conflict(Guid enrollment, Guid command, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var gate = await Gate(h, db, true); if (gate.Actor == null) return await Fail(h, 404, "resource_unavailable");
        var e = await Enrollments(db, gate.Actor.Id, gate.Vessel).AsNoTracking().SingleOrDefaultAsync(x => x.Id == enrollment, h.RequestAborted);
        if (e == null || !Matches(h, e, Policy(h, gate.Vessel), Now(h))) return await Fail(h, 403, "offline_policy_denied");
        var outcome = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.CommandId == command && o.Result == PermitToWorkOfflineRules.MaterialConflict, h.RequestAborted);
        if (outcome == null) return await Fail(h, 404, "resource_unavailable");
        var head = await db.WorkPermits.AsNoTracking().SingleOrDefaultAsync(r => r.Id == outcome.PermitId && r.VesselId == e.VesselId, h.RequestAborted);
        if (head == null) return await Fail(h, 404, "resource_unavailable");
        var retained = Private(h, e, outcome.ProtectedContext); var server = PermitToWorkEndpoints.Content(head.ContentJson);
        var resolved = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.ParentCommandId == command, h.RequestAborted);
        if (!await Fresh(h, e, e.PublicKey)) return await Fail(h, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Read, "Success", resourceId: outcome.PermitId);
        // Applying the captured value is offered only while the permit state still admits that offline write.
        string[] choices = resolved != null || !Human(h, e) ? [] : PermitToWorkOfflineRules.StateAllows(outcome.Operation, head.State)
            ? [PermitToWorkOfflineRules.KeepServer, PermitToWorkOfflineRules.UseCaptured] : [PermitToWorkOfflineRules.KeepServer];
        return Results.Ok(new PermitToWorkOfflineConflictDto(command, enrollment, outcome.PermitId, outcome.Operation, head.Version, head.Revision, head.State,
            retained.Base, retained.Local, server, retained.Gas, retained.Isolation, choices,
            resolved == null ? null : JsonSerializer.Deserialize<PermitToWorkOfflineResult>(resolved.OutcomeJson, Json)));
    }
}
