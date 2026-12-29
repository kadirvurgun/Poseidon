using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Poseidon.Domain;
using Poseidon.Persistence;

namespace Poseidon.Api;

// Origin is given with the first save only: a low-stock proposal of a critical spare or a work order of the same vessel.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequisitionOrigin([property: JsonRequired] string Kind, [property: JsonRequired] Guid Id);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RequisitionSaveCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] RequisitionContent Content, RequisitionOrigin? Origin)
{ public override string ToString() => nameof(RequisitionSaveCommand); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PurchaseStepCommand([property: JsonRequired] uint ExpectedVersion, [property: JsonRequired] string Action, string? Reason)
{ public override string ToString() => nameof(PurchaseStepCommand); }

public sealed record PurchaseEventDto(long Revision, string Action, string State, string? Reason, Guid ActorId, DateTimeOffset SavedAt);
// Ordered and Accepted: over every order of the line that was not cancelled.
public sealed record RequisitionLineDto(int LineNo, Guid? ItemId, string? ItemCode, string? ItemName, string? Description, string? Quantity, string? Unit, DateOnly? NeededBy, string? Urgency, string? CostCentre, string? Notes, string Ordered, string Accepted);
public sealed record RequisitionDto(Guid Id, Guid VesselId, string VesselCode, string VesselName, string Number, string Title, string? Notes, string State, string Origin, Guid? OriginId, RequisitionLineDto[] Lines,
    string[] Missing, long Revision, uint Version, Guid CreatedBy, Guid? ApprovedBy, DateTimeOffset? ApprovedAt, DateTimeOffset SavedAt, bool CanEdit, SupplyStepDto[] Steps, bool CanQuote, PurchaseEventDto[] History);
public sealed record RequisitionsDto(string SchemaVersion, RequisitionDto[] Items, int Total, int Page, int PageSize, string[] Urgencies, OperationVesselDto[] Vessels, string[] Coverage);

// Shared by the three records of a purchase: one revision per step and one history row with the content it had.
internal static class Purchasing
{
    internal const string Read = "PurchasingRead", Command = "PurchasingCommand";
    internal static string Number(string prefix, long number) => prefix + "-" + number.ToString("00000", System.Globalization.CultureInfo.InvariantCulture);
    internal static PurchaseEvent Event(IPurchaseHead head, string action, string? reason, object content, Guid actor, DateTimeOffset now) => new()
    {
        TenantId = head.TenantId, Id = Guid.NewGuid(), VesselId = head.VesselId, Revision = head.Revision, Action = action, State = head.State, Reason = reason, ContentJson = SupplyAccess.Json(content), ActorId = actor, SavedAt = now,
        RequisitionId = head is PurchaseRequisition ? head.Id : null, RfqId = head is PurchaseRfq ? head.Id : null, OrderId = head is PurchaseOrder ? head.Id : null
    };
    internal static PurchaseEventDto Dto(PurchaseEvent e) => new(e.Revision, e.Action, e.State, e.Reason, e.ActorId, e.SavedAt);
    // Lines keep their number. A changed line is updated in place, so that the audit shows a change and not a delete.
    internal static void Replace<T>(PoseidonDbContext db, T[] stored, T[] next, Func<T, object> key) where T : class
    {
        var old = stored.ToDictionary(key);
        foreach (var line in next) if (old.Remove(key(line), out var row)) db.Entry(row).CurrentValues.SetValues(line); else db.Add(line);
        db.RemoveRange(old.Values);
    }
    // A buyer works with prices, so buying needs the right to see them too.
    internal static bool Buys(HttpContext h, TrustedActor a, Guid? vessel) => SupplyAccess.SeesPrices(a) && vessel != null && SupplyAccess.On(h, a, vessel, PurchasePolicy.BuyPermission);
    // A rejected, unknown or foreign record is one answer.
    internal static async Task<(T? Row, RiskOutcome? Failure)> Tracked<T, TCommand>(RiskContext<TCommand> c, uint version) where T : class, IPurchaseHead
    {
        var row = await c.Db.Set<T>().SingleOrDefaultAsync(x => x.Id == c.RouteId && x.VesselId == c.Vessel, c.Ct);
        return row == null ? (null, RiskOutcome.Fail(404, "resource_not_found")) : c.Db.Entry(row).Property<uint>("Version").CurrentValue != version ? (null, RiskOutcome.Fail(409, "version_conflict")) : (row, null);
    }
    internal static async Task<RiskOutcome> Commit<T>(RiskContext<T> c, IPurchaseHead head, string action, string? reason, object content)
    {
        c.Db.PurchaseEvents.Add(Event(head, action, reason, content, c.Actor.Id, c.Now)); await c.Db.SaveChangesAsync(c.Ct); return RiskOutcome.Ok(head.Id, head.Revision);
    }
    // SEC-HARDEN-20261225 (06-HR-FIN-01): the second person of a purchasing decision is a PERSON, not only another account. When the acting account shares an
    // approved person link (ended links count, PersonAccounts) with one of the earlier authors, the actor counts as an author, so the policy refuses the step
    // with separation_of_duties exactly as for the same account. Unlinked accounts are compared by account, as before.
    internal static async Task<Guid[]> AuthorsWithPerson(PoseidonDbContext db, Guid actor, Guid[] authors, CancellationToken ct) =>
        authors.Length == 0 || authors.Contains(actor) || !await PersonAccounts.Same(db, actor, [.. authors.Select(a => (Guid?)a)], ct) ? authors : [.. authors, actor];
}

public static class PurchaseRequisitionEndpoints
{
    public static void MapPurchaseRequisitions(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/v1/purchasing/requisitions").RequireAuthorization("DirectoryRead");
        g.MapGet("", List).WithName("PurchaseRequisitionList").Produces<RequisitionsDto>();
        g.MapGet("/{id:guid}", Detail).WithName("PurchaseRequisitionRead").Produces<RequisitionDto>();
        void Map<T>(string method, string path, string name, Func<HttpContext, TrustedActor, Guid?, bool> allowed, Func<HttpContext, RiskContext<T>, Task<RiskOutcome>> apply) where T : class =>
            g.MapMethods(path, [method], (Guid id, HttpContext h, PoseidonDbContext db) => RiskCommands.Run<T>(h, db, name, Purchasing.Command, true, id, null, (a, v) => allowed(h, a, v), _ => id, c => apply(h, c),
                async (d, a, v, key, ct) => (await Describe(h, d, a, [.. await d.PurchaseRequisitions.AsNoTracking().Where(r => r.Id == key && r.VesselId == v).ToArrayAsync(ct)], true, ct)).SingleOrDefault()))
                .WithName(name).Accepts<T>("application/json").Produces<RequisitionDto>().Produces<RiskFailure>(422);
        Map<RequisitionSaveCommand>("PUT", "/{id:guid}", "PurchaseRequisitionSave", Writes, (_, c) => Save(c));
        Map<PurchaseStepCommand>("POST", "/{id:guid}/steps", "PurchaseRequisitionStep", (h, a, v) => Writes(h, a, v) || Approves(h, a, v), Step);
    }
    private static bool Writes(HttpContext h, TrustedActor a, Guid? vessel) => SupplyAccess.ReadsPurchases(a) && vessel != null && SupplyAccess.On(h, a, vessel, PurchasePolicy.RequestPermission);
    private static bool Approves(HttpContext h, TrustedActor a, Guid? vessel) => SupplyAccess.ReadsPurchases(a) && vessel != null && SupplyAccess.On(h, a, vessel, PurchasePolicy.RequestApprovePermission);
    private static bool May(HttpContext h, TrustedActor a, Guid vessel, string action) => PurchasePolicy.RequisitionDecision(action) ? Approves(h, a, vessel) : Writes(h, a, vessel);

    private static async Task<IResult> List(HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, page, error) = await SupplyAccess.BeginPage(h, db, Purchasing.Read, SupplyAccess.ReadsPurchases, "urgency"); if (error != null) return error; var ct = h.RequestAborted; var ids = reach!.Ids; var number = page!.Number("pr");
        // The urgency of a requisition is the highest one of its lines.
        var urgency = (string?)h.Request.Query["urgency"]; var higher = PurchasePolicy.Urgencies.SkipWhile(u => u != urgency).Skip(1).ToArray();
        var found = db.PurchaseRequisitions.AsNoTracking().Where(r => ids.Contains(r.VesselId) && (page.State == null || r.State == page.State) &&
            (urgency == null || db.PurchaseRequisitionLines.Any(l => l.RequisitionId == r.Id && l.Urgency == urgency) && !db.PurchaseRequisitionLines.Any(l => l.RequisitionId == r.Id && l.Urgency != null && higher.Contains(l.Urgency))) &&
            (page.Q == "" || r.Number == number || r.Title.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || db.PurchaseRequisitionLines.Any(l => l.RequisitionId == r.Id && l.Description != null && l.Description.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)) ||
            db.Vessels.Any(v => v.Id == r.VesselId && (v.Code.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q) || v.Name.ToUpper().Replace("İ", "I").Replace("ı", "I").Contains(page.Q)))));
        var rows = await page.Slice(page.Order(found, new() { ["number"] = r => r.Number, ["title"] = r => r.Title, ["vessel"] = r => db.Vessels.Where(v => v.Id == r.VesselId).Select(v => v.Code).First(), ["savedAt"] = r => r.SavedAt,
            ["neededBy"] = r => db.PurchaseRequisitionLines.Where(l => l.RequisitionId == r.Id).Min(l => l.NeededBy) }, "number", true).ThenBy(r => r.Id)).ToArrayAsync(ct);
        return await SupplyAccess.Ok(h, Purchasing.Read, new RequisitionsDto("purchase-requisitions.v1", await Describe(h, db, a!, rows, false, ct), await found.CountAsync(ct), page.Page, page.Size, PurchasePolicy.Urgencies,
            OperationVesselList.Describe(reach.Scoped, v => Writes(h, a!, v)), reach.Coverage));
    }
    private static async Task<IResult> Detail(Guid id, HttpContext h, PoseidonDbContext db)
    {
        var (a, reach, error) = await SupplyAccess.Begin(h, db, Purchasing.Read, SupplyAccess.ReadsPurchases); if (error != null) return error; var ids = reach!.Ids;
        var row = await db.PurchaseRequisitions.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && ids.Contains(r.VesselId), h.RequestAborted); if (row == null) return await RiskCommands.Fail(h, Purchasing.Read, 404, "resource_not_found");
        return await SupplyAccess.Ok(h, Purchasing.Read, (await Describe(h, db, a!, [row], true, h.RequestAborted))[0], id);
    }
    private static RequisitionLineInput Input(PurchaseRequisitionLine l) => new(l.ItemId, l.Description, SupplyAmounts.Text(l.Quantity), l.Unit, l.NeededBy, l.Urgency, l.CostCentre, l.Notes);
    private static RequisitionContent Content(PurchaseRequisition r, IEnumerable<PurchaseRequisitionLine> lines) => new(r.Title, r.Notes, [.. lines.OrderBy(l => l.LineNo).Select(Input)]);
    private static async Task<bool> Used(PoseidonDbContext db, Guid id, CancellationToken ct) =>
        await db.PurchaseRfqs.AnyAsync(r => r.RequisitionId == id && r.State != PurchasePolicy.Cancelled, ct) || await db.PurchaseOrders.AnyAsync(o => o.RequisitionId == id && o.State != PurchasePolicy.Cancelled, ct);

    private static async Task<RequisitionDto[]> Describe(HttpContext h, PoseidonDbContext db, TrustedActor a, PurchaseRequisition[] rows, bool history, CancellationToken ct)
    {
        var ids = rows.Select(r => r.Id).ToArray(); var vesselIds = rows.Select(r => r.VesselId).Distinct().ToArray();
        var vessels = await db.Vessels.AsNoTracking().Where(v => vesselIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var lines = (await db.PurchaseRequisitionLines.AsNoTracking().Where(l => ids.Contains(l.RequisitionId)).OrderBy(l => l.LineNo).ToArrayAsync(ct)).ToLookup(l => l.RequisitionId);
        var items = lines.SelectMany(g => g).Select(l => l.ItemId).OfType<Guid>().Distinct().ToArray(); var parts = await db.PartCatalogItems.AsNoTracking().Where(p => items.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var ordered = await PurchaseOrderEndpoints.Committed(db, ids, null, ct);
        var accepted = (await (from l in db.GoodsReceiptLines.AsNoTracking() join o in db.PurchaseOrders on l.OrderId equals o.Id where ids.Contains(o.RequisitionId) && o.State != PurchasePolicy.Cancelled
            group l by new { o.RequisitionId, l.LineNo } into g select new { g.Key, Sum = g.Sum(l => l.Accepted) }).ToArrayAsync(ct)).ToDictionary(x => (x.Key.RequisitionId, x.Key.LineNo), x => x.Sum);
        var open = (await db.PurchaseRfqs.AsNoTracking().Where(r => ids.Contains(r.RequisitionId) && r.State != PurchasePolicy.Cancelled).Select(r => r.RequisitionId).Distinct().ToArrayAsync(ct)).Concat(await db.PurchaseOrders.AsNoTracking().Where(o => ids.Contains(o.RequisitionId) && o.State != PurchasePolicy.Cancelled).Select(o => o.RequisitionId).Distinct().ToArrayAsync(ct)).ToHashSet();
        var events = history ? (await db.PurchaseEvents.AsNoTracking().Where(e => e.RequisitionId != null && ids.Contains(e.RequisitionId.Value)).OrderByDescending(e => e.Revision).Take(200).ToArrayAsync(ct)).ToLookup(e => e.RequisitionId!.Value) : null;
        return [.. rows.Select(r =>
        {
            var missing = r.State == PurchasePolicy.Draft ? PurchasePolicy.Missing([.. lines[r.Id].Select(Input)]) : []; var authors = RiskCommands.AuthorIds(r.AuthorsJson); var v = vessels[r.VesselId];
            string? Open(string action) { var refusal = PurchasePolicy.Requisition(r.State, action, Why, a.Id, authors, missing, open.Contains(r.Id)).Refusal; return refusal == "invalid_state" ? refusal : !May(h, a, r.VesselId, action) ? "permission_denied" : refusal; }
            return new RequisitionDto(r.Id, r.VesselId, v.Code, v.Name, Purchasing.Number("PR", r.Number), r.Title, r.Notes, r.State, r.Origin, r.TechnicalRequisitionId ?? r.WorkOrderId,
                [.. lines[r.Id].Select(l => new RequisitionLineDto(l.LineNo, l.ItemId, l.ItemId is { } i ? parts[i].Code : null, l.ItemId is { } k ? parts[k].Name : null, l.Description, SupplyAmounts.Text(l.Quantity), l.Unit, l.NeededBy, l.Urgency, l.CostCentre, l.Notes,
                    SupplyAmounts.Text(ordered.GetValueOrDefault((r.Id, l.LineNo))), SupplyAmounts.Text(accepted.GetValueOrDefault((r.Id, l.LineNo)))))],
                missing, r.Revision, r.Version, r.CreatedBy, r.ApprovedBy, r.ApprovedAt, r.SavedAt, r.State == PurchasePolicy.Draft && Writes(h, a, r.VesselId),
                [.. PurchasePolicy.RequisitionActions.Select(x => new SupplyStepDto(x, Open(x)))],
                r.State == PurchasePolicy.Approved && Purchasing.Buys(h, a, r.VesselId), events == null ? [] : [.. events[r.Id].Select(Purchasing.Dto)]);
        })];
    }
    // Stands for the reason a person still has to write when a screen asks which steps are open.
    internal const string Why = "----------";

    private static async Task<RiskOutcome> Save(RiskContext<RequisitionSaveCommand> c)
    {
        var cmd = c.Command; var errors = PurchasePolicy.DraftErrors(cmd.Content); if (errors.Count > 0) return RiskOutcome.Invalid(errors);
        var vessel = c.Vessel!.Value; var id = c.RouteId!.Value; PurchaseRequisition row; PurchaseRequisitionLine[] before = [];
        if (cmd.ExpectedVersion != 0)
        {
            var (found, failure) = await Purchasing.Tracked<PurchaseRequisition, RequisitionSaveCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure; row = found!;
            if (cmd.Origin != null) return RiskOutcome.Fail(400, "invalid_request");
            if (row.State != PurchasePolicy.Draft) return SupplyAccess.Refuse("invalid_state");
            before = await c.Db.PurchaseRequisitionLines.Where(l => l.RequisitionId == id).ToArrayAsync(c.Ct); row.Revision++;
        }
        else
        {
            if (await c.Db.PurchaseRequisitions.AnyAsync(r => r.Id == id, c.Ct)) return RiskOutcome.Fail(409, "version_conflict");
            row = new() { TenantId = c.Actor.TenantId, Id = id, VesselId = vessel, Number = (await c.Db.PurchaseRequisitions.MaxAsync(r => (long?)r.Number, c.Ct) ?? 0) + 1, CreatedBy = c.Actor.Id };
            if (cmd.Origin is { } from)
            {
                if (from.Kind == PurchasePolicy.FromSpare && CriticalSpareEndpoints.CanRead(c.Actor) && await c.Db.TechnicalRequisitions.AnyAsync(r => r.Id == from.Id && r.VesselId == vessel && r.State != "REJECTED", c.Ct)) row.TechnicalRequisitionId = from.Id;
                else if (from.Kind == PurchasePolicy.FromWorkOrder && WorkOrderEndpoints.CanRead(c.Actor) && await c.Db.WorkOrders.Kept(c.Db).AnyAsync(w => w.Id == from.Id && w.VesselId == vessel, c.Ct)) row.WorkOrderId = from.Id;
                else return RiskOutcome.Fail(422, from.Kind == PurchasePolicy.FromSpare ? "proposal_unavailable" : "linked_resource_unavailable");
                row.Origin = from.Kind;
                if (row.TechnicalRequisitionId != null && await c.Db.PurchaseRequisitions.AnyAsync(r => r.TechnicalRequisitionId == from.Id && r.State != PurchasePolicy.Rejected && r.State != PurchasePolicy.Cancelled, c.Ct)) return RiskOutcome.Fail(409, "requisition_already_open");
            }
            c.Db.PurchaseRequisitions.Add(row);
        }
        // A part names its own unit; another unit would order something else. A deactivated part stays only where it already was.
        var wanted = cmd.Content.Lines.Select(l => l.ItemId).OfType<Guid>().Distinct().ToArray(); var parts = await c.Db.PartCatalogItems.AsNoTracking().Where(p => wanted.Contains(p.Id)).ToDictionaryAsync(p => p.Id, c.Ct); var next = new List<PurchaseRequisitionLine>();
        for (var i = 0; i < cmd.Content.Lines.Length; i++)
        {
            var l = cmd.Content.Lines[i]; PartCatalogItem? part = null;
            if (l.ItemId is { } item)
            {
                if (!parts.TryGetValue(item, out part)) errors[$"lines[{i}].itemId"] = ["linked_resource_unavailable"];
                else if (part.Status != SupplierPolicy.Active && before.All(b => b.ItemId != item)) errors[$"lines[{i}].itemId"] = ["part_inactive"];
                else if (l.Unit != null && l.Unit != part.Unit) errors[$"lines[{i}].unit"] = ["unit_mismatch"];
            }
            next.Add(new() { TenantId = row.TenantId, RequisitionId = id, LineNo = i + 1, ItemId = l.ItemId, Description = l.Description ?? part?.Name, Quantity = SupplyAmounts.Quantity(l.Quantity, out var q) ? q : null, Unit = l.Unit ?? part?.Unit,
                NeededBy = l.NeededBy, Urgency = l.Urgency, CostCentre = l.CostCentre, Notes = l.Notes });
        }
        if (errors.Count > 0) return RiskOutcome.Invalid(errors, 422);
        (row.Title, row.Notes, row.SavedAt, row.AuthorsJson) = (cmd.Content.Title, cmd.Content.Notes, c.Now, RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id));
        Purchasing.Replace(c.Db, before, [.. next], l => l.LineNo);
        return await Purchasing.Commit(c, row, cmd.ExpectedVersion == 0 ? "CREATE" : "EDIT", null, Content(row, next));
    }
    private static async Task<RiskOutcome> Step(HttpContext h, RiskContext<PurchaseStepCommand> c)
    {
        var cmd = c.Command; var (row, failure) = await Purchasing.Tracked<PurchaseRequisition, PurchaseStepCommand>(c, cmd.ExpectedVersion); if (failure != null) return failure;
        if (!PurchasePolicy.RequisitionActions.Contains(cmd.Action)) return RiskOutcome.Fail(400, "invalid_request");
        if (!May(h, c.Actor, row!.VesselId, cmd.Action)) return RiskOutcome.Fail(403, "permission_denied");
        var lines = await c.Db.PurchaseRequisitionLines.AsNoTracking().Where(l => l.RequisitionId == row.Id).OrderBy(l => l.LineNo).ToArrayAsync(c.Ct); var missing = PurchasePolicy.Missing([.. lines.Select(Input)]);
        var authors = RiskCommands.AuthorIds(row.AuthorsJson); if (PurchasePolicy.RequisitionDecision(cmd.Action)) authors = await Purchasing.AuthorsWithPerson(c.Db, c.Actor.Id, authors, c.Ct);
        var step = PurchasePolicy.Requisition(row.State, cmd.Action, cmd.Reason, c.Actor.Id, authors, missing, await Used(c.Db, row.Id, c.Ct));
        if (step.To == null) return SupplyAccess.Refuse(step.Refusal!, step.Refusal == "required_fields_missing" ? missing : null);
        row.State = step.To; row.Revision++; row.SavedAt = c.Now;
        if (cmd.Action == "SUBMIT") row.AuthorsJson = RiskCommands.WithAuthor(row.AuthorsJson, c.Actor.Id);
        if (cmd.Action == "APPROVE") (row.ApprovedBy, row.ApprovedAt) = (c.Actor.Id, c.Now);
        return await Purchasing.Commit(c, row, cmd.Action, cmd.Reason, Content(row, lines));
    }
}
