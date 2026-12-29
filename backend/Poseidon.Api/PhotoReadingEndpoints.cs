using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// RAD-007-S1 operator section "PhotoReading" (all optional). LowConfidence only highlights; DraftDays expires undecided drafts on read.
public sealed class PhotoReadingSettings
{
    public decimal LowConfidence { get; set; } = PhotoReadingPolicy.DefaultLowConfidence;
    public int DraftDays { get; set; } = PhotoReadingPolicy.DefaultDraftDays;
    public int PhotosPerHour { get; set; } = 20;
    public int CompanyPhotosPerHour { get; set; } = 200;
    public int ParallelPhotos { get; set; } = 2;
    internal void Validate()
    {
        if (LowConfidence is < 0m or > 1m || DraftDays is < 1 or > 90 || PhotosPerHour is < 1 or > 1000 || CompanyPhotosPerHour is < 1 or > 100000 || ParallelPhotos is < 1 or > 50)
            throw new InvalidOperationException("Invalid PhotoReading configuration.");
    }
}

public sealed class PhotoReadingRateLimiter(SharedRateLimiter limiter, PhotoReadingSettings settings)
{
    private readonly RateLimitPolicy person = new("vision.person", settings.PhotosPerHour, TimeSpan.FromHours(1)), company = new("vision.company", settings.CompanyPhotosPerHour, TimeSpan.FromHours(1));
    private readonly Dictionary<Guid, int> running = [];
    public async Task<RateLimitDecision> AcquireAsync(Guid tenant, Guid actor, CancellationToken ct)
    {
        var own = await limiter.AcquireAsync(person, [tenant.ToString("D"), actor.ToString("D")], ct);
        return own.Allowed ? await limiter.AcquireAsync(company, [tenant.ToString("D")], ct) : own;
    }
    internal IDisposable? Enter(Guid tenant)
    {
        lock (running) { var now = running.GetValueOrDefault(tenant); if (now >= settings.ParallelPhotos) return null; running[tenant] = now + 1; }
        return new Place(() => { lock (running) { if (--running[tenant] == 0) running.Remove(tenant); } });
    }
    private sealed class Place(Action leave) : IDisposable { private Action? leave = leave; public void Dispose() => Interlocked.Exchange(ref leave, null)?.Invoke(); }
}

// State: the effective state (EXPIRED derived). LowConfidence: a highlight only. Nothing here is a reading until ReadingId is set by a person's confirmation.
public sealed record PhotoReadingDraftDto(Guid Id, Guid PointId, Guid FileId, long FileRevision, string Task, string State, string? ReadStatus, string? SuggestedValue,
    string? SuggestedUnit, decimal? Confidence, bool LowConfidence, string? FailureCode, string? ProviderCode, string? ModelCode, string PromptVersion,
    Guid RequestedBy, DateTimeOffset RequestedAt, DateTimeOffset? AnsweredAt, Guid? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionReason, Guid? ReadingId,
    DateTimeOffset ExpiresAt, long Revision, uint Version, string Provenance);
// VisionEnabled: the company switch and a configured service. CanRequest/CanDecide: the caller's rights on this vessel.
public sealed record PhotoReadingPage(PhotoReadingDraftDto[] Items, bool VisionEnabled, bool ProviderReady, bool CanRequest, bool CanDecide, decimal LowConfidence, int DraftDays,
    string PointUnit, string PointSource);
public sealed record PhotoReadingOutcome(PhotoReadingDraftDto Draft, MeasurementReadingDto? Reading);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoReadingCreateCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid FileId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoReadingConfirmCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Value, [property: JsonRequired] DateTimeOffset MeasuredAt,
    string? Reason = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoReadingRejectCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhotoReadingReadCommand([property: JsonRequired] uint ExpectedVersion);

