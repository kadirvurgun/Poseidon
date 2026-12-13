using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveRegulatoryDraft(uint? ExpectedVersion, RegulatoryDraftContent? Content);
public sealed record RegulatoryDraftDto(Guid TenantId, VesselDto Vessel, uint Version, long Revision,
    DateTimeOffset? SavedAt, string Provenance, RegulatoryDraftContent Content);
public sealed record RegulatoryRevisionDto(long Revision, DateTimeOffset SavedAt, string Provenance, RegulatoryDraftContent Content);
internal sealed record CurrentRegulatoryDraft(bool Readable, RegulatoryDraft? Draft);

public static class RegulatoryDraftEndpoints
{
    public static void MapRegulatoryDrafts(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/vessels/{id:guid}/regulatory-profile").RequireAuthorization("DirectoryRead");
        group.MapGet("", Read).WithName("GetRegulatoryDraft").Produces<RegulatoryDraftDto>()
            .Produces(401).Produces(403).Produces(404).Produces(503);
        group.MapGet("/history", History).WithName("GetRegulatoryHistory").Produces<PageDto<RegulatoryRevisionDto>>()
            .Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
        group.MapPut("", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
            [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Save(id, http))
            .WithName("SaveRegulatoryDraft").Accepts<SaveRegulatoryDraft>("application/json").Produces<RegulatoryDraftDto>()
            .ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503)
            .WithDescription("Draft only. Trusted vessel edit grant, CSRF and Idempotency-Key required. expectedVersion 0 creates an absent draft; otherwise use returned xmin. No submission, verification or operational release.");
    }

    private static TrustedActor Actor(HttpContext http) => http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
    private static RegulatoryDraftDto Dto(TrustedActor actor, Vessel vessel, RegulatoryDraft? draft) => new(actor.TenantId,
        new(vessel.Id, vessel.CompanyId, vessel.Code, vessel.Name, vessel.Kind.ToString(), vessel.Version, actor.CanEditVessel(vessel.Id), vessel.Status),
        draft?.Version ?? 0, draft?.Revision ?? 0, draft?.SavedAt, draft?.Provenance ?? "Missing",
        draft == null ? new() : RegulatoryDraftStorage.Deserialize(draft.ContentJson));

    // Shared by owning and cross-module reads after the vessel selector is scoped.
    // Binding and content use ONE statement snapshot. SQL conditional projections
    // withhold restricted values rather than loading them and redacting afterward.
    internal static async Task<CurrentRegulatoryDraft> ReadCurrent(TrustedActor actor, Guid vessel, PoseidonDbContext db, CancellationToken ct)
    {
        var files = actor.Permissions.Contains("file.read");
        var row = await db.RegulatoryDrafts.AsNoTracking().Where(x => x.VesselId == vessel).Select(x => new {
            Readable = files || x.ConstructionFileId == null,
            Content = files || x.ConstructionFileId == null ? x.ContentJson : null,
            Revision = files || x.ConstructionFileId == null ? (long?)x.Revision : null,
            Version = files || x.ConstructionFileId == null ? (uint?)x.Version : null,
            SavedAt = files || x.ConstructionFileId == null ? (DateTimeOffset?)x.SavedAt : null,
            Provenance = files || x.ConstructionFileId == null ? x.Provenance : null
        }).SingleOrDefaultAsync(ct);
        if (row == null) return new(true, null);
        if (!row.Readable) return new(false, null);
        return new(true, new() { TenantId = actor.TenantId, VesselId = vessel, ContentJson = row.Content!,
            Revision = row.Revision!.Value, Version = row.Version!.Value, SavedAt = row.SavedAt!.Value, Provenance = row.Provenance! });
    }

    private static async Task<IResult> Read(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit)
    {
        var actor = Actor(http);
        var vessel = await actor.Scope(db.Vessels.AsNoTracking()).SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (vessel == null) { await audit.WriteAsync(http, "ProfileRead", "NotFound", resourceId: id); return Results.NotFound(); }
        var source = await ReadCurrent(actor, id, db, http.RequestAborted);
        if (!source.Readable) {
            await audit.WriteAsync(http, "ProfileRead", "permission_denied", resourceId: id); return Results.StatusCode(403);
        }
        var projection = Dto(actor, vessel, source.Draft);
        await audit.WriteAsync(http, "ProfileRead", "Success", resourceId: id);
        return Results.Ok(projection);
    }

