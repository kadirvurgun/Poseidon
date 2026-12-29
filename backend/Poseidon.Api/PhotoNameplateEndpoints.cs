using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// State: the effective state (EXPIRED derived). Candidates: the vessel's equipment the plate may belong to (a suggestion, never a choice; empty
// once decided). Nothing here changes equipment until a person confirms with the equipment they chose (AssetId set by that confirmation).
public sealed record PhotoNameplateDraftDto(Guid Id, Guid VesselId, Guid FileId, long FileRevision, string Task, string State, string? ReadStatus, string? SuggestedMaker,
    string? SuggestedModel, string? SuggestedSerial, decimal? Confidence, bool LowConfidence, string? FailureCode, string? ProviderCode, string? ModelCode, string PromptVersion,
    Guid RequestedBy, DateTimeOffset RequestedAt, DateTimeOffset? AnsweredAt, Guid? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionReason, Guid? AssetId, long? AssetRevision,
    string? AppliedFields, NameplateCandidate[] Candidates, DateTimeOffset ExpiresAt, long Revision, uint Version, string Provenance);
// VisionEnabled: the company switch and a configured service. CanRequest/CanDecide: the caller's rights on this vessel.
public sealed record PhotoNameplatePage(PhotoNameplateDraftDto[] Items, bool VisionEnabled, bool ProviderReady, bool CanRequest, bool CanDecide, decimal LowConfidence, int DraftDays, int MaxValue);
public sealed record PhotoNameplateOutcome(PhotoNameplateDraftDto Draft);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoNameplateCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid FileId);
// AssetId/AssetVersion: the equipment the person chose, at the version the person saw. Maker/Model/Serial: the values the person typed into the
// equipment (null = keep the recorded value; a value equal to the recorded one changes nothing). Linking without any value is allowed.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoNameplateConfirmCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] Guid AssetId, [property: JsonRequired] uint AssetVersion,
    string? Maker = null, string? Model = null, string? Serial = null, string? Reason = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoNameplateRejectCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoNameplateReadCommand([property: JsonRequired] uint ExpectedVersion);

// RAD-007-S3: an equipment nameplate photo is read by the configured AI service into a draft (maker, model, serial); the server lists the vessel's
// equipment the plate may belong to. A named person chooses the equipment and confirms, which links the photo to it and, for the values the person
// typed, creates one ordinary equipment revision in the same transaction (AI-INT-008), or rejects the draft. Same transport as RAD-007-S1/S2.
public static class PhotoNameplateEndpoints
{
    private const string ReadAction = "PhotoNameplateRead", CommandAction = "PhotoNameplateCommand", VisionAction = "PhotoNameplateVision", SendAction = "PhotoNameplateSend";

    internal static bool CanRead(TrustedActor? a) => a != null && TechnicalEndpoints.Read(a, "equipment");
    // Asking the service needs the right to change this vessel's equipment, to read the photo and to use the company's AI assistant; never while impersonating.
    internal static bool CanRequest(TrustedActor? a, Guid vessel) => a != null && TechnicalEndpoints.Write(a, vessel, "equipment") && a.Permissions.Contains("file.read") &&
        a.Permissions.Contains(CopilotPolicy.ReadPermission) && a.ImpersonatorId == null;
    // Deciding needs only the right to change this vessel's equipment: a person may confirm or reject without the AI right.
    internal static bool CanDecide(TrustedActor? a, Guid vessel) => a != null && TechnicalEndpoints.Write(a, vessel, "equipment") && a.ImpersonatorId == null;