// RAD-007-S1: a meter photo is read by the configured AI service into a draft; a named person confirms (or corrects) the value, which then
// becomes an ordinary declared reading (PHOTO_CONFIRMED) under all reading rules, or rejects the draft. The AI call runs outside any database
// transaction: create (PENDING, idempotent receipt) → read (service, then rights re-checked, answer stored) → confirm/reject (idempotent receipt).
public static class PhotoReadingEndpoints
{
    private const string ReadAction = "PhotoReadingRead", CommandAction = "PhotoReadingCommand", VisionAction = "PhotoReadingVision", SendAction = "PhotoReadingSend";

    internal static bool CanRead(TrustedActor? a) => MeasurementPointEndpoints.CanRead(a);
    // Asking the service needs the right to record a reading, to read the photo and to use the company's AI assistant.
    internal static bool CanRequest(TrustedActor? a, Guid vessel) => MeasurementPointEndpoints.CanWrite(a, vessel) && a!.Permissions.Contains("file.read") &&
        a.Permissions.Contains(CopilotPolicy.ReadPermission) && a.ImpersonatorId == null;
    // Deciding needs only the right to record a reading: a person may confirm or reject without the AI right.
    internal static bool CanDecide(TrustedActor? a, Guid vessel) => MeasurementPointEndpoints.CanWrite(a, vessel) && a!.ImpersonatorId == null;
    internal static bool ProviderReady(CopilotSettings s, IServiceProvider services) => s.Provider != null && s.Missing(Environment.GetEnvironmentVariable) == null &&
        services.GetServices<ICopilotProvider>().LastOrDefault(p => p.Name == s.Provider)?.SeesImages == true;

    internal static void AddPhotoReading(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection("PhotoReading").Get<PhotoReadingSettings>(o => o.ErrorOnUnknownConfiguration = true) ?? new(); settings.Validate();
        services.AddSingleton(settings); services.AddSingleton<PhotoReadingRateLimiter>();
    }

