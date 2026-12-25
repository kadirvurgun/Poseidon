using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// OPEN-HR. The document of a contract version. A contract document can hold pay and identity details, therefore opening it has its own
// permission and the file keeps no original name. POSEIDON neither reads nor signs the document; another person checks it.
public sealed record HrContractFileDto(Guid Id, Guid ContractId, string Name, string Mime, long Length, string State, bool Current, DateTimeOffset CreatedAt, uint Version);
public sealed record HrContractFileListDto(HrContractFileDto[] Items, bool CanUpload, bool CanOpen, bool Available, long MaxBytes, string[] AllowedTypes);
public sealed record HrContractFileAccessDto(string Token, DateTimeOffset ExpiresAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HrContractFileStageCommand(string? Mime, long? Length, string? Checksum);

public static partial class HrEndpoints
{
    private const string OpenDocument = "hr.contract.document.read";

    private static void MapContractFiles(RouteGroupBuilder g)
    {
        g.MapGet("/contracts/{id:guid}/files", (Guid id, HttpContext h) => ListContractFiles(id, h)).WithName("HrListContractFiles")
            .WithSummary("Document files of one contract version").Produces<HrContractFileListDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        Command<HrContractFileStageCommand, HrContractFileDto>(g.MapPost("/contracts/{id:guid}/files", (Guid id, HttpContext h) =>
            Run<HrContractFileStageCommand>(h, "HrContractFileStage", "hr.contract.write", id, null, StageContractFile, ContractFileRepresentation)).WithFileRateLimit(FileTransferKind.Upload), "HrStageContractFile");
        g.MapPut("/contracts/{id:guid}/files/{file:guid}/bytes", (Guid id, Guid file, HttpContext h) => UploadContractFile(id, file, h)).WithFileRateLimit(FileTransferKind.Upload).WithName("HrUploadContractFile")
            .WithSummary("Upload the declared bytes; they are validated and scanned before they are accepted").Accepts<byte[]>("image/png", "image/jpeg", "application/pdf")
            .Produces<HrContractFileDto>().ProducesProblem(400).Produces(401).ProducesProblem(403).ProducesProblem(404).ProducesProblem(409).Produces(503);
        g.MapPost("/contracts/{id:guid}/files/{file:guid}/access", (Guid id, Guid file, HttpContext h) => ContractFileAccess(id, file, h)).WithFileRateLimit(FileTransferKind.Download).WithName("HrIssueContractFileAccess")
            .WithSummary("Short-lived permission to read the bytes once").Produces<HrContractFileAccessDto>().Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
        g.MapGet("/contracts/{id:guid}/files/{file:guid}/bytes", (Guid id, Guid file, HttpContext h) => DownloadContractFile(id, file, h)).WithFileRateLimit(FileTransferKind.Download).WithName("HrDownloadContractFile")
            .Produces<byte[]>(contentType: "application/octet-stream").Produces(401).ProducesProblem(403).ProducesProblem(404).Produces(503);
    }

    private static string ContractFileName(string mime) => "contract" + (mime == "image/png" ? ".png" : mime == "image/jpeg" ? ".jpg" : ".pdf");
    private static HrContractFileDto ContractFileDto(HrContractFile x, Guid? current) => new(x.Id, x.ContractId, ContractFileName(x.Mime), x.Mime, x.Length, x.State, x.Id == current, x.CreatedAt, x.Version);
    private static async Task<object?> ContractFileRepresentation(Ctx c, Guid id) =>
        await c.Db.HrContractFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, c.Ct) is { } row
            ? ContractFileDto(row, await c.Db.HrContracts.Where(x => x.Id == row.ContractId).Select(x => x.DocumentFileId).SingleAsync(c.Ct)) : null;

    private static async Task<IResult> ListContractFiles(Guid id, HttpContext h)
    {
        var (actor, denied) = await Reader(h, "hr.contract.read", id); if (denied != null) return denied;
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        var contract = await db.HrContracts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (contract == null) return await Fail(h, ReadAction, 404, "resource_not_found", id);
        var rows = await db.HrContractFiles.AsNoTracking().Where(x => x.ContractId == id).OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).Take(50).ToArrayAsync(ct);
        var (settings, ready) = (h.RequestServices.GetRequiredService<SecureFileSettings>(), SecureFileEndpoints.Ready(h));
        return await Found(h, new HrContractFileListDto(rows.Select(x => ContractFileDto(x, contract.DocumentFileId)).ToArray(), ready && contract.State == "Draft" && Writes(actor!, "hr.contract.write"),
            ready && Allowed(actor, OpenDocument), ready, ready ? settings.MaxBytes : 0, settings.AllowedTypes), id);
    }

    private static async Task<Outcome> StageContractFile(Ctx c, Guid? id, Guid? _, HrContractFileStageCommand cmd)
    {
        if (!SecureFileEndpoints.Ready(c.Http)) return Outcome.Fail(503, "file_settings_unavailable");
        var settings = c.Http.RequestServices.GetRequiredService<SecureFileSettings>();
        if (cmd.Mime == null || !settings.AllowedTypes.Contains(cmd.Mime) || cmd.Length is not > 0 || cmd.Length > settings.MaxBytes || !SecureFilePolicy.Hash(cmd.Checksum))
            return Outcome.Fail(400, "invalid_file_metadata");
        var state = await c.Db.HrContracts.Where(x => x.Id == id).Select(x => x.State).SingleOrDefaultAsync(c.Ct);
        if (state == null) return Outcome.Fail(404, "resource_not_found");
        if (state != "Draft") return Outcome.Fail(409, "invalid_transition");
        if (await FileTransferGuards.OpenUploadsExceededAsync(c.Http, c.Db, c.Actor.Id, c.Ct)) return Outcome.Fail(429, "file_limit_reached");
        var row = new HrContractFile { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), ContractId = id!.Value, ActorId = c.Actor.Id, Mime = cmd.Mime, Length = cmd.Length.Value, Checksum = cmd.Checksum!.ToUpperInvariant(),
            StorageReference = settings.Adapter == "S3" ? settings.S3.ContextHash() : null, CreatedAt = c.Now };
        c.Db.HrContractFiles.Add(row);
        return Outcome.Ok(row.Id);
    }

    private static async Task<IResult> UploadContractFile(Guid id, Guid file, HttpContext h)
    {
        var (db, ct) = (h.RequestServices.GetRequiredService<PoseidonDbContext>(), h.RequestAborted);
        // The right to write this draft is resolved again after the scan and after the store answered.
        TrustedActor? Writer() => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User) is { } a && Writes(a, "hr.contract.write") ? a : null;
        var actor = Writer();
        if (actor == null) return await Fail(h, CommandAction, 403, "permission_denied", file);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, CommandAction, 403, "csrf_invalid", file); }
        var row = await db.HrContractFiles.SingleOrDefaultAsync(x => x.Id == file && x.ContractId == id && x.ActorId == actor.Id, ct);
        if (row == null) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        async Task<IResult> Current() => Results.Ok(ContractFileDto(row, await db.HrContracts.Where(x => x.Id == id).Select(x => x.DocumentFileId).SingleAsync(ct)));
        if (row.State == "CleanTransport") return await Current();
        if (row.State != "Pending") return await Fail(h, CommandAction, 409, "file_attempt_frozen", file);
        if (!await db.HrContracts.AnyAsync(x => x.Id == id && x.State == "Draft", ct)) return await Fail(h, CommandAction, 409, "invalid_transition", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var pinned = settings.Snapshot();
        var objects = new FileObjects(pinned, new LocalFileObjects(pinned), h.RequestServices.GetRequiredService<IWebHostEnvironment>());
        if (!pinned.AllowedTypes.Contains(row.Mime) || row.Length > pinned.MaxBytes || h.Request.ContentType != row.Mime || h.Request.ContentLength.HasValue && h.Request.ContentLength != row.Length)
            return await Fail(h, CommandAction, 400, "file_type_or_size_invalid", file);
        bool Same() => SecureFileEndpoints.Ready(h) && settings.Root == pinned.Root && settings.Adapter == pinned.Adapter && settings.ScannerReference == pinned.ScannerReference &&
            settings.ClamdPort == pinned.ClamdPort && settings.RetentionReference == pinned.RetentionReference && objects.Owns(row.StorageReference);
        if (!Same()) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        var finalizing = false;
        try
        {
            await SecureFileEndpoints.ReceiveAsync(objects, pinned, actor.TenantId, file, row.Mime, row.Length, row.Checksum, h.Request.Body, ct);
            if (Writer()?.Id != actor.Id) return await Fail(h, CommandAction, 403, "permission_denied", file);
            if (!Same()) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
            row.State = "Receiving";
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict", file); }
            finalizing = true;
            var provider = await objects.CommitAsync(actor.TenantId, file, row.Checksum, row.Length, row.Mime, ct);
            if (Writer()?.Id != actor.Id) return await Fail(h, CommandAction, 403, "permission_denied", file);
            // The bytes exist before the accepted metadata; a failed commit leaves an orphan, never a readable row.
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var contract = await db.HrContracts.SingleAsync(x => x.Id == id, ct);
            if (contract.State != "Draft") return await Fail(h, CommandAction, 409, "invalid_transition", file);
            var now = Clock(h);
            (row.State, row.ProviderVersion, row.ProviderETag, row.RetentionReference, row.ScannerReference, row.ScannedAt) = ("CleanTransport", provider.Version, provider.ETag, pinned.RetentionReference, pinned.ScannerReference, now);
            await db.SaveChangesAsync(ct);
            // A new document is changed content: its uploader is an author and the document is checked again.
            (contract.DocumentFileId, contract.EvidenceState, contract.EvidenceDecidedBy, contract.EvidenceDecidedAt) = (file, contract.SourceRef == null ? "NotProvided" : "PendingVerification", null, null);
            (contract.Authors, contract.Revision) = (HrIndependence.With(contract.Authors, actor.Id.ToString()), checked(contract.Revision + 1));
            await db.SaveChangesAsync(ct);
            db.CommandReceipts.Add(new() { TenantId = actor.TenantId, ActorId = actor.Id, Key = $"hr-contract-file-{file:N}", Action = "HrContractFileAccept", Fingerprint = row.Checksum, ResourceId = file, CommittedAt = now });
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            return await Current();
        }
        catch (FileObjectBusyException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict", file); }
        catch (Exception e) when (e is IOException or InvalidDataException or System.Net.Sockets.SocketException or OperationCanceledException or DbUpdateException)
        {
            // An unknown outcome keeps the fenced attempt and its private bytes for the audited reconciliation; nothing is deleted here.
            db.ChangeTracker.Clear();
            var (status, code) = SecureFileEndpoints.TransferRefusal(e, finalizing);
            return await Fail(h, CommandAction, status, code, file);
        }
    }

    private static Task<HrContractFile?> ReadableFile(PoseidonDbContext db, Guid id, Guid file, CancellationToken ct) =>
        db.HrContractFiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == file && x.ContractId == id && x.State == "CleanTransport", ct);

    private static async Task<IResult> ContractFileAccess(Guid id, Guid file, HttpContext h)
    {
        var a = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (!Allowed(a, "hr.contract.read") || !Allowed(a, OpenDocument)) return await Fail(h, CommandAction, 403, "permission_denied", file);
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(h, CommandAction, 403, "csrf_invalid", file); }
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        if (await ReadableFile(h.RequestServices.GetRequiredService<PoseidonDbContext>(), id, file, h.RequestAborted) == null) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        var expires = Clock(h).AddSeconds(h.RequestServices.GetRequiredService<SecureFileSettings>().CapabilitySeconds);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileAccessIssue", "Success", resourceId: file);
        // The contract takes the place of the vessel in the signed binding. The token travels in a header, never in an address or a log.
        return Results.Ok(new HrContractFileAccessDto(h.RequestServices.GetRequiredService<FileCapabilities>().Issue(a!.TenantId, a.Id, id, file, 1, expires), expires));
    }

    private static async Task<IResult> DownloadContractFile(Guid id, Guid file, HttpContext h)
    {
        TrustedActor? Opener() => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User) is { } x && Allowed(x, "hr.contract.read") && Allowed(x, OpenDocument) ? x : null;
        var (a, ct) = (Opener(), h.RequestAborted);
        if (a == null) return await Fail(h, ReadAction, 403, "permission_denied", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, ReadAction, 503, "file_settings_unavailable", file);
        var row = await ReadableFile(h.RequestServices.GetRequiredService<PoseidonDbContext>(), id, file, ct);
        if (row == null) return await Fail(h, ReadAction, 404, "resource_not_found", file);
        if (h.Request.Headers["X-File-Capability"].Count != 1 || !h.RequestServices.GetRequiredService<FileCapabilities>().Valid(h.Request.Headers["X-File-Capability"], a.TenantId, a.Id, id, file, 1, Clock(h)))
            return await Fail(h, ReadAction, 403, "file_capability_invalid", file);
        FileStream? stream = null;
        try
        {
            // Only the stored coordinates are handed to the shared store; this value is never attached to a database context.
            stream = await h.RequestServices.GetRequiredService<FileObjects>().OpenAsync(new StoredFile { TenantId = row.TenantId, Id = row.Id, Name = "", Checksum = row.Checksum, Length = row.Length, Mime = row.Mime,
                ProviderVersion = row.ProviderVersion, ProviderETag = row.ProviderETag, ProviderReference = row.StorageReference, RetentionReference = row.RetentionReference!, ScannerReference = row.ScannerReference! }, ct);
            if (stream.Length != row.Length || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != row.Checksum) throw new InvalidDataException();
            stream.Position = 0;
            if (Opener()?.Id != a.Id) { await stream.DisposeAsync(); stream = null; return await Fail(h, ReadAction, 403, "permission_denied", file); }
            await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileDownload", "Authorized", resourceId: file);
            return Results.Stream(stream, row.Mime, ContractFileName(row.Mime), enableRangeProcessing: false);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            if (stream != null) await stream.DisposeAsync();
            return await Fail(h, ReadAction, 503, "file_bytes_unavailable", file);
        }
        catch { if (stream != null) await stream.DisposeAsync(); throw; }
    }
}
