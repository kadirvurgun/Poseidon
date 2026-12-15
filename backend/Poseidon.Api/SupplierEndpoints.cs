using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// What a person may do next with a record, and the code of the reason when it is refused. The server decides; a screen only shows it.
public sealed record SupplyStepDto(string Action, string? Refusal);

// NP-12: who may read and write purchasing and stock. Every vessel record needs the right on that vessel; shore records belong to the whole company.
internal static class SupplyAccess
{
    internal const int Max = 500;
    internal static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    internal static bool Human(HttpContext h, TrustedActor a) => a.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a);
    internal static bool ReadsPurchases(TrustedActor? a) => Has(a, PurchasePolicy.ReadPermission);
    internal static bool ReadsStock(TrustedActor? a) => Has(a, StockPolicy.ReadPermission);
    internal static bool ReadsSuppliers(TrustedActor? a) => ReadsPurchases(a) || Has(a, SupplierPolicy.WritePermission);
    internal static bool Shore(TrustedActor a) => a.TenantWideRead || a.TenantWideManage;
    // A null vessel is ashore.
    internal static bool On(HttpContext h, TrustedActor a, Guid? vessel, string permission) =>
        Has(a, permission) && Human(h, a) && (vessel is { } v ? a.CanEditVessel(v) : a.CanManage);

    internal static string Json<T>(T value) => JsonSerializer.Serialize(value, RiskCommands.Json);
    internal static T Of<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("purchasing_content_unavailable");
    internal static T[] Tidy<T>(IEnumerable<T> rows, out bool more) { var all = rows.ToArray(); more = all.Length > Max; return more ? all[..Max] : all; }

    // Optional ?vesselId=; without it every vessel of the reader. Extra ids are further optional filters.
    internal static async Task<(TrustedActor? Actor, OperationVesselReach? Reach, IResult? Error)> Begin(HttpContext h, PoseidonDbContext db, string action, Func<TrustedActor?, bool> reads, params string[] extra)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!OperationVesselList.KnownKeys(h.Request.Query, extra) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return (null, null, await RiskCommands.Fail(h, action, 400, "invalid_query"));
        var a = RiskCommands.Actor(h); if (!reads(a) || db.TenantId != a!.TenantId) return (null, null, await RiskCommands.Fail(h, action, 403, "permission_denied"));
        var reach = await OperationVesselList.Reach(db, a, filter, h.RequestAborted);
        return reach == null ? (null, null, await RiskCommands.Fail(h, action, 404, "resource_not_found")) : (a, reach, null);
    }
    internal static async Task<IResult> Ok(HttpContext h, string action, object value, Guid? id = null)
    { await RiskCommands.Audit(h, action, "Success", id); return Results.Json(value, RiskCommands.Json); }
    internal static int Status(string code) => code switch
    {
        "invalid_request" or "invalid_reason" or "invalid_quantity" or "invalid_movement" => 400,
        "separation_of_duties" or "permission_denied" or "approval_limits_not_configured" or "approval_limit_not_granted" or "approval_limit_exceeded" => 403,
        "required_fields_missing" or "reason_required" or "award_reason_required" or "discrepancy_reason_required" or "negative_stock" or "location_required" or "quotation_expired" or "quantity_above_requisition" => 422,
        "invalid_state" or "requisition_in_use" or "rfq_has_orders" or "order_has_receipts" or "status_unchanged" or "version_conflict" => 409,
        _ => 422
    };
    internal static RiskOutcome Refuse(string code, string[]? missing = null) => RiskOutcome.Fail(Status(code), code, missing);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplierSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] SupplierContent Content)
{ public override string ToString() => nameof(SupplierSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplyStatusCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Status, string? Reason)
{ public override string ToString() => nameof(SupplyStatusCommand); }
// ListId: the approved version of the company supplier list that the person saw.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SupplierImportCommand([property: JsonRequired] Guid ListId);
public sealed record SupplierDto(Guid Id, SupplierContent Content, string Status, string? StatusReason, DateTimeOffset? StatusChangedAt, bool FromList, long Revision, uint Version);
// The approved company list that fuel bunkers and critical spares choose from, next to this master. Refused: codes that do not fit; they stay in the list.
public sealed record SupplierListStateDto(Guid ListId, long Revision, int Pending, int Known, string[] Refused);
public sealed record SuppliersDto(string SchemaVersion, SupplierDto[] Items, bool More, SupplierListStateDto? List, string[] Currencies, bool CanWrite);

public static class SupplierEndpoints
{
    private const string Read = "SupplierRead", Command = "SupplierCommand";
    public static void MapSuppliers(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchasing/suppliers").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("SupplierList").Produces<SuppliersDto>();
        g.MapPut("/{id:guid}", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SupplierSaveCommand>(h, db, "SupplierSave", Command, false, id, null, (a, _) => Writes(h, a), _ => id, Save,
            (d, _, _, key, ct) => One(d, key, ct))).WithName("SupplierSave").Accepts<SupplierSaveCommand>("application/json").Produces<SupplierDto>();
        g.MapPost("/{id:guid}/status", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SupplyStatusCommand>(h, db, "SupplierStatus", Command, false, id, null, (a, _) => Writes(h, a), _ => id, Status,
            (d, _, _, key, ct) => One(d, key, ct))).WithName("SupplierStatus").Accepts<SupplyStatusCommand>("application/json").Produces<SupplierDto>();
        g.MapPost("/import", (HttpContext h, PoseidonDbContext db) => RiskCommands.Run<SupplierImportCommand>(h, db, "SupplierImport", Command, false, null, null, (a, _) => Writes(h, a), c => c.ListId, Import,
            async (d, _, _, _, ct) => await ListState(d, ct))).WithName("SupplierImport").Accepts<SupplierImportCommand>("application/json").Produces<SupplierListStateDto>();
    }
    private static bool Writes(HttpContext h, TrustedActor a) => SupplyAccess.Has(a, SupplierPolicy.WritePermission) && SupplyAccess.Human(h, a);

    internal static SupplierDto Dto(Supplier s) => new(s.Id, new(s.Code, s.Name, s.Currency, SupplyAccess.Of<string[]>(s.CategoriesJson), SupplyAccess.Of<SupplierContact[]>(s.ContactsJson), s.Notes),
        s.Status, s.StatusReason, s.StatusChangedAt, s.ListId != null, s.Revision, s.Version);
    private static async Task<object?> One(PoseidonDbContext db, Guid id, CancellationToken ct) => await db.Suppliers.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, ct) is { } row ? Dto(row) : null;
    private static async Task<SupplierListStateDto?> ListState(PoseidonDbContext db, CancellationToken ct)
    {
        if (await CompanyRuleEndpoints.Current(db, CompanyRulePolicy.Suppliers, ct) is not { } rule) return null;
        var (add, known, refused) = SupplierPolicy.FromList(CompanyRuleEndpoints.Content(rule).Items, (await db.Suppliers.AsNoTracking().Select(s => s.Code).ToArrayAsync(ct)).ToHashSet(StringComparer.Ordinal));
        return new(rule.Id, rule.Revision, add.Length, known.Length, refused);
    }
    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!SupplyAccess.ReadsSuppliers(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var rows = SupplyAccess.Tidy(await db.Suppliers.AsNoTracking().OrderBy(s => s.Code).Take(SupplyAccess.Max + 1).ToArrayAsync(ct), out var more);
        return await SupplyAccess.Ok(h, Read, new SuppliersDto("suppliers.v1", [.. rows.Select(Dto)], more, await ListState(db, ct), IsoCurrency.Codes, Writes(h, a)));
    }
    private static async Task<RiskOutcome> Save(RiskContext<SupplierSaveCommand> c)
    {
        if (SupplierPolicy.Validate(c.Command.Content) is { Count: > 0 } errors) return RiskOutcome.Invalid(errors);
        var v = c.Command.Content; var id = c.RouteId!.Value; var row = await c.Db.Suppliers.SingleOrDefaultAsync(s => s.Id == id, c.Ct);
        if ((row?.Version ?? 0) != c.Command.ExpectedVersion) return row == null ? RiskOutcome.Fail(404, "resource_not_found") : RiskOutcome.Fail(409, "version_conflict");
        if (await c.Db.Suppliers.AnyAsync(s => s.Code == v.Code && s.Id != id, c.Ct)) return RiskOutcome.Invalid(new() { ["code"] = ["duplicate_code"] }, 409, "duplicate_code");
        if (row == null) c.Db.Suppliers.Add(row = new() { TenantId = c.Actor.TenantId, Id = id }); else row.Revision++;
        (row.Code, row.Name, row.Currency, row.Notes, row.CategoriesJson, row.ContactsJson) = (v.Code, v.Name, v.Currency, v.Notes, SupplyAccess.Json(v.Categories), SupplyAccess.Json(v.Contacts));
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(id, row.Revision);
    }
    private static async Task<RiskOutcome> Status(RiskContext<SupplyStatusCommand> c)
    {
        var row = await c.Db.Suppliers.SingleOrDefaultAsync(s => s.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (SupplierPolicy.StatusRefusal(row.Status, c.Command.Status, c.Command.Reason) is { } code) return SupplyAccess.Refuse(code);
        (row.Status, row.StatusReason, row.StatusChangedAt) = (c.Command.Status, c.Command.Reason, c.Now); row.Revision++;
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    // Adds what the approved list has and the master does not. Nothing in the master is changed and the list stays as it is.
    private static async Task<RiskOutcome> Import(RiskContext<SupplierImportCommand> c)
    {
        var rule = await CompanyRuleEndpoints.Current(c.Db, CompanyRulePolicy.Suppliers, c.Ct); if (rule == null) return RiskOutcome.Fail(422, "rule_not_approved");
        if (rule.Id != c.Command.ListId) return RiskOutcome.Fail(409, "version_conflict");
        var (add, _, _) = SupplierPolicy.FromList(CompanyRuleEndpoints.Content(rule).Items, (await c.Db.Suppliers.Select(s => s.Code).ToArrayAsync(c.Ct)).ToHashSet(StringComparer.Ordinal));
        foreach (var s in add) c.Db.Suppliers.Add(new() { TenantId = c.Actor.TenantId, Id = Guid.NewGuid(), Code = s.Code, Name = s.Name, ListId = rule.Id });
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(rule.Id, rule.Revision);
    }
}