    private static async Task<IResult> History(Guid id, HttpContext http, PoseidonDbContext db, SecurityAudit audit, int? offset, int? limit)
    {
        var actor = Actor(http);
        var allowed = await actor.Scope(db.Vessels.AsNoTracking()).AnyAsync(x => x.Id == id, http.RequestAborted);
        if (!allowed) { await audit.WriteAsync(http, "ProfileHistory", "NotFound", resourceId: id); return Results.NotFound(); }
        var invalid = offset is < 0 or > 100000 || limit is < 1 or > 100;
        var (skip, take) = invalid ? (0, 25) : (offset ?? 0, limit ?? 25);
        var files = actor.Permissions.Contains("file.read");
        // One statement snapshot covers the WHOLE history gate and the page.
        // Rooting in the visible vessel retains the denial even for an empty or
        // out-of-range page. The child filter withholds every content column if
        // any history revision is restricted; do not filter just that revision.
        var snapshot = await actor.Scope(db.Vessels.AsNoTracking()).Where(v => v.Id == id)
            .Select(v => new {
                Readable = files || !db.RegulatoryDraftRevisions.Any(r => r.VesselId == v.Id && r.ConstructionFileId != null),
                Rows = db.RegulatoryDraftRevisions.AsNoTracking()
                    .Where(r => !invalid && r.VesselId == v.Id && (files || !db.RegulatoryDraftRevisions.Any(blocked =>
                        blocked.VesselId == v.Id && blocked.ConstructionFileId != null)))
                    .OrderByDescending(r => r.Revision).Skip(skip).Take(take + 1)
                    .Select(r => new { r.Revision, r.SavedAt, r.Provenance, r.ContentJson }).ToArray()
            }).AsSingleQuery().SingleOrDefaultAsync(http.RequestAborted);
        if (snapshot == null) { await audit.WriteAsync(http, "ProfileHistory", "NotFound", resourceId: id); return Results.NotFound(); }
        if (!snapshot.Readable) {
            await audit.WriteAsync(http, "ProfileHistory", "permission_denied", resourceId: id); return Results.StatusCode(403);
        }
        if (invalid) { await audit.WriteAsync(http, "ProfileHistory", "Invalid", resourceId: id); return Results.BadRequest(); }
        var projection = new PageDto<RegulatoryRevisionDto>(snapshot.Rows.Take(take).Select(x =>
            new RegulatoryRevisionDto(x.Revision, x.SavedAt, x.Provenance, RegulatoryDraftStorage.Deserialize(x.ContentJson))).ToArray(), skip, take, snapshot.Rows.Length > take);
        await audit.WriteAsync(http, "ProfileHistory", "Success", resourceId: id);
        return Results.Ok(projection);
    }

