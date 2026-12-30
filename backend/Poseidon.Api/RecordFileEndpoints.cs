using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record RecordFileDto(Guid Id, string OwnerKind, Guid OwnerId, string Name, string Mime, long Length, string State, DateTimeOffset CreatedAt, bool UploadedByYou, bool CanWithdraw, uint Version);
// CanWrite: this reader may add and withdraw documents of the record now. AllowedTypes and MaxBytes are the configured file rules (empty/0 while files are unavailable).
// Truncated: more documents (or more of this reader's own unfinished attempts) exist than the list carries.
public sealed record RecordFileListDto(RecordFileDto[] Items, bool CanWrite, bool Available, long MaxBytes, string[] AllowedTypes, bool Truncated);
public sealed record RecordFileAccessDto(string Token, DateTimeOffset ExpiresAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordFileStageCommand([property: JsonRequired] string Name, [property: JsonRequired] string Mime, [property: JsonRequired] long Length, [property: JsonRequired] string Checksum)
{ public override string ToString() => nameof(RecordFileStageCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecordFileWithdrawCommand([property: JsonRequired] uint ExpectedVersion);

// UAT QA-055 (30.12.2026): the common "Files" section of a vessel certificate and of an invoice. The record's own rights decide: its read right
// (and vessel scope, or office reach for a shore invoice) lists and opens the documents, its write right adds and withdraws them. Bytes are
// validated and scanned before they are accepted; the accepted types and size are the configured file rules. The "evidence reference" text of
// the record stays as it is; a file here is not a verification of the document.
public static class RecordFileEndpoints
{
    private const string ReadAction = "RecordFileRead", CommandAction = "RecordFileCommand";
    private const int MaxFiles = 50, MaxOwnAttempts = 10;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 4 };

    internal sealed record Owner(string Kind, Guid Id, Guid? Vessel, bool CanWrite);

    public static void MapRecordFiles(this IEndpointRouteBuilder app)
    {
        var certificates = app.MapGroup("/api/v1/vessels/{vessel:guid}/certificates/{id:guid}/files").RequireAuthorization("DirectoryRead");
        Map(certificates, "Certificate", (h, db, a, ct) => Certificate(h, db, a, ct));
        var invoices = app.MapGroup("/api/v1/finance/invoices/{id:guid}/files").RequireAuthorization("DirectoryRead");
        Map(invoices, "Invoice", (h, db, a, ct) => Invoice(h, db, a, ct));
    }

    private delegate Task<Owner?> Resolve(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct);
    private static void Map(RouteGroupBuilder g, string name, Resolve owner)
    {
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db, owner)).WithName(name + "FileList").Produces<RecordFileListDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) => Stage(h, db, owner)).WithFileRateLimit(FileTransferKind.Upload).WithName(name + "FileStage")
            .Accepts<RecordFileStageCommand>("application/json").Produces<RecordFileDto>();
        g.MapPut("/{file:guid}/bytes", (Guid file, HttpContext h, PoseidonDbContext db) => Upload(file, h, db, owner)).WithFileRateLimit(FileTransferKind.Upload).WithName(name + "FileUpload")
            .Accepts<byte[]>("image/png", "image/jpeg", "application/pdf").WithSummary("Upload the declared bytes; they are validated and scanned before they are accepted").Produces<RecordFileDto>();
        g.MapPost("/{file:guid}/withdraw", (Guid file, HttpContext h, PoseidonDbContext db) => Withdraw(file, h, db, owner)).WithName(name + "FileWithdraw")
            .Accepts<RecordFileWithdrawCommand>("application/json").Produces<RecordFileDto>();
        g.MapPost("/{file:guid}/access", (Guid file, HttpContext h, PoseidonDbContext db) => Access(file, h, db, owner)).WithFileRateLimit(FileTransferKind.Download).WithName(name + "FileAccess")
            .WithSummary("Short-lived permission to read the bytes").Produces<RecordFileAccessDto>();
        g.MapGet("/{file:guid}/bytes", (Guid file, HttpContext h, PoseidonDbContext db) => Download(file, h, db, owner)).WithFileRateLimit(FileTransferKind.Download).WithName(name + "FileDownload")
            .Produces<byte[]>(contentType: "application/octet-stream");
    }

    private static TrustedActor? Actor(HttpContext h) => h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
    private static Guid Route(HttpContext h, string key) => Guid.Parse(h.Request.RouteValues[key]!.ToString()!);

    // A vessel certificate: certificate.read and file.read, the vessel in scope and the certificate visible to this reader; certificate.write and
    // file.write on the vessel to change files. A certificate document is a vessel file, so the file rights of the vessel files apply as well
    // (CertificateReader.Visible and SecureFileEndpoints ask the same file.read/file.write).
    private static async Task<Owner?> Certificate(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var vessel = Route(h, "vessel"); var id = Route(h, "id");
        if (!CertificateReader.Read(a) || !a.Permissions.Contains("file.read") || !await a.Scope(db.Vessels.AsNoTracking()).AnyAsync(v => v.Id == vessel, ct)) return null;
        if (!await db.VesselCertificates.AsNoTracking().AnyAsync(c => c.Id == id && c.VesselId == vessel, ct) ||
            !await CertificateReader.Visible(db, a, vessel).AnyAsync(r => r.CertificateId == id, ct)) return null;
        return new(RecordFile.Certificate, id, vessel, a.HasWriteAttribution && CertificateReader.Write(a, vessel) && a.Permissions.Contains("file.write"));
    }
    // An invoice: finance read and the invoice in the reader's reach (its vessel, or the office for a reader of the whole company); the invoice write right to change files.
    private static async Task<Owner?> Invoice(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var id = Route(h, "id");
        if (!Finance.Reads(a)) return null;
        var reach = await OperationVesselList.Reach(db, a, null, ct); if (reach == null) return null;
        var row = await Finance.Seen(h, db.Invoices.AsNoTracking(), a, reach).Where(i => i.Id == id).Select(i => new { i.Id, i.VesselId }).SingleOrDefaultAsync(ct);
        return row == null ? null : new(RecordFile.Invoice, row.Id, row.VesselId, InvoiceEndpoints.Writes(h, a, row.VesselId));
    }

    private static IQueryable<RecordFile> Files(PoseidonDbContext db, Owner o) => o.Kind == RecordFile.Invoice
        ? db.RecordFiles.Where(f => f.OwnerKind == RecordFile.Invoice && f.InvoiceId == o.Id)
        : db.RecordFiles.Where(f => f.OwnerKind == RecordFile.Certificate && f.CertificateId == o.Id && f.VesselId == o.Vessel);
    private static RecordFileDto Dto(TrustedActor a, RecordFile f, Owner o) => new(f.Id, f.OwnerKind, f.OwnerId, f.Name, f.Mime, f.Length, f.State, f.CreatedAt, f.UploadedBy == a.Id,
        f.State == "CleanTransport" && o.CanWrite, f.Version);

    private static async Task<IResult> Fail(HttpContext h, string action, int status, string code, Guid? id = null, string? field = null)
    {
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, code, resourceId: id);
        return Results.Json(ReferenceText.Refusal(code, field), statusCode: status);
    }
    private static Task Audit(HttpContext h, string action, string result, Guid? id) => h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, action, result, resourceId: id);
    private static async Task<bool> Csrf(HttpContext h)
    {
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }
    // The reader, its tenant and the record, resolved again on every request (and again after a scan or a store answer).
    private static async Task<(TrustedActor? Actor, Owner? Owner)> Open(HttpContext h, PoseidonDbContext db, Resolve resolve, CancellationToken ct)
    {
        var a = Actor(h);
        if (a == null || db.TenantId != a.TenantId) return (null, null);
        return (a, await resolve(h, db, a, ct));
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db, Resolve resolve)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query");
        var (a, o) = await Open(h, db, resolve, ct);
        if (a == null) return await Fail(h, ReadAction, 403, "permission_denied");
        if (o == null) return await Fail(h, ReadAction, 404, "resource_not_found");
        // A failed or unfinished attempt is of use to the account that made it only; a withdrawn document is no longer listed. The accepted
        // documents and this reader's own attempts are read separately, each under its own cap, so failed attempts never push documents off.
        var clean = await Files(db, o).AsNoTracking().Where(f => f.State == "CleanTransport")
            .OrderBy(f => f.CreatedAt).ThenBy(f => f.Id).Take(MaxFiles + 1).ToArrayAsync(ct);
        var own = await Files(db, o).AsNoTracking().Where(f => f.State != "CleanTransport" && f.State != "Withdrawn" && f.UploadedBy == a.Id)
            .OrderByDescending(f => f.CreatedAt).ThenBy(f => f.Id).Take(MaxOwnAttempts + 1).ToArrayAsync(ct);
        var truncated = clean.Length > MaxFiles || own.Length > MaxOwnAttempts;
        var rows = clean.Take(MaxFiles).Concat(own.Take(MaxOwnAttempts).OrderBy(f => f.CreatedAt).ThenBy(f => f.Id)).ToArray();
        var ready = SecureFileEndpoints.Ready(h); var settings = h.RequestServices.GetRequiredService<SecureFileSettings>();
        await Audit(h, ReadAction, "Success", o.Id);
        return Results.Json(new RecordFileListDto([.. rows.Select(f => Dto(a, f, o))], o.CanWrite && ready, ready, ready ? settings.MaxBytes : 0, ready ? settings.AllowedTypes : [], truncated), Json);
    }

    private static async Task<IResult> Stage(HttpContext h, PoseidonDbContext db, Resolve resolve)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await Fail(h, CommandAction, 400, "invalid_query");
        var (a, o) = await Open(h, db, resolve, ct);
        if (a == null || o != null && !o.CanWrite) return await Fail(h, CommandAction, 403, "permission_denied");
        if (o == null) return await Fail(h, CommandAction, 404, "resource_not_found");
        if (!await Csrf(h)) return await Fail(h, CommandAction, 403, "csrf_invalid");
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, CommandAction, 503, "file_settings_unavailable");
        var key = h.Request.Headers["Idempotency-Key"].Count == 1 ? h.Request.Headers["Idempotency-Key"].ToString() : "";
        if (key.Length is < 16 or > 80 || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')) return await Fail(h, CommandAction, 400, "invalid_idempotency_key");
        RecordFileStageCommand? cmd;
        try {
            if (!h.Request.HasJsonContentType()) return await Fail(h, CommandAction, 400, "invalid_request");
            using var buffer = new MemoryStream();
            await SecureFilePolicy.CopyAsync(h.Request.Body, buffer, 2048, ct);
            cmd = JsonSerializer.Deserialize<RecordFileStageCommand>(buffer.ToArray(), Json);
        } catch (Exception e) when (e is JsonException or InvalidDataException) { return await Fail(h, CommandAction, 400, "invalid_request"); }
        if (cmd == null) return await Fail(h, CommandAction, 400, "invalid_request");
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>();
        // An unsupported type names the file field; the screen says which types are accepted (the configured list it was given).
        if (!settings.AllowedTypes.Contains(cmd.Mime)) return await Fail(h, CommandAction, 400, "file_type_or_size_invalid", field: "file");
        if (cmd.Length <= 0 || cmd.Length > settings.MaxBytes) return await Fail(h, CommandAction, 400, "file_type_or_size_invalid", field: "file");
        if (!SecureFilePolicy.Hash(cmd.Checksum) || !DocumentBinaryPolicy.ValidName(cmd.Name, cmd.Mime)) return await Fail(h, CommandAction, 400, "invalid_file_metadata", field: "file");
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { o.Kind, o.Id, o.Vessel, cmd.Name, cmd.Mime, cmd.Length, Checksum = cmd.Checksum.ToUpperInvariant() }))));
        var existing = await db.RecordFiles.AsNoTracking().SingleOrDefaultAsync(x => x.UploadedBy == a.Id && x.Key == key, ct);
        if (existing != null) return existing.Fingerprint == fingerprint ? Results.Json(Dto(a, existing, o), Json) : await Fail(h, CommandAction, 409, "idempotency_key_reused", existing.Id);
        if (await Files(db, o).CountAsync(f => f.State != "Withdrawn" && f.State != "Abandoned", ct) >= MaxFiles) return await Fail(h, CommandAction, 409, "file_limit_reached");
        if (await FileTransferGuards.OpenUploadsExceededAsync(h, db, a.Id, ct)) return await Fail(h, CommandAction, 429, "file_limit_reached");
        var row = new RecordFile { TenantId = a.TenantId, Id = Guid.NewGuid(), VesselId = o.Vessel, OwnerKind = o.Kind, CertificateId = o.Kind == RecordFile.Certificate ? o.Id : null,
            InvoiceId = o.Kind == RecordFile.Invoice ? o.Id : null, Name = cmd.Name, Mime = cmd.Mime, Length = cmd.Length, Checksum = cmd.Checksum.ToUpperInvariant(), UploadedBy = a.Id,
            Key = key, Fingerprint = fingerprint, StorageReference = settings.Adapter == "S3" ? settings.S3.ContextHash() : null, CreatedAt = h.UtcNow() };
        db.RecordFiles.Add(row);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict"); }
        await Audit(h, CommandAction, "Attempted", row.Id);
        return Results.Json(Dto(a, row, o), Json);
    }

    private static async Task<IResult> Withdraw(Guid file, HttpContext h, PoseidonDbContext db, Resolve resolve)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await Fail(h, CommandAction, 400, "invalid_query", file);
        var (a, o) = await Open(h, db, resolve, ct);
        if (a == null || o != null && !o.CanWrite) return await Fail(h, CommandAction, 403, "permission_denied", file);
        if (o == null) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        if (!await Csrf(h)) return await Fail(h, CommandAction, 403, "csrf_invalid", file);
        RecordFileWithdrawCommand? cmd;
        try {
            if (!h.Request.HasJsonContentType()) return await Fail(h, CommandAction, 400, "invalid_request", file);
            using var buffer = new MemoryStream();
            await SecureFilePolicy.CopyAsync(h.Request.Body, buffer, 256, ct);
            cmd = JsonSerializer.Deserialize<RecordFileWithdrawCommand>(buffer.ToArray(), Json);
        } catch (Exception e) when (e is JsonException or InvalidDataException) { return await Fail(h, CommandAction, 400, "invalid_request", file); }
        if (cmd == null) return await Fail(h, CommandAction, 400, "invalid_request", file);
        var row = await Files(db, o).SingleOrDefaultAsync(f => f.Id == file, ct);
        if (row == null || row.State != "CleanTransport" && row.State != "Withdrawn" && row.UploadedBy != a.Id) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        // State-idempotent: a withdrawal sent again (its version is the one before the withdrawal) answers with the withdrawn document and
        // changes nothing; on a document still in use any version but the current one is a conflict.
        if (row.State == "Withdrawn") return Results.Json(Dto(a, row, o), Json);
        if (row.Version != cmd.ExpectedVersion) return await Fail(h, CommandAction, 409, "version_conflict", file);
        if (row.State != "CleanTransport") return await Fail(h, CommandAction, 409, "invalid_state", file);
        row.State = "Withdrawn";
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return await Fail(h, CommandAction, 409, "version_conflict", file); }
        await Audit(h, CommandAction, "Success", file);
        return Results.Json(Dto(a, row, o), Json);
    }

    private static async Task<IResult> Upload(Guid file, HttpContext h, PoseidonDbContext db, Resolve resolve)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await Fail(h, CommandAction, 400, "invalid_query", file);
        // The rights are resolved again after the scan and after the store answered.
        async Task<(TrustedActor?, Owner?)> Writer() { var (x, w) = await Open(h, db, resolve, ct); return x is { HasWriteAttribution: true } && w is { CanWrite: true } ? (x, w) : (null, null); }
        var (a, o) = await Writer();
        if (a == null || o == null) return await Fail(h, CommandAction, 403, "permission_denied", file);
        if (!await Csrf(h)) return await Fail(h, CommandAction, 403, "csrf_invalid", file);
        var row = await Files(db, o).SingleOrDefaultAsync(x => x.Id == file && x.UploadedBy == a.Id, ct);
        if (row == null) return await Fail(h, CommandAction, 404, "resource_not_found", file);
        if (row.State == "CleanTransport") return Results.Json(Dto(a, row, o), Json);
        if (row.State != "Pending") return await Fail(h, CommandAction, 409, "file_attempt_frozen", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        var settings = h.RequestServices.GetRequiredService<SecureFileSettings>(); var pinned = settings.Snapshot();
        var objects = new FileObjects(pinned, new LocalFileObjects(pinned), h.RequestServices.GetRequiredService<IWebHostEnvironment>());
        if (!pinned.AllowedTypes.Contains(row.Mime) || row.Length > pinned.MaxBytes || h.Request.ContentType != row.Mime || h.Request.ContentLength.HasValue && h.Request.ContentLength != row.Length)
            return await Fail(h, CommandAction, 400, "file_type_or_size_invalid", file, "file");
        bool Same() => SecureFileEndpoints.Ready(h) && settings.Root == pinned.Root && settings.Adapter == pinned.Adapter && settings.ScannerReference == pinned.ScannerReference &&
            settings.ClamdPort == pinned.ClamdPort && settings.RetentionReference == pinned.RetentionReference && settings.AllowedTypes.Contains(row.Mime) && objects.Owns(row.StorageReference);
        if (!Same()) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
        var finalizing = false;
        try
        {
            await SecureFileEndpoints.ReceiveAsync(objects, pinned, a.TenantId, file, row.Mime, row.Length, row.Checksum, h.Request.Body, ct);
            if ((await Writer()).Item1?.Id != a.Id) return await Fail(h, CommandAction, 403, "permission_denied", file);
            if (!Same()) return await Fail(h, CommandAction, 503, "file_settings_unavailable", file);
            row.State = "Receiving";
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict", file); }
            finalizing = true;
            var provider = await objects.CommitAsync(a.TenantId, file, row.Checksum, row.Length, row.Mime, ct);
            // The bytes exist before the accepted metadata; a failed commit leaves an orphan, never a readable row.
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var (live, still) = await Writer();
            if (live?.Id != a.Id || still == null) return await Fail(h, CommandAction, 403, "permission_denied", file);
            (row.State, row.ProviderVersion, row.ProviderETag, row.RetentionReference, row.ScannerReference, row.ScannedAt) =
                ("CleanTransport", provider.Version, provider.ETag, pinned.RetentionReference, pinned.ScannerReference, h.UtcNow());
            await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
            await Audit(h, CommandAction, "Success", file);
            return Results.Json(Dto(a, row, o), Json);
        }
        catch (FileObjectBusyException) { return await Fail(h, CommandAction, 409, "file_attempt_conflict", file); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Net.Sockets.SocketException or OperationCanceledException or DbUpdateException || PostgresFailure.IsDatabase(ex))
        {
            // An unknown outcome keeps the fenced attempt and its private bytes for the audited reconciliation; nothing is deleted here.
            db.ChangeTracker.Clear();
            var (status, code) = SecureFileEndpoints.TransferRefusal(ex, finalizing);
            return await Fail(h, CommandAction, status, code, file);
        }
    }

    private static async Task<RecordFile?> Readable(PoseidonDbContext db, Owner o, Guid file, CancellationToken ct) =>
        await Files(db, o).AsNoTracking().SingleOrDefaultAsync(x => x.Id == file && x.State == "CleanTransport", ct);

    private static async Task<IResult> Access(Guid file, HttpContext h, PoseidonDbContext db, Resolve resolve)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query", file);
        var (a, o) = await Open(h, db, resolve, ct);
        if (a == null) return await Fail(h, ReadAction, 403, "permission_denied", file);
        if (!await Csrf(h)) return await Fail(h, ReadAction, 403, "csrf_invalid", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, ReadAction, 503, "file_settings_unavailable", file);
        if (o == null || await Readable(db, o, file, ct) == null) return await Fail(h, ReadAction, 404, "resource_not_found", file);
        var expires = h.UtcNow().AddSeconds(h.RequestServices.GetRequiredService<SecureFileSettings>().CapabilitySeconds);
        await Audit(h, "FileAccessIssue", "Success", file);
        // The record takes the place of the vessel in the signed binding. The token travels in a header, never in an address or a log.
        return Results.Json(new RecordFileAccessDto(h.RequestServices.GetRequiredService<FileCapabilities>().Issue(a.TenantId, a.Id, o.Id, file, 1, expires), expires), Json);
    }

    private static async Task<IResult> Download(Guid file, HttpContext h, PoseidonDbContext db, Resolve resolve)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (h.Request.Query.Count != 0) return await Fail(h, ReadAction, 400, "invalid_query", file);
        var (a, o) = await Open(h, db, resolve, ct);
        if (a == null) return await Fail(h, ReadAction, 403, "permission_denied", file);
        if (!SecureFileEndpoints.Ready(h)) return await Fail(h, ReadAction, 503, "file_settings_unavailable", file);
        var row = o == null ? null : await Readable(db, o, file, ct);
        if (row == null) return await Fail(h, ReadAction, 404, "resource_not_found", file);
        if (h.Request.Headers["X-File-Capability"].Count != 1 || !h.RequestServices.GetRequiredService<FileCapabilities>().Valid(h.Request.Headers["X-File-Capability"], a.TenantId, a.Id, o!.Id, file, 1, h.UtcNow()))
            return await Fail(h, ReadAction, 403, "file_capability_invalid", file);
        FileStream? stream = null;
        try
        {
            // Only the stored coordinates are handed to the shared store; this value is never attached to a database context.
            stream = await h.RequestServices.GetRequiredService<FileObjects>().OpenAsync(new StoredFile { TenantId = row.TenantId, Id = row.Id, Name = "", Checksum = row.Checksum, Length = row.Length, Mime = row.Mime,
                ProviderVersion = row.ProviderVersion, ProviderETag = row.ProviderETag, ProviderReference = row.StorageReference, RetentionReference = row.RetentionReference!, ScannerReference = row.ScannerReference! }, ct);
            if (stream.Length != row.Length || Convert.ToHexString(await SHA256.HashDataAsync(stream, ct)) != row.Checksum) throw new InvalidDataException();
            stream.Position = 0;
            var (current, still) = await Open(h, db, resolve, ct);
            if (current?.Id != a.Id || still == null) { await stream.DisposeAsync(); stream = null; return await Fail(h, ReadAction, 403, "permission_denied", file); }
            await Audit(h, "FileDownload", "Authorized", file);
            return Results.Stream(stream, row.Mime, row.Name, enableRangeProcessing: false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            if (stream != null) await stream.DisposeAsync();
            return await Fail(h, ReadAction, 503, "file_bytes_unavailable", file);
        }
        catch { if (stream != null) await stream.DisposeAsync(); throw; }
    }
}
