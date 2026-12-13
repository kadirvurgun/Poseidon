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

// RAD-006 IMO-number based vessel identity history. GET lists the vessel's declared entries (name, flag, registered owner,
// operator, MMSI, call sign) newest effective first with the current value per attribute; POST appends one entry or a correction
// that supersedes an older entry of the same vessel and attribute. Nothing is edited or deleted. Declared master data only:
// "Declared" provenance, no verification state, and no sanctions screening (Screening = NotConfigured until the customer
// connects an authorized provider). The vessel definition's own name and particulars are not changed by an entry.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VesselIdentityEntryCommand(string? Attribute, string? Value, DateOnly? EffectiveFrom, string? SourceReference, string? Note, Guid? SupersedesId);

public sealed record VesselIdentityEntryDto(Guid Id, string Attribute, string Value, DateOnly EffectiveFrom, string? SourceReference, string? Note,
    Guid? SupersedesId, Guid? SupersededById, bool Current, DateTimeOffset RecordedAt, string Provenance);

public sealed record VesselIdentityHistoryDto(Guid VesselId, string? ImoNumber, IReadOnlyList<VesselIdentityEntryDto> Current, IReadOnlyList<VesselIdentityEntryDto> Items,
    int Total, int Offset, int Limit, string Screening, bool CanRecord);

public static class VesselIdentityHistoryEndpoints
{
    private const string Action = "VesselIdentityRecord", ReadAction = "VesselIdentityRead";
    public const string ScreeningNotConfigured = "NotConfigured";