    private static async Task<IResult> Save(Guid id, HttpContext http)
    {
        var actor = Actor(http);
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? errors = null)
        {
            await audit.WriteAsync(http, "ProfileSave", code, resourceId: id);
            return Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
                { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });
        }
        await audit.WriteAsync(http, "ProfileSave", "Attempted", resourceId: id);
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        // Scope and edit authorization are reevaluated before every receipt lookup, including replay.
        var vessel = await actor.Scope(db.Vessels.AsNoTracking()).SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (vessel == null) return await Fail(404, "resource_not_found");
        // PLAN-1511-5402: exact action derived equal to the former CanEditVessel(id) predicate.
        var access = new ExactAccessRequest(ExactActionCatalog.VesselRegulatoryProfileDraftSave,
            ExactActionCatalog.PurposeRegulatoryProfileDraft, vessel.TenantId, id);
        var decision = ExactActionAccess.Evaluate(actor, access);
        if (!decision.Allowed) return await Fail(403, "permission_denied");
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength > 32768) return await Fail(400, "invalid_request");
        SaveRegulatoryDraft command;
        try
        {
            using var buffer = new MemoryStream();
            var bytes = new byte[4096]; int count;
            while ((count = await http.Request.Body.ReadAsync(bytes, http.RequestAborted)) > 0)
            {
                if (buffer.Length + count > 32768) return await Fail(400, "invalid_request");
                buffer.Write(bytes, 0, count);
            }
            using var document = JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = 6 });
            ApplicabilityEngine.RejectDuplicateKeys(document.RootElement);
            command = document.RootElement.Deserialize<SaveRegulatoryDraft>(new JsonSerializerOptions(JsonSerializerDefaults.Web) { MaxDepth = 6, PropertyNameCaseInsensitive = false }) ?? throw new JsonException();
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        if (command.ExpectedVersion == null || command.Content == null) return await Fail(400, "validation_failed");
        var (content, errors) = RegulatoryDraftPolicy.Normalize(command.Content);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        // Returns null when current access holds, otherwise the failure code. The exact action is
        // re-resolved from the live membership on every call (pre-receipt, replay and pre-commit).
        async Task<string?> RecordAccess() {
            var live = Actor(http);
            if (live == null || live.Id != actor.Id || live.TenantId != actor.TenantId ||
                !ExactActionAccess.RevalidateBeforeCommit(http, decision, access, actor.Id).Allowed ||
                !await live.Scope(db.Vessels).AnyAsync(v => v.Id == id, http.RequestAborted)) return "permission_denied";
            if (!live.Permissions.Contains("file.read") && (content.ConstructionRecord != null || await db.RegulatoryDrafts.AnyAsync(x => x.VesselId == id && x.ConstructionFileId != null, http.RequestAborted))) return "construction_record_unavailable";
            if (content.ConstructionRecord is not { } pin) return null;
            return await db.StoredFiles.AnyAsync(f => f.Id == pin.Id && f.VesselId == id && f.Revision == pin.Revision && f.Checksum == pin.Checksum &&
                db.FileStages.Any(s => s.Id == f.Id && s.VesselId == id && s.PersonId == null && s.DocumentId == null && s.State == "CleanTransport"), http.RequestAborted)
                ? null : "construction_record_unavailable";
        }
        if (await RecordAccess() is { } accessFailure) return await Fail(403, accessFailure);
        var keys = http.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        if (key == null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            return await Fail(400, "invalid_idempotency_key");
        var json = RegulatoryDraftStorage.Serialize(content);
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"ProfileSave/{id}/{command.ExpectedVersion}/{json}")));
        async Task<IResult?> Replay()
        {
            if (await RecordAccess() is { } replayFailure) return await Fail(403, replayFailure);
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != "ProfileSave" || receipt.ResourceId != id || receipt.Fingerprint != fingerprint)
                return await Fail(409, "idempotency_key_reused");
            if (receipt.ProfileOutcomeJson == null) return await Fail(409, "historical_outcome_unavailable");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            return Results.Content(receipt.ProfileOutcomeJson, "application/json");
        }
        var replay = await Replay(); if (replay != null) return replay;
        var draft = await db.RegulatoryDrafts.SingleOrDefaultAsync(x => x.VesselId == id, http.RequestAborted);
        if ((draft?.Version ?? 0) != command.ExpectedVersion) return await Replay() ?? await Fail(409, "version_conflict");
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, http.RequestAborted);
        try
        {
            if (content.ConstructionRecord is { } record) {
                var stage = await db.FileStages.SingleOrDefaultAsync(s => s.Id == record.Id && s.VesselId == id && s.PersonId == null && s.DocumentId == null && s.State == "CleanTransport", http.RequestAborted);
                if (stage == null) return await Fail(403, "construction_record_unavailable");
                // CleanTransport is terminal and database-immutable. A no-op
                // UPDATE is forbidden by guard_stage; retain the exact read
                // here and the live access check before commit instead.
            }
            if (draft == null)
            {
                draft = new() { TenantId = actor.TenantId, VesselId = id, ContentJson = json, Provenance = "Missing" };
                db.RegulatoryDrafts.Add(draft);
            }
            else
            {
                db.Entry(draft).Property(x => x.Version).OriginalValue = command.ExpectedVersion.Value;
                // Always issue an audited UPDATE with xmin, even for unchanged values.
                db.Entry(draft).Property(x => x.ContentJson).IsModified = true;
            }
            draft.ContentJson = json; draft.Revision++;
            draft.ConstructionFileId = content.ConstructionRecord?.Id;
            draft.ConstructionFileRevision = content.ConstructionRecord?.Revision;
            draft.ConstructionFileChecksum = content.ConstructionRecord?.Checksum;
            // PostgreSQL timestamps have microsecond precision. Return the same timestamp a
            // subsequent history/read/replay will observe, without a sub-microsecond drift.
            var savedAt = http.UtcNow();
            draft.SavedAt = savedAt.AddTicks(-(savedAt.Ticks % 10));
            draft.Provenance = content.Declaration.State == "Known" || content.SourceReference.State == "Known" ? "DeclaredUnverified" :
                content.Declaration.State == "Unknown" || content.SourceReference.State == "Unknown" ? "Unknown" : "Missing";
            db.RegulatoryDraftRevisions.Add(draft.Snapshot());
            await db.SaveChangesAsync(http.RequestAborted);
            var outcomeJson = JsonSerializer.Serialize(Dto(actor, vessel, draft), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            db.CommandReceipts.Add(new() { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = "ProfileSave",
                Fingerprint = fingerprint, ResourceId = id, CommittedAt = draft.SavedAt, RegisterRevision = draft.Revision, RegisterVersion = draft.Version, ProfileVesselId = id, ProfileOutcomeJson = outcomeJson });
            await db.SaveChangesAsync(http.RequestAborted);
            // Commit-time revalidation (54.02 A03-007 step 8): revoked access rolls back the write.
            if (await RecordAccess() is { } commitFailure) {
                await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
                return await Fail(403, commitFailure);
            }
            await transaction.CommitAsync(http.RequestAborted);
            return Results.Content(outcomeJson, "application/json");
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "version_conflict");
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            var state = PostgresFailure.Provider(ex)?.SqlState;
            return await Replay() ?? await Fail(state is "40001" or "40P01" ? 409 : 503, state is "40001" or "40P01" ? "version_conflict" : "service_unavailable");
        }
    }
}