    public static void MapPhotoNameplates(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/equipment-photo-drafts/{vessel:guid}").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PhotoNameplateDraftList").Produces<PhotoNameplatePage>()
            .WithDescription("Nameplate photo drafts of one vessel (newest first, at most 50) with candidate equipment. A draft is an AI suggestion; equipment changes only by a person's confirmation. EXPIRED is derived from its age.");
        g.MapGet("/{id:guid}", One).WithName("PhotoNameplateDraftRead").Produces<PhotoNameplateOutcome>();
        g.MapPost("", (Guid vessel, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoNameplateCreateCommand>(h, db, vessel, "PhotoNameplateDraftCreate", CommandAction,
                null, null, (a, v) => CanRequest(a, v), c => c.Id, Create, Outcome, humanOnly: true))
            .WithName("PhotoNameplateDraftCreate").Accepts<PhotoNameplateCreateCommand>("application/json").Produces<PhotoNameplateOutcome>().Produces<PmsFailure>(422)
            .WithDescription("Pins a clean vessel photo (PNG/JPEG) as a PENDING nameplate draft. Needs ai.vision.enabled for the company and a configured AI service (422 vision_disabled / 503 vision_unavailable). Idempotency-Key.");
        g.MapPost("/{id:guid}/read", Read).WithName("PhotoNameplateDraftAsk").Accepts<PhotoNameplateReadCommand>("application/json").Produces<PhotoNameplateOutcome>().Produces<PmsFailure>(422)
            .WithDescription("Sends the pinned photo to the configured AI service and stores the plate values it read (SUGGESTED / NOT_FOUND / UNREADABLE / FAILED). Rate limited; rights are checked again after the service answered. Repeating it on an answered draft returns the draft unchanged.");
        g.MapPost("/{id:guid}/confirm", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoNameplateConfirmCommand>(h, db, vessel,
                "PhotoNameplateDraftConfirm", CommandAction, id, null, (a, v) => CanDecide(a, v), _ => id, Confirm, Outcome, humanOnly: true))
            .WithName("PhotoNameplateDraftConfirm").Accepts<PhotoNameplateConfirmCommand>("application/json").Produces<PhotoNameplateOutcome>().Produces<PmsFailure>(422)
            .WithDescription("A named person links the photo to the equipment they chose and, for the plate values they typed, saves one equipment revision in the same transaction. Idempotency-Key.");
        g.MapPost("/{id:guid}/reject", (Guid vessel, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoNameplateRejectCommand>(h, db, vessel,
                "PhotoNameplateDraftReject", CommandAction, id, null, (a, v) => CanDecide(a, v), _ => id, Reject, Outcome, humanOnly: true))
            .WithName("PhotoNameplateDraftReject").Accepts<PhotoNameplateRejectCommand>("application/json").Produces<PhotoNameplateOutcome>().Produces<PmsFailure>(422);
    }

    internal static PhotoNameplateDraftDto Dto(PhotoNameplateDraft d, PhotoReadingSettings s, DateTimeOffset now, NameplateAsset[] assets)
    {
        var state = PhotoNameplatePolicy.Effective(d.State, d.RequestedAt, now, s.DraftDays);
        var candidates = state != PhotoNameplatePolicy.Expired && PhotoNameplatePolicy.Undecided.Contains(d.State, StringComparer.Ordinal) && d.ReadStatus != null
            ? PhotoNameplatePolicy.Candidates(new(d.ReadStatus, d.SuggestedMaker, d.SuggestedModel, d.SuggestedSerial, d.Confidence), assets) : [];
        return new(d.Id, d.VesselId, d.FileId, d.FileRevision, d.Task, state, d.ReadStatus, d.SuggestedMaker, d.SuggestedModel, d.SuggestedSerial, d.Confidence,
            d.ReadStatus == PhotoNameplatePolicy.Read && PhotoReadingPolicy.LowConfidence(d.Confidence, s.LowConfidence), d.FailureCode, d.ProviderCode, d.ModelCode,
            d.PromptVersion, d.RequestedBy, d.RequestedAt, d.AnsweredAt, d.DecidedBy, d.DecidedAt, d.DecisionReason, d.AssetId, d.AssetRevision, d.AppliedFields, candidates,
            d.RequestedAt.AddDays(s.DraftDays), d.Revision, d.Version, d.Provenance);
    }

    // QA S3 #3: the vessel's equipment is read only for an undecided, unexpired READ draft (the only kind that shows candidates).
    private static bool NeedsCandidates(PhotoNameplateDraft d, PhotoReadingSettings s, DateTimeOffset now) => d.ReadStatus == PhotoNameplatePolicy.Read &&
        PhotoNameplatePolicy.Undecided.Contains(d.State, StringComparer.Ordinal) && PhotoNameplatePolicy.Effective(d.State, d.RequestedAt, now, s.DraftDays) != PhotoNameplatePolicy.Expired;
    private static Task<NameplateAsset[]> Assets(PoseidonDbContext db, Guid vessel, CancellationToken ct) => db.Assets.AsNoTracking().Where(a => a.VesselId == vessel)
        .Select(a => new NameplateAsset(a.Id, a.Code, a.Name, a.Maker, a.Model, a.SerialNumber, a.Status, a.Version)).ToArrayAsync(ct);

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
        var items = await db.PhotoNameplateDrafts.AsNoTracking().Where(d => d.VesselId == vessel)
            .OrderByDescending(d => d.RequestedAt).ThenByDescending(d => d.Id).Take(50).ToArrayAsync(ct);
        var assets = items.Any(d => NeedsCandidates(d, settings, now)) ? await Assets(db, vessel, ct) : [];
        var a = PmsCommands.Actor(h); var human = a != null && CertificateRenewalEndpoints.Human(h, a);
        await PmsCommands.Audit(h, ReadAction, "Success", vessel);
        return Results.Json(new PhotoNameplatePage([.. items.Select(d => Dto(d, settings, now, assets))], await VisionOn(db, copilot, h.RequestServices, ct),
            PhotoReadingEndpoints.ProviderReady(copilot, h.RequestServices), human && CanRequest(a, vessel), human && CanDecide(a, vessel), settings.LowConfidence, settings.DraftDays,
            PhotoNameplatePolicy.MaxValue), PmsCommands.Json);
    }

