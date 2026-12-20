using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

public sealed record RiskStarterDto(string Code, string Kind, string Version, string Title, string WorkType, string[] SourceNotes, int Likelihoods, int Severities, int HazardCount,
    RiskMethodContent? Method, RiskTemplateContent? Template);
public sealed record RiskStarterCopyDto(Guid Id, string StarterCode, string StarterVersion, string TargetKind, Guid TargetId, string? TargetCode, long? TargetRevision, string? TargetStatus,
    Guid ActorId, DateTimeOffset CopiedAt);
public sealed record RiskStarterListDto(RiskStarterDto[] Items, RiskStarterCopyDto[] Copies, bool CanCopyMethods, bool CanCopyTemplates, string Qualification);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskStarterCopyCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string StarterCode, [property: JsonRequired] string Code);

// NP-09 (Nozzle parity item 9). The starter catalog is shown with its sources; copying puts it into a tenant DRAFT through the same tables and
// the same publication rules as a draft written by hand: RiskMethodPublish and RiskTemplateReview refuse the copier (separation_of_duties).
public static class RiskStarterEndpoints
{
    private const string Read = "RiskTemplateRead", Command = "RiskTemplateCommand";
    private static bool Reads(TrustedActor? a) => RiskTemplateEndpoints.CanReadMethods(a) || RiskTemplateEndpoints.CanRead(a);

