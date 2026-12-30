using Microsoft.EntityFrameworkCore;
using Poseidon.Persistence;

namespace Poseidon.Api;

public enum FileTransferKind { Upload, Download, Import, Extraction }

// SEC-HARDEN-FILES (F07-04): per-actor budgets for byte transfers. Every upload, download, import and extraction holds a
// spool file, a scanner connection, provider egress or parser CPU, so a scripted session is bounded per (tenant, actor) over a
// fixed window. Technical limits only, not an approved quota. The partition is the keyed HMAC of the ids (RATE-LIMIT-01).
public sealed class FileTransferRateLimiter(SharedRateLimiter limiter)
{
    public static readonly RateLimitPolicy Upload = new("file.upload", 120, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy Download = new("file.download", 600, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy Import = new("file.import", 60, TimeSpan.FromMinutes(15));
    public static readonly RateLimitPolicy Extraction = new("file.extraction", 30, TimeSpan.FromMinutes(15));

    public static RateLimitPolicy For(FileTransferKind kind) => kind switch
    {
        FileTransferKind.Upload => Upload, FileTransferKind.Download => Download, FileTransferKind.Import => Import, FileTransferKind.Extraction => Extraction,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public Task<RateLimitDecision> AcquireAsync(FileTransferKind kind, Guid tenant, Guid actor, CancellationToken ct) =>
        limiter.AcquireAsync(For(kind), [tenant.ToString("D"), actor.ToString("D")], ct);
}

public static class FileTransferGuards
{
    // Served bytes are never a document of this origin: opened directly they run no script, plugin or form (F07-03).
    internal const string DownloadContentSecurityPolicy = "default-src 'none'; sandbox";

    public static TBuilder WithFileRateLimit<TBuilder>(this TBuilder builder, FileTransferKind kind) where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter((context, next) => GuardAsync(context, next, kind));

    private static async ValueTask<object?> GuardAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next, FileTransferKind kind)
    {
        var h = context.HttpContext;
        if (kind == FileTransferKind.Download && HttpMethods.IsGet(h.Request.Method))
        {
            h.Response.Headers.ContentSecurityPolicy = DownloadContentSecurityPolicy;
            h.Response.Headers.XContentTypeOptions = "nosniff";
        }
        // An unresolved caller is refused by the endpoint itself; there is no partition to charge.
        var actor = h.RequestServices.GetRequiredService<ActorResolver>().Resolve(h.User);
        if (actor == null) return await next(context);
        var decision = await h.RequestServices.GetRequiredService<FileTransferRateLimiter>().AcquireAsync(kind, actor.TenantId, actor.Id, h.RequestAborted);
        if (decision.Allowed) return await next(context);
        RateLimitingRuntime.RetryAfter(h, decision);
        await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, "FileRequest", "request_limit");
        return Results.Problem(statusCode: StatusCodes.Status429TooManyRequests, title: "request_limit", extensions: new Dictionary<string, object?> { ["code"] = "request_limit" });
    }

    // F07-01: open (Pending or Receiving) upload attempts of one actor across every file owner. An attempt that is never
    // completed keeps its row until FileReconciliationWorker abandons it, so the number of open attempts is bounded.
    internal static async Task<bool> OpenUploadsExceededAsync(HttpContext h, PoseidonDbContext db, Guid actor, CancellationToken ct)
    {
        var max = h.RequestServices.GetRequiredService<SecureFileSettings>().MaxOpenUploadsPerActor;
        var open = await db.FileStages.CountAsync(x => x.ActorId == actor && (x.State == "Pending" || x.State == "Receiving"), ct);
        if (open >= max) return true;
        open += await db.HrContractFiles.CountAsync(x => x.ActorId == actor && (x.State == "Pending" || x.State == "Receiving"), ct);
        open += await db.PersonCredentialFiles.CountAsync(x => x.ActorId == actor && (x.State == "Pending" || x.State == "Receiving"), ct);
        open += await db.CrewCredentialDraftFiles.CountAsync(x => x.ActorId == actor && (x.State == "Pending" || x.State == "Receiving"), ct);
        open += await db.SafetyEventFiles.CountAsync(x => x.UploadedBy == actor && (x.State == "Pending" || x.State == "Receiving"), ct);
        open += await db.RecordFiles.CountAsync(x => x.UploadedBy == actor && (x.State == "Pending" || x.State == "Receiving"), ct);
        return open >= max;
    }
}
