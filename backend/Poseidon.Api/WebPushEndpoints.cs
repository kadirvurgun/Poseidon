using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-07: the signed-in person registers a browser or phone for web push and removes it again. Only the own devices are seen or changed.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PushSubscriptionCommand([property: JsonRequired] Guid Id, [property: JsonRequired] string Endpoint, [property: JsonRequired] string P256dh, [property: JsonRequired] string Auth, string? Label)
{ public override string ToString() => nameof(PushSubscriptionCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PushSubscriptionRevokeCommand([property: JsonRequired] uint ExpectedVersion);

public sealed record PushDeviceDto(Guid Id, string? Label, string State, DateTimeOffset CreatedAt, DateTimeOffset? LastSentAt, DateTimeOffset? RevokedAt, string? RevokeReason, uint Version);
// State: CONFIGURED or NOT_CONFIGURED. PublicKey is the VAPID public key the browser needs to subscribe; it is public by design and null without configuration.
public sealed record PushStatusDto(string State, string? PublicKey, PushDeviceDto[] Devices, int MaxDevices, string[] MuteCodes);

public static class WebPushEndpoints
{
    private const string Read = "WebPushRead", Command = "WebPushCommand", Configured = "CONFIGURED";
    private const int RevokedShown = 20;

    public static void MapWebPush(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/me/push").RequireAuthorization("DirectoryRead");
        g.MapGet("", (HttpContext h, PoseidonDbContext db) => Status(h, db)).WithName("PushStatusRead").Produces<PushStatusDto>();
        g.MapPost("/subscriptions", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PushSubscriptionCommand>(h, db, "PushSubscriptionSave", Command, false, null, null,
                (a, _) => InboxNoticeEndpoints.CanUse(a), c => c.Id, c => Save(c, h), Fresh(h)))
            .WithName("PushSubscriptionSave").Accepts<PushSubscriptionCommand>("application/json").Produces<PushStatusDto>().Produces<RiskFailure>(409).Produces<RiskFailure>(422);
        g.MapPost("/subscriptions/{id:guid}/revoke", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PushSubscriptionRevokeCommand>(h, db, "PushSubscriptionRevoke", Command, false, id, null,
                (a, _) => InboxNoticeEndpoints.CanUse(a), _ => id, Revoke, Fresh(h)))
            .WithName("PushSubscriptionRevoke").Accepts<PushSubscriptionRevokeCommand>("application/json").Produces<PushStatusDto>().Produces<RiskFailure>(409);
    }

    internal static string State(HttpContext h) => h.RequestServices.GetRequiredService<WebPushVapid>().Configured ? Configured : NoticeDeliveryPolicy.NotConfigured;
    internal static string EndpointHash(string endpoint) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(endpoint)));

    private static async Task<PushStatusDto> Own(HttpContext h, PoseidonDbContext db, TrustedActor a, CancellationToken ct)
    {
        var vapid = h.RequestServices.GetRequiredService<WebPushVapid>();
        var mine = db.PushSubscriptions.AsNoTracking().Where(s => s.ActorId == a.Id);
        var active = await mine.Where(s => s.State == WebPushPolicy.Active).OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).ToArrayAsync(ct);
        var revoked = await mine.Where(s => s.State == WebPushPolicy.Revoked).OrderByDescending(s => s.RevokedAt).ThenBy(s => s.Id).Take(RevokedShown).ToArrayAsync(ct);
        return new(State(h), vapid.Configured ? vapid.PublicKey : null, [.. active.Concat(revoked).Select(s => new PushDeviceDto(s.Id, s.Label, s.State, s.CreatedAt, s.LastSentAt, s.RevokedAt, s.RevokeReason, s.Version))],
            WebPushPolicy.MaxDevicesPerPerson, WebPushPolicy.MuteCodes);
    }
    private static Func<PoseidonDbContext, TrustedActor, Guid?, Guid, CancellationToken, Task<object?>> Fresh(HttpContext h) => async (db, a, _, _, ct) => await Own(h, db, a, ct);

    private static async Task<IResult> Status(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h);
        if (!InboxNoticeEndpoints.CanUse(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var dto = await Own(h, db, a, h.RequestAborted);
        await RiskCommands.Audit(h, Read, "Success");
        return Results.Json(dto, RiskCommands.Json);
    }

    private static async Task<RiskOutcome> Save(RiskContext<PushSubscriptionCommand> c, HttpContext h)
    {
        var (cmd, db, a) = (c.Command, c.Db, c.Actor);
        var vapid = h.RequestServices.GetRequiredService<WebPushVapid>();
        // Without keys nothing could ever arrive: the device is not registered, so that no screen can claim push works.
        if (!vapid.Configured) return RiskOutcome.Fail(409, "push_not_configured");
        if (cmd.Id == Guid.Empty || !WebPushPolicy.ValidKeys(cmd.P256dh, cmd.Auth) || !WebPushPolicy.ValidLabel(cmd.Label)) return RiskOutcome.Fail(400, "invalid_request");
        if (!WebPushPolicy.ValidEndpoint(cmd.Endpoint, vapid.Hosts)) return RiskOutcome.Fail(422, "push_endpoint_refused");
        if (await db.PushSubscriptions.AnyAsync(s => s.Id == cmd.Id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
        var hash = EndpointHash(cmd.Endpoint);
        var active = await db.PushSubscriptions.Where(s => s.ActorId == a.Id && s.State == WebPushPolicy.Active).OrderBy(s => s.CreatedAt).ThenBy(s => s.Id).ToListAsync(c.Ct);
        // The same browser registered again (its keys may have changed) replaces its row; a device over the limit replaces the oldest one.
        foreach (var old in active.Where(s => s.EndpointHash == hash)) WebPushDevices.Revoke(old, a.Id.ToString("D"), WebPushPolicy.Replaced, c.Now);
        var left = active.Where(s => s.State == WebPushPolicy.Active).ToList();
        while (left.Count >= WebPushPolicy.MaxDevicesPerPerson) { WebPushDevices.Revoke(left[0], a.Id.ToString("D"), WebPushPolicy.Replaced, c.Now); left.RemoveAt(0); }
        // The replaced rows end first: the unique index allows one active row per device.
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(c.Ct);
        var protection = h.RequestServices.GetRequiredService<PushSubscriptionProtection>();
        db.PushSubscriptions.Add(new PushSubscription { TenantId = a.TenantId, Id = cmd.Id, ActorId = a.Id, EndpointHash = hash, Label = cmd.Label, CreatedAt = c.Now,
            ProtectedSubscription = protection.Protect(a.TenantId, cmd.Id, new(cmd.Endpoint, cmd.P256dh, cmd.Auth)) });
        await db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(cmd.Id, 1);
    }

    private static async Task<RiskOutcome> Revoke(RiskContext<PushSubscriptionRevokeCommand> c)
    {
        var id = c.RouteId!.Value;
        var row = await c.Db.PushSubscriptions.SingleOrDefaultAsync(s => s.Id == id && s.ActorId == c.Actor.Id, c.Ct);
        if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (row.State != WebPushPolicy.Active) return RiskOutcome.Fail(409, "invalid_state");
        WebPushDevices.Revoke(row, c.Actor.Id.ToString("D"), WebPushPolicy.ByPerson, c.Now);
        await c.Db.SaveChangesAsync(c.Ct);
        return RiskOutcome.Ok(row.Id, row.Revision);
    }
}