    public static void MapRiskStarters(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/hse").RequireAuthorization("DirectoryRead");
        g.MapGet("/risk-starters", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("RiskStarterList").Produces<RiskStarterListDto>();
        g.MapPost("/risk-starters/copy", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<RiskStarterCopyCommand>(h, db, "RiskStarterCopy", Command, false, null, null,
                (a, _) => RiskTemplateEndpoints.CanWriteMethod(a) || RiskTemplateEndpoints.CanWrite(a), c => c.Id, Copy, Fresh))
            .WithName("RiskStarterCopy").Accepts<RiskStarterCopyCommand>("application/json").Produces<RiskStarterCopyDto>();
    }

    private static RiskStarterDto Dto(RiskStarter s) => new(s.Code, s.Kind, s.Version, s.Title, s.WorkType, s.SourceNotes, s.Likelihoods, s.Severities, s.HazardCount,
        s.Kind == RiskStarterCatalog.Method ? RiskStarterCatalog.MethodContent(s.Code, s.Code) : null,
        s.Kind == RiskStarterCatalog.Template ? RiskStarterCatalog.TemplateContent(s.Code, StablePreviewIds(s.Code)) : null);
    // Preview ids are stable per starter so the page does not change between reads; a copy always gets new ids.
    private static Func<Guid> StablePreviewIds(string code) { var n = 0; return () => new Guid(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code + ":" + n++)).AsSpan(0, 16)); }

    private static async Task<RiskStarterCopyDto[]> Copies(PoseidonDbContext db, Guid? only, CancellationToken ct)
    {
        var rows = await db.RiskStarterCopies.AsNoTracking().Where(c => only == null || c.Id == only).OrderByDescending(c => c.CopiedAt).Take(100).ToArrayAsync(ct);
        var methodIds = rows.Where(r => r.TargetKind == RiskStarterCatalog.Method).Select(r => r.TargetId).ToArray();
        var templateIds = rows.Where(r => r.TargetKind == RiskStarterCatalog.Template).Select(r => r.TargetId).ToArray();
        var methods = await db.RiskMethods.AsNoTracking().Where(m => methodIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, ct);
        var templates = await db.RiskTemplates.AsNoTracking().Where(t => templateIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var latest = (await db.RiskTemplateRevisions.AsNoTracking().Where(r => templateIds.Contains(r.TemplateId)).Select(r => new { r.TemplateId, r.Revision, r.Status }).ToArrayAsync(ct))
            .GroupBy(r => r.TemplateId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Revision).First());
        return [.. rows.Select(r => r.TargetKind == RiskStarterCatalog.Method
            ? new RiskStarterCopyDto(r.Id, r.StarterCode, r.StarterVersion, r.TargetKind, r.TargetId, methods.GetValueOrDefault(r.TargetId)?.Code, methods.GetValueOrDefault(r.TargetId)?.Revision,
                methods.GetValueOrDefault(r.TargetId)?.Status, r.ActorId, r.CopiedAt)
            : new RiskStarterCopyDto(r.Id, r.StarterCode, r.StarterVersion, r.TargetKind, r.TargetId, templates.GetValueOrDefault(r.TargetId)?.TemplateCode, latest.GetValueOrDefault(r.TargetId)?.Revision,
                latest.GetValueOrDefault(r.TargetId)?.Status, r.ActorId, r.CopiedAt))];
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (h.Request.Query.Count != 0) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!Reads(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var dto = new RiskStarterListDto([.. RiskStarterCatalog.All.Select(Dto)], await Copies(db, null, h.RequestAborted), RiskTemplateEndpoints.CanWriteMethod(a), RiskTemplateEndpoints.CanWrite(a),
            "STARTER_PROPOSAL_COPY_IS_A_DRAFT_SECOND_PERSON_PUBLISHES");
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<object?> Fresh(PoseidonDbContext db, TrustedActor a, Guid? _, Guid id, CancellationToken ct) => Reads(a) ? (await Copies(db, id, ct)).SingleOrDefault() : null;

    private static async Task<RiskOutcome> Copy(RiskContext<RiskStarterCopyCommand> c)
    {
        var cmd = c.Command; var starter = RiskStarterCatalog.Find(cmd.StarterCode);
        if (cmd.Id == Guid.Empty || starter == null || cmd.Code is not { Length: >= 1 and <= 40 } || !cmd.Code.All(x => char.IsAsciiLetterOrDigit(x) || x is '-' or '_' or '.')) return RiskOutcome.Fail(400, "invalid_request");
        if (await c.Db.RiskStarterCopies.AnyAsync(x => x.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var target = Guid.NewGuid();
        if (starter.Kind == RiskStarterCatalog.Method)
        {
            if (!RiskTemplateEndpoints.CanWriteMethod(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
            var content = RiskStarterCatalog.MethodContent(starter.Code, cmd.Code);
            if (RiskPolicy.MethodFailure(content) != null) return RiskOutcome.Fail(400, "invalid_request");
            // An unpublished draft of the same code is corrected by its preparer, not duplicated.
            if (await c.Db.RiskMethods.AnyAsync(m => m.Code == cmd.Code && m.Status == RiskPolicy.Draft, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
            var revision = (await c.Db.RiskMethods.Where(m => m.Code == cmd.Code).MaxAsync(m => (long?)m.Revision, c.Ct) ?? 0) + 1;
            var m = new RiskMethod { TenantId = c.Actor.TenantId, Id = target, Code = cmd.Code, Revision = revision, Status = RiskPolicy.Draft, ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json), ActorId = c.Actor.Id, SavedAt = c.Now };
            m.Hash = RiskTemplateEndpoints.MethodHash(m); c.Db.RiskMethods.Add(m);
        }
        else
        {
            if (!RiskTemplateEndpoints.CanWrite(c.Actor)) return RiskOutcome.Fail(403, "permission_denied");
            if (cmd.Code.Length > 50) return RiskOutcome.Fail(400, "invalid_request");
            if (await c.Db.RiskTemplates.AnyAsync(t => t.TemplateCode == cmd.Code, c.Ct)) return RiskOutcome.Fail(409, "duplicate_code");
            var content = RiskStarterCatalog.TemplateContent(starter.Code, Guid.NewGuid);
            var t = new RiskTemplate { TenantId = c.Actor.TenantId, Id = target, TemplateCode = cmd.Code, LatestRevision = 1, CreatedBy = c.Actor.Id, CreatedAt = c.Now };
            c.Db.RiskTemplates.Add(t); await c.Db.SaveChangesAsync(c.Ct);
            var r = new RiskTemplateRevision { TenantId = t.TenantId, TemplateId = t.Id, Revision = 1, Status = RiskPolicy.Draft, ContentJson = JsonSerializer.Serialize(content, RiskCommands.Json),
                AuthorsJson = RiskCommands.WithAuthor("[]", c.Actor.Id), ActorId = c.Actor.Id, SavedAt = c.Now };
            r.Hash = RiskTemplateEndpoints.Hash(t, r); c.Db.RiskTemplateRevisions.Add(r);
        }
        await c.Db.SaveChangesAsync(c.Ct);
        c.Db.RiskStarterCopies.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, StarterCode = starter.Code, StarterVersion = starter.Version, TargetKind = starter.Kind, TargetId = target, ActorId = c.Actor.Id, CopiedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(cmd.Id, 1);
    }
}