    public static void MapPhotoReadings(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/equipment-hierarchy/{vessel:guid}/measurement-points/{point:guid}/photo-drafts").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PhotoReadingDraftList").Produces<PhotoReadingPage>()
            .WithDescription("Photo reading drafts of one measurement point (newest first, at most 50). A draft is an AI suggestion, never a reading; EXPIRED is derived from its age.");
        g.MapGet("/{id:guid}", One).WithName("PhotoReadingDraftRead").Produces<PhotoReadingOutcome>();
        g.MapPost("", (Guid vessel, Guid point, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoReadingCreateCommand>(h, db, vessel, "PhotoReadingDraftCreate", CommandAction,
                point, null, (a, v) => CanRequest(a, v), c => c.Id, Create, Outcome, humanOnly: true))
            .WithName("PhotoReadingDraftCreate").Accepts<PhotoReadingCreateCommand>("application/json").Produces<PhotoReadingOutcome>().Produces<PmsFailure>(422)
            .WithDescription("Pins a clean vessel photo (PNG/JPEG) to a MANUAL measurement point as a PENDING draft. Needs ai.vision.enabled for the company and a configured AI service (422 vision_disabled / 503 vision_unavailable). Idempotency-Key.");
        g.MapPost("/{id:guid}/read", Read).WithName("PhotoReadingDraftAsk").Accepts<PhotoReadingReadCommand>("application/json").Produces<PhotoReadingOutcome>().Produces<PmsFailure>(422)
            .WithDescription("Sends the pinned photo to the configured AI service and stores its structured answer (SUGGESTED / UNREADABLE / FAILED). Rate limited; rights are checked again after the service answered. Repeating it on an answered draft returns the draft unchanged.");
        g.MapPost("/{id:guid}/confirm", (Guid vessel, Guid point, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoReadingConfirmCommand>(h, db, vessel,
                "PhotoReadingDraftConfirm", CommandAction, point, id, (a, v) => CanDecide(a, v), _ => id, Confirm, Outcome, humanOnly: true))
            .WithName("PhotoReadingDraftConfirm").Accepts<PhotoReadingConfirmCommand>("application/json").Produces<PhotoReadingOutcome>().Produces<PmsFailure>(422)
            .WithDescription("A named person confirms the value (the suggestion or a correction). Creates one PHOTO_CONFIRMED reading under every reading rule in the same transaction. A unit that differs from the point's is refused (no conversion). Idempotency-Key.");
        g.MapPost("/{id:guid}/reject", (Guid vessel, Guid point, Guid id, HttpContext h, PoseidonDbContext db) => PmsCommands.Run<PhotoReadingRejectCommand>(h, db, vessel,
                "PhotoReadingDraftReject", CommandAction, point, id, (a, v) => CanDecide(a, v), _ => id, Reject, Outcome, humanOnly: true))
            .WithName("PhotoReadingDraftReject").Accepts<PhotoReadingRejectCommand>("application/json").Produces<PhotoReadingOutcome>().Produces<PmsFailure>(422);
    }

    internal static PhotoReadingDraftDto Dto(PhotoReadingDraft d, PhotoReadingSettings s, DateTimeOffset now) => new(d.Id, d.PointId, d.FileId, d.FileRevision, d.Task,
        PhotoReadingPolicy.Effective(d.State, d.RequestedAt, now, s.DraftDays), d.ReadStatus, d.SuggestedValue, d.SuggestedUnit, d.Confidence,
        d.ReadStatus == PhotoReadingPolicy.Read && PhotoReadingPolicy.LowConfidence(d.Confidence, s.LowConfidence), d.FailureCode, d.ProviderCode, d.ModelCode, d.PromptVersion,
        d.RequestedBy, d.RequestedAt, d.AnsweredAt, d.DecidedBy, d.DecidedAt, d.DecisionReason, d.ReadingId, d.RequestedAt.AddDays(s.DraftDays), d.Revision, d.Version, d.Provenance);

    private static async Task<bool> VisionOn(PoseidonDbContext db, CopilotSettings s, IServiceProvider services, CancellationToken ct) =>
        PhotoReadingPolicy.Enabled(await db.TenantAiSettings.AsNoTracking().Select(r => r.VisionEnabled).SingleOrDefaultAsync(ct), ProviderReady(s, services));

    private static async Task<IResult?> ReadGate(HttpContext h, PoseidonDbContext db, Guid vessel)
    {
        h.Response.Headers.CacheControl = "no-store";
        var actor = PmsCommands.Actor(h);
        if (!CanRead(actor) || db.TenantId != actor!.TenantId) return await PmsCommands.Fail(h, ReadAction, 403, "permission_denied");
        if (!await PmsCommands.InScope(db, actor, vessel, h.RequestAborted)) return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found");
        return null;
    }

    private static async Task<IResult> List(Guid vessel, Guid point, HttpContext h, PoseidonDbContext db, PhotoReadingSettings settings, CopilotSettings copilot)
    {
        if (await ReadGate(h, db, vessel) is { } denied) return denied;
        var ct = h.RequestAborted; var now = PmsCommands.Now(h);
        var row = await db.MeasurementPoints.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == point, ct);
        if (row == null) return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found", point);
        var items = await db.PhotoReadingDrafts.AsNoTracking().Where(d => d.VesselId == vessel && d.PointId == point)
            .OrderByDescending(d => d.RequestedAt).ThenByDescending(d => d.Id).Take(50).ToArrayAsync(ct);
        var a = PmsCommands.Actor(h); var human = a != null && CertificateRenewalEndpoints.Human(h, a);
        await PmsCommands.Audit(h, ReadAction, "Success", point);
        return Results.Json(new PhotoReadingPage([.. items.Select(d => Dto(d, settings, now))], await VisionOn(db, copilot, h.RequestServices, ct), ProviderReady(copilot, h.RequestServices),
            human && CanRequest(a, vessel), human && CanDecide(a, vessel), settings.LowConfidence, settings.DraftDays, row.Unit, row.Source), PmsCommands.Json);
    }

