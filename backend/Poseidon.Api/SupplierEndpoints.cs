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
    internal static bool Has(TrustedActor? a, string permission) => a?.CanRead == true && a.Permissions.Contains(permission);
    internal static bool Human(HttpContext h, TrustedActor a) => a.HasWriteAttribution && CertificateRenewalEndpoints.Human(h, a);
    internal static bool ReadsPurchases(TrustedActor? a) => Has(a, PurchasePolicy.ReadPermission);
    internal static bool SeesPrices(TrustedActor? a) => ReadsPurchases(a) && Has(a, PurchasePolicy.PricePermission);
    internal static bool ReadsStock(TrustedActor? a) => Has(a, StockPolicy.ReadPermission);
    internal static bool ReadsSuppliers(TrustedActor? a) => ReadsPurchases(a) || Has(a, SupplierPolicy.WritePermission);
    internal static bool Shore(TrustedActor a) => a.TenantWideRead || a.TenantWideManage;
    // A null vessel is ashore.
    internal static bool On(HttpContext h, TrustedActor a, Guid? vessel, string permission) =>
        Has(a, permission) && Human(h, a) && (vessel is { } v ? a.CanEditVessel(v) : a.CanManage);

    internal static string Json<T>(T value) => JsonSerializer.Serialize(value, RiskCommands.Json);
    internal static T Of<T>(string json) => JsonSerializer.Deserialize<T>(json, RiskCommands.Json) ?? throw new InvalidDataException("purchasing_content_unavailable");

    // Optional ?vesselId=; without it every vessel of the reader. Extra ids are further optional filters.
    internal static async Task<(TrustedActor? Actor, OperationVesselReach? Reach, IResult? Error)> Begin(HttpContext h, PoseidonDbContext db, string action, Func<TrustedActor?, bool> reads, params string[] extra)
    {
        h.Response.Headers.CacheControl = "no-store";
        if (!OperationVesselList.KnownKeys(h.Request.Query, extra) || !OperationVesselList.OptionalVessel(h.Request.Query, out var filter)) return (null, null, await RiskCommands.Fail(h, action, 400, "invalid_query"));
        var a = RiskCommands.Actor(h); if (!reads(a) || db.TenantId != a!.TenantId) return (null, null, await RiskCommands.Fail(h, action, 403, "permission_denied"));
        var reach = await OperationVesselList.Reach(db, a, filter, h.RequestAborted);
        return reach == null ? (null, null, await RiskCommands.Fail(h, action, 404, "resource_not_found")) : (a, reach, null);
    }
    // A list the server searches, filters, sorts and pages. Anything that does not fit the query is refused, never ignored.
    internal static async Task<(TrustedActor? Actor, OperationVesselReach? Reach, SupplyPage? Page, IResult? Error)> BeginPage(HttpContext h, PoseidonDbContext db, string action, Func<TrustedActor?, bool> reads, params string[] extra)
    {
        var (a, reach, error) = await Begin(h, db, action, reads, [.. SupplyPage.Keys, .. extra]); if (error != null) return (null, null, null, error);
        return SupplyPage.Read(h.Request.Query) is { } page ? (a, reach, page, null) : (null, null, null, await RiskCommands.Fail(h, action, 400, "invalid_query"));
    }
    internal static async Task<IResult> Ok(HttpContext h, string action, object value, Guid? id = null)
    { await RiskCommands.Audit(h, action, "Success", id); return Results.Json(value, RiskCommands.Json); }
    internal static int Status(string code) => code switch
    {
        "invalid_request" or "invalid_reason" or "invalid_quantity" or "invalid_movement" => 400,
        "separation_of_duties" or "permission_denied" or "approval_limits_not_configured" or "approval_limit_not_granted" or "approval_limit_exceeded" or "approval_total_not_comparable" => 403,
        "required_fields_missing" or "reason_required" or "award_reason_required" or "discrepancy_reason_required" or "negative_stock" or "location_required" or "quotation_expired" or "quantity_above_requisition" => 422,
        "invalid_state" or "requisition_in_use" or "rfq_has_orders" or "excess_to_take_over" or "order_has_receipts" or "status_unchanged" or "version_conflict" or "approval_no_longer_valid" or "order_not_issued" => 409,
        // NP-13
        "budget_version_open" or "payment_already_reversed" or "invoice_has_payments" or "settings_draft_exists" or "rfq_closed" or "order_not_invoiceable" => 409,
        // NP-14: a newer basis, an existing month, a claim already paid back and an open scale version are conflicts; the rest of payroll refusals are 422.
        "statement_stale" or "statement_exists" or "expense_already_settled" or "scale_version_open" => 409,
        // NP-13 QA: the second person is a person (same codes and statuses as the readiness and emissions packages).
        "person_link_required_to_decide" or "writer_person_link_required" => 409,
        _ => 422
    };
    internal static RiskOutcome Refuse(string code, string[]? missing = null) => RiskOutcome.Fail(Status(code), code, missing);
}

