using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// State: the effective state (EXPIRED derived). LowConfidence: a highlight only. Nothing here is a defect until DefectId is set by a person's confirmation.
public sealed record PhotoDefectDraftDto(Guid Id, Guid VesselId, Guid FileId, long FileRevision, string Task, string State, string? ObservationStatus, string? SuggestedKind,
    string? SuggestedText, decimal? Confidence, bool LowConfidence, string? FailureCode, string? ProviderCode, string? ModelCode, string PromptVersion,
    Guid RequestedBy, DateTimeOffset RequestedAt, DateTimeOffset? AnsweredAt, Guid? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionReason, Guid? DefectId,
    DateTimeOffset ExpiresAt, long Revision, uint Version, string Provenance);
// VisionEnabled: the company switch and a configured service. CanRequest/CanDecide: the caller's rights on this vessel.
public sealed record PhotoDefectPage(PhotoDefectDraftDto[] Items, bool VisionEnabled, bool ProviderReady, bool CanRequest, bool CanDecide, decimal LowConfidence, int DraftDays,
    string[] Kinds, int MaxNotes);
public sealed record PhotoDefectOutcome(PhotoDefectDraftDto Draft);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoDefectCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid FileId);
// DefectId: the id of the declaration this confirmation creates (chosen by the client, so that a repeat is the same declaration).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoDefectConfirmCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid DefectId, [property: JsonRequired] string Notes,
    DateTimeOffset? ObservedAt = null, string? Reason = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoDefectRejectCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoDefectReadCommand([property: JsonRequired] uint ExpectedVersion);

// RAD-007-S2: an equipment photo is described by the configured AI service into a draft observation; a named person writes (or keeps) the
// text and confirms it, which creates one ordinary defect declaration (DefectWriter: UserDeclaredUnverified, every assessment field Missing),
// or rejects the draft. Same transport as RAD-007-S1: create (PENDING, idempotent receipt) → describe (service outside any transaction, rights
// re-checked, answer stored) → confirm/reject (idempotent receipt). The service never assesses criticality or decides anything.
public static class PhotoDefectEndpoints
{
    private const string ReadAction = "PhotoDefectRead", CommandAction = "PhotoDefectCommand", VisionAction = "PhotoDefectVision", SendAction = "PhotoDefectSend";

    internal static bool CanRead(TrustedActor? a) => DefectEndpoints.CanRead(a);
    // Asking the service needs the right to declare a defect, to read the photo and to use the company's AI assistant; never while impersonating.
    internal static bool CanRequest(TrustedActor? a, Guid vessel) => DefectEndpoints.CanWrite(a, vessel) && a!.Permissions.Contains("file.read") &&
        a.Permissions.Contains(CopilotPolicy.ReadPermission) && a.ImpersonatorId == null;
    // Deciding needs only the right to declare a defect: a person may confirm or reject without the AI right.
    internal static bool CanDecide(TrustedActor? a, Guid vessel) => DefectEndpoints.CanWrite(a, vessel) && a!.ImpersonatorId == null;

