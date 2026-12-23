using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// NP-13 supplier portal. A person of the company issues a link for one supplier; the link is valid for the approved number of days or until it is
// revoked, and only the hash of its secret is kept. Through it the supplier sees its own open requests for quotation and issued orders and sends a
// quotation or an invoice draft. What it sends changes nothing until a person of the company accepts it; every portal request is audited.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalLinkIssueCommand([property: JsonRequired] Guid Id, [property: JsonRequired] Guid SupplierId, [property: JsonRequired] int Days, [property: JsonRequired] bool AllowQuotes, [property: JsonRequired] bool AllowInvoices, string? Note)
{ public override string ToString() => nameof(PortalLinkIssueCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalLinkRevokeCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Reason)
{ public override string ToString() => nameof(PortalLinkRevokeCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalSubmissionDecisionCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Decision, string? Reason)
{ public override string ToString() => nameof(PortalSubmissionDecisionCommand); }
// Token is returned once, in the answer to the issue; a replay of the same request returns the link without it.
public sealed record PortalLinkDto(Guid Id, Guid SupplierId, string SupplierCode, string SupplierName, DateTimeOffset ExpiresAt, bool AllowQuotes, bool AllowInvoices, string? Note, string State, Guid CreatedBy, DateTimeOffset CreatedAt,
    Guid? RevokedBy, DateTimeOffset? RevokedAt, string? RevokeReason, long Revision, uint Version, bool CanRevoke, string? Token);
public sealed record PortalLinksDto(string SchemaVersion, PortalLinkDto[] Items, int Total, int Page, int PageSize, int? LinkDays, bool CanIssue);
public sealed record PortalSubmissionDto(Guid Id, Guid LinkId, Guid SupplierId, string SupplierName, Guid VesselId, string VesselCode, string Kind, Guid? RfqId, string? RfqNumber, Guid? OrderId, string? OrderNumber, JsonElement Content,
    string State, DateTimeOffset SubmittedAt, Guid? DecidedBy, DateTimeOffset? DecidedAt, string? DecisionReason, Guid? ResultId, long Revision, uint Version, string? AcceptRefusal, string? DeclineRefusal, bool PricesHidden);
public sealed record PortalSubmissionsDto(string SchemaVersion, PortalSubmissionDto[] Items, int Total, int Page, int PageSize, OperationVesselDto[] Vessels, string[] Coverage);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalQuoteContent([property: JsonRequired] Guid RfqId, [property: JsonRequired] string Reference, [property: JsonRequired] string Currency, [property: JsonRequired] DateOnly ValidUntil, string? Remarks, [property: JsonRequired] QuotationLineInput[] Lines)
{ public override string ToString() => nameof(PortalQuoteContent); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalInvoiceContent([property: JsonRequired] Guid OrderId, [property: JsonRequired] string ExternalNumber, [property: JsonRequired] DateOnly IssuedOn, DateOnly? DueOn, [property: JsonRequired] string Currency, string? Notes, [property: JsonRequired] InvoiceLineInput[] Lines)
{ public override string ToString() => nameof(PortalInvoiceContent); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalViewCommand([property: JsonRequired] string Token)
{ public override string ToString() => nameof(PortalViewCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalQuoteCommand([property: JsonRequired] string Token, [property: JsonRequired] Guid SubmissionId, [property: JsonRequired] PortalQuoteContent Content)
{ public override string ToString() => nameof(PortalQuoteCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortalInvoiceCommand([property: JsonRequired] string Token, [property: JsonRequired] Guid SubmissionId, [property: JsonRequired] PortalInvoiceContent Content)
{ public override string ToString() => nameof(PortalInvoiceCommand); }
public sealed record PortalRfqLineDto(int LineNo, string Description, string Quantity, string Unit, DateOnly? NeededBy);
public sealed record PortalRfqDto(Guid Id, string Number, DateOnly? DueOn, PortalRfqLineDto[] Lines);
public sealed record PortalOrderLineDto(int LineNo, string Description, string Quantity, string Unit, string UnitPrice, string Accepted);
public sealed record PortalOrderDto(Guid Id, string Number, int OrderRevision, string State, string Currency, string Total, string? DeliveryPlace, DateOnly? DeliveryOn, PortalOrderLineDto[] Lines);
public sealed record PortalOwnSubmissionDto(Guid Id, string Kind, string? Reference, string State, DateTimeOffset SubmittedAt, string? DecisionReason);
public sealed record PortalViewDto(string SchemaVersion, string SupplierName, DateTimeOffset ExpiresAt, bool AllowQuotes, bool AllowInvoices, PortalRfqDto[] Rfqs, PortalOrderDto[] Orders, PortalOwnSubmissionDto[] Submissions);
public sealed record PortalReceiptDto(Guid SubmissionId, string Kind, string State, DateTimeOffset SubmittedAt);

// Technical abuse guard per client network for the anonymous portal requests (RATE-LIMIT-01 shared limiter); not an approved quota.
public sealed class SupplierPortalLimiter(SharedRateLimiter limiter)
{
    public const int NetworkAttemptsPerWindow = 60;
    public static readonly RateLimitPolicy NetworkPolicy = new("supplier-portal.network", NetworkAttemptsPerWindow, TimeSpan.FromMinutes(15));
    public Task<RateLimitDecision> AcquireAsync(string network, CancellationToken cancellationToken) => limiter.AcquireAsync(NetworkPolicy, ["network", network], cancellationToken);
}

public static class SupplierPortalEndpoints
{
    private const string Read = "SupplierPortalLinkRead", Command = "SupplierPortalLinkCommand", PortalAction = "SupplierPortal";
    private static readonly string[] OpenOrders = [PurchasePolicy.Issued, PurchasePolicy.PartlyReceived, PurchasePolicy.Received];
    private const int PortalBody = 65536;

    public static void MapSupplierPortal(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/finance/portal-links").RequireAuthorization("DirectoryRead");
        g.MapGet("", Links).WithName("SupplierPortalLinkList").Produces<PortalLinksDto>();
        g.MapPost("", (HttpContext h, PoseidonDbContext db) =>
        {
            string? issued = null;
            return RiskCommands.Run<PortalLinkIssueCommand>(h, db, "SupplierPortalLinkIssue", Command, false, null, null, (a, _) => Manages(h, a), c => c.Id, async c => { var (outcome, token) = await Issue(c); issued = token; return outcome; },
                async (d, a, _, key, ct) => await d.SupplierPortalLinks.AsNoTracking().SingleOrDefaultAsync(l => l.Id == key, ct) is { } row ? (await Describe(h, d, a, [row], ct))[0] with { Token = issued } : null);
        }).WithName("SupplierPortalLinkIssue").Accepts<PortalLinkIssueCommand>("application/json").Produces<PortalLinkDto>();
        g.MapPost("/{id:guid}/revoke", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PortalLinkRevokeCommand>(h, db, "SupplierPortalLinkRevoke", Command, false, id, null, (a, _) => Manages(h, a), _ => id, Revoke,
            async (d, a, _, key, ct) => await d.SupplierPortalLinks.AsNoTracking().SingleOrDefaultAsync(l => l.Id == key, ct) is { } row ? (await Describe(h, d, a, [row], ct))[0] : null))
            .WithName("SupplierPortalLinkRevoke").Accepts<PortalLinkRevokeCommand>("application/json").Produces<PortalLinkDto>();
        var s = app.MapGroup("/api/v1/finance/portal-submissions").RequireAuthorization("DirectoryRead");
        s.MapGet("", Submissions).WithName("SupplierPortalSubmissionList").Produces<PortalSubmissionsDto>();
        s.MapPost("/{id:guid}/decision", (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<PortalSubmissionDecisionCommand>(h, db, "SupplierPortalSubmissionDecide", Command, true, id, null, (a, v) => Decides(h, a, v), _ => id, c => Decide(h, c),
            async (d, a, v, key, ct) => await d.SupplierPortalSubmissions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == key && x.VesselId == v, ct) is { } row ? (await Described(h, d, a, [row], ct))[0] : null))
            .WithName("SupplierPortalSubmissionDecide").Accepts<PortalSubmissionDecisionCommand>("application/json").Produces<PortalSubmissionDto>();

        // Anonymous: the token is in the body, never in the address, so it stays out of logs and Referer headers.
        app.MapPost("/api/v1/supplier-portal/view", (HttpContext h, CancellationToken _) => Guarded(h, () => View(h))).WithName("SupplierPortalView").WithMetadata(new AnonymousIdentityOperation())
            .Accepts<PortalViewCommand>("application/json").Produces<PortalViewDto>().Produces(409).Produces(429);
        app.MapPost("/api/v1/supplier-portal/quotes", (HttpContext h, CancellationToken _) => Guarded(h, () => Submit<PortalQuoteCommand>(h, FinancePolicy.Quote))).WithName("SupplierPortalQuote").WithMetadata(new AnonymousIdentityOperation())
            .Accepts<PortalQuoteCommand>("application/json").Produces<PortalReceiptDto>().Produces(409).Produces(429);
        app.MapPost("/api/v1/supplier-portal/invoices", (HttpContext h, CancellationToken _) => Guarded(h, () => Submit<PortalInvoiceCommand>(h, FinancePolicy.InvoiceDraft))).WithName("SupplierPortalInvoice").WithMetadata(new AnonymousIdentityOperation())
            .Accepts<PortalInvoiceCommand>("application/json").Produces<PortalReceiptDto>().Produces(409).Produces(429);
    }
    private static bool Manages(HttpContext h, TrustedActor a) => SupplyAccess.Has(a, FinancePolicy.PortalPermission) && SupplyAccess.ReadsSuppliers(a) && SupplyAccess.Human(h, a) && a.CanManage;
    private static bool Decides(HttpContext h, TrustedActor a, Guid? vessel) => vessel != null && SupplyAccess.On(h, a, vessel, FinancePolicy.PortalPermission);
    private static bool ReadsLinks(TrustedActor? a) => SupplyAccess.Has(a, FinancePolicy.PortalPermission);

    // ---- Links ----------------------------------------------------------------------------------------------------
    private static async Task<PortalLinkDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, SupplierPortalLink[] rows, CancellationToken ct)
    {
        var ids = rows.Select(r => r.SupplierId).Distinct().ToArray(); var suppliers = await db.Suppliers.AsNoTracking().Where(s => ids.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct); var now = RiskCommands.Now(h);
        return [.. rows.Select(l => new PortalLinkDto(l.Id, l.SupplierId, suppliers[l.SupplierId].Code, suppliers[l.SupplierId].Name, l.ExpiresAt, l.AllowQuotes, l.AllowInvoices, l.Note,
            l.RevokedAt != null ? "REVOKED" : now >= l.ExpiresAt ? "EXPIRED" : "ACTIVE", l.CreatedBy, l.CreatedAt, l.RevokedBy, l.RevokedAt, l.RevokeReason, l.Revision, l.Version, l.RevokedAt == null && now < l.ExpiresAt && Manages(h, a), null))];
    }
    private static async Task<IResult> Links(HttpContext h, PoseidonDbContext db)
    {
        h.Response.Headers.CacheControl = "no-store"; var ct = h.RequestAborted;
        if (!RiskCommands.Query(h, false, out _, [.. SupplyPage.Keys, "supplierId"]) || SupplyPage.Read(h.Request.Query) is not { } page) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var a = RiskCommands.Actor(h); if (!ReadsLinks(a) || db.TenantId != a!.TenantId) return await RiskCommands.Fail(h, Read, 403, "permission_denied");
        Guid? supplier = h.Request.Query.ContainsKey("supplierId") ? Guid.TryParseExact(h.Request.Query["supplierId"], "D", out var sid) ? sid : Guid.Empty : null; var now = RiskCommands.Now(h);
        var found = db.SupplierPortalLinks.AsNoTracking().Where(l => (supplier == null || l.SupplierId == supplier) && (page.State == null || page.State == "ACTIVE" && l.RevokedAt == null && l.ExpiresAt > now || page.State == "REVOKED" && l.RevokedAt != null || page.State == "EXPIRED" && l.RevokedAt == null && l.ExpiresAt <= now) &&
            (page.Q == "" || db.Suppliers.Any(s => s.Id == l.SupplierId && (s.Code.ToUpper().Contains(page.Q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page.Slice(page.Order(found, new() { ["createdAt"] = l => l.CreatedAt, ["expiresAt"] = l => l.ExpiresAt }, "createdAt", true).ThenBy(l => l.Id)).ToArrayAsync(ct);
        var days = Finance.Content(await Finance.Settings(db, ct))?.PortalLinkDays;
        return await SupplyAccess.Ok(h, Read, new PortalLinksDto("supplier-portal-links.v1", await Describe(h, db, a, rows, ct), await found.CountAsync(ct), page.Page, page.Size, days, Manages(h, a)));
    }
    private static async Task<(RiskOutcome Outcome, string? Token)> Issue(RiskContext<PortalLinkIssueCommand> c)
    {
        var cmd = c.Command; var days = Finance.Content(await Finance.Settings(c.Db, c.Ct))?.PortalLinkDays;
        if (days == null) return (SupplyAccess.Refuse("portal_lifetime_not_configured"), null);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (cmd.Days < 1 || cmd.Days > days) errors["days"] = ["out_of_range"];
        if (!cmd.AllowQuotes && !cmd.AllowInvoices) errors["allowQuotes"] = ["required"];
        if (cmd.Note != null && (cmd.Note.Length > 500 || !RiskPolicy.TextLong(cmd.Note))) errors["note"] = ["invalid"];
        if (errors.Count > 0) return (RiskOutcome.Invalid(errors), null);
        var supplier = await c.Db.Suppliers.AsNoTracking().SingleOrDefaultAsync(s => s.Id == cmd.SupplierId, c.Ct);
        if (supplier == null) return (RiskOutcome.Invalid(new() { ["supplierId"] = ["linked_resource_unavailable"] }, 422, "linked_resource_unavailable"), null);
        if (supplier.Status != SupplierPolicy.Active) return (SupplyAccess.Refuse("supplier_inactive"), null);
        if (await c.Db.SupplierPortalLinks.AnyAsync(l => l.Id == cmd.Id, c.Ct)) return (RiskOutcome.Fail(409, "version_conflict"), null);
        var (token, hash) = FinancePolicy.NewToken(c.Actor.TenantId);
        c.Db.SupplierPortalLinks.Add(new() { TenantId = c.Actor.TenantId, Id = cmd.Id, SupplierId = cmd.SupplierId, TokenHash = hash, ExpiresAt = c.Now.AddDays(cmd.Days), AllowQuotes = cmd.AllowQuotes, AllowInvoices = cmd.AllowInvoices, Note = cmd.Note, CreatedBy = c.Actor.Id, CreatedAt = c.Now });
        await c.Db.SaveChangesAsync(c.Ct); return (RiskOutcome.Ok(cmd.Id, 1), token);
    }
    private static async Task<RiskOutcome> Revoke(RiskContext<PortalLinkRevokeCommand> c)
    {
        var row = await c.Db.SupplierPortalLinks.SingleOrDefaultAsync(l => l.Id == c.RouteId, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != c.Command.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (!RiskPolicy.Reason(c.Command.Reason)) return RiskOutcome.Fail(400, "invalid_reason");
        if (row.RevokedAt != null) return SupplyAccess.Refuse("invalid_state");
        (row.RevokedBy, row.RevokedAt, row.RevokeReason) = (c.Actor.Id, c.Now, c.Command.Reason); row.Revision++;
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }

    // ---- Submissions -----------------------------------------------------------------------------------------------
    private static async Task<PortalSubmissionDto[]> Described(HttpContext h, PoseidonDbContext db, TrustedActor a, SupplierPortalSubmission[] rows, CancellationToken ct)
    {
        var prices = SupplyAccess.SeesPrices(a);
        var suppliers = rows.Select(r => r.SupplierId).Distinct().ToArray(); var names = await db.Suppliers.AsNoTracking().Where(s => suppliers.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var vesselIds = rows.Select(r => r.VesselId).Distinct().ToArray(); var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Code, ct);
        var rfqIds = rows.Select(r => r.RfqId).OfType<Guid>().ToArray(); var rfqs = await db.PurchaseRfqs.AsNoTracking().Where(r => rfqIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Number, ct);
        var orderIds = rows.Select(r => r.OrderId).OfType<Guid>().ToArray(); var orders = await db.PurchaseOrders.AsNoTracking().Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number, ct);
        string? Refusal(SupplierPortalSubmission x, string decision)
        {
            var code = FinancePolicy.DecisionRefusal(x.State, decision, decision == "DECLINE" ? PurchaseRequisitionEndpoints.Why : null);
            if (code == "invalid_state") return code;
            if (!Decides(h, a, x.VesselId) || decision == "ACCEPT" && (x.Kind == FinancePolicy.Quote ? !Purchasing.Buys(h, a, x.VesselId) : !InvoiceEndpoints.Writes(h, a, x.VesselId))) return "permission_denied";
            return code;
        }
        return [.. rows.Select(x => new PortalSubmissionDto(x.Id, x.LinkId, x.SupplierId, names[x.SupplierId], x.VesselId, vessels[x.VesselId], x.Kind, x.RfqId, x.RfqId is { } r && rfqs.TryGetValue(r, out var rn) ? Purchasing.Number("RFQ", rn) : null,
            x.OrderId, x.OrderId is { } o && orders.TryGetValue(o, out var on) ? Purchasing.Number("PO", on) : null, Shown(x), x.State, x.SubmittedAt, x.DecidedBy, x.DecidedAt, x.DecisionReason, x.ResultId,
            x.Revision, x.Version, Refusal(x, "ACCEPT"), Refusal(x, "DECLINE"), x.Kind == FinancePolicy.Quote && !prices))];
        // QA NP-13: quoted prices are purchase prices; without purchase.price.read they are withheld like in NP-12 (the field is removed, never zero).
        JsonElement Shown(SupplierPortalSubmission x)
        {
            if (x.Kind != FinancePolicy.Quote || prices) return JsonDocument.Parse(x.ContentJson).RootElement.Clone();
            var node = System.Text.Json.Nodes.JsonNode.Parse(x.ContentJson)!;
            if (node["lines"] is System.Text.Json.Nodes.JsonArray lines) foreach (var line in lines.OfType<System.Text.Json.Nodes.JsonObject>()) line.Remove("unitPrice");
            return JsonDocument.Parse(node.ToJsonString()).RootElement.Clone();
        }
    }
    private static async Task<IResult> Submissions(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Read, ReadsLinks, "kind"); if (error != null) return error; var ct = h.RequestAborted; var ids = reach!.Ids; var kind = (string?)h.Request.Query["kind"];
        if (kind != null && !FinancePolicy.SubmissionKinds.Contains(kind)) return await RiskCommands.Fail(h, Read, 400, "invalid_query");
        var found = db.SupplierPortalSubmissions.AsNoTracking().Where(x => ids.Contains(x.VesselId) && (page!.State == null || x.State == page.State) && (kind == null || x.Kind == kind) &&
            (page.Q == "" || db.Suppliers.Any(s => s.Id == x.SupplierId && (s.Code.ToUpper().Contains(page.Q) || s.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page!.Slice(page.Order(found, new() { ["submittedAt"] = x => x.SubmittedAt, ["state"] = x => x.State }, "submittedAt", true).ThenBy(x => x.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Read, new PortalSubmissionsDto("supplier-portal-submissions.v1", await Described(h, db, a!, rows, ct), await found.CountAsync(ct), page.Page, page.Size,
            OperationVesselList.Describe(reach.Scoped, v => Decides(h, a!, v)), reach.Coverage));
    }
    // Accepting turns the submission into the company's own record, written by the person who accepts it: a quotation of the request, or an invoice draft
    // that this person then checks and records. That person is a recorder and does not approve the invoice for payment.
    private static async Task<RiskOutcome> Decide(HttpContext h, RiskContext<PortalSubmissionDecisionCommand> c)
    {
        var cmd = c.Command; var row = await c.Db.SupplierPortalSubmissions.SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel, c.Ct); if (row == null) return RiskOutcome.Fail(404, "resource_not_found");
        if (row.Version != cmd.ExpectedVersion) return RiskOutcome.Fail(409, "version_conflict");
        if (FinancePolicy.DecisionRefusal(row.State, cmd.Decision, cmd.Reason) is { } code) return code == "invalid_request" ? RiskOutcome.Fail(400, code) : SupplyAccess.Refuse(code);
        if (cmd.Decision == "ACCEPT")
        {
            var outcome = row.Kind == FinancePolicy.Quote ? await AcceptQuote(h, c, row) : await AcceptInvoice(h, c, row);
            if (outcome.Failure != null) return outcome.Failure;
            row.ResultId = outcome.Result;
        }
        (row.State, row.DecidedBy, row.DecidedAt, row.DecisionReason) = (cmd.Decision == "ACCEPT" ? FinancePolicy.Accepted : FinancePolicy.Declined, c.Actor.Id, c.Now, cmd.Reason); row.Revision++;
        await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(row.Id, row.Revision);
    }
    private static async Task<(Guid? Result, RiskOutcome? Failure)> AcceptQuote(HttpContext h, RiskContext<PortalSubmissionDecisionCommand> c, SupplierPortalSubmission row)
    {
        if (!Purchasing.Buys(h, c.Actor, row.VesselId)) return (null, RiskOutcome.Fail(403, "permission_denied"));
        var q = SupplyAccess.Of<PortalQuoteContent>(row.ContentJson);
        var rfq = await c.Db.PurchaseRfqs.SingleOrDefaultAsync(r => r.Id == row.RfqId && r.VesselId == row.VesselId, c.Ct);
        if (rfq == null || !await c.Db.PurchaseRfqSuppliers.AnyAsync(s => s.RfqId == rfq.Id && s.SupplierId == row.SupplierId, c.Ct)) return (null, RiskOutcome.Fail(422, "linked_resource_unavailable"));
        if (rfq.State != PurchasePolicy.Sent) return (null, SupplyAccess.Refuse("rfq_closed"));
        var known = await c.Db.PurchaseRfqLines.Where(l => l.RfqId == rfq.Id).Select(l => l.LineNo).ToArrayAsync(c.Ct); if (q.Lines.Any(l => !known.Contains(l.LineNo))) return (null, RiskOutcome.Fail(422, "linked_resource_unavailable"));
        var quotation = new SupplierQuotation { TenantId = rfq.TenantId, Id = Guid.NewGuid(), VesselId = rfq.VesselId, RfqId = rfq.Id, SupplierId = row.SupplierId, Reference = q.Reference, Currency = q.Currency, ValidUntil = q.ValidUntil, Remarks = q.Remarks,
            ActorId = c.Actor.Id, RecordedAt = c.Now, Sequence = (await c.Db.SupplierQuotations.Where(x => x.RfqId == rfq.Id && x.SupplierId == row.SupplierId).MaxAsync(x => (int?)x.Sequence, c.Ct) ?? 0) + 1 };
        c.Db.SupplierQuotations.Add(quotation);
        foreach (var l in q.Lines) c.Db.SupplierQuotationLines.Add(new() { TenantId = rfq.TenantId, QuotationId = quotation.Id, RfqId = rfq.Id, LineNo = l.LineNo, UnitPrice = SupplyAmounts.Price(l.UnitPrice, out var p) ? p : 0, LeadTimeDays = l.LeadTimeDays, Remarks = l.Remarks });
        rfq.Revision++; rfq.SavedAt = c.Now; c.Db.PurchaseEvents.Add(Purchasing.Event(rfq, "QUOTE", null, new { quotation.Id, quotation.SupplierId, quotation.Sequence, Portal = row.Id }, c.Actor.Id, c.Now));
        return (quotation.Id, null);
    }
    private static async Task<(Guid? Result, RiskOutcome? Failure)> AcceptInvoice(HttpContext h, RiskContext<PortalSubmissionDecisionCommand> c, SupplierPortalSubmission row)
    {
        if (!InvoiceEndpoints.Writes(h, c.Actor, row.VesselId)) return (null, RiskOutcome.Fail(403, "permission_denied"));
        var p = SupplyAccess.Of<PortalInvoiceContent>(row.ContentJson);
        var content = new InvoiceContent(row.SupplierId, p.OrderId, null, p.ExternalNumber, p.IssuedOn, p.DueOn, p.Currency, null, null, p.Notes, p.Lines);
        if (FinancePolicy.Validate(FinancePolicy.Purchase, content, out var priced) is { Count: > 0 } errors) return (null, RiskOutcome.Invalid(errors, 422));
        var invoice = new Invoice { TenantId = row.TenantId, Id = Guid.NewGuid(), Kind = FinancePolicy.Purchase, VesselId = row.VesselId, Origin = FinancePolicy.Portal, SubmissionId = row.Id, CreatedBy = c.Actor.Id,
            Number = (await c.Db.Invoices.Where(i => i.Kind == FinancePolicy.Purchase).MaxAsync(i => (long?)i.Number, c.Ct) ?? 0) + 1 };
        if (await InvoiceEndpoints.Links(c.Db, invoice, content, c.Ct) is { } refusal) return (null, refusal);
        var lines = p.Lines.Select((l, n) => new InvoiceLine { TenantId = row.TenantId, InvoiceId = invoice.Id, LineNo = n + 1, Description = l.Description, Quantity = priced[n].Quantity, UnitPrice = priced[n].UnitPrice, TaxAmount = priced[n].Tax, Amount = priced[n].Amount, OrderLineNo = l.OrderLineNo }).ToArray();
        (invoice.SupplierId, invoice.OrderId, invoice.ExternalNumber, invoice.IssuedOn, invoice.DueOn, invoice.Currency, invoice.Notes) = (row.SupplierId, p.OrderId, p.ExternalNumber, p.IssuedOn, p.DueOn, p.Currency, p.Notes);
        (invoice.Total, invoice.TaxTotal, invoice.SavedAt, invoice.AuthorsJson) = (lines.Sum(l => l.Amount + l.TaxAmount), lines.Sum(l => l.TaxAmount), c.Now, RiskCommands.WithAuthor("[]", c.Actor.Id));
        c.Db.Invoices.Add(invoice); c.Db.InvoiceLines.AddRange(lines);
        c.Db.FinanceEvents.Add(Finance.Event(invoice, "CREATE", null, new { Portal = row.Id }, c.Actor.Id, c.Now));
        return (invoice.Id, null);
    }

    // ---- Anonymous portal --------------------------------------------------------------------------------------------
    private sealed record PortalRequest(Guid Tenant, string Hash, byte[] Body);
    private static IResult Problem(HttpContext h, int status, string code, Dictionary<string, string[]>? errors = null) =>
        Results.Problem(statusCode: status, title: code, extensions: new Dictionary<string, object?> { ["code"] = code, ["errors"] = errors ?? [], ["correlationId"] = h.TraceIdentifier });
    private static async Task<IResult> Guarded(HttpContext h, Func<Task<IResult>> handler)
    {
        h.Response.Headers.CacheControl = "no-store";
        try { return await handler(); }
        catch (AuditUnavailableException) { return Problem(h, 503, "service_unavailable"); }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex)) { await h.RequestServices.GetRequiredService<SecurityAudit>().TryWriteAsync(h, PortalAction, "Unavailable"); return Problem(h, 503, "service_unavailable"); }
    }
    // Rate limit per client network before anything else, antiforgery, a bounded body and a well-formed token. Later refusals of an unknown,
    // expired or revoked link are one neutral answer.
    private static async Task<(PortalRequest? Value, IResult? Failure)> Begin(HttpContext h)
    {
        var audit = h.RequestServices.GetRequiredService<SecurityAudit>(); Guid? claimed = null;
        async Task<(PortalRequest?, IResult?)> Fail(int status, string code) { await audit.WriteAsync(h, PortalAction, code, unverifiedTenant: claimed); return (null, Problem(h, status, code)); }
        var limit = await h.RequestServices.GetRequiredService<SupplierPortalLimiter>().AcquireAsync(LoginRateLimiter.Network(h.Connection.RemoteIpAddress), h.RequestAborted);
        if (!limit.Allowed) RateLimitingRuntime.RetryAfter(h, limit);
        switch (limit.Outcome)
        {
            case RateLimitOutcome.Limited: return await Fail(429, "request_limit");
            case RateLimitOutcome.LimitedRepeat: return (null, Problem(h, 429, "request_limit"));
        }
        await audit.WriteAsync(h, PortalAction, "Attempted");
        try { await h.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(h); }
        catch (AntiforgeryValidationException) { return await Fail(403, "csrf_invalid"); }
        if (!h.Request.HasJsonContentType() || h.Request.ContentLength > PortalBody) return await Fail(400, "invalid_request");
        using var buffer = new MemoryStream(); var bytes = new byte[4096]; int read;
        while ((read = await h.Request.Body.ReadAsync(bytes, h.RequestAborted)) > 0) { if (buffer.Length + read > PortalBody) return await Fail(400, "invalid_request"); buffer.Write(bytes, 0, read); }
        string? token;
        try { using var doc = JsonDocument.Parse(buffer.ToArray(), new() { MaxDepth = 16 }); token = doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("token", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null; }
        catch (JsonException) { return await Fail(400, "invalid_request"); }
        if (!FinancePolicy.TryParse(token, out var tenant, out var secret)) return await Fail(409, FinancePolicy.PortalUnavailable);
        claimed = tenant;
        return (new PortalRequest(tenant, FinancePolicy.Hash(secret), buffer.ToArray()), null);
    }
    // A context of the one tenant the token names: query filters stay on (no IgnoreQueryFilters, no administrative import). The writer is the portal
    // system actor; the link it came through is named in every row and event.
    private static PoseidonDbContext Context(HttpContext h, Guid tenant)
    {
        var connection = OperatorSecretReferences.Database(h.RequestServices.GetRequiredService<IConfiguration>(), h.RequestServices.GetRequiredService<IHostEnvironment>());
        if (string.IsNullOrWhiteSpace(connection)) throw new AuditUnavailableException();
        return new PoseidonDbContext(new DbContextOptionsBuilder<PoseidonDbContext>().UseNpgsql(connection).Options, tenant, new ActorContext("system:supplier-portal", "System", h.TraceIdentifier, Source: "SupplierPortal"),
            qualifiedInputs: h.RequestServices.GetRequiredService<IQualifiedInputRuntime>(), timeProvider: h.RequestServices.GetRequiredService<TimeProvider>());
    }
    private static async Task<(SupplierPortalLink? Link, IResult? Failure)> Locate(HttpContext h, PoseidonDbContext db, PortalRequest request, bool tracked)
    {
        var links = tracked ? db.SupplierPortalLinks : db.SupplierPortalLinks.AsNoTracking();
        var link = await links.SingleOrDefaultAsync(l => l.TokenHash == request.Hash, h.RequestAborted);
        var supplierActive = link != null && await db.Suppliers.AsNoTracking().AnyAsync(s => s.Id == link.SupplierId && s.Status == SupplierPolicy.Active, h.RequestAborted);
        if (link == null || !supplierActive || !FinancePolicy.Usable(link.ExpiresAt, link.RevokedAt, RiskCommands.Now(h)))
        {
            await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, PortalAction, FinancePolicy.PortalUnavailable, resourceId: link?.Id, attributedTenant: link == null ? null : request.Tenant, unverifiedTenant: link == null ? request.Tenant : null);
            return (null, Problem(h, 409, FinancePolicy.PortalUnavailable));
        }
        return (link, null);
    }
    private static Task Audit(HttpContext h, string result, Guid tenant, Guid link) =>
        h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, PortalAction, result, resourceId: link, attributedTenant: tenant, attributedActor: "supplier-portal:" + link.ToString("N"));

    private static async Task<IResult> View(HttpContext h)
    {
        var (request, failure) = await Begin(h); if (request == null) return failure!;
        PortalViewCommand? command; try { command = JsonSerializer.Deserialize<PortalViewCommand>(request.Body, RiskCommands.Json); } catch (JsonException) { command = null; }
        if (command == null) { await h.RequestServices.GetRequiredService<SecurityAudit>().WriteAsync(h, PortalAction, "invalid_request", unverifiedTenant: request.Tenant); return Problem(h, 400, "invalid_request"); }
        await using var db = Context(h, request.Tenant); var ct = h.RequestAborted;
        var (link, refused) = await Locate(h, db, request, false); if (link == null) return refused!;
        var supplier = await db.Suppliers.AsNoTracking().SingleAsync(s => s.Id == link.SupplierId, ct);
        PortalRfqDto[] rfqs = [];
        if (link.AllowQuotes)
        {
            var heads = await db.PurchaseRfqs.AsNoTracking().Where(r => r.State == PurchasePolicy.Sent && db.PurchaseRfqSuppliers.Any(s => s.RfqId == r.Id && s.SupplierId == link.SupplierId)).OrderByDescending(r => r.Number).Take(50).ToArrayAsync(ct);
            var ids = heads.Select(r => r.Id).ToArray();
            var lines = (await (from l in db.PurchaseRfqLines.AsNoTracking() join r in db.PurchaseRequisitionLines on new { l.RequisitionId, l.LineNo } equals new { r.RequisitionId, r.LineNo } where ids.Contains(l.RfqId)
                select new { l.RfqId, l.LineNo, r.Description, r.Quantity, r.Unit, r.NeededBy }).ToArrayAsync(ct)).ToLookup(x => x.RfqId);
            rfqs = [.. heads.Select(r => new PortalRfqDto(r.Id, Purchasing.Number("RFQ", r.Number), r.DueOn, [.. lines[r.Id].OrderBy(l => l.LineNo).Select(l => new PortalRfqLineDto(l.LineNo, l.Description ?? "", SupplyAmounts.Text(l.Quantity) ?? "", l.Unit ?? "", l.NeededBy))]))];
        }
        var orders = await db.PurchaseOrders.AsNoTracking().Where(o => o.SupplierId == link.SupplierId && OpenOrders.Contains(o.State)).OrderByDescending(o => o.Number).Take(50).ToArrayAsync(ct);
        var orderIds = orders.Select(o => o.Id).ToArray();
        var orderLines = (await db.PurchaseOrderLines.AsNoTracking().Where(l => orderIds.Contains(l.OrderId)).ToArrayAsync(ct)).ToLookup(l => l.OrderId);
        var accepted = (await db.GoodsReceiptLines.AsNoTracking().Where(r => orderIds.Contains(r.OrderId)).GroupBy(r => new { r.OrderId, r.LineNo }).Select(g => new { g.Key, Sum = g.Sum(r => r.Accepted) }).ToArrayAsync(ct)).ToDictionary(x => (x.Key.OrderId, x.Key.LineNo), x => x.Sum);
        var own = await db.SupplierPortalSubmissions.AsNoTracking().Where(x => x.SupplierId == link.SupplierId).OrderByDescending(x => x.SubmittedAt).Take(50).ToArrayAsync(ct);
        var view = new PortalViewDto("supplier-portal.v1", supplier.Name, link.ExpiresAt, link.AllowQuotes, link.AllowInvoices, rfqs,
            [.. orders.Select(o => new PortalOrderDto(o.Id, Purchasing.Number("PO", o.Number), o.OrderRevision, o.State, o.Currency, SupplyAmounts.Text(o.Total), o.DeliveryPlace, o.DeliveryOn,
                [.. orderLines[o.Id].OrderBy(l => l.LineNo).Select(l => new PortalOrderLineDto(l.LineNo, l.Description, SupplyAmounts.Text(l.Quantity), l.Unit, SupplyAmounts.Text(l.UnitPrice), SupplyAmounts.Text(accepted.GetValueOrDefault((o.Id, l.LineNo)))))]))],
            [.. own.Select(x => new PortalOwnSubmissionDto(x.Id, x.Kind, Reference(x), x.State, x.SubmittedAt, x.State == FinancePolicy.Declined ? x.DecisionReason : null))]);
        await Audit(h, "Authorized", request.Tenant, link.Id);
        return Results.Json(view, RiskCommands.Json);
    }
    private static string? Reference(SupplierPortalSubmission x)
    {
        using var doc = JsonDocument.Parse(x.ContentJson);
        return doc.RootElement.TryGetProperty(x.Kind == FinancePolicy.Quote ? "reference" : "externalNumber", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : null;
    }

    private static async Task<IResult> Submit<T>(HttpContext h, string kind) where T : class
    {
        var (request, failure) = await Begin(h); if (request == null) return failure!;
        var security = h.RequestServices.GetRequiredService<SecurityAudit>();
        T? command; try { command = JsonSerializer.Deserialize<T>(request.Body, RiskCommands.Json); } catch (JsonException) { command = null; }
        if (command == null) { await security.WriteAsync(h, PortalAction, "invalid_request", unverifiedTenant: request.Tenant); return Problem(h, 400, "invalid_request"); }
        var (submissionId, content) = command switch { PortalQuoteCommand q => (q.SubmissionId, (object)q.Content), PortalInvoiceCommand i => (i.SubmissionId, i.Content), _ => (Guid.Empty, new object()) };
        await using var db = Context(h, request.Tenant); var ct = h.RequestAborted; var now = RiskCommands.Now(h);
        var (link, refused) = await Locate(h, db, request, false); if (link == null) return refused!;
        async Task<IResult> Refuse(int status, string code, Dictionary<string, string[]>? errors = null) { await Audit(h, code, request.Tenant, link.Id); return Problem(h, status, code, errors); }
        if (submissionId == Guid.Empty) return await Refuse(400, "invalid_request");
        if (kind == FinancePolicy.Quote ? !link.AllowQuotes : !link.AllowInvoices) return await Refuse(409, FinancePolicy.PortalUnavailable);
        var json = SupplyAccess.Json(content); var fingerprint = RegisterStorage.Hash(link.Id.ToString("N") + kind + json);
        // The same submission again is the same receipt; another content under its id is refused.
        if (await db.SupplierPortalSubmissions.AsNoTracking().SingleOrDefaultAsync(x => x.Id == submissionId, ct) is { } earlier)
        {
            if (earlier.LinkId != link.Id || earlier.Fingerprint != fingerprint) return await Refuse(409, "idempotency_key_reused");
            await Audit(h, "Success", request.Tenant, link.Id);
            return Results.Json(new PortalReceiptDto(earlier.Id, earlier.Kind, earlier.State, earlier.SubmittedAt), RiskCommands.Json);
        }
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal); Guid vessel; Guid? rfqId = null, orderId = null;
        if (content is PortalQuoteContent quote)
        {
            if (!RiskPolicy.TextShort(quote.Reference) || quote.Reference.Length > 100) errors["reference"] = ["required"];
            if (!IsoCurrency.IsCode(quote.Currency)) errors["currency"] = ["invalid_currency"];
            if (quote.ValidUntil < DateOnly.FromDateTime(now.UtcDateTime)) errors["validUntil"] = ["in_the_past"];
            if (quote.Remarks != null && (quote.Remarks.Length > 1000 || !RiskPolicy.TextLong(quote.Remarks))) errors["remarks"] = ["invalid"];
            if (quote.Lines is not { Length: > 0 and <= PurchasePolicy.MaxLines } || quote.Lines.Any(l => l == null) || quote.Lines.Select(l => l.LineNo).Distinct().Count() != quote.Lines.Length) errors["lines"] = ["required"];
            else for (var n = 0; n < quote.Lines.Length; n++)
            {
                if (!SupplyAmounts.Price(quote.Lines[n].UnitPrice, out _)) errors[$"lines[{n}].unitPrice"] = ["invalid_amount"];
                if (quote.Lines[n].LeadTimeDays is < 0 or > 3650) errors[$"lines[{n}].leadTimeDays"] = ["out_of_range"];
                if (quote.Lines[n].Remarks is { } r && (r.Length > 500 || !RiskPolicy.TextLong(r))) errors[$"lines[{n}].remarks"] = ["invalid"];
            }
            if (errors.Count > 0) return await Refuse(400, "validation_failed", errors);
            var rfq = await db.PurchaseRfqs.AsNoTracking().SingleOrDefaultAsync(r => r.Id == quote.RfqId && db.PurchaseRfqSuppliers.Any(s => s.RfqId == r.Id && s.SupplierId == link.SupplierId), ct);
            if (rfq == null) return await Refuse(409, FinancePolicy.PortalUnavailable);
            if (rfq.State != PurchasePolicy.Sent || rfq.DueOn is { } due && due < DateOnly.FromDateTime(now.UtcDateTime)) return await Refuse(409, "rfq_closed");
            var known = await db.PurchaseRfqLines.AsNoTracking().Where(l => l.RfqId == rfq.Id).Select(l => l.LineNo).ToArrayAsync(ct);
            if (quote.Lines.Any(l => !known.Contains(l.LineNo))) return await Refuse(422, "linked_resource_unavailable", new() { ["lines"] = ["linked_resource_unavailable"] });
            (vessel, rfqId) = (rfq.VesselId, rfq.Id);
        }
        else if (content is PortalInvoiceContent inv)
        {
            if (inv.ExternalNumber is not { Length: >= 1 and <= 60 } || inv.ExternalNumber.Trim() != inv.ExternalNumber || inv.ExternalNumber.Any(char.IsControl)) errors["externalNumber"] = ["required"];
            if (inv.Lines is not { Length: > 0 }) errors["lines"] = ["required"];
            foreach (var (key, codes) in FinancePolicy.Validate(FinancePolicy.Purchase, new InvoiceContent(link.SupplierId, inv.OrderId, null, inv.ExternalNumber, inv.IssuedOn, inv.DueOn, inv.Currency, null, null, inv.Notes, inv.Lines ?? []), out _)) errors[key] = codes;
            if (inv.IssuedOn > DateOnly.FromDateTime(now.UtcDateTime)) errors["issuedOn"] = ["in_the_future"];
            if (FinancePolicy.HasPrecisionError(errors)) return await Refuse(422, FinancePolicy.PrecisionCode, errors);
            if (errors.Count > 0) return await Refuse(400, "validation_failed", errors);
            var order = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == inv.OrderId && o.SupplierId == link.SupplierId, ct);
            if (order == null) return await Refuse(409, FinancePolicy.PortalUnavailable);
            if (!OpenOrders.Contains(order.State)) return await Refuse(409, "order_not_invoiceable");
            var known = await db.PurchaseOrderLines.AsNoTracking().Where(l => l.OrderId == order.Id).Select(l => l.LineNo).ToArrayAsync(ct);
            if (inv.Lines!.Any(l => l.OrderLineNo is { } no && !known.Contains(no))) return await Refuse(422, "linked_resource_unavailable", new() { ["lines"] = ["linked_resource_unavailable"] });
            (vessel, orderId) = (order.VesselId, order.Id);
        }
        else return await Refuse(400, "invalid_request");
        var row = new SupplierPortalSubmission { TenantId = request.Tenant, Id = submissionId, LinkId = link.Id, SupplierId = link.SupplierId, VesselId = vessel, Kind = kind, RfqId = rfqId, OrderId = orderId, ContentJson = json, Fingerprint = fingerprint, SubmittedAt = now };
        db.SupplierPortalSubmissions.Add(row);
        try { await db.SaveChangesAsync(ct); }
        catch (Exception ex) when (PostgresFailure.IsDatabase(ex) && PostgresFailure.IsConflict(ex)) { return await Refuse(409, "idempotency_key_reused"); }
        await Audit(h, "Success", request.Tenant, link.Id);
        return Results.Json(new PortalReceiptDto(row.Id, row.Kind, row.State, row.SubmittedAt), RiskCommands.Json);
    }
}