    private static async Task<IResult> One(Guid vessel, Guid id, HttpContext h, PoseidonDbContext db)
    {
        if (await ReadGate(h, db, vessel) is { } denied) return denied;
        if (await Outcome(db, PmsCommands.Actor(h)!, vessel, id, h, h.RequestAborted) is not PhotoNameplateOutcome o)
            return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        await PmsCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(o, PmsCommands.Json);
    }

    private static async Task<object?> Outcome(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, HttpContext h, CancellationToken ct)
    {
        var d = await db.PhotoNameplateDrafts.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (d == null) return null;
        var settings = h.RequestServices.GetRequiredService<PhotoReadingSettings>(); var now = PmsCommands.Now(h);
        var assets = NeedsCandidates(d, settings, now) ? await Assets(db, vessel, ct) : [];
        return new PhotoNameplateOutcome(Dto(d, settings, now, assets));
    }

    private static async Task<PmsOutcome> Create(PmsContext<PhotoNameplateCreateCommand> c)
    {
        var cmd = c.Command; var db = c.Db;
        if (cmd.Id == Guid.Empty || cmd.FileId == Guid.Empty) return PmsOutcome.Fail(400, "invalid_request");
        var copilot = c.Http.RequestServices.GetRequiredService<CopilotSettings>();
        if (!PhotoReadingEndpoints.ProviderReady(copilot, c.Http.RequestServices)) return PmsOutcome.Fail(503, PhotoReadingPolicy.VisionUnavailable);
        if (!await VisionOn(db, copilot, c.Http.RequestServices, c.Ct)) return PmsOutcome.Fail(422, PhotoReadingPolicy.VisionDisabled);
        if (await db.PhotoNameplateDrafts.AnyAsync(d => d.Id == cmd.Id, c.Ct)) return PmsOutcome.Fail(409, "version_conflict");
        // Another vessel's or a non-photo file (crew file, receipt, controlled document) is indistinguishable from a missing one.
        var file = await PhotoReadingEndpoints.Photos(db, c.Vessel).AsNoTracking().SingleOrDefaultAsync(f => f.Id == cmd.FileId, c.Ct);
        if (file == null) return PmsOutcome.Fail(404, PhotoReadingPolicy.FileNotUsable);
        db.PhotoNameplateDrafts.Add(new PhotoNameplateDraft { TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, FileId = file.Id, FileRevision = file.Revision,
            FileChecksum = file.Checksum, Task = PhotoNameplatePolicy.NameplateReading, PromptVersion = PhotoNameplatePolicy.PromptVersion, State = PhotoNameplatePolicy.Pending,
            RequestedBy = c.Actor.Id, RequestedAt = c.Now, Revision = 1 });
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<PmsOutcome> Confirm(PmsContext<PhotoNameplateConfirmCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var id = c.RouteId!.Value;
        var settings = c.Http.RequestServices.GetRequiredService<PhotoReadingSettings>();
        if (!PmsCommands.Text(cmd.Reason?.Trim(), PhotoNameplatePolicy.MaxReason)) return PmsOutcome.Fail(400, "invalid_request");
        if (cmd.AssetId == Guid.Empty) return PmsOutcome.Fail(422, PhotoNameplatePolicy.AssetRequired);
        // A typed value passes the same character rule as the reading; an empty text is not a value (to clear a field the person edits the equipment).
        string? maker = null, model = null, serial = null;
        foreach (var (given, set) in new (string?, Action<string>)[] { (cmd.Maker, v => maker = v), (cmd.Model, v => model = v), (cmd.Serial, v => serial = v) })
        {
            if (given == null) continue;
            if (PhotoNameplatePolicy.Value(given) is not { } v) return PmsOutcome.Fail(422, PhotoNameplatePolicy.ValueInvalid);
            set(v);
        }
        var draft = await db.PhotoNameplateDrafts.SingleOrDefaultAsync(d => d.VesselId == c.Vessel && d.Id == id, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != cmd.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (PhotoNameplatePolicy.CanConfirm(PhotoNameplatePolicy.Effective(draft.State, draft.RequestedAt, c.Now, settings.DraftDays)) is { } refused)
            return PmsOutcome.Fail(409, refused);
        // The photo of the draft must still be the clean pinned vessel photo (a file quarantined later links nothing).
        if (!await PhotoReadingEndpoints.Photos(db, c.Vessel).AsNoTracking().AnyAsync(f => f.Id == draft.FileId && f.Revision == draft.FileRevision && f.Checksum == draft.FileChecksum, c.Ct))
            return PmsOutcome.Fail(409, PhotoReadingPolicy.FileNotUsable);
        // Equipment of another vessel or tenant is indistinguishable from missing equipment.
        var asset = await db.Assets.SingleOrDefaultAsync(a => a.VesselId == c.Vessel && a.Id == cmd.AssetId, c.Ct);
        if (asset == null) return PmsOutcome.Fail(422, PhotoNameplatePolicy.AssetRequired);
        if (asset.Version != cmd.AssetVersion) return PmsOutcome.Fail(409, "version_conflict");
        // The values are the person's; the server copies nothing of the AI answer. Only a value that differs from the recorded one is written.
        var applied = PhotoNameplatePolicy.Applied(maker, model, serial, asset.Maker, asset.Model, asset.SerialNumber);
        if (applied.Length > 0)
        {
            db.Entry(asset).Property(a => a.Version).OriginalValue = cmd.AssetVersion;
            if (maker != null) asset.Maker = maker;
            if (model != null) asset.Model = model;
            if (serial != null) asset.SerialNumber = serial;
            // QA S3 #4: the values are now the person's declaration (an imported record no longer looks imported for these fields).
            asset.Provenance = "UserDeclaredUnverified";
            asset.Revision = checked(asset.Revision + 1);
            db.AssetRevisions.Add(asset.Snapshot(c.Now));
        }
        // QA S3 #1: the right to change this vessel's equipment is read again from the current membership just before commit, as the equipment
        // status command does; a right revoked during the request rolls back the equipment revision and the decision.
        try
        {
            if (await MembershipSessionGate.RecheckAsync(c.Http, c.Ct) is not { } live || !CanDecide(live, c.Vessel) || !await PmsCommands.InScope(db, live, c.Vessel, c.Ct))
                return PmsOutcome.Fail(403, "permission_denied");
        }
        catch (Exception ex) when (ex is not AuditUnavailableException && !c.Ct.IsCancellationRequested && MembershipSessionGate.StateUnavailable(ex))
        { return PmsOutcome.Fail(503, "service_unavailable"); }
        db.Entry(draft).Property(d => d.Version).OriginalValue = cmd.ExpectedVersion;
        draft.State = PhotoNameplatePolicy.Confirmed; draft.DecidedBy = c.Actor.Id; draft.DecidedAt = c.Now;
        draft.DecisionReason = string.IsNullOrWhiteSpace(cmd.Reason) ? null : cmd.Reason.Trim();
        draft.AssetId = asset.Id; draft.AssetRevision = asset.Revision; draft.AppliedFields = applied; draft.Revision = checked(draft.Revision + 1);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(draft.Id, draft.Revision);
    }

    private static async Task<PmsOutcome> Reject(PmsContext<PhotoNameplateRejectCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var id = c.RouteId!.Value;
        var settings = c.Http.RequestServices.GetRequiredService<PhotoReadingSettings>();
        if (cmd.Reason?.Trim() is not { Length: > 0 } reason || !PmsCommands.Text(reason, PhotoNameplatePolicy.MaxReason)) return PmsOutcome.Fail(400, "invalid_request");
        var draft = await db.PhotoNameplateDrafts.SingleOrDefaultAsync(d => d.VesselId == c.Vessel && d.Id == id, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != cmd.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (PhotoNameplatePolicy.CanReject(PhotoNameplatePolicy.Effective(draft.State, draft.RequestedAt, c.Now, settings.DraftDays)) is { } refused)
            return PmsOutcome.Fail(409, refused);
        db.Entry(draft).Property(d => d.Version).OriginalValue = cmd.ExpectedVersion;
        draft.State = PhotoNameplatePolicy.Rejected; draft.DecidedBy = c.Actor.Id; draft.DecidedAt = c.Now; draft.DecisionReason = reason; draft.Revision = checked(draft.Revision + 1);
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
        if (await RiskCommands.Body<PhotoNameplateReadCommand>(h, ct) is not { } x) return await PmsCommands.Fail(h, VisionAction, 400, "invalid_request", id);

        var settings = h.RequestServices.GetRequiredService<PhotoReadingSettings>(); var copilot = h.RequestServices.GetRequiredService<CopilotSettings>();
        var draft = await db.PhotoNameplateDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == vessel && d.Id == id, ct);
        if (draft == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        if (draft.State != PhotoNameplatePolicy.Pending)
        {
            await PmsCommands.Audit(h, VisionAction, "Success", id);
            return Results.Json(await Outcome(db, a, vessel, id, h, ct), PmsCommands.Json);
        }
        if (draft.Version != x.ExpectedVersion) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        if (PhotoNameplatePolicy.Effective(draft.State, draft.RequestedAt, PmsCommands.Now(h), settings.DraftDays) == PhotoNameplatePolicy.Expired)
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
            await PmsCommands.Audit(h, SendAction, PhotoNameplatePolicy.Sent(copilot.Provider!), id);
            try
            {
                json = await h.RequestServices.GetServices<ICopilotProvider>().Last(p => p.Name == copilot.Provider)
                    .ReadNameplate(bytes, file.Mime, PhotoNameplatePolicy.Instructions(), model, ct);
                if (json == null) failure = PhotoReadingPolicy.OutputInvalid;
            }
            catch (CopilotUnavailableException ex)
            {
                h.RequestServices.GetRequiredService<ILogger<PhotoReadingSettings>>().LogWarning("The photo nameplate service failed with {Code}. Correlation {CorrelationId}", ex.Message, h.TraceIdentifier);
                // An outage is not an answer: the draft stays PENDING and can be described again later.
                await PmsCommands.Audit(h, VisionAction, ex.Message, id);
                return Results.Json(new PmsFailure(PhotoReadingPolicy.VisionUnavailable, h.TraceIdentifier), PmsCommands.Json, statusCode: 503);
            }
            catch (Exception ex) when (ex is not AuditUnavailableException) { await PmsCommands.Audit(h, VisionAction, ex is OperationCanceledException ? "copilot_cancelled" : "Failed", id); throw; }
        }
        var reply = json == null ? null : PhotoNameplatePolicy.Parse(json);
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

        var row = await db.PhotoNameplateDrafts.SingleOrDefaultAsync(d => d.VesselId == vessel && d.Id == id, ct);
        if (row == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        if (row.State != PhotoNameplatePolicy.Pending || row.Version != x.ExpectedVersion) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        db.Entry(row).Property(d => d.Version).OriginalValue = x.ExpectedVersion;
        row.ProviderCode = copilot.Provider; row.ModelCode = CopilotPolicy.ModelCode(model); row.AnsweredAt = PmsCommands.Now(h); row.Revision = checked(row.Revision + 1);
        if (reply == null) { row.State = PhotoNameplatePolicy.Failed; row.FailureCode = failure ?? PhotoReadingPolicy.OutputInvalid; }
        else { row.State = PhotoNameplatePolicy.StateOf(reply); row.ReadStatus = reply.Status; row.SuggestedMaker = reply.Maker; row.SuggestedModel = reply.Model; row.SuggestedSerial = reply.Serial; row.Confidence = reply.Confidence; }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id); }
        db.ChangeTracker.Clear();
        await PmsCommands.Audit(h, VisionAction, row.State, id);
        return Results.Json(await Outcome(db, a, vessel, id, h, ct), PmsCommands.Json);
    }
}
