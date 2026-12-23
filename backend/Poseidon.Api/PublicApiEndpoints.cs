using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-08 public read API (GET only, API key via the PoseidonApiKey scheme, policy PublicApiRead, profile NATIVE-API-KEY-READ-1). A key reads only
// its tenant and, when it names one, only its company; each list needs its scope. Paging is offset/limit (limit at most 200). Every request,
// granted or refused, is security-audited with the key as the attributed actor. Nothing here writes.
public sealed record PublicVesselDto(Guid Id, Guid CompanyId, string Code, string Name, string Kind, string Status, string? ImoNumber, string? Mmsi, string? CallSign);
public sealed record PublicVesselsDto(string SchemaVersion, PublicVesselDto[] Items, int Offset, int Limit, int Total);
public sealed record PublicPurchaseOrderLineDto(int LineNo, string Description, string Quantity, string Unit, string UnitPrice);
public sealed record PublicPurchaseOrderDto(Guid Id, string Number, int OrderRevision, Guid VesselId, string VesselCode, Guid SupplierId, string SupplierCode, string SupplierName, string State,
    string Currency, string Total, DateOnly? DeliveryOn, string? DeliveryPlace, DateTimeOffset? ApprovedAt, DateTimeOffset? IssuedAt, DateTimeOffset SavedAt, PublicPurchaseOrderLineDto[] Lines);
public sealed record PublicPurchaseOrdersDto(string SchemaVersion, PublicPurchaseOrderDto[] Items, int Offset, int Limit, int Total);

public static class PublicApiEndpoints
{
    private const int MaxLimit = 200;
    // Approved orders and later; drafts, submissions, rejections and cancellations are internal work.
    private static readonly string[] ExposedOrderStates = [PurchasePolicy.Approved, PurchasePolicy.Issued, PurchasePolicy.PartlyReceived, PurchasePolicy.Received, PurchasePolicy.Closed];

    public static void MapPublicApi(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/public").RequireAuthorization(PublicApiAuthentication.Policy);
        g.MapGet("/vessels", (HttpContext h, CancellationToken _) => Vessels(h)).WithName("PublicVesselList")
            .WithDescription("Read-only vessel list for an API key with scope vessels.read ('Authorization: Bearer <key>'). offset (0..100000), limit (1..200).")
            .Produces<PublicVesselsDto>().Produces(400).Produces(401).Produces(403).Produces(429);
        g.MapGet("/purchase-orders", (HttpContext h, CancellationToken _) => PurchaseOrders(h)).WithName("PublicPurchaseOrderList")
            .WithDescription("Read-only approved/issued purchase orders with lines for an API key with scope purchase-orders.read. updatedSince (ISO 8601) filters on the last save; offset, limit (1..200).")
            .Produces<PublicPurchaseOrdersDto>().Produces(400).Produces(401).Produces(403).Produces(429);
    }