// One page of a list: q searches and is folded (İ, ı and i are one letter), so a query folds its text the same way; sort names a column of that list, page starts at 1. The total is counted on the server.
internal sealed record SupplyPage(string Q, int Page, int Size, string? Sort, bool Desc, string? State)
{
    internal static readonly string[] Keys = ["q", "page", "pageSize", "sort", "dir", "state"];
    internal static SupplyPage? Read(IQueryCollection query)
    {
        string? Of(string key) => query.TryGetValue(key, out var v) ? v[0] : null;
        int page = 1, size = 25; var q = VesselRegistryPolicy.SearchFold((Of("q") ?? "").Trim());
        if (Of("page") is { } p && (!int.TryParse(p, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out page) || page is < 1 or > 1_000_000)) return null;
        if (Of("pageSize") is { } s && (!int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out size) || size is < 1 or > 100)) return null;
        if (q.Length > 200 || q.Any(char.IsControl) || Of("sort") is { Length: > 20 } || Of("state") is { Length: > 20 } || Of("dir") is not (null or "asc" or "desc")) return null;
        return new(q, page, size, Of("sort"), Of("dir") == "desc", Of("state"));
    }
    // "PR-00012", "pr 12" and "12" are the same number.
    internal long? Number(string prefix)
    {
        var text = Q.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? Q[prefix.Length..].TrimStart('-', ' ') : Q;
        return long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
    }
    internal IOrderedQueryable<T> Order<T>(IQueryable<T> rows, Dictionary<string, System.Linq.Expressions.Expression<Func<T, object?>>> keys, string first, bool desc = false) =>
        Sort != null && keys.TryGetValue(Sort, out var key) ? Desc ? rows.OrderByDescending(key) : rows.OrderBy(key) : desc ? rows.OrderByDescending(keys[first]) : rows.OrderBy(keys[first]);
    internal IQueryable<T> Slice<T>(IQueryable<T> rows) => rows.Skip((Page - 1) * Size).Take(Size);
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
public sealed record SuppliersDto(string SchemaVersion, SupplierDto[] Items, int Total, int Page, int PageSize, SupplierListStateDto? List, string[] Currencies, bool CanWrite);

public static class SupplierEndpoints
{
    private const string Read = "SupplierRead", Command = "SupplierCommand";
    public static void MapSuppliers(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchasing/suppliers").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("SupplierList").Produces<SuppliersDto>();
        g.MapGet("/{id:guid}", Detail).WithName("SupplierRead").Produces<SupplierDto>();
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
        if (!RiskCommands.Query(h, false, out _, SupplyPage.Keys) || SupplyPage.Read(h.Request.Query) is not { } page) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!SupplyAccess.ReadsSuppliers(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        var found = db.Suppliers.AsNoTracking().Where(s => (page.State == null || s.Status == page.State) && (page.Q == "" || s.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)));
        var rows = await page.Slice(page.Order(found, new() { ["code"] = s => s.Code, ["name"] = s => s.Name, ["currency"] = s => s.Currency }, "code").ThenBy(s => s.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new SuppliersDto("suppliers.v1", [.. rows.Select(Dto)], await found.CountAsync(ct), page.Page, page.Size, await ListState(db, ct), IsoCurrency.Codes, Writes(h, a)));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; if (!RiskCommands.Query(h, false, out _)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!SupplyAccess.ReadsSuppliers(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        return await One(db, id, h.RequestAborted) is { } row ? await SupplyAccess.Ok(h, Read, row, id) : await RiskCommands.Fail(h, Read, 404, "resource_not_found", id);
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