    public static void MapPhotoDefects(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/defect-photo-drafts/{vessel:guid}").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PhotoDefectDraftList").Produces<PhotoDefectPage>()
            .WithDescription("Photo defect drafts of one vessel (newest first, at most 50). A draft is an AI suggestion, never a defect; EXPIRED is derived from its age.");
        g.MapGet("/{id:guid}", One).WithName("PhotoDefectDraftRead").Produces<PhotoDefectOutcome>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoDefectCreateCommand>(h, db, vessel, "PhotoDefectDraftCreate", CommandAction,
                null, null, (a, v) => CanRequest(a, v), c => c.Id, Create, Outcome, humanOnly: true))
            .WithName("PhotoDefectDraftCreate").Accepts<PhotoDefectCreateCommand>("application/json").Produces<PhotoDefectOutcome>().Produces<PmsFailure>(422)
            .WithDescription("Pins a clean vessel photo (PNG/JPEG) as a PENDING defect draft. Needs ai.vision.enabled for the company and a configured AI service (422 vision_disabled / 503 vision_unavailable). Idempotency-Key.");
        g.MapPost("/{id:guid}/read", Read).WithName("PhotoDefectDraftAsk").Accepts<PhotoDefectReadCommand>("application/json").Produces<PhotoDefectOutcome>().Produces<PmsFailure>(422)
            .WithDescription("Sends the pinned photo to the configured AI service and stores its structured description (SUGGESTED / NOTHING_FOUND / UNREADABLE / FAILED). Rate limited; rights are checked again after the service answered. Repeating it on an answered draft returns the draft unchanged.");
        g.MapPost("/{id:guid}/confirm", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoDefectConfirmCommand>(h, db, vessel,
                "PhotoDefectDraftConfirm", CommandAction, id, null, (a, v) => CanDecide(a, v), _ => id, Confirm, Outcome, humanOnly: true))
            .WithName("PhotoDefectDraftConfirm").Accepts<PhotoDefectConfirmCommand>("application/json").Produces<PhotoDefectOutcome>().Produces<PmsFailure>(422)
            .WithDescription("A named person confirms the defect text (the suggestion or their own). Creates one defect declaration (UserDeclaredUnverified, criticality and every assessment field Missing) in the same transaction. Idempotency-Key.");
        g.MapPost("/{id:guid}/reject", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoDefectRejectCommand>(h, db, vessel,
                "PhotoDefectDraftReject", CommandAction, id, null, (a, v) => CanDecide(a, v), _ => id, Reject, Outcome, humanOnly: true))
            .WithName("PhotoDefectDraftReject").Accepts<PhotoDefectRejectCommand>("application/json").Produces<PhotoDefectOutcome>().Produces<PmsFailure>(422);
    }

    internal static PhotoDefectDraftDto Dto(PhotoDefectDraft d, PhotoReadingSettings s, DateTimeOffset now) => new(d.Id, d.VesselId, d.FileId, d.FileRevision, d.Task,
        PhotoDefectPolicy.Effective(d.State, d.RequestedAt, now, s.DraftDays), d.ObservationStatus, d.SuggestedKind, d.SuggestedText, d.Confidence,
        d.ObservationStatus == PhotoDefectPolicy.Observed && PhotoReadingPolicy.LowConfidence(d.Confidence, s.LowConfidence), d.FailureCode, d.ProviderCode, d.ModelCode,
        d.PromptVersion, d.RequestedBy, d.RequestedAt, d.AnsweredAt, d.DecidedBy, d.DecidedAt, d.DecisionReason, d.DefectId, d.RequestedAt.AddDays(s.DraftDays), d.Revision,
        d.Version, d.Provenance);

    private static async Task<bool> VisionOn(PoseidonDbContext db, CopilotSettings s, IServiceProvider services, CancellationToken ct) =>
        PhotoReadingPolicy.Enabled(await db.TenantAiSettings.AsNoTracking().Select(r => r.VisionEnabled).SingleOrDefaultAsync(ct), PhotoReadingEndpoints.ProviderReady(s, services));

    private static async Task<IResult?> ReadGate(HttpContext h, PoseidonDbContext db, Guid vessel)
    {
        h.Response.Headers.CacheControl = "no-store";
        var actor = PmsCommands.Actor(h);
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) return await PmsCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (!await PmsCommands.InScope(db, actor, vessel, h.RequestAborted)) return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found");
        return null;
    }

    private static async Task<IResult> List(Guid vessel, HttpContext h, PoseidonDbContext db, PhotoReadingSettings settings, CopilotSettings copilot)
    {
        if (await ReadGate(h, db, vessel) is { } denied) return denied;
        if (h.Request.Query.Count != 0) return await PmsCommands.Fail(h, ReadAction, 400, "invalid_query");
        var ct = h.RequestAborted; var now = PmsCommands.Now(h);
        var items = await db.PhotoDefectDrafts.AsNoTracking().Where(d => d.VesselId == vessel)
            .OrderByDescending(d => d.RequestedAt).ThenByDescending(d => d.Id).Take(50).ToArrayAsync(ct);
        var a = PmsCommands.Actor(h); var human = a != null && CertificateRenewalEndpoints.Human(h, a);
        await PmsCommands.Audit(h, ReadAction, "Success", vessel);
        return Results.Json(new PhotoDefectPage([.. items.Select(d => Dto(d, settings, now))], await VisionOn(db, copilot, h.RequestServices, ct), PhotoReadingEndpoints.ProviderReady(copilot, h.RequestServices),
            human && CanRequest(a, vessel), human && CanDecide(a, vessel), settings.LowConfidence, settings.DraftDays, PhotoDefectPolicy.Kinds, PhotoDefectPolicy.MaxNotes), PmsCommands.Json);
    }

    private static async Task<IResult> One(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        if (await ReadGate(h, db, vessel) is { } denied) return denied;
        if (await Outcome(db, PmsCommands.Actor(h)!, vessel, id, h, h.RequestAborted) is not PhotoDefectOutcome o)
            return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        await PmsCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(o, PmsCommands.Json);
    }

    private static async Task<object?> Outcome(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, HttpContext h, CancellationToken ct)
    {
        var d = await db.PhotoDefectDrafts.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        return d == null ? null : new PhotoDefectOutcome(Dto(d, h.RequestServices.GetRequiredService<PhotoReadingSettings>(), PmsCommands.Now(h)));
    }

    private static async Task<PmsOutcome> Create(PmsContext<PhotoDefectCreateCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        if (cmd.Id == Guid.Empty || cmd.FileId == Guid.Empty) return PmsOutcome.Fail(400, "invalid_request");
        var copilot = c.Http.RequestServices.GetRequiredService<CopilotSettings>();
        if (!PhotoReadingEndpoints.ProviderReady(copilot, c.Http.RequestServices)) return PmsOutcome.Fail(503, PhotoReadingPolicy.VisionUnavailable);
        if (!await VisionOn(db, copilot, c.Http.RequestServices, c.Ct)) return PmsOutcome.Fail(422, PhotoReadingPolicy.VisionDisabled);
        if (await db.PhotoDefectDrafts.AnyAsync(d => d.Id == cmd.Id, c.Ct)) return PmsOutcome.Fail(409, "version_conflict");
        // Another vessel's or a non-photo file (crew file, receipt, controlled document) is indistinguishable from a missing one.
        var file = await PhotoReadingEndpoints.Photos(db, c.Vessel).AsNoTracking().SingleOrDefaultAsync(f => f.Id == cmd.FileId, c.Ct);
        if (file == null) return PmsOutcome.Fail(404, PhotoReadingPolicy.FileNotUsable);
        db.PhotoDefectDrafts.Add(new PhotoDefectDraft { TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, FileId = file.Id, FileRevision = file.Revision,
            FileChecksum = file.Checksum, Task = PhotoDefectPolicy.DefectObservation, PromptVersion = PhotoDefectPolicy.PromptVersion, State = PhotoDefectPolicy.Pending,
            RequestedBy = c.Actor.Id, RequestedAt = c.Now, Revision = 1 });
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<PmsOutcome> Confirm(PmsContext<PhotoDefectConfirmCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var id = c.RouteId!.Value;
        var settings = c.Http.RequestServices.GetRequiredService<PhotoReadingSettings>();
        if (cmd.DefectId == Guid.Empty || cmd.ObservedAt == default(DateTimeOffset) || !PmsCommands.Text(cmd.Reason?.Trim(), PhotoDefectPolicy.MaxReason)) return PmsOutcome.Fail(400, "invalid_request");
        if (!PhotoDefectPolicy.ValidNotes(cmd.Notes)) return PmsOutcome.Fail(422, PhotoDefectPolicy.NotesRequired);
        // An observation time in the future is not an observation.
        if (cmd.ObservedAt is { } observed && observed > c.Now.AddMinutes(5)) return PmsOutcome.Fail(400, "invalid_request");
        var draft = await db.PhotoDefectDrafts.SingleOrDefaultAsync(d => d.VesselId == c.Vessel && d.Id == id, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != cmd.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (PhotoDefectPolicy.CanConfirm(PhotoDefectPolicy.Effective(draft.State, draft.RequestedAt, c.Now, settings.DraftDays)) is { } refused)
            return PmsOutcome.Fail(409, refused);
        // QA RAD-007-S2 #5: the photo of the draft must still be the clean pinned vessel photo (a file quarantined later declares nothing).
        if (!await PhotoReadingEndpoints.Photos(db, c.Vessel).AsNoTracking().AnyAsync(f => f.Id == draft.FileId && f.Revision == draft.FileRevision && f.Checksum == draft.FileChecksum, c.Ct))
            return PmsOutcome.Fail(409, PhotoReadingPolicy.FileNotUsable);
        if (await db.Defects.AnyAsync(d => d.Id == cmd.DefectId, c.Ct)) return PmsOutcome.Fail(409, PhotoDefectPolicy.DefectExists);
        // The text is the person's. The declaration passes the ordinary defect writer; nothing of the AI answer is copied by the server.
        var applied = await DefectWriter.Apply(db, c.Actor, c.Vessel, new DefectDraftCommand(cmd.DefectId, 0, PhotoDefectPolicy.DefectFields(cmd.Notes, cmd.ObservedAt),
            DefectPolicy.SourceVersion, null), true, c.Now, c.Ct);
        if (applied.Record == null) return PmsOutcome.Fail(applied.Status, applied.Code!);
        db.Entry(draft).Property(d => d.Version).OriginalValue = cmd.ExpectedVersion;
        draft.State = PhotoDefectPolicy.Confirmed; draft.DecidedBy = c.Actor.Id; draft.DecidedAt = c.Now;
        draft.DecisionReason = string.IsNullOrWhiteSpace(cmd.Reason) ? null : cmd.Reason.Trim(); draft.DefectId = cmd.DefectId; draft.Revision = checked(draft.Revision + 1);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(draft.Id, draft.Revision);
    }

    private static async Task<PmsOutcome> Reject(PmsContext<PhotoDefectRejectCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var id = c.RouteId!.Value;
        var settings = c.Http.RequestServices.GetRequiredService<PhotoReadingSettings>();
        if (cmd.Reason?.Trim() is not { Length: > 0 } reason || !PmsCommands.Text(reason, PhotoDefectPolicy.MaxReason)) return PmsOutcome.Fail(400, "invalid_request");
        var draft = await db.PhotoDefectDrafts.SingleOrDefaultAsync(d => d.VesselId == c.Vessel && d.Id == id, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != cmd.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (PhotoDefectPolicy.CanReject(PhotoDefectPolicy.Effective(draft.State, draft.RequestedAt, c.Now, settings.DraftDays)) is { } refused)
            return PmsOutcome.Fail(409, refused);
        db.Entry(draft).Property(d => d.Version).OriginalValue = cmd.ExpectedVersion;
        draft.State = PhotoDefectPolicy.Rejected; draft.DecidedBy = c.Actor.Id; draft.DecidedAt = c.Now; draft.DecisionReason = reason; draft.Revision = checked(draft.Revision + 1);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(draft.Id, draft.Revision);
    }

    // The AI step (as RAD-007-S1): not a receipt; the effect is bound to the draft (only a PENDING draft at the expected version is answered,
    // under optimistic concurrency), so a repeat after an answer returns the stored answer and never calls the service again.
    private static async Task<IResult> Read(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await PmsCommands.Fail(h, VisionAction, 400, "invalid_query", id);
        var a = PmsCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !CanRequest(a, vessel)) return await PmsCommands.Fail(h, VisionAction, 403, "permission_denied", id);
        if (!CertificateRenewalEndpoints.Human(h, a)) return await PmsCommands.Fail(h, VisionAction, 403, "human_actor_required", id);
        if (!await PmsCommands.InScope(db, a, vessel, ct)) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await PmsCommands.Fail(h, VisionAction, 403, "csrf_invalid", id); }
        if (await RiskCommands.Body<PhotoDefectReadCommand>(h, ct) is not { } x) return await PmsCommands.Fail(h, VisionAction, 400, "invalid_request", id);

        var settings = h.RequestServices.GetRequiredService<PhotoReadingSettings>(); var copilot = h.RequestServices.GetRequiredService<CopilotSettings>();
        var draft = await db.PhotoDefectDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == vessel && d.Id == id, ct);
        if (draft == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        if (draft.State != PhotoDefectPolicy.Pending)
        {
            await PmsCommands.Audit(h, VisionAction, "Success", id);
            return Results.Json(await Outcome(db, a, vessel, id, h, ct), PmsCommands.Json);
        }
        if (draft.Version != x.ExpectedVersion) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        if (PhotoDefectPolicy.Effective(draft.State, draft.RequestedAt, PmsCommands.Now(h), settings.DraftDays) == PhotoDefectPolicy.Expired)
            return await PmsCommands.Fail(h, VisionAction, 409, PhotoReadingPolicy.DraftExpired, id);
        if (!PhotoReadingEndpoints.ProviderReady(copilot, h.RequestServices)) return await PmsCommands.Fail(h, VisionAction, 503, PhotoReadingPolicy.VisionUnavailable, id);
        if (!await VisionOn(db, copilot, h.RequestServices, ct)) return await PmsCommands.Fail(h, VisionAction, 422, PhotoReadingPolicy.VisionDisabled, id);
        var file = await PhotoReadingEndpoints.Photos(db, vessel).AsNoTracking().SingleOrDefaultAsync(f => f.Id == draft.FileId, ct);
        if (file == null || file.Revision != draft.FileRevision || file.Checksum != draft.FileChecksum) return await PmsCommands.Fail(h, VisionAction, 409, PhotoReadingPolicy.FileNotUsable, id);
        if (!SecureFileEndpoints.Ready(h)) return await PmsCommands.Fail(h, VisionAction, 503, "file_settings_unavailable", id);

        // The pinned bytes, checked again against the pin (length, SHA-256) before anything leaves the server.
        byte[] bytes;
        try
        {
            await using var stream = await h.RequestServices.GetRequiredService<FileObjects>().OpenAsync(file, ct);
            if (stream.Length != file.Length || stream.Length > h.RequestServices.GetRequiredService<SecureFileSettings>().MaxBytes) throw new InvalidDataException();
            using var buffer = new MemoryStream((int)stream.Length); await stream.CopyToAsync(buffer, ct); bytes = buffer.ToArray();
            if (Convert.ToHexString(SHA256.HashData(bytes)) != draft.FileChecksum) throw new InvalidDataException();
        }
        catch (Exception e) when (e is IOException or InvalidDataException) { return await PmsCommands.Fail(h, VisionAction, 503, "file_bytes_unavailable", id); }

        string? json = null; string? failure = null;
        var model = copilot.Effective(null).Model;
        if (PhotoReadingPolicy.HasMetadata(bytes, file.Mime)) failure = PhotoReadingPolicy.MetadataPresent;
        else
        {
            // QA RAD-007-S1 #11: only a photo that really leaves the server uses the limits.
            var limiter = h.RequestServices.GetRequiredService<PhotoReadingRateLimiter>(); using var place = limiter.Enter(a.TenantId);
            if (place == null) { h.Response.Headers.RetryAfter = "5"; return await PmsCommands.Fail(h, VisionAction, 429, PhotoReadingPolicy.VisionBusy, id); }
            var decision = await limiter.AcquireAsync(a.TenantId, a.Id, ct);
            if (!decision.Allowed) { RateLimitingRuntime.RetryAfter(h, decision); return await PmsCommands.Fail(h, VisionAction, 429, "request_limit", id); }
            // Written before the photo leaves the server, with closed codes only: never the photo, a text or the answer.
            await PmsCommands.Audit(h, VisionAction, "Attempted", id);
            await PmsCommands.Audit(h, "CopilotModel", CopilotPolicy.ModelCode(model), id);
            await PmsCommands.Audit(h, SendAction, PhotoDefectPolicy.Sent(copilot.Provider!), id);
            try
            {
                json = await h.RequestServices.GetServices<ICopilotProvider>().Last(p => p.Name == copilot.Provider)
                    .DescribePhoto(bytes, file.Mime, PhotoDefectPolicy.Instructions(), model, ct);
                if (json == null) failure = PhotoReadingPolicy.OutputInvalid;
            }
            catch (CopilotUnavailableException ex)
            {
                h.RequestServices.GetRequiredService<ILogger<PhotoReadingSettings>>().LogWarning("The photo defect service failed with {Code}. Correlation {CorrelationId}", ex.Message, h.TraceIdentifier);
                // An outage is not an answer: the draft stays PENDING and can be described again later.
                await PmsCommands.Audit(h, VisionAction, ex.Message, id);
                return Results.Json(new PmsFailure(PhotoReadingPolicy.VisionUnavailable, h.TraceIdentifier), PmsCommands.Json, statusCode: 503);
            }
            catch (Exception ex) when (ex is not AuditUnavailableException) { await PmsCommands.Audit(h, VisionAction, ex is OperationCanceledException ? "copilot_cancelled" : "Failed", id); throw; }
        }
        var reply = json == null ? null : PhotoDefectPolicy.Parse(json);
        if (json != null && reply == null) failure = PhotoReadingPolicy.OutputInvalid;

        // Rights can have changed while the service worked: the answer is stored only for a person who may still ask.
        try
        {
            if (await MembershipSessionGate.RecheckAsync(h, ct) is not { } live || !CanRequest(live, vessel) || !await PmsCommands.InScope(db, live, vessel, ct))
                return await PmsCommands.Fail(h, VisionAction, 403, "permission_denied", id);
        }
        catch (Exception ex) when (ex is not AuditUnavailableException && !ct.IsCancellationRequested && MembershipSessionGate.StateUnavailable(ex))
        { return await PmsCommands.Fail(h, VisionAction, 503, "service_unavailable", id); }
        // The company switch and the photo pin can also have changed while the service worked.
        if (!await VisionOn(db, copilot, h.RequestServices, ct)) return await PmsCommands.Fail(h, VisionAction, 422, PhotoReadingPolicy.VisionDisabled, id);
        if (!await PhotoReadingEndpoints.Photos(db, vessel).AsNoTracking().AnyAsync(f => f.Id == draft.FileId && f.Revision == draft.FileRevision && f.Checksum == draft.FileChecksum, ct))
            return await PmsCommands.Fail(h, VisionAction, 409, PhotoReadingPolicy.FileNotUsable, id);

        var row = await db.PhotoDefectDrafts.SingleOrDefaultAsync(d => d.VesselId == vessel && d.Id == id, ct);
        if (row == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        if (row.State != PhotoDefectPolicy.Pending || row.Version != x.ExpectedVersion) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        db.Entry(row).Property(d => d.Version).OriginalValue = x.ExpectedVersion;
        row.ProviderCode = copilot.Provider; row.ModelCode = CopilotPolicy.ModelCode(model); row.AnsweredAt = PmsCommands.Now(h); row.Revision = checked(row.Revision + 1);
        if (reply == null) { row.State = PhotoDefectPolicy.Failed; row.FailureCode = failure ?? PhotoReadingPolicy.OutputInvalid; }
        else { row.State = PhotoDefectPolicy.StateOf(reply); row.ObservationStatus = reply.Status; row.SuggestedKind = reply.Kind; row.SuggestedText = reply.Observation; row.Confidence = reply.Confidence; }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id); }
        db.ChangeTracker.Clear();
        await PmsCommands.Audit(h, VisionAction, row.State, id);
        return Results.Json(await Outcome(db, a, vessel, id, h, ct), PmsCommands.Json);
    }
}