    private static async Task<IResult> One(Guid vessel, Guid point, Guid id, HttpContext h, PoseidonDbContext db)
    {
        if (await ReadGate(h, db, vessel) is { } denied) return denied;
        if (await Outcome(db, PmsCommands.Actor(h)!, vessel, id, h, h.RequestAborted) is not PhotoReadingOutcome o || o.Draft.PointId != point)
            return await PmsCommands.Fail(h, ReadAction, 404, "resource_not_found", id);
        await PmsCommands.Audit(h, ReadAction, "Success", id);
        return Results.Json(o, PmsCommands.Json);
    }

    private static async Task<object?> Outcome(PoseidonDbContext db, TrustedActor actor, Guid vessel, Guid id, HttpContext h, CancellationToken ct)
    {
        var d = await db.PhotoReadingDrafts.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (d == null) return null;
        var reading = d.ReadingId == null ? null : await db.MeasurementReadings.AsNoTracking().SingleOrDefaultAsync(r => r.VesselId == vessel && r.Id == d.ReadingId, ct);
        return new PhotoReadingOutcome(Dto(d, h.RequestServices.GetRequiredService<PhotoReadingSettings>(), PmsCommands.Now(h)), reading == null ? null : MeasurementPointEndpoints.Dto(reading));
    }

    // Only a plain vessel photo: not a personal crew file, an expense receipt or a controlled document revision (those never go to the AI service).
    internal static IQueryable<StoredFile> Photos(PoseidonDbContext db, Guid vessel) =>
        db.StoredFiles.Where(f => f.VesselId == vessel && PhotoReadingPolicy.ImageMimes.Contains(f.Mime) &&
            db.FileStages.Any(s => s.Id == f.Id && s.VesselId == vessel && s.PersonId == null && s.DocumentId == null && s.ExpenseClaimId == null));

