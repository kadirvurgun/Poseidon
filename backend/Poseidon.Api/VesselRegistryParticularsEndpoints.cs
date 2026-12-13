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

// MD-01 registry particulars: IMO number (check digit), MMSI, call sign, gross/net tonnage, deadweight, build year, port of
// registry and (tugs) bollard pull on the vessel definition. A whole-record replacement: null clears a value, so the form sends
// every field. All optional (POL-DEFAULT-01): an incomplete record is accepted and an unknown value stays null, never 0.
// A dedicated sub-resource command (like /status and /classification) instead of widening PUT /api/v1/vessels/{id}, whose
// contract is shared with the import apply path. Declared master data: not verified evidence, not the regulatory profile and
// not the tug planning measurement.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VesselRegistryParticularsCommand(string? ImoNumber, string? Mmsi, string? CallSign, decimal? GrossTonnage, decimal? NetTonnage,
    decimal? Deadweight, int? BuildYear, string? PortOfRegistry, decimal? BollardPullTonnes, uint? ExpectedVersion);

public static class VesselRegistryParticularsEndpoints
{
    private const string Action = "VesselParticularsChange";

    internal static void MapVesselRegistryParticulars(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/v1/vessels/{id:guid}/registry-particulars", (Guid id, HttpContext http, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
                [FromHeader(Name = "X-CSRF-TOKEN")] string? csrfToken) => Change(http, id))
            .RequireAuthorization("DirectoryRead").WithName("ChangeVesselRegistryParticulars").WithSummary("ChangeVesselRegistryParticulars")
            .WithDescription("Replace the vessel's registry particulars (null clears a value; every field optional). Validation (400 validation_failed): " +
                "imoNumber seven_digits_required|invalid_check_digit, mmsi nine_digits_required, callSign invalid_call_sign, tonnages out_of_range|too_many_decimals, " +
                "netTonnage exceeds_gross_tonnage, buildYear out_of_range, portOfRegistry invalid_length_or_control, bollardPullTonnes tug_only. " +
                "An IMO number already recorded on another vessel of the tenant ⇒ 409 duplicate_imo. Vessel editor (same exact action as PUT /vessels/{id}); " +
                "antiforgery, a 16–80 character Idempotency-Key and expectedVersion required; stale ⇒ 409 version_conflict.")
            .Accepts<VesselRegistryParticularsCommand>("application/json").Produces<VesselRegistryRowDto>()
            .ProducesProblem(400).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(401).Produces(503);

    private static IResult Problem(HttpContext http, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?>
        { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = http.TraceIdentifier });

    private static async Task<IResult> Change(HttpContext http, Guid id)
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
        if (!http.Request.HasJsonContentType() || http.Request.ContentLength is > 4096) return await Fail(400, "invalid_request");
        VesselRegistryParticularsCommand body;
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
            body = JsonSerializer.Deserialize<VesselRegistryParticularsCommand>(buffer.ToArray(), new JsonSerializerOptions(JsonSerializerDefaults.Web) { MaxDepth = 4 })
                ?? throw new JsonException();
        }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        var db = http.RequestServices.GetRequiredService<PoseidonDbContext>();
        // Fresh object authorization precedes validation that depends on the vessel (kind) and receipt reads.
        var target = await actor.Scope(db.Vessels).SingleOrDefaultAsync(x => x.Id == id, http.RequestAborted);
        if (target == null) return await Fail(404, "resource_not_found");
        // The same exact-action gate as PUT /vessels/{id} (a per-vessel editor may record the particulars), re-checked before commit.
        var access = new ExactAccessRequest(ExactActionCatalog.VesselDirectoryUpdate, ExactActionCatalog.PurposeDirectoryMaintenance, target.TenantId, id);
        var decision = ExactActionAccess.Evaluate(actor, access);
        if (!decision.Allowed) return await Fail(403, "permission_denied");
        var input = new VesselRegistryParticularsInput(body.ImoNumber, body.Mmsi, body.CallSign, body.GrossTonnage, body.NetTonnage, body.Deadweight,
            body.BuildYear, body.PortOfRegistry, body.BollardPullTonnes, body.ExpectedVersion);
        var clock = http.RequestServices.GetRequiredService<TimeProvider>();
        var errors = VesselRegistryParticularsPolicy.Validate(input, target.Kind == VesselKind.Tug, clock.GetUtcNow().Year);
        if (errors.Count > 0) return await Fail(400, "validation_failed", errors);
        var value = VesselRegistryParticularsPolicy.Normalize(input);
        var version = value.ExpectedVersion!.Value;
        var keys = http.Request.Headers["Idempotency-Key"];
        var key = keys.Count == 1 ? keys[0] : null;
        if (key is null || key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-'))
            return await Fail(400, "invalid_idempotency_key");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { action = Action, id, value }))));

        async Task<IResult?> Replay()
        {
            var receipt = await db.CommandReceipts.AsNoTracking().SingleOrDefaultAsync(x => x.ActorId == actor.Id && x.Key == key, http.RequestAborted);
            if (receipt == null) return null;
            if (receipt.Action != Action || receipt.Fingerprint != fingerprint) return await Fail(409, "idempotency_key_reused");
            http.Response.Headers["Idempotency-Replayed"] = "true";
            // The fresh authorized representation; receipts hold no business body or snapshot.
            var fresh = await VesselRegistryEndpoints.ReadRow(actor, db, receipt.ResourceId, http.RequestAborted);
            return fresh == null ? await Fail(404, "resource_not_found") : Results.Ok(fresh);
        }
        var replay = await Replay(); if (replay != null) return replay;
        if (target.Version != version) return await Fail(409, "version_conflict");
        // Tenant-wide (query filter), not limited to the actor's vessel scope: one IMO number identifies one ship. Only the fact
        // of a duplicate is returned, never which vessel holds it. The filtered unique index is the race backstop.
        if (value.ImoNumber is { } imo && await db.Vessels.AnyAsync(v => v.ImoNumber == imo && v.Id != id, http.RequestAborted))
            return await Fail(409, "duplicate_imo", new() { ["imoNumber"] = ["duplicate_imo"] });

        await using var transaction = db.Database.CurrentTransaction == null ? await db.Database.BeginTransactionAsync(http.RequestAborted) : null;
        try
        {
            target.ImoNumber = value.ImoNumber; target.Mmsi = value.Mmsi; target.CallSign = value.CallSign;
            target.GrossTonnage = value.GrossTonnage; target.NetTonnage = value.NetTonnage; target.Deadweight = value.Deadweight;
            target.BuildYear = value.BuildYear; target.PortOfRegistry = value.PortOfRegistry; target.BollardPullTonnes = value.BollardPullTonnes;
            db.Entry(target).Property(x => x.Version).OriginalValue = version;
            // An unchanged record is an audited touch with an xmin check.
            db.Entry(target).Property(x => x.ImoNumber).IsModified = true;
            await db.SaveChangesAsync(http.RequestAborted);
            db.CommandReceipts.Add(new CommandReceipt { TenantId = actor.TenantId, ActorId = actor.Id, Key = key, Action = Action,
                Fingerprint = fingerprint, ResourceId = id, CommittedAt = http.UtcNow() });
            await db.SaveChangesAsync(http.RequestAborted);
            // Commit-time revalidation of the exact action and the live vessel scope (as the directory vessel update).
            if (!await ExactActionAccess.VesselWriteHoldsBeforeCommit(http, db, decision, access, actor))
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
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another vessel took the IMO number between the check and the save (or the receipt key raced: Replay answers).
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None); db.ChangeTracker.Clear();
            return await Replay() ?? await Fail(409, "duplicate_imo", new() { ["imoNumber"] = ["duplicate_imo"] });
        }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex))
        {
            if (transaction != null) await transaction.RollbackAsync(CancellationToken.None);
            return await Fail(503, "service_unavailable");
        }
        // No independent HTTP Success before commit and no fallible audit write after it; the row is re-read under current scope.
        db.ChangeTracker.Clear();
        var row = await VesselRegistryEndpoints.ReadRow(actor, db, id, http.RequestAborted);
        return row == null ? Problem(http, 404, "resource_not_found") : Results.Ok(row);
    }
}
