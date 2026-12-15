using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// UAT4-NOTIFY (58.01 Rev3 PL-S08, PL-045, PL-034): the signed-in person's own in-app notices. Default and only scope is the
// caller; nobody reads or marks another person's notice. A notice whose vessel the caller no longer sees is masked: kind and
// topic stay, the record id, state and link are withheld.
public sealed record InboxNoticeDto(Guid Id, string Topic, string RecordKind, Guid? RecordId, string? RecordState, string? Href,
    bool Masked, DateOnly? DueDate, bool Mandatory, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, uint Version);
public sealed record InboxNoticePageDto(InboxNoticeDto[] Items, int Offset, bool HasMore, int UnreadCount, string Delivery, string SourceVersion);
// PL-045: marking read needs no version; the first read time is kept and a repeat changes nothing.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InboxNoticeReadCommand();

public static class InboxNoticeEndpoints
{
    private const string Read = "NotificationRead", Command = "NotificationCommand";
    internal static bool CanUse(TrustedActor? a) => a != null && a.CanRead && a.HasWriteAttribution;

    public static void MapInboxNotices(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/me/notices").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => List(h, db)).WithName("InboxNoticeList").Produces<InboxNoticePageDto>();
        g.MapPost("/{id:guid}/read", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<InboxNoticeReadCommand>(h, db, "InboxNoticeMarkRead", Command, false, id, null,
                (a, _) => CanUse(a), _ => id, MarkRead, Fresh))
            .WithName("InboxNoticeMarkRead").Accepts<InboxNoticeReadCommand>("application/json").Produces<InboxNoticeDto>();
    }

    private static async Task<HashSet<Guid>> VisibleVessels(PoseidonDbContext db, TrustedActor a, IEnumerable<Guid?> vessels, CancellationToken ct)
    {
        var ids = vessels.OfType<Guid>().Distinct().ToArray();
        return ids.Length == 0 ? [] : (await a.Scope(db.Vessels.AsNoTracking()).Where(v => ids.Contains(v.Id)).Select(v => v.Id).ToArrayAsync(ct)).ToHashSet();
    }
    // NP-03: a reminder is also masked when the person may no longer read that kind of record (the vessel alone does not tell).
    internal static InboxNoticeDto Dto(InboxNotice n, HashSet<Guid> vessels, TrustedActor a)
    {
        var masked = n.VesselId is { } v && !vessels.Contains(v) || DueNoticePolicy.Topics.Contains(n.Topic) && (DueNoticePolicy.SourceOf(n.RecordKind) is not { } source || !DueNoticeSources.MayRead(a, source, n.VesselId));
        return new(n.Id, n.Topic, n.RecordKind, masked ? null : n.RecordId, masked ? null : n.RecordState, masked || !WorkflowNoticePolicy.SafeRoute(n.Route) ? null : n.Route,
            masked, masked ? null : n.DueDate, n.Mandatory, n.CreatedAt, n.ReadAt, n.Version);
    }

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        var a = RiskCommands.Actor(h);
        if (!CanUse(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var query = h.Request.Query; var offset = 0; var unreadOnly = false;
        if (query.Any(q => q.Value.Count != 1 || q.Key is not ("offset" or "unread")) ||
            query.ContainsKey("offset") && (!int.TryParse(query["offset"], NumberStyles.None, CultureInfo.InvariantCulture, out offset) || offset > WorkflowNoticePolicy.MaxOffset) ||
            query.ContainsKey("unread") && !bool.TryParse(query["unread"], out unreadOnly))
            return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var own = db.InboxNotices.AsNoTracking().Where(n => n.RecipientId == a.Id);
        var rows = await own.Where(n => !unreadOnly || n.ReadAt == null).OrderByDescending(n => n.CreatedAt).ThenBy(n => n.Id)
            .Skip(offset).Take(WorkflowNoticePolicy.PageSize + 1).ToArrayAsync(ct);
        var unread = await own.CountAsync(n => n.ReadAt == null, ct);
        var page = rows.Take(WorkflowNoticePolicy.PageSize).ToArray();
        var vessels = await VisibleVessels(db, a, page.Select(n => n.VesselId), ct);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(new InboxNoticePageDto([.. page.Select(n => Dto(n, vessels, a))], offset, rows.Length > WorkflowNoticePolicy.PageSize, unread,
            "InAppOnly", WorkflowNoticePolicy.SourceVersion), RiskCommands.Json);
    }

    private static async Task<RiskOutcome> MarkRead(RiskContext<InboxNoticeReadCommand> c)
    {
        var id = c.RouteId!.Value;
        var notice = await c.Db.InboxNotices.SingleOrDefaultAsync(n => n.Id == id && n.RecipientId == c.Actor.Id, c.Ct);
        if (notice == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (notice.ReadAt == null)
        {
            notice.ReadAt = c.Now < notice.CreatedAt ? notice.CreatedAt : c.Now;
            await c.Db.SaveChangesAsync(c.Ct);
        }
        return RiskOutcome.Ok(notice.Id, 1);
    }

    private static async Task<object?> Fresh(PoseidonDbContext db, TrustedActor a, Guid? _, Guid id, CancellationToken ct)
    {
        var notice = await db.InboxNotices.AsNoTracking().SingleOrDefaultAsync(n => n.Id == id && n.RecipientId == a.Id, ct);
        return notice == null ? null : Dto(notice, await VisibleVessels(db, a, [notice.VesselId], ct), a);
    }
}
