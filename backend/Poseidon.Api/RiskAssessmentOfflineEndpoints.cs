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

public sealed record RiskAssessmentOfflineContextDto(Guid Id, Guid TenantId, Guid ActorId, Guid VesselId, Guid DeviceId, Guid KeyId, string Challenge, string PolicyVersion,
    string PolicyDigest, string AuthorityDigest, string SourceVersion, string[] Operations, string[] AllowedParts, DateTimeOffset ServerTime, DateTimeOffset ExpiresAt,
    DateTimeOffset RetainUntil, int MaxRecords, int MaxEncryptedBytes, int MaxDeviceRecords, int MaxDeviceEncryptedBytes)
{ public override string ToString() => nameof(RiskAssessmentOfflineContextDto); }
// BaseVersion/BaseRevision = the assessment head the device last read (0/0 for a create). A resolution (ParentCommandId) carries
// no values: the captured values are taken from the recorded conflict, never re-sent. PredecessorCommandId chains several
// offline edits of one assessment made against the same read (409 offline_predecessor_pending until that predecessor is
// recorded). PredecessorDigest (QA OFF-06 #1) is the X-Offline-Hash of the predecessor's signed body: the device declares that
// its content was edited from the predecessor's captured content. Only then is the predecessor's committed outcome the base
// (a conflicted predecessor makes this one a conflict too); otherwise the capture is judged against its own read and a moved
// head is a MaterialConflict (OfflineChainRules). Content holds the hazard rows and their control measures; Links are
// re-pinned by the ordinary command.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskAssessmentOfflineCapture(Guid CommandId, Guid AssessmentId, Guid KeyId, Guid DeviceId, string PolicyVersion, string PolicyDigest, string SourceVersion,
    string Operation, uint BaseVersion, long BaseRevision, DateTimeOffset CapturedAt, int OffsetMinutes, string? AssessmentNo = null, RiskAssessmentContent? Content = null,
    RiskLinkRequest[]? Links = null, Guid? ParentCommandId = null, uint? ExpectedServerVersion = null, string? Choice = null, string? ReasonCode = null, Guid? PredecessorCommandId = null,
    string? PredecessorDigest = null)
{ public override string ToString() => nameof(RiskAssessmentOfflineCapture); }
// State = the assessment state after the replay (never changed by it; DRAFT for a created assessment). ApprovedRevision is
// never set by a replay (null for every assessment an offline edit may touch).
public sealed record RiskAssessmentOfflineResult(Guid CommandId, string Operation, string Result, Guid AssessmentId, uint BaseVersion, uint ServerVersion, long Revision, string State,
    Guid? ParentCommandId, DateTimeOffset ReceivedAt);
internal sealed record RiskAssessmentOfflinePrivate(string Operation, long BaseRevision, RiskAssessmentContent? Base = null, RiskAssessmentContent? Local = null,
    RiskAssessmentContent? Server = null, RiskLinkRequest[]? BaseLinks = null, RiskLinkRequest[]? LocalLinks = null, RiskLinkRequest[]? ServerLinks = null,
    string? AssessmentNo = null, string? ReasonCode = null)
{ public override string ToString() => nameof(RiskAssessmentOfflinePrivate); }
// Base = what the capture was made against (for a chained capture: what its committed predecessor left on the server).
public sealed record RiskAssessmentOfflineConflictDto(Guid CommandId, Guid EnrollmentId, Guid AssessmentId, string Operation, uint CurrentVersion, long CurrentRevision, string State,
    RiskAssessmentContent? Base, RiskAssessmentContent? Captured, RiskAssessmentContent? Server, RiskLinkRequest[] BaseLinks, RiskLinkRequest[] CapturedLinks,
    RiskLinkRequest[] ServerLinks, string[] Choices, RiskAssessmentOfflineResult? Resolved);