    private static async Task<PmsOutcome> Create(PmsContext<PhotoReadingCreateCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var pointId = c.RouteId!.Value;
        if (cmd.Id == Guid.Empty || cmd.FileId == Guid.Empty) return PmsOutcome.Fail(400, "invalid_request");
        var copilot = c.Http.RequestServices.GetRequiredService<CopilotSettings>();
        if (!ProviderReady(copilot, c.Http.RequestServices)) return PmsOutcome.Fail(503, PhotoReadingPolicy.VisionUnavailable);
        if (!await VisionOn(db, copilot, c.Http.RequestServices, c.Ct)) return PmsOutcome.Fail(422, PhotoReadingPolicy.VisionDisabled);
        var point = await db.MeasurementPoints.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.Vessel && p.Id == pointId, c.Ct);
        if (point == null) return PmsOutcome.Fail(404, "resource_not_found");
        // A photo reading is a manual reading; a DEVICE point is fed by its device.
        if (point.Source != PmsMeasurementPolicy.Manual) return PmsOutcome.Fail(422, PhotoReadingPolicy.PointNotManual);
        if (await db.PhotoReadingDrafts.AnyAsync(d => d.Id == cmd.Id, c.Ct)) return PmsOutcome.Fail(409, "version_conflict");
        // Another vessel's or a non-photo file is indistinguishable from a missing one.
        var file = await Photos(db, c.Vessel).AsNoTracking().SingleOrDefaultAsync(f => f.Id == cmd.FileId, c.Ct);
        if (file == null) return PmsOutcome.Fail(404, PhotoReadingPolicy.FileNotUsable);
        db.PhotoReadingDrafts.Add(new PhotoReadingDraft { TenantId = c.Actor.TenantId, VesselId = c.Vessel, Id = cmd.Id, PointId = point.Id, FileId = file.Id,
            FileRevision = file.Revision, FileChecksum = file.Checksum, Task = PhotoReadingPolicy.MeterReading, PromptVersion = PhotoReadingPolicy.PromptVersion,
            State = PhotoReadingPolicy.Pending, RequestedBy = c.Actor.Id, RequestedAt = c.Now, Revision = 1 });
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<PmsOutcome> Confirm(PmsContext<PhotoReadingConfirmCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var pointId = c.RouteId!.Value; var id = c.SubId!.Value;
        var settings = c.Http.RequestServices.GetRequiredService<PhotoReadingSettings>();
        if (cmd.MeasuredAt == default || !PmsCommands.Text(cmd.Reason, PhotoReadingPolicy.MaxReason)) return PmsOutcome.Fail(400, "invalid_request");
        if (string.IsNullOrWhiteSpace(cmd.Value)) return PmsOutcome.Fail(422, PhotoReadingPolicy.ValueRequired);
        var draft = await db.PhotoReadingDrafts.SingleOrDefaultAsync(d => d.VesselId == c.Vessel && d.Id == id && d.PointId == pointId, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != cmd.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (PhotoReadingPolicy.CanConfirm(PhotoReadingPolicy.Effective(draft.State, draft.RequestedAt, c.Now, settings.DraftDays)) is { } refused)
            return PmsOutcome.Fail(409, refused);
        var point = await db.MeasurementPoints.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == c.Vessel && p.Id == pointId, c.Ct);
        if (point == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (point.Source != PmsMeasurementPolicy.Manual) return PmsOutcome.Fail(422, PhotoReadingPolicy.PointNotManual);
        if (!PhotoReadingPolicy.UnitMatches(draft.SuggestedUnit, point.Unit)) return PmsOutcome.Fail(422, PhotoReadingPolicy.UnitMismatch);
        // The value is the person's: the suggestion or a correction. It passes every reading rule; the AI answer cannot skip one.
        var readingId = Guid.NewGuid();
        var added = await MeasurementPointEndpoints.Append(db, c.Actor, c.Vessel, point, readingId, cmd.Value.Trim(), cmd.MeasuredAt, PhotoReadingPolicy.PhotoConfirmed,
            "photo-draft:" + draft.Id.ToString("D"), draft.FileId, c.Now, c.Http, c.Ct);
        if (added.Status != 200) return added;
        db.Entry(draft).Property(d => d.Version).OriginalValue = cmd.ExpectedVersion;
        draft.State = PhotoReadingPolicy.Confirmed; draft.DecidedBy = c.Actor.Id; draft.DecidedAt = c.Now; draft.DecisionReason = string.IsNullOrWhiteSpace(cmd.Reason) ? null : cmd.Reason.Trim();
        draft.ReadingId = readingId; draft.Revision = checked(draft.Revision + 1);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(draft.Id, draft.Revision);
    }

    private static async Task<PmsOutcome> Reject(PmsContext<PhotoReadingRejectCommand> c)
    {
        var cmd = c.Command; var db = c.Db; var pointId = c.RouteId!.Value; var id = c.SubId!.Value;
        var settings = c.Http.RequestServices.GetRequiredService<PhotoReadingSettings>();
        if (cmd.Reason?.Trim() is not { Length: > 0 } reason || !PmsCommands.Text(reason, PhotoReadingPolicy.MaxReason)) return PmsOutcome.Fail(400, "invalid_request");
        var draft = await db.PhotoReadingDrafts.SingleOrDefaultAsync(d => d.VesselId == c.Vessel && d.Id == id && d.PointId == pointId, c.Ct);
        if (draft == null) return PmsOutcome.Fail(404, "resource_not_found");
        if (draft.Version != cmd.ExpectedVersion) return PmsOutcome.Fail(409, "version_conflict");
        if (PhotoReadingPolicy.CanReject(PhotoReadingPolicy.Effective(draft.State, draft.RequestedAt, c.Now, settings.DraftDays)) is { } refused)
            return PmsOutcome.Fail(409, refused);
        db.Entry(draft).Property(d => d.Version).OriginalValue = cmd.ExpectedVersion;
        draft.State = PhotoReadingPolicy.Rejected; draft.DecidedBy = c.Actor.Id; draft.DecidedAt = c.Now; draft.DecisionReason = reason; draft.Revision = checked(draft.Revision + 1);
        await db.SaveChangesAsync(c.Ct);
        return PmsOutcome.Ok(draft.Id, draft.Revision);
    }

    // The AI step. Not a PmsCommands receipt: the effect is bound to the draft itself (only a PENDING draft at the expected version is answered,
    // under optimistic concurrency), so a repeat after an answer returns the stored answer and never calls the service again.
    private static async Task<IResult> Read(Guid vessel, Guid point, Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await PmsCommands.Fail(h, VisionAction, 400, "invalid_query", id);
        var a = PmsCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !CanRequest(a, vessel)) return await PmsCommands.Fail(h, VisionAction, 403, "permission_denied", id);
        if (!CertificateRenewalEndpoints.Human(h, a)) return await PmsCommands.Fail(h, VisionAction, 403, "human_actor_required", id);
        if (!await PmsCommands.InScope(db, a, vessel, ct)) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await PmsCommands.Fail(h, VisionAction, 403, "csrf_invalid", id); }
        if (await RiskCommands.Body<PhotoReadingReadCommand>(h, ct) is not { } x) return await PmsCommands.Fail(h, VisionAction, 400, "invalid_request", id);