    private static Task Audit(HttpContext h, PublicApiCaller caller, string result) =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, PublicApiAuthentication.AuditAction, result, resourceId: caller.KeyId,
            attributedTenant: caller.TenantId, attributedActor: PublicApiAuthentication.Actor(caller.KeyId));
    private static async Task<IResult> Refuse(HttpContext h, PublicApiCaller caller, int status, string code)
    { await Audit(h, caller, code); return Results.Json(new { code, correlationId = h.TraceIdentifier }, statusCode: status); }

    // The caller, the granted scope and a well-formed page; anything else is refused before a query runs.
    private static async Task<(PublicApiCaller? Caller, int Offset, int Limit, IResult? Error)> Begin(HttpContext h, string scope, params string[] extra)
    {
        h.Response.Headers.CacheControl = "no-store";
        var caller = PublicApiCaller.From(h.User);
        if (caller == null) return (null, 0, 0, Results.Json(new { code = PublicApiPolicy.KeyInvalid, correlationId = h.TraceIdentifier }, statusCode: 401));
        if (!PublicApiPolicy.Grants(caller.Scopes, scope)) return (null, 0, 0, await Refuse(h, caller, 403, PublicApiPolicy.ScopeDenied));
        string[] known = ["offset", "limit", .. extra];
        if (h.Request.Query.Any(q => q.Value.Count != 1 || !known.Contains(q.Key))) return (null, 0, 0, await Refuse(h, caller, 400, "invalid_query"));
        int offset = 0, limit = 50;
        if (h.Request.Query.TryGetValue("offset", out var o) && (!int.TryParse(o, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out offset) || offset > 100000) ||
            h.Request.Query.TryGetValue("limit", out var l) && (!int.TryParse(l, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out limit) || limit is < 1 or > MaxLimit))
            return (null, 0, 0, await Refuse(h, caller, 400, "invalid_query"));
        return (caller, offset, limit, null);
    }

    private static async Task<IResult> Vessels(HttpContext h)
    {
        var (caller, offset, limit, error) = await Begin(h, PublicApiPolicy.VesselsRead); if (error != null) return error;
        await using var db = PublicApiAuthentication.Context(h, caller!.TenantId); var ct = h.RequestAborted;
        var query = db.Vessels.AsNoTracking().Where(v => caller.CompanyId == null || v.CompanyId == caller.CompanyId);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(v => v.Code).ThenBy(v => v.Id).Skip(offset).Take(limit).ToArrayAsync(ct);
        await Audit(h, caller, "Success");
        return Results.Json(new PublicVesselsDto("public-vessels.v1", [.. rows.Select(v => new PublicVesselDto(v.Id, v.CompanyId, v.Code, v.Name, v.Kind.ToString().ToUpperInvariant(), v.Status, v.ImoNumber, v.Mmsi, v.CallSign))],
            offset, limit, total), RiskCommands.Json);
    }

    private static async Task<IResult> PurchaseOrders(HttpContext h)
    {
        var (caller, offset, limit, error) = await Begin(h, PublicApiPolicy.PurchaseOrdersRead, "updatedSince"); if (error != null) return error;
        DateTimeOffset? since = null;
        if (h.Request.Query.TryGetValue("updatedSince", out var s))
        {
            if (!DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed)) return await Refuse(h, caller!, 400, "invalid_query");
            since = parsed.ToUniversalTime();
        }
        await using var db = PublicApiAuthentication.Context(h, caller!.TenantId); var ct = h.RequestAborted;
        var vessels = db.Vessels.AsNoTracking().Where(v => caller.CompanyId == null || v.CompanyId == caller.CompanyId);
        var query = db.PurchaseOrders.AsNoTracking().Where(o => ExposedOrderStates.Contains(o.State) && vessels.Any(v => v.Id == o.VesselId) && (since == null || o.SavedAt >= since));
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(o => o.SavedAt).ThenBy(o => o.Id).Skip(offset).Take(limit).ToArrayAsync(ct);
        var ids = rows.Select(o => o.Id).ToArray(); var vesselIds = rows.Select(o => o.VesselId).Distinct().ToArray(); var supplierIds = rows.Select(o => o.SupplierId).Distinct().ToArray();
        var lines = (await db.PurchaseOrderLines.AsNoTracking().Where(l => ids.Contains(l.OrderId)).ToArrayAsync(ct)).ToLookup(l => l.OrderId);
        var codes = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Code, ct);
        var suppliers = await db.Suppliers.AsNoTracking().Where(x => supplierIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
        var items = rows.Select(o => new PublicPurchaseOrderDto(o.Id, Purchasing.Number("PO", o.Number), o.OrderRevision, o.VesselId, codes.GetValueOrDefault(o.VesselId, ""), o.SupplierId,
            suppliers.TryGetValue(o.SupplierId, out var sup) ? sup.Code : "", sup?.Name ?? "", o.State, o.Currency, SupplyAmounts.Text(o.Total), o.DeliveryOn, o.DeliveryPlace, o.ApprovedAt, o.IssuedAt, o.SavedAt,
            [.. lines[o.Id].OrderBy(l => l.LineNo).Select(l => new PublicPurchaseOrderLineDto(l.LineNo, l.Description, SupplyAmounts.Text(l.Quantity), l.Unit, SupplyAmounts.Text(l.UnitPrice)))])).ToArray();
        await Audit(h, caller, "Success");
        return Results.Json(new PublicPurchaseOrdersDto("public-purchase-orders.v1", items, offset, limit, total), RiskCommands.Json);
    }
}
