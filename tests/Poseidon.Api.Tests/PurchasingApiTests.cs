using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-12 purchasing and stock over the real host and an owned PostgreSQL; synthetic people and FICTIONAL content only.
public sealed partial class DirectoryWorkspaceTests
{
    private const string BuyWhy = "FICTIONAL recorded reason";
    private static readonly string[] SupplyRights = ["purchase.read", "purchase.price.read", "purchase.request", "purchase.request.approve", "purchase.buy", "purchase.order.approve", "supplier.write", "stock.read", "stock.write"];
    private string AtVessel => "?vesselId=" + SeedVessel.Id.ToString("D");
    private static DateOnly UtcToday => DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task Buyer(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        m = m with { ActorId = actor, ActorKind = "Human", Permissions = [.. m.Permissions.Where(p => !SupplyRights.Contains(p) && !RulePermissions.Contains(p) && !p.StartsWith("spare.", StringComparison.Ordinal)), .. permissions],
            RoleReferences = [MembershipRoleBundles.Find("master")!.RoleId.ToString("D")] };
        settings.Memberships = [m, .. colleagues.Where(x => x.ActorId != actor)]; await Token(c);
    }
    // Another person of the company. An approval stays valid only while the one who gave it still has the right.
    private readonly List<Membership> colleagues = [];
    private void Colleague(IServiceProvider services, Guid actor)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        colleagues.Add(m with { Subject = "synthetic-" + actor.ToString("N"), ActorId = actor, ActorKind = "Human", Permissions = ["purchase.read", "purchase.price.read", "purchase.order.approve"], RoleReferences = [MembershipRoleBundles.Find("master")!.RoleId.ToString("D")] }); settings.Memberships = [m, .. colleagues];
    }
    private static async Task<string> Refused(HttpResponseMessage r) { var body = await r.Content.ReadAsStringAsync(); return (int)r.StatusCode + " " + body; }
    private async Task<(Guid Part, Guid Store)> StockRoom(HttpClient c, string unit = "pcs")
    {
        var part = new PartCatalogItem { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), Code = "FICT-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(), Name = "FICTIONAL filter", Unit = unit };
        await using (var db = Db()) { db.PartCatalogItems.Add(part); await db.SaveChangesAsync(Ct); }
        var store = Guid.NewGuid(); await RiskOk<StockLocationDto>(await Send(c, $"stock/locations/{store}{AtVessel}", new StockLocationSaveCommand(0, "FICT-" + store.ToString("N")[..8].ToUpperInvariant(), "FICTIONAL store", null), update: true));
        return (part.Id, store);
    }
    private Task<HttpResponseMessage> Move(HttpClient c, string kind, Guid store, Guid part, string quantity, long sequence, string? reason = null, Guid? to = null, Guid? order = null, string? key = null, Guid? id = null, DateTimeOffset? at = null) =>
        Send(c, "stock/movements" + AtVessel, new StockMovementCommand(id ?? Guid.NewGuid(), kind, store, part, quantity, sequence, at ?? DateTimeOffset.UtcNow.AddMinutes(-1), to, reason, order), key);

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Stock_is_the_sum_of_its_ledger_and_never_negative()
    {
        await using var host = Host(); using var c = Client(host); await Buyer(host.Services, c, Guid.NewGuid(), "stock.read", "stock.write"); var (part, store) = await StockRoom(c); var (_, second) = await StockRoom(c);
        await AssertCode(await Move(c, "ISSUE", store, part, "1", 0), HttpStatusCode.UnprocessableEntity, "negative_stock");
        var id = Guid.NewGuid(); var key = Guid.NewGuid().ToString(); var at = DateTimeOffset.UtcNow.AddMinutes(-1);
        var counted = await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", store, part, "5", 0, key: key, id: id, at: at)); Assert.Equal(("5", "5", 1L), (counted.Quantity, counted.BalanceAfter, counted.Sequence));
        // The same request again is the same movement; an old view of the stock is a conflict.
        Assert.Equal(counted.Id, (await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", store, part, "5", 0, key: key, id: id, at: at))).Id);
        await AssertCode(await Move(c, "ISSUE", store, part, "1", 0), HttpStatusCode.Conflict, "version_conflict");
        await AssertCode(await Move(c, "ADJUSTMENT", store, part, "-1", 1), HttpStatusCode.UnprocessableEntity, "reason_required");
        Assert.Equal("4.5", (await RiskOk<StockMovementDto>(await Move(c, "ADJUSTMENT", store, part, "-0.5", 1, BuyWhy))).BalanceAfter);
        await RiskOk<StockMovementDto>(await Move(c, "TRANSFER", store, part, "2", 2, to: second));
        await RiskOk<StockBalanceDto>(await Send(c, $"stock/locations/{store}/levels{AtVessel}", new StockLevelSaveCommand(0, part, "3", "10"), update: true));
        var rows = (await c.GetFromJsonAsync<StockBalancesDto>("/api/v1/stock/balances" + AtVessel, Ct))!.Items.Where(i => i.ItemId == part).ToDictionary(i => i.LocationId);
        Assert.Equal(("2.5", "BELOW_MINIMUM"), (rows[store].Balance, rows[store].State)); Assert.Equal(("2", "NOT_CONFIGURED"), (rows[second].Balance, rows[second].State));
        var all = (await c.GetFromJsonAsync<StockMovementsDto>($"/api/v1/stock/movements{AtVessel}&itemId={part}", Ct))!.Items; Assert.Equal(4, all.Length); Assert.Equal(0, all.Where(m => m.Kind.StartsWith("TRANSFER", StringComparison.Ordinal)).Sum(m => decimal.Parse(m.Quantity, System.Globalization.CultureInfo.InvariantCulture)));
        var location = (await c.GetFromJsonAsync<StockLocationsDto>("/api/v1/stock/locations" + AtVessel, Ct))!.Items.Single(l => l.Id == store); Assert.Equal("location_not_empty", location.DeactivateRefusal);
        await AssertCode(await Send(c, $"stock/locations/{store}/status{AtVessel}", new SupplyStatusCommand(location.Version, "Inactive", BuyWhy)), HttpStatusCode.Conflict, "location_not_empty");
        // An empty store is retired and brought back; each change is a new revision.
        var spare = Guid.NewGuid(); var empty = await RiskOk<StockLocationDto>(await Send(c, $"stock/locations/{spare}{AtVessel}", new StockLocationSaveCommand(0, "FICT-" + spare.ToString("N")[..8].ToUpperInvariant(), "FICTIONAL empty store", null), update: true));
        var retired = await RiskOk<StockLocationDto>(await Send(c, $"stock/locations/{spare}/status{AtVessel}", new SupplyStatusCommand(empty.Version, "Inactive", BuyWhy))); Assert.Equal("Inactive", retired.Status);
        Assert.Equal("Active", (await RiskOk<StockLocationDto>(await Send(c, $"stock/locations/{spare}/status{AtVessel}", new SupplyStatusCommand(retired.Version, "Active", BuyWhy)))).Status);
        // The ledger cannot be rewritten, neither through the product nor in the database.
        await using var db = Db(); var row = await db.StockMovements.SingleAsync(m => m.Id == id, Ct); row.Quantity = 9; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => Sql($"UPDATE supply.\"StockMovements\" SET \"Quantity\"=9 WHERE \"Id\"='{id:D}'")); await Assert.ThrowsAnyAsync<Exception>(() => Sql($"DELETE FROM supply.\"StockMovements\" WHERE \"Id\"='{id:D}'"));
        // Reading stock gives no right to change it.
        await Buyer(host.Services, c, Guid.NewGuid(), "stock.read"); await AssertCode(await Move(c, "ISSUE", store, part, "1", 3), HttpStatusCode.Forbidden, "permission_denied");
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Two_issues_of_the_last_piece_leave_one_winner()
    {
        await using var host = Host(); using var c = Client(host); await Buyer(host.Services, c, Guid.NewGuid(), "stock.read", "stock.write"); var (part, store) = await StockRoom(c); await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", store, part, "1", 0));
        var both = await Task.WhenAll(Move(c, "ISSUE", store, part, "1", 1), Move(c, "ISSUE", store, part, "1", 1));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], both.Select(r => r.StatusCode).Order());
        await using var db = Db(); Assert.Equal(0, await db.StockMovements.Where(m => m.LocationId == store && m.ItemId == part).SumAsync(m => m.Quantity, Ct));
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task The_approved_supplier_list_is_taken_into_the_master_and_both_stay()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var plain = services.GetRequiredService<FederationSettings>().Memberships[0];
        var rule = await OpenRule(c, services, CompanyRulePolicy.Suppliers, CompanyRuleFixtures.Example(CompanyRulePolicy.Suppliers) with { Items = [new("FICT-LIST-1", "FICTIONAL supplier one", null, null, null)] });
        await Buyer(services, c, Guid.NewGuid(), "supplier.write"); var before = (await c.GetFromJsonAsync<SuppliersDto>("/api/v1/purchasing/suppliers", Ct))!;
        Assert.Equal((rule.Id, 1), (before.List!.ListId, before.List.Pending)); Assert.Empty(before.List.Refused);
        var after = await RiskOk<SupplierListStateDto>(await Send(c, "purchasing/suppliers/import", new SupplierImportCommand(rule.Id))); Assert.Equal((0, 1), (after.Pending, after.Known));
        var row = (await c.GetFromJsonAsync<SuppliersDto>("/api/v1/purchasing/suppliers", Ct))!.Items.Single(s => s.Content.Code == "FICT-LIST-1"); Assert.True(row.FromList);
        var saved = await RiskOk<SupplierDto>(await Send(c, $"purchasing/suppliers/{row.Id}", new SupplierSaveCommand(row.Version, row.Content with { Currency = "EUR", Contacts = [new("FICTIONAL contact", null, "a@example.invalid", null)] }), update: true)); Assert.Equal("EUR", saved.Content.Currency);
        Assert.Contains("duplicate_code", await Refused(await Send(c, $"purchasing/suppliers/{Guid.NewGuid()}", new SupplierSaveCommand(0, row.Content), update: true)));
        Assert.Contains("invalid_reason", await Refused(await Send(c, $"purchasing/suppliers/{row.Id}/status", new SupplyStatusCommand(saved.Version, "Inactive", null))));
        Assert.Equal("Inactive", (await RiskOk<SupplierDto>(await Send(c, $"purchasing/suppliers/{row.Id}/status", new SupplyStatusCommand(saved.Version, "Inactive", BuyWhy)))).Status);
        services.GetRequiredService<FederationSettings>().Memberships[0] = plain;
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Material_is_requested_quoted_compared_ordered_approved_received_and_put_into_stock()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; Guid crew = Guid.NewGuid(), head = Guid.NewGuid(), buyer = Guid.NewGuid(), manager = Guid.NewGuid(), keeper = Guid.NewGuid();
        await Buyer(services, c, keeper, "stock.read", "stock.write"); var (part, store) = await StockRoom(c);
        await Buyer(services, c, buyer, "supplier.write"); Guid one = Guid.NewGuid(), two = Guid.NewGuid();
        foreach (var s in new[] { one, two }) await RiskOk<SupplierDto>(await Send(c, $"purchasing/suppliers/{s}", new SupplierSaveCommand(0, new("FICT-" + s.ToString("N")[..8].ToUpperInvariant(), "FICTIONAL supplier", null, [], [], null)), update: true));

        // Requisition: incomplete draft, completed, sent, approved by another person.
        await Buyer(services, c, crew, "purchase.read", "purchase.request", "purchase.request.approve"); var id = Guid.NewGuid(); var path = $"purchasing/requisitions/{id}";
        var draft = await RiskOk<RequisitionDto>(await Send(c, path + AtVessel, new RequisitionSaveCommand(0, new("FICTIONAL engine stores", null, [new(part, null, null, null, UtcToday.AddDays(30), "URGENT", null, null)]), null), update: true));
        Assert.Equal(["lines[0].quantity"], draft.Missing); Assert.Equal("pcs", draft.Lines[0].Unit); await AssertCode(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(draft.Version, "SUBMIT", null)), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        Assert.Contains("unit_mismatch", await Refused(await Send(c, path + AtVessel, new RequisitionSaveCommand(draft.Version, new("FICTIONAL", null, [new(part, null, "1", "kg", null, null, null, null)]), null), update: true)));
        draft = await RiskOk<RequisitionDto>(await Send(c, path + AtVessel, new RequisitionSaveCommand(draft.Version, new("FICTIONAL engine stores", null, [new(part, null, "10", null, UtcToday.AddDays(30), "URGENT", "ENG-1", null), new(null, "FICTIONAL rope", "2", "m", UtcToday, "ROUTINE", null, null)]), null), update: true));
        var sent = await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(draft.Version, "SUBMIT", null))); Assert.Equal("separation_of_duties", sent.Steps.Single(s => s.Action == "APPROVE").Refusal);
        await AssertCode(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(sent.Version, "APPROVE", null)), HttpStatusCode.Forbidden, "separation_of_duties");
        await Buyer(services, c, head, "purchase.read", "purchase.request.approve"); var approved = await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(sent.Version, "APPROVE", null))); Assert.Equal(("APPROVED", head), (approved.State, approved.ApprovedBy!.Value));

        // Two quotations in two currencies cannot be compared until somebody records a rate.
        await Buyer(services, c, buyer, "purchase.read", "purchase.price.read", "purchase.buy"); var rfqId = Guid.NewGuid(); var rfqPath = $"purchasing/rfqs/{rfqId}";
        var rfq = await RiskOk<RfqDto>(await Send(c, rfqPath + AtVessel, new RfqSaveCommand(0, id, [1, 2], [one, two], UtcToday.AddDays(7), "EUR", null), update: true));
        rfq = await RiskOk<RfqDto>(await Send(c, rfqPath + "/steps" + AtVessel, new PurchaseStepCommand(rfq.Version, "SEND", null)));
        rfq = await RiskOk<RfqDto>(await Send(c, rfqPath + "/quotations" + AtVessel, new QuotationCommand(rfq.Version, one, "FICT-Q1", "EUR", UtcToday.AddDays(10), null, [new(1, "12.5", 14, null), new(2, "3", null, null)])));
        rfq = await RiskOk<RfqDto>(await Send(c, rfqPath + "/quotations" + AtVessel, new QuotationCommand(rfq.Version, two, "FICT-Q2", "JPY", UtcToday.AddDays(10), null, [new(1, "1000", 3, null)])));
        Assert.False(rfq.Lines[0].Complete); Assert.Equal(["COMPARABLE", "NO_RATE"], rfq.Lines[0].Offers.Select(o => o.State).Order()); Guid euro = rfq.Quotations.Single(q => q.SupplierId == one).Id;
        Assert.Contains("award_reason_required", await Refused(await Send(c, rfqPath + "/awards" + AtVessel, new AwardCommand(rfq.Version, [new(1, euro, null)]))));
        await RiskOk<ExchangeRateDto>(await Send(c, "purchasing/exchange-rates", new ExchangeRateCommand(Guid.NewGuid(), "JPY", "EUR", "0.006", UtcToday, "FICTIONAL rate sheet")));
        rfq = (await c.GetFromJsonAsync<RfqDto>("/api/v1/" + rfqPath + AtVessel, Ct))!; var yen = rfq.Lines[0].Offers.Single(o => o.SupplierId == two); Assert.Equal(("1000", "JPY", "6", true), (yen.Price, yen.Currency, yen.ComparedPrice, yen.Lowest));
        Assert.Contains("award_reason_required", await Refused(await Send(c, rfqPath + "/awards" + AtVessel, new AwardCommand(rfq.Version, [new(1, euro, null)]))));
        rfq = await RiskOk<RfqDto>(await Send(c, rfqPath + "/awards" + AtVessel, new AwardCommand(rfq.Version, [new(1, euro, BuyWhy), new(2, euro, null)]))); Assert.Equal("NOT_LOWEST", rfq.Lines[0].Award!.Basis); Assert.Equal("LOWEST_COMPARABLE", rfq.Lines[1].Award!.Basis);

        // The order takes price and currency from the award and stays within the approved quantity.
        var orderId = Guid.NewGuid(); var orderPath = $"purchasing/orders/{orderId}"; OrderSaveCommand Order(uint version, string first) => new(version, rfqId, one, "FICTIONAL port", UtcToday.AddDays(20), null, [new(1, first, true, true), new(2, "2", false, false)]);
        Assert.Contains("quantity_above_requisition", await Refused(await Send(c, orderPath + AtVessel, Order(0, "10.001"), update: true)));
        var order = await RiskOk<OrderDto>(await Send(c, orderPath + AtVessel, Order(0, "10"), update: true)); Assert.Equal(("131", "EUR", true), (order.Total, order.Currency, order.Lines[0].RequiresMaterialDeclaration));
        order = await RiskOk<OrderDto>(await Send(c, orderPath + "/steps" + AtVessel, new PurchaseStepCommand(order.Version, "SUBMIT", null)));
        // No approved limit: nobody approves. A limit that is too low: not this person. The writer of the limits does not approve them.
        Colleague(services, manager); async Task<HttpResponseMessage> Approve(Guid who) { await Buyer(services, c, who, "purchase.read", "purchase.price.read", "purchase.order.approve"); return await Send(c, orderPath + "/steps" + AtVessel, new PurchaseStepCommand(order.Version, "APPROVE", null)); }
        async Task Limit(string amount)
        {
            Guid limits = Guid.NewGuid(), writer = Guid.NewGuid(); await Buyer(services, c, writer, RulePermissions); var set = await RiskOk<PurchaseLimitSetDto>(await Send(c, $"purchasing/approval-limits/{limits}", new PurchaseLimitSaveCommand(0, new("FICTIONAL limits", BuyWhy, [new("master", SeedVessel.Id, "EUR", amount)])), update: true));
            await AssertCode(await Send(c, $"purchasing/approval-limits/{limits}/decision", new PurchaseLimitDecisionCommand(set.Version, "APPROVE", BuyWhy)), HttpStatusCode.Forbidden, "separation_of_duties");
            await Buyer(services, c, Guid.NewGuid(), RulePermissions); Assert.Equal("APPROVED", (await RiskOk<PurchaseLimitSetDto>(await Send(c, $"purchasing/approval-limits/{limits}/decision", new PurchaseLimitDecisionCommand(set.Version, "APPROVE", BuyWhy)))).State);
        }
        await AssertCode(await Approve(manager), HttpStatusCode.Forbidden, "approval_limits_not_configured");
        await Limit("130"); await AssertCode(await Approve(manager), HttpStatusCode.Forbidden, "approval_limit_exceeded");
        await Limit("131"); await AssertCode(await Approve(buyer), HttpStatusCode.Forbidden, "separation_of_duties"); await AssertCode(await Approve(crew), HttpStatusCode.Forbidden, "separation_of_duties");
        order = await RiskOk<OrderDto>(await Approve(manager)); Assert.Equal(("APPROVED", manager), (order.State, order.ApprovedBy!.Value)); Assert.NotNull(order.LimitSetId);

        // A revision loses the approval; the order is approved again and issued.
        await Buyer(services, c, buyer, "purchase.read", "purchase.price.read", "purchase.buy"); order = await RiskOk<OrderDto>(await Send(c, orderPath + "/steps" + AtVessel, new PurchaseStepCommand(order.Version, "REVISE", BuyWhy))); Assert.Equal(("DRAFT", 1, (Guid?)null), (order.State, order.OrderRevision, order.ApprovedBy));
        order = await RiskOk<OrderDto>(await Send(c, orderPath + "/steps" + AtVessel, new PurchaseStepCommand(order.Version, "SUBMIT", null))); order = await RiskOk<OrderDto>(await Approve(manager));
        await Buyer(services, c, buyer, "purchase.read", "purchase.price.read", "purchase.buy"); order = await RiskOk<OrderDto>(await Send(c, orderPath + "/steps" + AtVessel, new PurchaseStepCommand(order.Version, "ISSUE", null)));

        // Goods come in two parts, one of them broken; only accepted catalog goods enter the stock.
        // NP-01: a critical spare linked to this part. Goods received against the approved order raise its stock at once; nothing waits for a second person.
        await Buyer(services, c, keeper, "purchase.read", "stock.read", "stock.write", "spare.read", "spare.write"); var linked = await SpareCreate(c, "2", "6", "5");
        await RiskOk<SpareStockLinkDto>(await Send(c, $"stock/spare-links/{linked.Id}{AtVessel}", new SpareStockLinkCommand(part)));
        async Task<int> Easings() { await using var db = Db(); return await db.ReadinessChanges.CountAsync(x => x.RecordId == linked.Id, Ct); } var easings = await Easings();
        ReceiptCommand Receipt(Guid? at, params ReceiptLineInput[] lines) => new(order.Version, at, "FICT-DN", DateTimeOffset.UtcNow, lines);
        Assert.Contains("discrepancy_reason_required", await Refused(await Send(c, orderPath + "/receipts" + AtVessel, Receipt(store, new ReceiptLineInput(1, "6", "1", null, null))))); Assert.Contains("location_required", await Refused(await Send(c, orderPath + "/receipts" + AtVessel, Receipt(null, new ReceiptLineInput(1, "10", null, null, null)))));
        order = await RiskOk<OrderDto>(await Send(c, orderPath + "/receipts" + AtVessel, Receipt(store, new ReceiptLineInput(1, "6", "1", "DAMAGED_IN_TRANSIT", null), new ReceiptLineInput(2, "2", null, null, null))));
        Assert.Equal(("PARTIALLY_RECEIVED", "5", "1", "5"), (order.State, order.Lines[0].Accepted, order.Lines[0].Damaged, order.Lines[0].Outstanding)); Assert.Equal([true, false], order.Receipts[0].Lines.Select(l => l.Stocked));
        order = await RiskOk<OrderDto>(await Send(c, orderPath + "/receipts" + AtVessel, Receipt(store, new ReceiptLineInput(1, "7", null, "OVER_DELIVERY", null)))); Assert.Equal(("RECEIVED", "10", "2", "0"), (order.State, order.Lines[0].Accepted, order.Lines[0].Excess, order.Lines[0].Outstanding));
        // Who receives goods has no right to see prices and is told so.
        Assert.True(order.PricesWithheld); Assert.Null(order.Total); Assert.Null(order.Lines[0].UnitPrice); Assert.Null(order.Lines[0].AcceptedValue); Assert.Null(order.Lines[0].QuotationReference);
        await AssertCode(await Send(c, orderPath + "/receipts" + AtVessel, Receipt(store, new ReceiptLineInput(1, "1", null, "OVER_DELIVERY", null))), HttpStatusCode.Conflict, "order_not_issued");
        var balance = (await c.GetFromJsonAsync<StockBalancesDto>("/api/v1/stock/balances" + AtVessel, Ct))!.Items.Single(i => i.ItemId == part); Assert.Equal(("10", 2L), (balance.Balance, balance.Sequence));
        Assert.Equal(easings, await Easings());
        var ledger = (await c.GetFromJsonAsync<StockMovementsDto>($"/api/v1/stock/movements{AtVessel}&itemId={part}", Ct))!.Items; Assert.All(ledger, m => { Assert.Equal("RECEIPT", m.Kind); Assert.NotNull(m.ReceiptId); });
        Assert.Equal(["RECEIVE", "RECEIVE", "ISSUE", "APPROVE", "SUBMIT", "REVISE", "APPROVE", "SUBMIT", "CREATE"], order.History.Select(e => e.Action));
        // Lists answer without a vessel, and another tenant sees nothing of it.
        Assert.Contains((await c.GetFromJsonAsync<OrdersDto>("/api/v1/purchasing/orders", Ct))!.Items, o => o.Id == orderId); Assert.Contains((await c.GetFromJsonAsync<RequisitionsDto>("/api/v1/purchasing/requisitions", Ct))!.Items, r => r.Id == id && r.Lines[0].Accepted == "10");
        await using var foreign = Db(seed.Tenants[1].Id); Assert.Equal((0, 0), (await foreign.PurchaseOrders.CountAsync(o => o.Id == orderId, Ct), await foreign.StockMovements.CountAsync(m => m.ItemId == part, Ct)));
        await using var own = Db(); var audit = await own.AuditEvents.Where(a => a.VesselId == SeedVessel.Id && a.EntityType.StartsWith("Purchase")).Select(a => a.ChangeSummary!).ToArrayAsync(Ct); Assert.NotEmpty(audit); Assert.DoesNotContain(audit, s => s.Contains("12.5") || s.Contains("FICTIONAL"));
        // A part that was ordered keeps its unit and cannot be deleted.
        Assert.True(await own.PartCatalogItems.AnyAsync(p => p.Id == part, Ct)); own.PartCatalogItems.Remove(await own.PartCatalogItems.SingleAsync(p => p.Id == part, Ct)); await Assert.ThrowsAnyAsync<Exception>(() => own.SaveChangesAsync(Ct));
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task A_linked_critical_spare_shows_the_ledger_and_its_proposal_becomes_one_requisition()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var writer = Guid.NewGuid(); string[] spareRights = ["spare.read", "spare.write", "requisition.propose"];
        await Buyer(services, c, writer, [.. spareRights, "stock.read", "stock.write", "purchase.read", "purchase.request"]); var (part, store) = await StockRoom(c); var spare = await SpareCreate(c, "2", "6", "5"); Assert.Equal("ABOVE_MINIMUM", spare.Stock.State);
        var (metres, _) = await StockRoom(c, "m"); Assert.Contains("unit_mismatch", await Refused(await Send(c, $"stock/spare-links/{spare.Id}{AtVessel}", new SpareStockLinkCommand(metres))));
        var link = await RiskOk<SpareStockLinkDto>(await Send(c, $"stock/spare-links/{spare.Id}{AtVessel}", new SpareStockLinkCommand(part))); Assert.Equal((part, (string?)null, false), (link.LinkedItemId!.Value, link.Balance, link.CanLink));
        await AssertCode(await Send(c, $"stock/spare-links/{spare.Id}{AtVessel}", new SpareStockLinkCommand(part)), HttpStatusCode.Conflict, "spare_already_linked");
        // Nothing counted in the ledger yet: unknown, not the old declared five.
        async Task<CriticalSpareDto> Spare() => (await c.GetFromJsonAsync<CriticalSpareDto>($"/api/v1/critical-spares/{spare.Id}{AtVessel}", Ct))!; Assert.Equal("STOCK_UNKNOWN", (await Spare()).Stock.State);
        await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", store, part, "1", 0)); var low = await Spare(); Assert.Equal(("LOW_STOCK", "1"), (low.Stock.State, low.Stock.Projected));
        await AssertCode(await Send(c, $"critical-spares/{spare.Id}{AtVessel}", new CriticalSpareSaveCommand(spare.Id, low.Version, low.Revision, low.Definition, new("9", DateTimeOffset.UtcNow.AddMinutes(-1))), update: true), HttpStatusCode.Conflict, "stock_in_ledger");
        low = await RiskOk<CriticalSpareDto>(await Send(c, $"critical-spares/{spare.Id}{AtVessel}", new CriticalSpareSaveCommand(spare.Id, low.Version, low.Revision, low.Definition with { Location = "FICTIONAL shelf" }, low.Count), update: true)); Assert.Equal("LOW_STOCK", low.Stock.State);
        var proposal = await RiskOk<TechnicalRequisitionDto>(await Send(c, "technical-requisitions" + AtVessel, new TechnicalRequisitionProposeCommand(Guid.NewGuid(), spare.Id, low.Revision)));
        var from = new RequisitionOrigin(PurchasePolicy.FromSpare, proposal.Id); var content = new RequisitionContent("FICTIONAL spare order", null, [new(part, null, proposal.ProposedQuantity, null, null, "CRITICAL", null, null)]);
        var first = await RiskOk<RequisitionDto>(await Send(c, $"purchasing/requisitions/{Guid.NewGuid()}{AtVessel}", new RequisitionSaveCommand(0, content, from), update: true)); Assert.Equal((PurchasePolicy.FromSpare, proposal.Id), (first.Origin, first.OriginId!.Value));
        await AssertCode(await Send(c, $"purchasing/requisitions/{Guid.NewGuid()}{AtVessel}", new RequisitionSaveCommand(0, content, from), update: true), HttpStatusCode.Conflict, "requisition_already_open");
        await RiskOk<RequisitionDto>(await Send(c, $"purchasing/requisitions/{first.Id}/steps{AtVessel}", new PurchaseStepCommand(first.Version, "CANCEL", BuyWhy))); await RiskOk<RequisitionDto>(await Send(c, $"purchasing/requisitions/{Guid.NewGuid()}{AtVessel}", new RequisitionSaveCommand(0, content, from), update: true));
        await AssertCode(await Send(c, $"purchasing/requisitions/{Guid.NewGuid()}{AtVessel}", new RequisitionSaveCommand(0, content, new(PurchasePolicy.FromWorkOrder, Guid.NewGuid())), update: true), HttpStatusCode.UnprocessableEntity, "linked_resource_unavailable");
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Purchasing_fixtures_are_idempotent_drafts_that_nobody_can_approve()
    {
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new("fixture-test", "System", "fixture"), true); await using var tx = await db.Database.BeginTransactionAsync(Ct);
        await PurchasingFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, Ct); var count = (await db.Suppliers.CountAsync(Ct), await db.StockLocations.CountAsync(Ct), await db.PurchaseRequisitions.CountAsync(Ct), await db.PurchaseLimitSets.CountAsync(Ct));
        await PurchasingFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, Ct); Assert.Equal(count, (await db.Suppliers.CountAsync(Ct), await db.StockLocations.CountAsync(Ct), await db.PurchaseRequisitions.CountAsync(Ct), await db.PurchaseLimitSets.CountAsync(Ct)));
        var limits = await db.PurchaseLimitSets.FirstAsync(l => l.Provenance == "SyntheticUnverified", Ct); Assert.Equal("DRAFT", limits.State); Assert.Empty(PurchaseLimitPolicy.Validate(System.Text.Json.JsonSerializer.Deserialize<PurchaseLimitContent>(limits.ContentJson, RiskCommands.Json)!));
        Assert.Equal(0, await db.StockMovements.CountAsync(m => m.ActorId == Guid.Empty, Ct)); await tx.RollbackAsync(Ct);
    }
}