        var settings = h.RequestServices.GetRequiredService<PhotoReadingSettings>(); var copilot = h.RequestServices.GetRequiredService<CopilotSettings>();
        var draft = await db.PhotoReadingDrafts.AsNoTracking().SingleOrDefaultAsync(d => d.VesselId == vessel && d.Id == id && d.PointId == point, ct);
        if (draft == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        if (draft.State != PhotoReadingPolicy.Pending)
        {
            await PmsCommands.Audit(h, VisionAction, "Success", id);
            return Results.Json(await Outcome(db, a, vessel, id, h, ct), PmsCommands.Json);
        }
        if (draft.Version != x.ExpectedVersion) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        if (PhotoReadingPolicy.Effective(draft.State, draft.RequestedAt, PmsCommands.Now(h), settings.DraftDays) == PhotoReadingPolicy.Expired)
            return await PmsCommands.Fail(h, VisionAction, 409, PhotoReadingPolicy.DraftExpired, id);
        if (!ProviderReady(copilot, h.RequestServices)) return await PmsCommands.Fail(h, VisionAction, 503, PhotoReadingPolicy.VisionUnavailable, id);
        if (!await VisionOn(db, copilot, h.RequestServices, ct)) return await PmsCommands.Fail(h, VisionAction, 422, PhotoReadingPolicy.VisionDisabled, id);
        var pointRow = await db.MeasurementPoints.AsNoTracking().SingleOrDefaultAsync(p => p.VesselId == vessel && p.Id == point, ct);
        var file = await Photos(db, vessel).AsNoTracking().SingleOrDefaultAsync(f => f.Id == draft.FileId, ct);
        if (pointRow == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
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
            // Written before the photo leaves the server, with closed codes only: never the photo, a value or the answer.
            await PmsCommands.Audit(h, VisionAction, "Attempted", id);
            await PmsCommands.Audit(h, "CopilotModel", CopilotPolicy.ModelCode(model), id);
            await PmsCommands.Audit(h, SendAction, PhotoReadingPolicy.Sent(copilot.Provider!, draft.Task), id);
            try
            {
                var units = PmsMeasurementPolicy.Units.GetValueOrDefault(pointRow.Kind) ?? [];
                json = await h.RequestServices.GetServices<ICopilotProvider>().Last(p => p.Name == copilot.Provider)
                    .ReadPhoto(bytes, file.Mime, PhotoReadingPolicy.Instructions(pointRow.Kind, pointRow.Unit, units, pointRow.Precision), model, ct);
                if (json == null) failure = PhotoReadingPolicy.OutputInvalid;
            }
            catch (CopilotUnavailableException ex)
            {
                h.RequestServices.GetRequiredService<ILogger<PhotoReadingSettings>>().LogWarning("The photo reading service failed with {Code}. Correlation {CorrelationId}", ex.Message, h.TraceIdentifier);
                // An outage is not an answer: the draft stays PENDING and can be read again later.
                await PmsCommands.Audit(h, VisionAction, ex.Message, id);
                return Results.Json(new PmsFailure(PhotoReadingPolicy.VisionUnavailable, h.TraceIdentifier), PmsCommands.Json, statusCode: 503);
            }
            catch (Exception ex) when (ex is not AuditUnavailableException) { await PmsCommands.Audit(h, VisionAction, ex is OperationCanceledException ? "copilot_cancelled" : "Failed", id); throw; }
        }
        var reply = json == null ? null : PhotoReadingPolicy.Parse(json, pointRow.Kind, pointRow.Precision);
        if (json != null && reply == null) failure = PhotoReadingPolicy.OutputInvalid;

        // Rights can have changed while the service worked: the answer is stored only for a person who may still ask.
        try
        {
            if (await MembershipSessionGate.RecheckAsync(h, ct) is not { } live || !CanRequest(live, vessel) || !await PmsCommands.InScope(db, live, vessel, ct))
                return await PmsCommands.Fail(h, VisionAction, 403, "permission_denied", id);
        }
        catch (Exception ex) when (ex is not AuditUnavailableException && !ct.IsCancellationRequested && MembershipSessionGate.StateUnavailable(ex))
        { return await PmsCommands.Fail(h, VisionAction, 503, "service_unavailable", id); }
        // QA RAD-007-S1 #2: the company switch, the point definition and the photo pin can also have changed; an answer to an earlier question is not stored.
        if (!await VisionOn(db, copilot, h.RequestServices, ct)) return await PmsCommands.Fail(h, VisionAction, 422, PhotoReadingPolicy.VisionDisabled, id);
        if (!await db.MeasurementPoints.AsNoTracking().AnyAsync(p => p.VesselId == vessel && p.Id == point && p.Kind == pointRow.Kind && p.Unit == pointRow.Unit &&
                p.Precision == pointRow.Precision && p.Source == pointRow.Source, ct)) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        if (!await Photos(db, vessel).AsNoTracking().AnyAsync(f => f.Id == draft.FileId && f.Revision == draft.FileRevision && f.Checksum == draft.FileChecksum, ct))
            return await PmsCommands.Fail(h, VisionAction, 409, PhotoReadingPolicy.FileNotUsable, id);

        var row = await db.PhotoReadingDrafts.SingleOrDefaultAsync(d => d.VesselId == vessel && d.Id == id, ct);
        if (row == null) return await PmsCommands.Fail(h, VisionAction, 404, "resource_not_found", id);
        if (row.State != PhotoReadingPolicy.Pending || row.Version != x.ExpectedVersion) return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id);
        db.Entry(row).Property(d => d.Version).OriginalValue = x.ExpectedVersion;
        row.ProviderCode = copilot.Provider; row.ModelCode = CopilotPolicy.ModelCode(model); row.AnsweredAt = PmsCommands.Now(h); row.Revision = checked(row.Revision + 1);
        if (reply == null) { row.State = PhotoReadingPolicy.Failed; row.FailureCode = failure ?? PhotoReadingPolicy.OutputInvalid; }
        else { row.State = PhotoReadingPolicy.StateOf(reply); row.ReadStatus = reply.ReadStatus; row.SuggestedValue = reply.Value; row.SuggestedUnit = reply.Unit; row.Confidence = reply.Confidence; }
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return await PmsCommands.Fail(h, VisionAction, 409, "version_conflict", id); }
        db.ChangeTracker.Clear();
        await PmsCommands.Audit(h, VisionAction, row.State, id);
        return Results.Json(await Outcome(db, a, vessel, id, h, ct), PmsCommands.Json);
    }
}