// OFF-06 (RAD-001-AC3): /api/v1/risk-assessment-offline?vesselId=. Same enrollment / P-256 key proof / signed idempotent replay
// protocol as the permit-to-work offline namespace (OFF-05). A replay re-checks tenant, vessel, current risk write authority
// (403 offline_authority_withdrawn), human actor, policy fingerprint and the issued lease window of the claimed capture time
// (409 offline_capture_outside_lease) on the server. The same command key and digest returns the immutable first outcome; the
// same key with another body is 409 offline_command_reused. A capture against an assessment that changed since its base
// version is a MaterialConflict listed in the conflict center and resolved only by a reasoned human command (keepServer /
// useCaptured). A replay never submits, approves, returns, amends or acknowledges an assessment and never states a new
// control effectiveness PASS (422 offline_effectiveness_online). A replay whose own state guard trips writes nothing and
// answers 409 offline_replay_refused with an audit entry.
public static class RiskAssessmentOfflineEndpoints
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNameCaseInsensitive = false, MaxDepth = 16, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private const string Read = "RiskAssessmentOfflineRead", Request = "RiskAssessmentOfflineRequest";
    // Allowlisted grant codes; together they are exactly ReplayRights for one vessel (never hse.risk.approve).
    internal static readonly string[] RequiredGrants = ["hse.risk.read", "hse.risk.write", "read", "vessel.edit", "write.attribution"];

    public static void MapRiskAssessmentOffline(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/risk-assessment-offline").RequireAuthorization("DirectoryRead");
        g.MapGet("", Inventory).WithName("RiskAssessmentOfflineInventory");
        g.MapPost("", Enroll).WithName("RiskAssessmentOfflineEnroll").Produces<RiskAssessmentOfflineContextDto>();
        g.MapPost("/{enrollment:guid}/{action}", Action).WithName("RiskAssessmentOfflineAction");
        g.MapGet("/{enrollment:guid}/history", History).WithName("RiskAssessmentOfflineHistory");
        g.MapGet("/{enrollment:guid}/conflicts/{command:guid}", Conflict).WithName("RiskAssessmentOfflineConflict").Produces<RiskAssessmentOfflineConflictDto>();
    }
    private static TrustedActor? Actor(HttpContext h) => RiskCommands.Actor(h);
    private static DateTimeOffset Now(HttpContext h) { var now = RiskCommands.Now(h).ToUniversalTime(); return now.AddTicks(-(now.Ticks % 10)); }
    private static RiskAssessmentOfflinePolicy? Policy(HttpContext h, Guid vessel) => Actor(h) is { } a ? OfflineTenantPolicy.Apply(h, a.TenantId, OfflinePolicySettingsPolicy.RiskAssessment, h.RequestServices.GetRequiredService<RiskAssessmentOfflineSettings>().For(a.TenantId, a.Id, vessel, Now(h))) : null;
    // Shared with the sync reconciliation: identical ordinary risk write rights for the vessel (visibility checked separately).
    internal static bool ReplayRights(TrustedActor? a, Guid vessel) => RiskAssessmentEndpoints.CanWrite(a, vessel);
    internal static string[] Grants(TrustedActor? a, Guid vessel)
    {
        if (a == null) return [];
        var grants = new List<string>();
        if (a.CanRead) grants.Add("read");
        if (a.HasWriteAttribution) grants.Add("write.attribution");
        if (a.Permissions.Contains("hse.risk.read")) grants.Add("hse.risk.read");
        if (a.Permissions.Contains("hse.risk.write")) grants.Add("hse.risk.write");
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
    // write=false: the ordinary risk read right and vessel scope only. Replay deliberately passes this read gate so that a
    // withdrawn write authority is reported as offline_authority_withdrawn (data retained on the device), not as a 404.
    private static async Task<(TrustedActor? Actor, Guid Vessel)> Gate(HttpContext h, PoseidonDbContext db, bool write, bool paging = false)
    {
        if (!Query(h, paging, out var vessel, out _)) return (null, Guid.Empty);
        var a = Actor(h); if (!RiskAssessmentEndpoints.CanRead(a) || write && !ReplayRights(a, vessel) || db.TenantId != a!.TenantId) return (null, Guid.Empty);
        if (!await a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, h.RequestAborted)) return (null, Guid.Empty);
        return (a, vessel);
    }
    private static bool Human(HttpContext h, RiskAssessmentOfflineEnrollment e) => Actor(h) is { } a && a.Id == e.ActorId && a.TenantId == e.TenantId && CertificateRenewalEndpoints.Human(h, a);
    private static bool PolicyMatches(RiskAssessmentOfflineEnrollment e, RiskAssessmentOfflinePolicy? p, DateTimeOffset now) => p != null && e.RevokedAt == null && now < e.RetainUntil &&
        e.PolicyVersion == p.Version && e.PolicyDigest == p.Fingerprint() && e.SourceVersion == p.SourceVersion;
    private static bool Matches(HttpContext h, RiskAssessmentOfflineEnrollment e, RiskAssessmentOfflinePolicy? p, DateTimeOffset now) => PolicyMatches(e, p, now) &&
        Actor(h) is { } a && a.Id == e.ActorId && a.TenantId == e.TenantId && ReplayRights(a, e.VesselId) && e.AuthorityDigest == Authority(a, e.VesselId);
    internal static bool EnrollmentCurrent(HttpContext h, RiskAssessmentOfflineEnrollment e) => Matches(h, e, Policy(h, e.VesselId), Now(h));
    // Revocation/key binding observed in a NEW trusted tenant context together with vessel visibility.
    private static async Task<bool> Fresh(HttpContext h, RiskAssessmentOfflineEnrollment expected, string? publicKey, bool privateAccess = true, bool captureLease = false)
    {
        await using var scope = h.RequestServices.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<ActorResolver>(); var a = resolver.Resolve(h.User);
        if (a == null || a.Id != expected.ActorId || a.TenantId != expected.TenantId || !ReplayRights(a, expected.VesselId) || Authority(a, expected.VesselId) != expected.AuthorityDigest) return false;
        PoseidonDbContext db; try { db = scope.ServiceProvider.GetRequiredService<PoseidonDbContext>(); } catch (UnauthorizedAccessException) { return false; }
        if (db.TenantId != expected.TenantId) return false;
        var vessels = a.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == expected.VesselId);
        var fresh = await db.RiskAssessmentOfflineEnrollments.AsNoTracking().Where(e => e.Id == expected.Id && e.ActorId == expected.ActorId && e.VesselId == expected.VesselId && vessels.Any())
            .SingleOrDefaultAsync(h.RequestAborted);
        if (fresh == null || fresh.DeviceId != expected.DeviceId || fresh.KeyId != expected.KeyId || fresh.PublicKey != publicKey || fresh.Challenge != expected.Challenge ||
            fresh.PolicyVersion != expected.PolicyVersion || fresh.PolicyDigest != expected.PolicyDigest || fresh.AuthorityDigest != expected.AuthorityDigest ||
            fresh.SourceVersion != expected.SourceVersion || fresh.CreatedAt != expected.CreatedAt || fresh.RetainUntil != expected.RetainUntil) return false;
        var live = resolver.Resolve(h.User);
        return live != null && live.Id == expected.ActorId && ReplayRights(live, expected.VesselId) && Authority(live, expected.VesselId) == expected.AuthorityDigest &&
            (!privateAccess || Matches(h, fresh, Policy(h, expected.VesselId), Now(h)) && (!captureLease || Now(h) < fresh.ExpiresAt));
    }
    private static async Task<IResult> Committed(HttpContext h, RiskAssessmentOfflineEnrollment e, Func<IResult> response, bool privateAccess = true, bool captureLease = false,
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
    private static IDataProtector Protector(HttpContext h, RiskAssessmentOfflineEnrollment e) => h.RequestServices.GetRequiredService<IDataProtectionProvider>()
        .CreateProtector("Poseidon.RiskAssessmentOffline.Private.v1", e.TenantId.ToString("D"), e.ActorId.ToString("D"), e.VesselId.ToString("D"), e.Id.ToString("D"),
            e.PolicyDigest, e.AuthorityDigest, e.SourceVersion);
    private static string Protect(HttpContext h, RiskAssessmentOfflineEnrollment e, RiskAssessmentOfflinePrivate value) => Protector(h, e).Protect(JsonSerializer.Serialize(value, Json));
    private static RiskAssessmentOfflinePrivate Private(HttpContext h, RiskAssessmentOfflineEnrollment e, string value) => JsonSerializer.Deserialize<RiskAssessmentOfflinePrivate>(Protector(h, e).Unprotect(value), Json)!;
    private static IQueryable<RiskAssessmentOfflineEnrollment> Enrollments(PoseidonDbContext db, Guid actor, Guid vessel) => db.RiskAssessmentOfflineEnrollments.Where(e => e.ActorId == actor && e.VesselId == vessel);
    private static IQueryable<RiskAssessmentOfflineOutcome> Outcomes(PoseidonDbContext db, RiskAssessmentOfflineEnrollment e) =>
        db.RiskAssessmentOfflineOutcomes.Where(o => o.ActorId == e.ActorId && o.EnrollmentId == e.Id && o.VesselId == e.VesselId);
    private static void Event(PoseidonDbContext db, RiskAssessmentOfflineEnrollment e, string action, DateTimeOffset now) => db.RiskAssessmentOfflineLifecycles.Add(new() {
        TenantId = e.TenantId, Id = Guid.NewGuid(), EnrollmentId = e.Id, ActorId = e.ActorId, VesselId = e.VesselId, Action = action, RecordedAt = now });
    // Lease window with its issued authority snapshot (same audited SaveChanges as the lifecycle event).
    private static void IssueWindow(PoseidonDbContext db, RiskAssessmentOfflineEnrollment e, TrustedActor a, DateTimeOffset now) =>
        OfflineLeaseLedger.Issue(db, OfflineLeaseLedger.RiskAssessment, e.TenantId, e.Id, e.ActorId, e.VesselId, now, e.ExpiresAt, e.AuthorityDigest, Grants(a, e.VesselId));
    private static RiskAssessmentOfflineContextDto Context(HttpContext h, RiskAssessmentOfflineEnrollment e, RiskAssessmentOfflinePolicy p) => new(e.Id, e.TenantId, e.ActorId, e.VesselId,
        e.DeviceId, e.KeyId, e.Challenge, e.PolicyVersion, e.PolicyDigest, e.AuthorityDigest, e.SourceVersion, RiskAssessmentOfflineRules.Operations, p.Fields.Select(f => f.Key).ToArray(),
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
        IDbContextTransaction? tx = null; RiskAssessmentOfflineEnrollment? committed = null;
        try
        {
            tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, h.RequestAborted);
            if (await Enrollments(db, gate.Actor.Id, gate.Vessel).CountAsync(e => e.RevokedAt == null, h.RequestAborted) >= p.MaxEnrollments) return await Fail(h, 409, "enrollment_limit");
            var now = Now(h); var e = new RiskAssessmentOfflineEnrollment { TenantId = gate.Actor.TenantId, ActorId = gate.Actor.Id, VesselId = gate.Vessel, Id = Guid.NewGuid(),
                DeviceId = Guid.NewGuid(), KeyId = Guid.NewGuid(), Challenge = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)), PolicyVersion = p.Version, PolicyDigest = p.Fingerprint(),
                AuthorityDigest = Authority(gate.Actor, gate.Vessel), SourceVersion = p.SourceVersion, CreatedAt = now, ExpiresAt = new[] { now.AddSeconds(p.LeaseSeconds), p.ExpiresAt }.Min(),
                RetainUntil = now.AddSeconds(p.RetentionSeconds) };
            db.RiskAssessmentOfflineEnrollments.Add(e); Event(db, e, "Enrolled", now); IssueWindow(db, e, gate.Actor, now);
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
        IDbContextTransaction? tx = null; RiskAssessmentOfflineEnrollment? committed = null; RiskAssessmentOfflinePolicy? committedPolicy = null;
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
                    await OfflineLeaseLedger.PreserveLegacyWindow(db, OfflineLeaseLedger.RiskAssessment, e.TenantId, e.Id, e.ActorId, e.VesselId, e.ExpiresAt, e.AuthorityDigest, h.RequestAborted);
                    e.ExpiresAt = new[] { now.AddSeconds(p!.LeaseSeconds), p.ExpiresAt, e.RetainUntil }.Min(); Event(db, e, "Renewed", now); IssueWindow(db, e, gate.Actor, now);
                }
                else
                {
                    if (e.ExpiresAt <= now) return await Fail(h, 403, "reauthorization_required");
                    var key = JsonSerializer.Deserialize<OfflineKeyEnrollment>(await Body(h, 1024), Json);
                    if (key == null || !OfflineApplicationEndpoints.VerifyKey(key.PublicKey, key.Proof, $"risk-assessment/{e.VesselId:D}/{e.Id:D}/{e.KeyId:D}/{e.Challenge}") || e.PublicKey != null && e.PublicKey != key.PublicKey)
                        return await Fail(h, 403, "invalid_key_enrollment");
                    if (e.PublicKey == null) { e.PublicKey = key.PublicKey; Event(db, e, "KeyEnrolled", now); }
                }
            }
            await db.SaveChangesAsync(h.RequestAborted);
            if (action is "renew" or "key" && !await Fresh(h, e, originalKey, privateAccess: true, captureLease: action == "key")) return await Fail(h, 403, "permission_denied");
            await tx.CommitAsync(h.RequestAborted); committed = e; committedPolicy = p;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException) { return await Fail(h, 400, "invalid_request"); }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || PostgresFailure.IsDatabase(ex)) { db.ChangeTracker.Clear(); return await Failure(h, ex); }
        // QA OFF-05 (c): a replay state guard or a storage guard that trips is a closed, audited refusal (nothing committed), never an unhandled 500.
        catch (InvalidOperationException) when (replay) { db.ChangeTracker.Clear(); return await Fail(h, 409, "offline_replay_refused"); }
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

    // The closed shape of each offline operation; a resolution carries no values.
    private static bool ValidShape(RiskAssessmentOfflineCapture c)
    {
        if (c.PredecessorCommandId != null && (c.ParentCommandId != null || c.Operation == RiskAssessmentOfflineRules.Create || c.PredecessorCommandId == Guid.Empty ||
            c.PredecessorCommandId == c.CommandId)) return false;
        if (c.PredecessorDigest != null && (c.PredecessorCommandId == null || !OfflineChainRules.ValidDigest(c.PredecessorDigest))) return false;
        if (c.ParentCommandId != null)
            return c.Operation == RiskAssessmentOfflineRules.Edit && c.AssessmentNo == null && c.Content == null && c.Links == null && c.ExpectedServerVersion is > 0 &&
                c.BaseVersion == c.ExpectedServerVersion && RiskAssessmentOfflineRules.ValidChoice(c.Choice, c.ReasonCode);
        if (c.ExpectedServerVersion != null || c.Choice != null || c.ReasonCode != null || c.Links == null || c.Links.Length > RiskPolicy.MaxLinks ||
            c.Links.Any(l => l == null || l.Id == Guid.Empty || !RiskPolicy.LinkKinds.Contains(l.Kind)) || !RiskPolicy.ValidDraft(c.Content)) return false;
        return c.Operation switch
        {
            RiskAssessmentOfflineRules.Create => c.BaseVersion == 0 && c.BaseRevision == 0 && RiskPolicy.TextShort(c.AssessmentNo) && c.AssessmentNo!.Length <= 50,
            RiskAssessmentOfflineRules.Edit => c.BaseVersion > 0 && c.BaseRevision > 0 && c.AssessmentNo == null,
            _ => false,
        };
    }
    private static RiskLinkRequest[] Requests(RiskLinkPin[] pins) => [.. pins.Select(p => new RiskLinkRequest(p.Kind, p.Id))];
    // The business effect through the ordinary risk command functions (same validation, link pinning, people and method lookups, audited SaveChanges).
    private static Task<RiskOutcome> Apply(HttpContext h, PoseidonDbContext db, TrustedActor writer, Guid vessel, Guid assessment, string operation, uint version,
        RiskAssessmentOfflinePrivate values, DateTimeOffset now, CancellationToken ct) => operation switch
    {
        RiskAssessmentOfflineRules.Create => RiskAssessmentEndpoints.Create(h, new(writer, vessel, null, null,
            new RiskAssessmentCreateCommand(assessment, values.AssessmentNo!, values.Local!, values.LocalLinks!), now, db, ct)),
        RiskAssessmentOfflineRules.Edit => RiskAssessmentEndpoints.Update(h, new(writer, vessel, assessment, null,
            new RiskAssessmentUpdateCommand(version, values.Local!, values.LocalLinks!), now, db, ct)),
        _ => throw new InvalidOperationException("Unsupported offline risk assessment operation."),
    };
    private static async Task<IResult> Replay(HttpContext h, PoseidonDbContext db, IDbContextTransaction tx, RiskAssessmentOfflineEnrollment e)
    {
        var bytes = await Body(h, 262144); var capture = JsonSerializer.Deserialize<RiskAssessmentOfflineCapture>(bytes, Json); var now = Now(h); var ct = h.RequestAborted;
        using var parsed = JsonDocument.Parse(bytes, new() { MaxDepth = 16 });
        var capturedText = parsed.RootElement.TryGetProperty("capturedAt", out var at) && at.ValueKind == JsonValueKind.String ? at.GetString() : null;
        if (capture == null || capture.CommandId == Guid.Empty || capture.AssessmentId == Guid.Empty || capture.ParentCommandId == capture.CommandId || capture.KeyId != e.KeyId ||
            capture.DeviceId != e.DeviceId || capture.PolicyVersion != e.PolicyVersion || capture.PolicyDigest != e.PolicyDigest || capture.SourceVersion != e.SourceVersion ||
            !RiskAssessmentOfflineRules.IsOfflineOperation(capture.Operation) || capturedText == null || !(capturedText.EndsWith('Z') || capturedText.EndsWith("+00:00", StringComparison.Ordinal)) ||
            !ValidShape(capture))
            return await Fail(h, 400, "invalid_offline_command");
        var idempotency = h.Request.Headers["Idempotency-Key"]; if (idempotency.Count != 1 || idempotency[0] != capture.CommandId.ToString("D")) return await Fail(h, 400, "invalid_idempotency_key");
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        if (h.Request.Headers["X-Offline-Hash"].Count != 1 || !string.Equals(h.Request.Headers["X-Offline-Hash"], digest, StringComparison.Ordinal)) return await Fail(h, 400, "offline_hash_mismatch");
        if (h.Request.Headers["X-Offline-Signature"].Count != 1 || !OfflineApplicationEndpoints.VerifyKey(e.PublicKey, h.Request.Headers["X-Offline-Signature"], digest)) return await Fail(h, 403, "offline_key_proof_denied");
        // Current risk write authority on this vessel precedes even receipt recovery (§6): a withdrawn grant is refused, data stays on the device.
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
            return await Committed(h, e, () => Results.Content(old.OutcomeJson, "application/json"), human: true, audit: true, resource: old.AssessmentId);
        }
        if (e.ExpiresAt <= now) return await Fail(h, 409, "offline_recovery_required");
        // OFF-01: the claimed capture time is judged against the issued lease-window history and both authority copies.
        switch (await OfflineLeaseLedger.Judge(db, OfflineLeaseLedger.RiskAssessment, e.Id, e.ActorId, e.ExpiresAt, capture.CapturedAt, capture.OffsetMinutes, now, ct,
            RequiredGrants, current, legacyGrants: RequiredGrants))
        {
            case OfflineLeaseJudgement.Inside: break;
            case OfflineLeaseJudgement.OutsideWindow: return await Fail(h, 409, "offline_capture_outside_lease");
            case OfflineLeaseJudgement.AuthorityWithdrawn: return await Fail(h, 403, "offline_authority_withdrawn");
            default: return await Fail(h, 409, "offline_recovery_required");
        }
        var head = await db.RiskAssessments.SingleOrDefaultAsync(r => r.Id == capture.AssessmentId && r.VesselId == e.VesselId, ct);
        RiskAssessmentOfflinePrivate values; RiskAssessmentOfflineOutcome? parent = null; var operation = capture.Operation;
        uint baseVersion = capture.BaseVersion; var baseRevision = capture.BaseRevision;
        if (capture.Operation == RiskAssessmentOfflineRules.Create)
        {
            // A create never conflicts: an existing id is refused (the device keeps its capture for an explicit decision).
            if (head != null || await db.RiskAssessments.AnyAsync(r => r.Id == capture.AssessmentId, ct)) return await Fail(h, 409, "offline_assessment_exists");
            if (RiskAssessmentOfflineRules.NewEffectivenessClaims(null, capture.Content).Length > 0) return await Fail(h, 422, "offline_effectiveness_online");
            values = new(operation, 0, null, capture.Content, null, null, capture.Links, null, capture.AssessmentNo);
        }
        else
        {
            if (head == null) return await Fail(h, 404, "resource_unavailable");
            if (capture.ParentCommandId == null)
            {
                RiskAssessmentOfflinePrivate? unapplied = null;
                if (capture.PredecessorCommandId is { } prior)
                {
                    // Chained capture (QA OFF-06 #1/#2): built on its predecessor only when it declares the predecessor's digest and
                    // the predecessor is newer than its own read; otherwise it stands on its own read (a moved head conflicts).
                    var prev = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.CommandId == prior, ct);
                    if (prev == null) return await Fail(h, 409, "offline_predecessor_pending");
                    if (prev.AssessmentId != capture.AssessmentId || prev.CapturedAt > capture.CapturedAt.ToUniversalTime()) return await Fail(h, 400, "invalid_offline_command");
                    var chain = OfflineChainRules.Base(prev.Result == RiskAssessmentOfflineRules.Committed, prev.ServerVersion, prev.Digest, capture.PredecessorDigest, capture.BaseVersion);
                    if (chain != OfflineChainBase.OwnRead && prev.Operation != RiskAssessmentOfflineRules.Create && prev.BaseVersion != capture.BaseVersion)
                        return await Fail(h, 400, "invalid_offline_command");
                    if (chain == OfflineChainBase.PredecessorCommitted) (baseVersion, baseRevision) = (prev.ServerVersion, prev.Revision);
                    // The predecessor's content never reached the server: conflict, with what the person edited from as the base.
                    else if (chain == OfflineChainBase.PredecessorUnapplied) { baseVersion = 0; unapplied = Private(h, e, prev.ProtectedContext); }
                }
                // The read the device edited must be a real revision of this assessment.
                var revisions = db.RiskAssessmentRevisions.AsNoTracking().Where(x => x.AssessmentId == head.Id && x.VesselId == e.VesselId);
                var read = await revisions.Where(x => x.Revision == capture.BaseRevision).Select(x => new { x.ContentJson, x.LinksJson }).SingleOrDefaultAsync(ct);
                if (read == null || capture.BaseRevision > head.Revision || head.Version == baseVersion && head.Revision != baseRevision) return await Fail(h, 409, "offline_conflict_changed");
                // A control effectiveness PASS the device's read did not state is the residual-risk acceptance basis: online only.
                if (RiskAssessmentOfflineRules.NewEffectivenessClaims(RiskAssessmentEndpoints.Content(read.ContentJson), capture.Content).Length > 0)
                    return await Fail(h, 422, "offline_effectiveness_online");
                // The conflict base is what the capture effectively stands on (QA OFF-05 d): for a chained capture, its committed predecessor's revision.
                var effective = baseRevision == capture.BaseRevision ? read
                    : await revisions.Where(x => x.Revision == baseRevision).Select(x => new { x.ContentJson, x.LinksJson }).SingleOrDefaultAsync(ct) ?? read;
                values = new(operation, baseRevision, unapplied?.Local ?? RiskAssessmentEndpoints.Content(effective.ContentJson), capture.Content, RiskAssessmentEndpoints.Content(head.ContentJson),
                    unapplied?.LocalLinks ?? Requests(RiskAssessmentEndpoints.Links(effective.LinksJson)), capture.Links, Requests(RiskAssessmentEndpoints.Links(head.LinksJson)));
            }
            else
            {
                parent = await Outcomes(db, e).SingleOrDefaultAsync(o => o.CommandId == capture.ParentCommandId && o.Result == RiskAssessmentOfflineRules.MaterialConflict, ct);
                if (parent == null || parent.AssessmentId != capture.AssessmentId || parent.Operation != capture.Operation || capture.ExpectedServerVersion != head.Version)
                    return await Fail(h, 409, "offline_conflict_changed");
                if (await Outcomes(db, e).AnyAsync(o => o.ParentCommandId == parent.CommandId, ct)) return await Fail(h, 409, "offline_resolution_exists");
                var retained = Private(h, e, parent.ProtectedContext); var server = RiskAssessmentEndpoints.Content(head.ContentJson);
                // QA OFF-06 #5: applying the captured copy never states a PASS that the current server copy does not state (the
                // server may have withdrawn it since the base), nor one its base did not state.
                if (capture.Choice == RiskAssessmentOfflineRules.UseCaptured &&
                    RiskAssessmentOfflineRules.ResolutionClaims(retained.Base, retained.Local, server).Length > 0)
                    return await Fail(h, 422, "offline_effectiveness_online");
                values = retained with { Server = server, ServerLinks = Requests(RiskAssessmentEndpoints.Links(head.LinksJson)), ReasonCode = capture.ReasonCode };
            }
        }
        var before = head?.State; var approvedBefore = head?.ApprovedRevision;
        var result = operation == RiskAssessmentOfflineRules.Create ? RiskAssessmentOfflineRules.Committed
            : RiskAssessmentOfflineRules.Result(capture.ParentCommandId != null, capture.Choice, baseVersion, head!.Version);
        uint serverVersion = head?.Version ?? 0; long revision = head?.Revision ?? 0; var state = before ?? RiskPolicy.Draft;
        if (result == RiskAssessmentOfflineRules.Committed)
        {
            if (!RiskAssessmentOfflineRules.StateAllows(operation, before)) return await Fail(h, 409, "assessment_state_locked");
            if (!ReplayRights(writer, e.VesselId)) return await Fail(h, 403, "offline_authority_withdrawn");
            var applied = await Apply(h, db, writer, e.VesselId, capture.AssessmentId, operation, head?.Version ?? 0, values, now, ct);
            if (applied.Status != 200) { db.ChangeTracker.Clear(); return await Fail(h, applied.Status, applied.Code ?? "invalid_request"); }
            var after = await db.RiskAssessments.SingleAsync(r => r.Id == capture.AssessmentId && r.VesselId == e.VesselId, ct);
            // Defense in depth: an offline replay never changes the assessment state or its approval.
            if (after.State != RiskAssessmentOfflineRules.StateAfter(operation, before) || after.ApprovedRevision != approvedBefore || after.SubmittedBy != null)
                throw new InvalidOperationException("An offline risk assessment replay must not change the assessment state or approval.");
            serverVersion = after.Version; revision = after.Revision; state = after.State;
        }
        var outcome = new RiskAssessmentOfflineResult(capture.CommandId, operation, result, capture.AssessmentId, capture.BaseVersion, serverVersion, revision, state, capture.ParentCommandId, now);
        var outcomeJson = JsonSerializer.Serialize(outcome, Json);
        db.RiskAssessmentOfflineOutcomes.Add(new() { TenantId = e.TenantId, ActorId = e.ActorId, CommandId = capture.CommandId, EnrollmentId = e.Id, VesselId = e.VesselId,
            AssessmentId = capture.AssessmentId, Operation = operation, ParentCommandId = capture.ParentCommandId, Digest = digest, Result = result, BaseVersion = capture.BaseVersion,
            ServerVersion = serverVersion, Revision = revision, OutcomeJson = outcomeJson, ProtectedContext = Protect(h, e, values),
            CapturedAt = capture.CapturedAt.ToUniversalTime(), ReceivedAt = now });
        await db.SaveChangesAsync(ct);
        if (!await Fresh(h, e, e.PublicKey, captureLease: true) || !Human(h, e)) return await Fail(h, 403, "permission_denied");
        await tx.CommitAsync(ct);
        return await Committed(h, e, () => Results.Content(outcomeJson, "application/json"), human: true, audit: true, resource: capture.AssessmentId);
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
        return Results.Ok(new { items = rows.Take(25).Select(s => JsonSerializer.Deserialize<RiskAssessmentOfflineResult>(s, Json)), offset, hasMore = rows.Length > 25 });
    }
    private static async Task<IResult> Conflict(Guid enrollment, Guid command, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var gate = await Gate(h, db, true); if (gate.Actor == null) return await Fail(h, 404, "resource_unavailable");
        var e = await Enrollments(db, gate.Actor.Id, gate.Vessel).AsNoTracking().SingleOrDefaultAsync(x => x.Id == enrollment, h.RequestAborted);
        if (e == null || !Matches(h, e, Policy(h, gate.Vessel), Now(h))) return await Fail(h, 403, "offline_policy_denied");
        var outcome = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.CommandId == command && o.Result == RiskAssessmentOfflineRules.MaterialConflict, h.RequestAborted);
        if (outcome == null) return await Fail(h, 404, "resource_unavailable");
        var head = await db.RiskAssessments.AsNoTracking().SingleOrDefaultAsync(r => r.Id == outcome.AssessmentId && r.VesselId == e.VesselId, h.RequestAborted);
        if (head == null) return await Fail(h, 404, "resource_unavailable");
        var retained = Private(h, e, outcome.ProtectedContext); var server = RiskAssessmentEndpoints.Content(head.ContentJson);
        var resolved = await Outcomes(db, e).AsNoTracking().SingleOrDefaultAsync(o => o.ParentCommandId == command, h.RequestAborted);
        if (!await Fresh(h, e, e.PublicKey)) return await Fail(h, 403, "permission_denied");
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, Read, "Success", resourceId: outcome.AssessmentId);
        // Applying the captured copy is offered only while the assessment state still admits that offline write.
        string[] choices = resolved != null || !Human(h, e) ? [] : RiskAssessmentOfflineRules.StateAllows(outcome.Operation, head.State)
            ? [RiskAssessmentOfflineRules.KeepServer, RiskAssessmentOfflineRules.UseCaptured] : [RiskAssessmentOfflineRules.KeepServer];
        return Results.Ok(new RiskAssessmentOfflineConflictDto(command, enrollment, outcome.AssessmentId, outcome.Operation, head.Version, head.Revision, head.State,
            retained.Base, retained.Local, server, retained.BaseLinks ?? [], retained.LocalLinks ?? [], Requests(RiskAssessmentEndpoints.Links(head.LinksJson)), choices,
            resolved == null ? null : JsonSerializer.Deserialize<RiskAssessmentOfflineResult>(resolved.OutcomeJson, Json)));
    }
}
