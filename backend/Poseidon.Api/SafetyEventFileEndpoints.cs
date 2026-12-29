using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// An account has no name in this product: people are shown by the roles of their account.
public sealed record SafetyPersonDto(Guid Id, string[] Roles, bool CanOwn);
public sealed record SafetyEventFileDto(Guid Id, Guid EventId, string Purpose, Guid? ActionId, string? Caption, string Name, string Mime, long Length, string State, DateTimeOffset CreatedAt, Guid? UploadedBy,
    bool CanWithdraw, uint Version);
public sealed record SafetyEventFileListDto(SafetyEventFileDto[] Items, string[] UploadPurposes, Guid[] UploadActions, bool Available, long MaxBytes, string[] AllowedTypes);
public sealed record SafetyEventFileAccessDto(string Token, DateTimeOffset ExpiresAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafetyEventFileStageCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Purpose, Guid? ActionId, string? Caption, [property: JsonRequired] string Mime,
    [property: JsonRequired] long Length, [property: JsonRequired] string Checksum)
{ public override string ToString() => nameof(SafetyEventFileStageCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SafetyEventFileWithdrawCommand([property: JsonRequired] uint ExpectedVersion);

// FIELDS-SAFETY. Evidence of one safety event. Who sees the event sees its report files; investigation and action files need the read permission
// of the event. Bytes are validated and scanned before they are accepted; a clean scan is not a checked statement.
public static class SafetyEventFileEndpoints
{
    private const int MaxFiles = 50;

    public static void MapSafetyEventFiles(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/safety-events").RequireAuthorization("DirectoryRead");
        g.MapGet("/people", People).WithName("SafetyEventPeople").Produces<SafetyPersonDto[]>();
        g.MapGet("/{id:guid}/files", List).WithName("SafetyEventFileList").Produces<SafetyEventFileListDto>();
        g.MapPost("/{id:guid}/files", (Guid id, HttpContext h, PoseidonDbContext db) => SafetyEventCommands.Run<SafetyEventFileStageCommand>(h, db, "SafetyEventFileStage", id, null,
                (a, _) => SafetyEventAccess.Any(a), c => c.Id, Stage, Fresh))
            .WithFileRateLimit(FileTransferKind.Upload).WithName("SafetyEventFileStage").Accepts<SafetyEventFileStageCommand>("application/json").Produces<SafetyEventFileDto>();
        g.MapPost("/{id:guid}/files/{file:guid}/withdraw", (Guid id, Guid file, HttpContext h, PoseidonDbContext db) => SafetyEventCommands.Run<SafetyEventFileWithdrawCommand>(h, db, "SafetyEventFileWithdraw", id, file,
                (a, _) => SafetyEventAccess.Any(a), _ => file, Withdraw, Fresh))
            .WithName("SafetyEventFileWithdraw").Accepts<SafetyEventFileWithdrawCommand>("application/json").Produces<SafetyEventFileDto>();
        g.MapPut("/{id:guid}/files/{file:guid}/bytes", Upload).WithFileRateLimit(FileTransferKind.Upload).WithName("SafetyEventFileUpload").Accepts<byte[]>("image/png", "image/jpeg", "application/pdf")
            .WithSummary("Upload the declared bytes; they are validated and scanned before they are accepted").Produces<SafetyEventFileDto>();
        g.MapPost("/{id:guid}/files/{file:guid}/access", Access).WithFileRateLimit(FileTransferKind.Download).WithName("SafetyEventFileAccess").WithSummary("Short-lived permission to read the bytes").Produces<SafetyEventFileAccessDto>();
        g.MapGet("/{id:guid}/files/{file:guid}/bytes", Download).WithFileRateLimit(FileTransferKind.Download).WithName("SafetyEventFileDownload").Produces<byte[]>(contentType: "application/octet-stream");
    }

    // Every person with one account of this company is listed, independent of any event, so the list says nothing about a reporter.
    internal static SafetyPersonDto[] Accounts(HttpContext h, Guid tenant, Vessel vessel, Func<TrustedActor, bool> own) => [.. h.RequestServices.GetRequiredService<FederationSettings>().People(tenant)
        .Where(m => m.ActorKind == "Human" && ActorResolver.TrustedRoleContext(m.RoleReferences) != null).GroupBy(m => m.ActorId)
        // An account with more than one membership is one person: shown once, with the roles of all of them, and chosen only when every one of them may do the work.
        .Select(g => new SafetyPersonDto(g.Key, [.. MembershipRoleBundles.All.Where(b => g.Any(m => m.RoleReferences!.Contains(b.RoleId.ToString("D"), StringComparer.OrdinalIgnoreCase))).Select(b => b.Code)], g.All(m => Opens(m, vessel) is { } a && own(a))))
        .OrderBy(p => string.Join(',', p.Roles), StringComparer.Ordinal).ThenBy(p => p.Id)];
    // The owner of an action has to be able to open this vessel and to complete the action.
    internal static SafetyPersonDto[] Accounts(HttpContext h, Guid tenant, Vessel vessel) => Accounts(h, tenant, vessel, SafetyEventAccess.ActionActor);
    internal static TrustedActor? Opens(Membership m, Vessel vessel)
    {
        var actor = new TrustedActor(m.ActorId, m.TenantId, ActorResolver.ConfiguredPermissions(m), m.TenantWideRead, m.TenantWideManage, m.VesselGrants ?? []) { RoleContext = ActorResolver.TrustedRoleContext(m.RoleReferences) };
        return actor.CanRead && actor.CanAccessKind(vessel.Kind) && (m.TenantWideRead || m.TenantWideManage || actor.VesselGrants.Any(g => g.VesselId == vessel.Id)) ? actor : null;
    }
    private static async Task<IResult> People(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!SafetyEventCommands.Query(h, out var vessel)) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 400, "invalid_query");
        var a = SafetyEventCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !SafetyEventAccess.Reader(a)) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 403, "permission_denied");
        var v = await SafetyEventCommands.Vessels(db, a, vessel).SingleOrDefaultAsync(h.RequestAborted);
        if (v == null) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 404, "resource_not_found");
        await SafetyEventCommands.Audit(h, SafetyEventCommands.ReadAction, "Success");
        return Results.Json(Accounts(h, a.TenantId, v), SafetyEventCommands.Json);
    }

    private static string Name(string purpose, string mime) => "evidence-" + purpose.ToLowerInvariant() + (mime == "image/png" ? ".png" : mime == "image/jpeg" ? ".jpg" : ".pdf");
    private static bool Seen(TrustedActor a, SafetyEventFile f) => f.Purpose == SafetyEventFile.Report || SafetyEventAccess.Reader(a);
    // A report file belongs to the reporter, everything else to the account that declared it.
    private static bool Uploader(TrustedActor a, SafetyEventFile f, bool reporter) => f.Purpose == SafetyEventFile.Report ? reporter : f.UploadedBy == a.Id;

    // What this person may add now. The report is open for its reporter only before it is sent; the investigation only while it can be edited,
    // so the approved content and its files stay the same; an action takes files from the person whose step is next.
    private static async Task<(string[] Purposes, Guid[] Actions)> Open(HttpContext h, PoseidonDbContext db, TrustedActor a, SafetyEvent e, bool reporter, CancellationToken ct)
    {
        var purposes = new List<string>(); Guid[] actions = [];
        if (reporter && SafetyEventAccess.Reporter(a) && SafetyEventPolicy.Edit(e.State, true).Ok) purposes.Add(SafetyEventFile.Report);
        var human = CertificateRenewalEndpoints.Human(h, a); var decides = human && a.CanEditVessel(e.VesselId);
        if (decides && !reporter && SafetyEventAccess.Investigator(a) && e.State is SafetyEventPolicy.Triaged or SafetyEventPolicy.Investigating &&
            await db.SafetyInvestigations.AsNoTracking().Where(v => v.EventId == e.Id).Select(v => v.State).SingleOrDefaultAsync(ct) is "DRAFT" or "RETURNED" or "REJECTED") purposes.Add(SafetyEventFile.Investigation);
        if (e.State == SafetyEventPolicy.ActionTracking && SafetyEventAccess.ActionActor(a))
        {
            var permissions = a.Permissions.ToHashSet(StringComparer.Ordinal);
            actions = [.. (await db.SafetyActions.AsNoTracking().Where(x => x.EventId == e.Id).ToArrayAsync(ct)).Where(x => SafetyEventPolicy.StepKinds.Any(k => (k == "COMPLETE" || decides) &&
                SafetyEventPolicy.Step(SafetyEventReader.View(x), k, k == "COMPLETE" ? null : k == "VERIFY" ? "VERIFIED" : "EFFECTIVE", a.Id, permissions).Ok)).Select(x => x.Id)];
            if (actions.Length > 0) purposes.Add(SafetyEventFile.Action);
        }
        return ([.. purposes], actions);
    }
    private static bool Allows((string[] Purposes, Guid[] Actions) open, string purpose, Guid? action) => open.Purposes.Contains(purpose) && (purpose != SafetyEventFile.Action || open.Actions.Contains(action ?? Guid.Empty));
    private static SafetyEventFileDto Dto(TrustedActor a, SafetyEventFile f, bool reporter, (string[], Guid[]) open) => new(f.Id, f.EventId, f.Purpose, f.ActionId, f.Caption, Name(f.Purpose, f.Mime), f.Mime, f.Length, f.State, f.CreatedAt,
        f.Purpose == SafetyEventFile.Report ? null : f.UploadedBy, f.State == "CleanTransport" && Uploader(a, f, reporter) && Allows(open, f.Purpose, f.ActionId), f.Version);

    private static async Task<(SafetyEvent? Event, bool Reporter)> Event(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, CancellationToken ct)
    {
        if (!SafetyEventAccess.Any(a) || !await SafetyEventCommands.Vessels(db, a, vessel).AnyAsync(ct)) return (null, false);
        var e = await db.SafetyEvents.AsNoTracking().SingleOrDefaultAsync(x => x.VesselId == vessel && x.Id == id, ct);
        if (e == null) return (null, false);
        var reporter = await SafetyEventReader.IsReporter(db, e, a.Id, ct);
        return SafetyEventReader.Visible(a, e, reporter) ? (e, reporter) : (null, false);
    }
    // Nobody who put a file into the investigation decides about it.
    // NP-01 safety QA7, finding 4: every account that put a file into the investigation, for the person comparison.
    internal static async Task<Guid?[]> InvestigationUploaders(PoseidonDbContext db, Guid ev, CancellationToken ct) =>
        await db.SafetyEventFiles.AsNoTracking().Where(f => f.EventId == ev && f.Purpose == SafetyEventFile.Investigation && f.UploadedBy != null).Select(f => f.UploadedBy).Distinct().ToArrayAsync(ct);
    internal static Task<bool> InvestigationUploader(PoseidonDbContext db, Guid ev, Guid actor, CancellationToken ct) =>
        db.SafetyEventFiles.AsNoTracking().AnyAsync(f => f.EventId == ev && f.Purpose == SafetyEventFile.Investigation && f.UploadedBy == actor, ct);

    private static async Task<IResult> List(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!SafetyEventCommands.Query(h, out var vessel)) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 400, "invalid_query", id);
        var a = SafetyEventCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !SafetyEventAccess.Any(a)) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 403, "permission_denied", id);
        var (e, reporter) = await Event(db, a, vessel, id, ct);
        if (e == null) return await SafetyEventCommands.Fail(h, SafetyEventCommands.ReadAction, 404, "resource_not_found", id);
        var ready = SecureFileEndpoints.Ready(h); var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var open = await Open(h, db, a, e, reporter, ct); var reader = SafetyEventAccess.Reader(a);
        // A failed or unfinished attempt is of use to the person who made it only.
        var rows = (await db.SafetyEventFiles.AsNoTracking().Where(f => f.EventId == id && f.VesselId == vessel && f.State != "Withdrawn" && (reader || f.Purpose == SafetyEventFile.Report))
            .OrderBy(f => f.State == "CleanTransport" ? 0 : 1).ThenBy(f => f.CreatedAt).ThenBy(f => f.Id).Take(MaxFiles * 4).ToArrayAsync(ct)).Where(f => f.State == "CleanTransport" || Uploader(a, f, reporter));
        await SafetyEventCommands.Audit(h, SafetyEventCommands.ReadAction, "Success", id);
        return Results.Json(new SafetyEventFileListDto([.. rows.Select(f => Dto(a, f, reporter, open))], ready ? open.Purposes : [], ready ? open.Actions : [], ready, ready ? settings.MaxBytes : 0, settings.AllowedTypes), SafetyEventCommands.Json);
    }

    private static async Task<object?> Fresh(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, SafetyOutcome? outcome, HttpContext h, CancellationToken ct)
    {
        var f = await db.SafetyEventFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.VesselId == vessel, ct);
        if (f == null || !Seen(a, f)) return null;
        var (e, reporter) = await Event(db, a, vessel, f.EventId, ct);
        return e == null ? null : Dto(a, f, reporter, await Open(h, db, a, e, reporter, ct));
    }

    private static async Task<SafetyOutcome> Stage(SafetyContext<SafetyEventFileStageCommand> c)
    {
        var cmd = c.Command;
        if (!SecureFileEndpoints.Ready(c.Http)) return SafetyOutcome.Fail(503, "file_settings_unavailable");
        var settings = c.Http.RequestServices.GetRequiredService<SecureFileSettings>();
        if (cmd.Id == Guid.Empty || !SafetyEventFile.Purposes.Contains(cmd.Purpose) || (cmd.Purpose == SafetyEventFile.Action) != (cmd.ActionId != null) || cmd.Caption != null && !SafetyEventPolicy.Text(cmd.Caption, 1, 200))
            return SafetyOutcome.Fail(400, "invalid_request");
        if (!settings.AllowedTypes.Contains(cmd.Mime) || cmd.Length <= 0 || cmd.Length > settings.MaxBytes || !SecureFilePolicy.Hash(cmd.Checksum)) return SafetyOutcome.Fail(400, "invalid_file_metadata");
        var (e, reporter) = await Event(c.Db, c.Actor, c.Vessel, c.RouteId!.Value, c.Ct);
        if (e == null) return SafetyOutcome.Fail(404, "resource_not_found");
        if (!Allows(await Open(c.Http, c.Db, c.Actor, e, reporter, c.Ct), cmd.Purpose, cmd.ActionId)) return SafetyOutcome.Fail(409, "invalid_state");
        if (await c.Db.SafetyEventFiles.AnyAsync(f => f.Id == cmd.Id, c.Ct)) return SafetyOutcome.Fail(409, "version_conflict");
        if (await c.Db.SafetyEventFiles.CountAsync(f => f.EventId == e.Id && f.Purpose == cmd.Purpose && f.State != "Withdrawn" && f.State != "Abandoned", c.Ct) >= MaxFiles) return SafetyOutcome.Fail(409, "file_limit_reached");
        if (await FileTransferGuards.OpenUploadsExceededAsync(c.Http, c.Db, c.Actor.Id, c.Ct)) return SafetyOutcome.Fail(429, "file_limit_reached");
        c.Db.SafetyEventFiles.Add(new() { TenantId = e.TenantId, VesselId = e.VesselId, EventId = e.Id, Id = cmd.Id, Purpose = cmd.Purpose, ActionId = cmd.ActionId, Caption = cmd.Caption, Mime = cmd.Mime, Length = cmd.Length,
            UploadedBy = cmd.Purpose == SafetyEventFile.Report && e.ReportingMode == SafetyEventPolicy.Confidential ? null : c.Actor.Id, Checksum = cmd.Checksum.ToUpperInvariant(),
            StorageReference = settings.Adapter == "S3" ? settings.S3.ContextHash() : null, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return SafetyOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<SafetyOutcome> Withdraw(SafetyContext<SafetyEventFileWithdrawCommand> c)
    {
        var (e, reporter) = await Event(c.Db, c.Actor, c.Vessel, c.RouteId!.Value, c.Ct);
        var f = e == null ? null : await c.Db.SafetyEventFiles.SingleOrDefaultAsync(x => x.Id == c.SubId && x.EventId == e.Id, c.Ct);
        if (f == null || !Seen(c.Actor, f)) return SafetyOutcome.Fail(404, "resource_not_found");
        if (f.Version != c.Command.ExpectedVersion) return SafetyOutcome.Fail(409, "version_conflict");
        if (f.State != "CleanTransport" || !Allows(await Open(c.Http, c.Db, c.Actor, e!, reporter, c.Ct), f.Purpose, f.ActionId)) return SafetyOutcome.Fail(409, "invalid_state");
        if (!Uploader(c.Actor, f, reporter)) return SafetyOutcome.Fail(403, "permission_denied");
        f.State = "Withdrawn"; await c.Db.SaveChangesAsync(c.Ct);
        return SafetyOutcome.Ok(f.Id, 1);
    }

    private static async Task<IResult> Upload(Guid id, Guid file, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; const string action = SafetyEventCommands.CommandAction;
        if (!SafetyEventCommands.Query(h, out var vessel)) return await SafetyEventCommands.Fail(h, action, 400, "invalid_query", file);
        // The rights are resolved again after the scan and after the store answered.
        TrustedActor? Writer() => SafetyEventCommands.Actor(h) is { HasWriteAttribution: true } x && x.TenantId == db.TenantId && SafetyEventAccess.Any(x) ? x : null;
        var a = Writer();
        if (a == null) return await SafetyEventCommands.Fail(h, action, 403, "permission_denied", file);
        if (!await SafetyEventCommands.Csrf(h)) return await SafetyEventCommands.Fail(h, action, 403, "csrf_invalid", file);
        var (e, reporter) = await Event(db, a, vessel, id, ct);
        var row = e == null ? null : await db.SafetyEventFiles.SingleOrDefaultAsync(x => x.Id == file && x.EventId == id && x.VesselId == vessel, ct);
        if (row == null || !Uploader(a, row, reporter)) return await SafetyEventCommands.Fail(h, action, 404, "resource_not_found", file);
        async Task<IResult> Current() => Results.Json(await Fresh(db, a, vessel, file, null, h, ct), SafetyEventCommands.Json);
        if (row.State == "CleanTransport") return await Current();
        if (row.State != "Pending") return await SafetyEventCommands.Fail(h, action, 409, "file_attempt_frozen", file);
        if (!Allows(await Open(h, db, a, e!, reporter, ct), row.Purpose, row.ActionId)) return await SafetyEventCommands.Fail(h, action, 409, "invalid_state", file);
        if (!SecureFileEndpoints.Ready(h)) return await SafetyEventCommands.Fail(h, action, 503, "file_settings_unavailable", file);
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var pinned = settings.Snapshot();
        var objects = new FileObjects(pinned, new LocalFileObjects(pinned), h.RequestServices.GetRequiredService<IWebHostEnvironment>());
        if (!pinned.AllowedTypes.Contains(row.Mime) || row.Length > pinned.MaxBytes || h.Request.ContentType != row.Mime || h.Request.ContentLength.HasValue && h.Request.ContentLength != row.Length)
            return await SafetyEventCommands.Fail(h, action, 400, "file_type_or_size_invalid", file);
        bool Same() => SecureFileEndpoints.Ready(h) && settings.Root == pinned.Root && settings.Adapter == pinned.Adapter && settings.ScannerReference == pinned.ScannerReference &&
            settings.ClamdPort == pinned.ClamdPort && settings.RetentionReference == pinned.RetentionReference && objects.Owns(row.StorageReference);
        if (!Same()) return await SafetyEventCommands.Fail(h, action, 503, "file_settings_unavailable", file);
        var finalizing = false;
        try
        {
            await SecureFileEndpoints.ReceiveAsync(objects, pinned, a.TenantId, file, row.Mime, row.Length, row.Checksum, h.Request.Body, ct);
            if (Writer()?.Id != a.Id) return await SafetyEventCommands.Fail(h, action, 403, "permission_denied", file);
            if (!Same()) return await SafetyEventCommands.Fail(h, action, 503, "file_settings_unavailable", file);
            row.State = "Receiving";
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return await SafetyEventCommands.Fail(h, action, 409, "file_attempt_conflict", file); }
            finalizing = true;
            var provider = await objects.CommitAsync(a.TenantId, file, row.Checksum, row.Length, row.Mime, ct);
            // The bytes exist before the accepted metadata; a failed commit leaves an orphan, never a readable row. The event may have moved on meanwhile.
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var live = Writer(); var (now, still) = live?.Id == a.Id ? await Event(db, live, vessel, id, ct) : (null, false);
            if (now == null) return await SafetyEventCommands.Fail(h, action, 403, "permission_denied", file);
            if (!Allows(await Open(h, db, live!, now, still, ct), row.Purpose, row.ActionId)) return await SafetyEventCommands.Fail(h, action, 409, "invalid_state", file);
            (row.State, row.ProviderVersion, row.ProviderETag, row.RetentionReference, row.ScannerReference, row.ScannedAt) =
                ("CleanTransport", provider.Version, provider.ETag, pinned.RetentionReference, pinned.ScannerReference, SafetyEventCommands.Now(h));
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            await SafetyEventCommands.Audit(h, action, "Success", file);
            return await Current();
        }
        catch (FileObjectBusyException) { return await SafetyEventCommands.Fail(h, action, 409, "file_attempt_conflict", file); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Net.Sockets.SocketException or OperationCanceledException or DbUpdateException || PostgresFailure.IsDatabase(ex))
        {
            // An unknown outcome keeps the fenced attempt and its private bytes for the audited reconciliation; nothing is deleted here.
            db.ChangeTracker.Clear();
            var (status, code) = SecureFileEndpoints.TransferRefusal(ex, finalizing);
            return await SafetyEventCommands.Fail(h, action, status, code, file);
        }
    }

    private static async Task<SafetyEventFile?> Readable(PoseidonDbContext db, TrustedActor a, Guid vessel, Guid id, Guid file, CancellationToken ct)
    {
        if ((await Event(db, a, vessel, id, ct)).Event == null) return null;
        var f = await db.SafetyEventFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == file && x.EventId == id && x.VesselId == vessel && x.State == "CleanTransport", ct);
        return f != null && Seen(a, f) ? f : null;
    }

    private static async Task<IResult> Access(Guid id, Guid file, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; const string action = SafetyEventCommands.CommandAction;
        if (!SafetyEventCommands.Query(h, out var vessel)) return await SafetyEventCommands.Fail(h, action, 400, "invalid_query", file);
        var a = SafetyEventCommands.Actor(h);
        if (a == null || db.TenantId != a.TenantId || !SafetyEventAccess.Any(a)) return await SafetyEventCommands.Fail(h, action, 403, "permission_denied", file);
        if (!await SafetyEventCommands.Csrf(h)) return await SafetyEventCommands.Fail(h, action, 403, "csrf_invalid", file);
        if (!SecureFileEndpoints.Ready(h)) return await SafetyEventCommands.Fail(h, action, 503, "file_settings_unavailable", file);
        if (await Readable(db, a, vessel, id, file, h.RequestAborted) == null) return await SafetyEventCommands.Fail(h, action, 404, "resource_not_found", file);
        var expires = SafetyEventCommands.Now(h).AddSeconds(h.RequestServices.GetRequiredService<SecureFileSettings>().CapabilitySeconds);
        await SafetyEventCommands.Audit(h, "FileAccessIssue", "Success", file);
        // The event takes the place of the vessel in the signed binding. The token travels in a header, never in an address or a log.
        return Results.Json(new SafetyEventFileAccessDto(h.RequestServices.GetRequiredService<FileCapabilities>().Issue(a.TenantId, a.Id, id, file, 1, expires), expires), SafetyEventCommands.Json);
    }

    private static async Task<IResult> Download(Guid id, Guid file, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted; const string action = SafetyEventCommands.ReadAction;
        if (!SafetyEventCommands.Query(h, out var vessel)) return await SafetyEventCommands.Fail(h, action, 400, "invalid_query", file);
        TrustedActor? Opener() => SafetyEventCommands.Actor(h) is { } x && x.TenantId == db.TenantId && SafetyEventAccess.Any(x) ? x : null;
        var a = Opener();
        if (a == null) return await SafetyEventCommands.Fail(h, action, 403, "permission_denied", file);
        if (!SecureFileEndpoints.Ready(h)) return await SafetyEventCommands.Fail(h, action, 503, "file_settings_unavailable", file);
        var row = await Readable(db, a, vessel, id, file, ct);
        if (row == null) return await SafetyEventCommands.Fail(h, action, 404, "resource_not_found", file);
        if (h.Request.Headers["X-File-Capability"].Count != 1 || !h.RequestServices.GetRequiredService<FileCapabilities>().Valid(h.Request.Headers["X-File-Capability"], a.TenantId, a.Id, id, file, 1, SafetyEventCommands.Now(h)))
            return await SafetyEventCommands.Fail(h, action, 403, "file_capability_invalid", file);
        FileStream? stream = null;
        try
        {
            // Only the stored coordinates are handed to the shared store; this value is never attached to a database context.
            stream = await h.RequestServices.GetRequiredService<FileObjects>().OpenAsync(new StoredFile { TenantId = row.TenantId, Id = row.Id, Name = "", Checksum = row.Checksum, Length = row.Length, Mime = row.Mime,
                ProviderVersion = row.ProviderVersion, ProviderETag = row.ProviderETag, ProviderReference = row.StorageReference, RetentionReference = row.RetentionReference!, ScannerReference = row.ScannerReference! }, ct);
            if (stream.Length != row.Length || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != row.Checksum) throw new InvalidDataException();
            stream.Position = 0;
            if (Opener()?.Id != a.Id) { await stream.DisposeAsync(); stream = null; return await SafetyEventCommands.Fail(h, action, 403, "permission_denied", file); }
            await SafetyEventCommands.Audit(h, "FileDownload", "Authorized", file);
            return Results.Stream(stream, row.Mime, Name(row.Purpose, row.Mime), enableRangeProcessing: false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            if (stream != null) await stream.DisposeAsync();
            return await SafetyEventCommands.Fail(h, action, 503, "file_bytes_unavailable", file);
        }
        catch { if (stream != null) await stream.DisposeAsync(); throw; }
    }
}