    internal static void MapVesselIdentityHistory(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/vessels/{id:guid}/identity-history", (Guid id, HttpContext http, int? offset, int? limit) => List(http, id, offset, limit))
            .RequireAuthorization("DirectoryRead").WithName("GetVesselIdentityHistory").WithSummary("GetVesselIdentityHistory")
            .WithDescription("RAD-006 declared vessel identity history (name, flag, registered owner, operator, MMSI, call sign), newest effective first; " +
                "current marks the latest effective entry per attribute that no correction supersedes. Provenance is always Declared; Screening is NotConfigured " +
                "(no sanctions source is connected, no screening result exists). Vessel-scoped read; offset ≥ 0, limit 1–100.")
            .Produces<VesselIdentityHistoryDto>().Produces(400).Produces(401).Produces(403).Produces(404).Produces(503);
        app.MapPost("/api/v1/vessels/{id:guid}/identity-history", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Record(http, id))
            .RequireAuthorization("DirectoryRead").WithName("RecordVesselIdentityEntry").WithSummary("RecordVesselIdentityEntry")
            .WithDescription("Append one declared identity entry (or a correction with supersedesId and a note). Validation (400 validation_failed): attribute unknown_attribute, " +
                "value required|invalid_length_or_control|iso_country_code_required|nine_digits_required|invalid_call_sign, effectiveFrom required|out_of_range, " +
                "sourceReference/note invalid_length_or_control, note correction_reason_required. A correction of an already corrected entry ⇒ 409 identity_entry_superseded; " +
                "of another vessel's or attribute's entry ⇒ 409 identity_entry_mismatch. Vessel editor (same exact action as PUT /vessels/{id}); antiforgery and a " +
                "16–80 character Idempotency-Key required. Allowed on a retired vessel (history of a sold ship).")
            .Accepts<VesselIdentityEntryCommand>("application/json").Produces<VesselIdentityHistoryDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);
    }

    private static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    private static bool CanRecord(TrustedActor actor, Vessel vessel) => ExactActionAccess.Evaluate(actor,
        new ExactAccessRequest(ExactActionCatalog.VesselDirectoryUpdate, ExactActionCatalog.PurposeDirectoryMaintenance, vessel.TenantId, vessel.Id)).Allowed;

    internal static async Task<VesselIdentityHistoryDto> Read(TrustedActor actor, PoseidonDbContext db, Vessel vessel, int offset, int limit, CancellationToken ct)
    {
        // QA RAD-006 #2/#3: the current value per attribute and the correction links come from the whole (key-only) set, never
        // from one page, and the total is the real count; only the listed page carries values.
        var keys = await db.VesselIdentityEntries.AsNoTracking().Where(x => x.VesselId == vessel.Id)
            .Select(x => new { x.Id, x.Attribute, x.EffectiveFrom, x.RecordedAt, x.SupersedesId }).ToListAsync(ct);
        var currentIds = VesselIdentityHistoryPolicy.Current(keys.Select(x => new VesselIdentityEntryView(x.Id, x.Attribute, "", x.EffectiveFrom, x.RecordedAt, x.SupersedesId)))
            .Values.Select(x => x.Id).ToHashSet();
        var supersededBy = keys.Where(x => x.SupersedesId != null).ToDictionary(x => x.SupersedesId!.Value, x => x.Id);
        var ordered = db.VesselIdentityEntries.AsNoTracking().Where(x => x.VesselId == vessel.Id)
            .OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.RecordedAt).ThenByDescending(x => x.Id);
        var page = await ordered.Skip(offset).Take(limit).ToListAsync(ct);
        var current = await db.VesselIdentityEntries.AsNoTracking().Where(x => x.VesselId == vessel.Id && currentIds.Contains(x.Id)).ToListAsync(ct);
        VesselIdentityEntryDto Dto(VesselIdentityEntry x) => new(x.Id, x.Attribute, x.Value, x.EffectiveFrom, x.SourceReference, x.Note,
            x.SupersedesId, supersededBy.TryGetValue(x.Id, out var by) ? by : null, currentIds.Contains(x.Id), x.RecordedAt, "Declared");
        return new(vessel.Id, vessel.ImoNumber,
            current.OrderBy(x => Array.IndexOf(VesselIdentityHistoryPolicy.Attributes, x.Attribute)).Select(Dto).ToList(),
            page.Select(Dto).ToList(), keys.Count, offset, limit, ScreeningNotConfigured, CanRecord(actor, vessel));
    }

    private static async Task<IResult> List(HttpContext http, Guid id, int? offset, int? limit)
    {
        var actor = http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        if (offset is < 0 || limit is < 1 or > VesselIdentityHistoryPolicy.PageLimit)
        {
            await audit.WriteAsync(http, ReadAction, "Invalid", resourceId: id);
            return Results.BadRequest(new { code = "invalid_page" });
        }
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        var vessel = await actor.Scope(db.Vessels).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (vessel == null)
        {
            await audit.WriteAsync(http, ReadAction, "NotFound", resourceId: id);
            return Results.NotFound(new { code = "resource_not_found" });
        }
        var page = await Read(actor, db, vessel, offset ?? 0, limit ?? 50, http.RequestAborted);
        await audit.WriteAsync(http, ReadAction, "Success", resourceId: id);
        return Results.Ok(page);
    }

    private static async Task<IResult> Record(HttpContext http, Guid id)
    {
        var actor = http.RequestServices.GetRequiredService<ActorResolver>().Resolve(http.User)!;
        var audit = http.RequestServices.GetRequiredService<SecurityAudit>();
        async Task<IResult> Fail(int status, string code, Dictionary<string, string[]>? fields = null)
        {
            await audit.WriteAsync(http, Action, code, resourceId: id);
            return Problem(http, status, code, fields);
        }
        // Metadata audit persists before parsing or changing business data. Never labelled Success.
        await audit.WriteAsync(http, Action, "Attempted", resourceId: id);
        try { await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 8192) return await Fail(400, "invalid_request");
        VesselIdentityEntryCommand body;
        try
        {
            using var buffer = new MemoryStream();
            var bytes = new byte[1024]; int read;
            while ((read = await http.Request.Body.ReadAsync(bytes, http.RequestAborted)) > 0)
            {
                if (buffer.Length + read > 8192) return await Fail(400, "invalid_request");
                buffer.Write(bytes, 0, read);
            }
            body = JsonSerializer.Deserialize<VesselIdentityEntryCommand>(buffer.ToArray(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { MaxDepth = 4 })
                ?? throw new JsonException();
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        var target = await actor.Scope(db.Vessels).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (target == null) return await Fail(404, "resource_not_found");
        var access = new ExactAccessRequest(ExactActionCatalog.VesselDirectoryUpdate, ExactActionCatalog.PurposeDirectoryMaintenance, target.TenantId, id);
        var decision = ExactActionAccess.Evaluate(actor, access);
        if (!decision.Allowed) return await Fail(403, "permission_denied");
        var input = new VesselIdentityEntryInput(body.Attribute, body.Value, body.EffectiveFrom, body.SourceReference, body.Note, body.SupersedesId);
        var clock = http.RequestServices.GetRequiredService<TimeProvider>();
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime.AddHours(14));
        var errors = VesselIdentityHistoryPolicy.Validate(input, today);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        var attribute = body.Attribute!;
        var value = VesselIdentityHistoryPolicy.NormalizeValue(attribute, body.Value)!;
        var source = VesselIdentityHistoryPolicy.NormalizeText(body.SourceReference);
        var note = VesselIdentityHistoryPolicy.NormalizeText(body.Note);
        var keys = http.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        if (key is null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            { action = Action, id, attribute, value, effectiveFrom = body.EffectiveFrom, source, note, supersedes = body.SupersedesId }))));

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != Action || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            var fresh = await actor.Scope(db.Vessels).AsNoTracking().SingleOrDefaultAsync(x => x.Id == receipt.ResourceId, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(await Read(actor, db, fresh, 0, 50, http.RequestAborted));
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (body.SupersedesId is { } supersedes)
        {
            // Tenant query filter + vessel match: another vessel's or tenant's entry is never named as existing (mismatch for both).
            var old = await db.VesselIdentityEntries.AsNoTracking().SingleOrDefaultAsync(x => x.Id == supersedes && x.VesselId == id, http.RequestAborted);
            if (old == null || old.Attribute != attribute) return await Fail(409, "identity_entry_mismatch", new() { ["supersedesId"] = ["identity_entry_mismatch"] });
            if (await db.VesselIdentityEntries.AnyAsync(x => x.SupersedesId == supersedes, http.RequestAborted))
                return await Fail(409, "identity_entry_superseded", new() { ["supersedesId"] = ["identity_entry_superseded"] });
        }

        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            var now = http.UtcNow();
            db.VesselIdentityEntries.Add(new VesselIdentityEntry { TenantId = target.TenantId, Id = Guid.NewGuid(), VesselId = id, Attribute = attribute, Value = value,
                EffectiveFrom = body.EffectiveFrom!.Value, SourceReference = source, Note = note, SupersedesId = body.SupersedesId, RecordedAt = now, RecordedBy = actor.Id });
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = Action,
                Fingerprint = fingerprint, ResourceId = id, CommittedAt = now });
            await db.SaveChangesAsync(http.RequestAborted);
            // Commit-time revalidation of the exact action and the live vessel scope (as the directory vessel update).
            if (!await ExactActionAccess.VesselWriteHoldsBeforeCommit(http, db, decision, access, actor))
            {
                if (transaction != null) { await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear(); }
                return await Fail(403, "permission_denied");
            }
            if (transaction != null) await transaction.CommitAsync(http.RequestAborted);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another correction of the same entry won the race (filtered unique index), or the receipt key raced: Replay answers.
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "identity_entry_superseded", new() { ["supersedesId"] = ["identity_entry_superseded"] });
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        db.ChangeTracker.Clear();
        var vessel = await actor.Scope(db.Vessels).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        return vessel == null ? Problem(http, 404, "resource_not_found") : Results.Ok(await Read(actor, db, vessel, 0, 50, http.RequestAborted));
    }
}
