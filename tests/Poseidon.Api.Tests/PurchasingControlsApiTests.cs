using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-12: what keeps money and stock honest, over the real host and an owned PostgreSQL; synthetic people and FICTIONAL content only.
public sealed partial class DirectoryWorkspaceTests
{
    private sealed record Deal(Guid Requisition, Guid Rfq, Guid Supplier, Guid Part, Guid Store, Guid Buyer, Guid Recorder, Guid Manager, Guid Keeper);
    private Task AsBuyer(IServiceProvider s, HttpClient c, Guid who) => Buyer(s, c, who, "purchase.read", "purchase.price.read", "purchase.buy");
    private Task AsKeeper(IServiceProvider s, HttpClient c, Guid who) => Buyer(s, c, who, "purchase.read", "stock.read", "stock.write");
    private async Task<OrderDto> Step(HttpClient c, OrderDto o, string action, string? reason = null) => await RiskOk<OrderDto>(await Send(c, $"purchasing/orders/{o.Id}/steps{AtVessel}", new PurchaseStepCommand(o.Version, action, reason)));
    private Task<HttpResponseMessage> TryStep(HttpClient c, OrderDto o, string action, string? reason = null) => Send(c, $"purchasing/orders/{o.Id}/steps{AtVessel}", new PurchaseStepCommand(o.Version, action, reason));
    private Task<HttpResponseMessage> SaveOrder(HttpClient c, Deal d, Guid id, uint version, string quantity, Guid? supplier = null) =>
        Send(c, $"purchasing/orders/{id}{AtVessel}", new OrderSaveCommand(version, d.Rfq, supplier ?? d.Supplier, "FICTIONAL port", null, null, [new(1, quantity, false, false)]), update: true);
    private Task<HttpResponseMessage> Receive(HttpClient c, OrderDto o, Guid store, string quantity, DateTimeOffset? at = null, string? reason = "OVER_DELIVERY") =>
        Send(c, $"purchasing/orders/{o.Id}/receipts{AtVessel}", new ReceiptCommand(o.Version, store, null, at ?? DateTimeOffset.UtcNow, [new(1, quantity, null, reason, null)]));
    private async Task Limits(IServiceProvider services, HttpClient c, string amount, string? tolerance = null, string currency = "EUR")
    {
        Guid id = Guid.NewGuid(); await Buyer(services, c, Guid.NewGuid(), RulePermissions); var set = await RiskOk<PurchaseLimitSetDto>(await Send(c, $"purchasing/approval-limits/{id}", new PurchaseLimitSaveCommand(0, new("FICTIONAL limits", BuyWhy, [new("master", null, currency, amount)], tolerance)), update: true));
        await Buyer(services, c, Guid.NewGuid(), RulePermissions); await RiskOk<PurchaseLimitSetDto>(await Send(c, $"purchasing/approval-limits/{id}/decision", new PurchaseLimitDecisionCommand(set.Version, "APPROVE", BuyWhy)));
    }
    // A requisition for quantity pieces, answered by one supplier whose offer somebody else than the buyer recorded, and awarded.
    private async Task<Deal> Awarded(IServiceProvider services, HttpClient c, string quantity, string price, string currency = "EUR", DateOnly? until = null)
    {
        var d = new Deal(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await AsKeeper(services, c, d.Keeper); var (part, store) = await StockRoom(c); d = d with { Part = part, Store = store }; Colleague(services, d.Manager);
        await Buyer(services, c, d.Buyer, "supplier.write"); await RiskOk<SupplierDto>(await Send(c, $"purchasing/suppliers/{d.Supplier}", new SupplierSaveCommand(0, new("FICT-" + d.Supplier.ToString("N")[..8].ToUpperInvariant(), "FICTIONAL supplier", null, [], [], null)), update: true));
        var path = $"purchasing/requisitions/{d.Requisition}"; await Buyer(services, c, Guid.NewGuid(), "purchase.read", "purchase.request");
        var asked = await RiskOk<RequisitionDto>(await Send(c, path + AtVessel, new RequisitionSaveCommand(0, new("FICTIONAL stores", null, [new(part, null, quantity, null, UtcToday, "ROUTINE", null, null)]), null), update: true));
        asked = await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(asked.Version, "SUBMIT", null)));
        await Buyer(services, c, Guid.NewGuid(), "purchase.read", "purchase.request.approve"); await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(asked.Version, "APPROVE", null)));
        await AsBuyer(services, c, d.Recorder); path = $"purchasing/rfqs/{d.Rfq}"; var rfq = await RiskOk<RfqDto>(await Send(c, path + AtVessel, new RfqSaveCommand(0, d.Requisition, [1], [d.Supplier], null, null, null), update: true));
        rfq = await RiskOk<RfqDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(rfq.Version, "SEND", null)));
        rfq = await RiskOk<RfqDto>(await Send(c, path + "/quotations" + AtVessel, new QuotationCommand(rfq.Version, d.Supplier, "FICT-Q", currency, until ?? UtcToday.AddDays(10), null, [new(1, price, null, null)])));
        await AsBuyer(services, c, d.Buyer); await RiskOk<RfqDto>(await Send(c, path + "/awards" + AtVessel, new AwardCommand(rfq.Version, [new(1, rfq.Quotations[0].Id, null)]))); return d;
    }
    private async Task<OrderDto> Submitted(HttpClient c, Deal d, string quantity) => await Step(c, await RiskOk<OrderDto>(await SaveOrder(c, d, Guid.NewGuid(), 0, quantity)), "SUBMIT");
    private async Task<OrderDto> Issued(IServiceProvider services, HttpClient c, Deal d, OrderDto submitted)
    {
        await Buyer(services, c, d.Manager, "purchase.read", "purchase.price.read", "purchase.order.approve"); var order = await Step(c, submitted, "APPROVE");
        await AsBuyer(services, c, d.Buyer); return await Step(c, order, "ISSUE");
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Goods_above_the_order_stay_out_of_stock_and_value_until_a_revised_order_is_approved()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "5", "10"); await Limits(services, c, "200"); await AsBuyer(services, c, d.Buyer); var order = await Issued(services, c, d, await Submitted(c, d, "5"));
        // Who wrote the order does not receive it, also with the right to.
        Assert.Equal("permission_denied", order.ReceiveRefusal); await Buyer(services, c, d.Buyer, "purchase.read", "stock.read", "stock.write"); Assert.Equal("separation_of_duties", (await c.GetFromJsonAsync<OrderDto>($"/api/v1/purchasing/orders/{order.Id}{AtVessel}", Ct))!.ReceiveRefusal);
        await AssertCode(await Receive(c, order, d.Store, "5", reason: null), HttpStatusCode.Forbidden, "separation_of_duties");
        // The receipt lies between the issue and now.
        await AsKeeper(services, c, d.Keeper); Assert.Contains("received_before_issue", await Refused(await Receive(c, order, d.Store, "5", order.IssuedAt!.Value.AddMinutes(-2), null))); Assert.Contains("occurrence_time_invalid", await Refused(await Receive(c, order, d.Store, "5", DateTimeOffset.UtcNow.AddHours(1), null)));
        order = await RiskOk<OrderDto>(await Receive(c, order, d.Store, "9999")); Assert.Equal(("RECEIVED", "5", "9994"), (order.State, order.Lines[0].Accepted, order.Lines[0].Excess));
        async Task<string?> Held() => (await c.GetFromJsonAsync<StockBalanceDto>($"/api/v1/stock/balances/{d.Store}/{d.Part}{AtVessel}", Ct))!.Balance; Assert.Equal("5", await Held());

        // The excess opens the order for a revision; another person approves it, and only then more is accepted.
        await AsBuyer(services, c, d.Buyer); order = (await c.GetFromJsonAsync<OrderDto>($"/api/v1/purchasing/orders/{order.Id}{AtVessel}", Ct))!; Assert.Equal("50", order.Lines[0].AcceptedValue);
        Assert.Equal("order_has_receipts", order.Steps.Single(s => s.Action == "CANCEL").Refusal); order = await Step(c, order, "REVISE", BuyWhy);
        Assert.Contains("quantity_below_received", await Refused(await SaveOrder(c, d, order.Id, order.Version, "4"))); order = await RiskOk<OrderDto>(await SaveOrder(c, d, order.Id, order.Version, "7"));
        order = await Issued(services, c, d, await Step(c, order, "SUBMIT")); Assert.Equal(("PARTIALLY_RECEIVED", "2"), (order.State, order.Lines[0].Outstanding));
        await AsKeeper(services, c, d.Keeper); order = await RiskOk<OrderDto>(await Receive(c, order, d.Store, "2", reason: null)); Assert.Equal(("RECEIVED", "7"), (order.State, order.Lines[0].Accepted)); Assert.Equal("7", await Held());
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task A_receipt_accepts_only_the_tolerance_of_the_approved_limits()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "10", "1"); await Limits(services, c, "100", "10"); await AsBuyer(services, c, d.Buyer); var order = await Issued(services, c, d, await Submitted(c, d, "10"));
        await AsKeeper(services, c, d.Keeper); Assert.Equal("10", (await c.GetFromJsonAsync<OrdersDto>("/api/v1/purchasing/orders" + AtVessel, Ct))!.ReceiptTolerancePercent);
        order = await RiskOk<OrderDto>(await Receive(c, order, d.Store, "12")); Assert.Equal(("11", "1"), (order.Lines[0].Accepted, order.Lines[0].Excess));
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Splitting_a_purchase_is_measured_with_its_sum_and_recorders_do_not_approve()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "10", "10"); await Limits(services, c, "90"); await AsBuyer(services, c, d.Buyer);
        var first = await Issued(services, c, d, await Submitted(c, d, "5")); var second = await Submitted(c, d, "5");
        await Buyer(services, c, d.Manager, "purchase.read", "purchase.price.read", "purchase.order.approve"); var seen = (await c.GetFromJsonAsync<OrderDto>($"/api/v1/purchasing/orders/{second.Id}{AtVessel}", Ct))!;
        Assert.Equal(("EUR", "100"), (seen.Sum!.Currency, seen.Sum.Amount)); Assert.Equal([second.Id, first.Id], seen.Sum.Orders.Select(o => o.Id)); Assert.Equal("approval_limit_exceeded", seen.Steps.Single(s => s.Action == "APPROVE").Refusal);
        await AssertCode(await TryStep(c, second, "APPROVE"), HttpStatusCode.Forbidden, "approval_limit_exceeded");
        await Limits(services, c, "100");
        // The person who recorded the offer does not approve the order that was made from it.
        await Buyer(services, c, d.Recorder, "purchase.read", "purchase.price.read", "purchase.order.approve"); await AssertCode(await TryStep(c, second, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        await Buyer(services, c, d.Manager, "purchase.read", "purchase.price.read", "purchase.order.approve"); Assert.Equal("APPROVED", (await Step(c, second, "APPROVE")).State);
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task A_total_without_a_rate_is_not_approved_and_a_wrong_rate_is_corrected_in_history()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "10", "100", "JPY"); await Limits(services, c, "10"); await AsBuyer(services, c, d.Buyer); var order = await Submitted(c, d, "10");
        async Task<HttpResponseMessage> Approve(Guid who) { await Buyer(services, c, who, "purchase.read", "purchase.price.read", "purchase.order.approve"); return await TryStep(c, order, "APPROVE"); }
        await AssertCode(await Approve(d.Manager), HttpStatusCode.Forbidden, "approval_total_not_comparable"); Assert.Null((await c.GetFromJsonAsync<OrderDto>($"/api/v1/purchasing/orders/{order.Id}{AtVessel}", Ct))!.Sum!.Amount);
        var clerk = Guid.NewGuid(); await AsBuyer(services, c, clerk); Guid wrong = Guid.NewGuid(), right = Guid.NewGuid(); ExchangeRateCommand Rate(Guid id, string value, Guid? old = null, string? why = null) => new(id, "JPY", "EUR", value, UtcToday, "FICTIONAL rate sheet", old, why);
        await RiskOk<ExchangeRateDto>(await Send(c, "purchasing/exchange-rates", Rate(wrong, "0.6"))); await AssertCode(await Send(c, "purchasing/exchange-rates", Rate(wrong, "0.6")), HttpStatusCode.Conflict, "rate_exists");
        await AssertCode(await Approve(d.Manager), HttpStatusCode.Forbidden, "approval_limit_exceeded");
        await AsBuyer(services, c, clerk); Assert.Contains("invalid_reason", await Refused(await Send(c, "purchasing/exchange-rates", Rate(right, "0.006", wrong)))); await RiskOk<ExchangeRateDto>(await Send(c, "purchasing/exchange-rates", Rate(right, "0.006", wrong, BuyWhy)));
        await AssertCode(await Send(c, "purchasing/exchange-rates", Rate(Guid.NewGuid(), "0.007", wrong, BuyWhy)), HttpStatusCode.Conflict, "rate_replaced");
        var rates = (await c.GetFromJsonAsync<ExchangeRatesDto>("/api/v1/purchasing/exchange-rates?currencies=EUR,JPY", Ct))!.Items.ToDictionary(r => r.Id); Assert.Equal((right, "0.6"), (rates[wrong].ReplacedById!.Value, rates[wrong].Rate)); Assert.Equal((wrong, BuyWhy), (rates[right].ReplacesId!.Value, rates[right].Reason));
        // Who recorded the rate does not approve the total that depends on it.
        await AssertCode(await Approve(clerk), HttpStatusCode.Forbidden, "separation_of_duties"); order = await RiskOk<OrderDto>(await Approve(d.Manager)); Assert.Equal("APPROVED", order.State);
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task An_order_is_issued_only_while_its_approval_and_its_offer_hold()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "5", "10", until: UtcToday); await Limits(services, c, "50"); await AsBuyer(services, c, d.Buyer); var order = await Submitted(c, d, "5");
        await Buyer(services, c, d.Manager, "purchase.read", "purchase.price.read", "purchase.order.approve"); order = await Step(c, order, "APPROVE");
        await Limits(services, c, "49"); await AsBuyer(services, c, d.Buyer); await AssertCode(await TryStep(c, order, "ISSUE"), HttpStatusCode.Conflict, "approval_no_longer_valid");
        await Limits(services, c, "50"); await AsBuyer(services, c, d.Buyer); var settings = services.GetRequiredService<FederationSettings>(); var people = settings.Memberships;
        settings.Memberships = [.. people.Select(m => m.ActorId == d.Manager ? m with { Permissions = ["purchase.read"] } : m)]; await AssertCode(await TryStep(c, order, "ISSUE"), HttpStatusCode.Conflict, "approval_no_longer_valid"); settings.Memberships = people;
        // The offer ends: an approved order is not issued any more and a draft cannot be changed on it.
        await Sql($"SET session_replication_role = replica; UPDATE supply.\"SupplierQuotations\" SET \"ValidUntil\"='{UtcToday.AddDays(-1):yyyy-MM-dd}' WHERE \"RfqId\"='{d.Rfq:D}'");
        await AssertCode(await TryStep(c, order, "ISSUE"), HttpStatusCode.UnprocessableEntity, "quotation_expired"); order = await Step(c, order, "REVISE", BuyWhy); Assert.Contains("quotation_expired", await Refused(await SaveOrder(c, d, order.Id, order.Version, "4")));
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Prices_and_quotations_are_withheld_by_the_server_from_people_without_the_right()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "5", "12.34"); var order = await Submitted(c, d, "5"); Assert.Equal("61.7", order.Total);
        await Buyer(services, c, Guid.NewGuid(), "purchase.read", "purchase.request", "purchase.buy");
        foreach (var path in new[] { $"rfqs/{d.Rfq}", "rfqs", $"orders/{order.Id}", "orders", $"requisitions/{d.Requisition}" })
        { var body = await c.GetStringAsync("/api/v1/purchasing/" + path + AtVessel, Ct); Assert.DoesNotContain("12.34", body); Assert.DoesNotContain("61.7", body); Assert.DoesNotContain("FICT-Q", body); if (!path.StartsWith("req", StringComparison.Ordinal)) Assert.Contains("\"pricesWithheld\":true", body); }
        // Buying means working with prices: without the right to see them nobody buys.
        await AssertCode(await TryStep(c, order, "RETURN", BuyWhy), HttpStatusCode.Forbidden, "permission_denied"); await AssertCode(await SaveOrder(c, d, Guid.NewGuid(), 0, "1"), HttpStatusCode.Forbidden, "permission_denied");
        Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/purchasing/choices/awards", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Every_stock_record_is_reached_however_many_there_are()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; await Buyer(services, c, Guid.NewGuid(), "stock.read", "stock.write", "purchase.read"); var (_, store) = await StockRoom(c); const int count = 520;
        var parts = Enumerable.Range(0, count).Select(i => new PartCatalogItem { TenantId = seed.Tenants[0].Id, Id = Guid.NewGuid(), Code = $"FICT-MANY-{i:000}", Name = "FICTIONAL many " + i, Unit = "pcs" }).ToArray();
        await using (var db = Db())
        {
            db.PartCatalogItems.AddRange(parts); await db.SaveChangesAsync(Ct); var now = DateTimeOffset.UtcNow.AddMinutes(-1);
            db.StockMovements.AddRange(parts.Select(p => { var id = Guid.NewGuid(); return new StockMovement { TenantId = p.TenantId, Id = id, GroupId = id, LocationId = store, ItemId = p.Id, VesselId = SeedVessel.Id, Sequence = 1, Kind = StockPolicy.Stocktake, Quantity = 7, BalanceAfter = 7, OccurredAt = now, RecordedAt = now, ActorId = Guid.NewGuid() }; })); await db.SaveChangesAsync(Ct);
        }
        var last = parts[^1]; async Task<StockBalancesDto> Page(string query) => (await c.GetFromJsonAsync<StockBalancesDto>($"/api/v1/stock/balances{AtVessel}&{query}", Ct))!;
        var page = await Page($"locationId={store}&sort=item&page=6&pageSize=100"); Assert.Equal((count, 20), (page.Total, page.Items.Length)); Assert.Equal(last.Id, page.Items[^1].ItemId);
        var found = Assert.Single((await Page("q=many-519")).Items); Assert.Equal(("7", last.Name, SeedVessel.Id), (found.Balance, found.Item.Name, found.VesselId!.Value)); Assert.Equal(count, (await Page("state=NOT_CONFIGURED&q=many")).Total); Assert.Equal(0, (await Page("state=NO_MOVEMENT&q=many")).Total);
        Assert.Equal(("7", 1L), ((await c.GetFromJsonAsync<StockBalanceDto>($"/api/v1/stock/balances/{store}/{last.Id}{AtVessel}", Ct)) is { } one ? (one.Balance, one.Sequence) : default));
        // An item that was never counted here says so; one that does not exist is not found.
        var (fresh, _) = await StockRoom(c); Assert.Equal((null, "NO_MOVEMENT", 0L), ((await c.GetFromJsonAsync<StockBalanceDto>($"/api/v1/stock/balances/{store}/{fresh}{AtVessel}", Ct)) is { } none ? (none.Balance, none.State, none.Sequence) : default));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync($"/api/v1/stock/balances/{store}/{Guid.NewGuid()}{AtVessel}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/stock/balances?pageSize=1000", Ct)).StatusCode);
        // A choice list sends the first ones, says how many there are, and finds the rest by search or by link.
        var choices = (await c.GetFromJsonAsync<SupplyChoicesDto>("/api/v1/purchasing/choices/parts?q=fict-many", Ct))!; Assert.Equal((20, count), (choices.Items.Length, choices.Total));
        Assert.Equal(last.Id, Assert.Single((await c.GetFromJsonAsync<SupplyChoicesDto>("/api/v1/purchasing/choices/parts?q=MANY-519", Ct))!.Items).Id); Assert.Equal(last.Code, Assert.Single((await c.GetFromJsonAsync<SupplyChoicesDto>($"/api/v1/purchasing/choices/parts?id={last.Id}", Ct))!.Items).Code);
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task Choices_reach_requisitions_awards_suppliers_locations_and_work_orders()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var d = await Awarded(services, c, "5", "10"); ExecutionActor(services, Guid.NewGuid()); await Token(c); using var created = await WorkOrderSend(c, WorkOrderDraft()); var work = (await created.Content.ReadFromJsonAsync<WorkOrderRecordDto>(Ct))!;
        await Buyer(services, c, d.Buyer, "purchase.read", "purchase.price.read", "purchase.buy", "stock.read", "stock.write"); async Task<SupplyChoicesDto> Of(string kind, string query) => (await c.GetFromJsonAsync<SupplyChoicesDto>($"/api/v1/purchasing/choices/{kind}?{query}", Ct))!;
        var requisition = Assert.Single((await Of("requisitions", $"id={d.Requisition}")).Items); Assert.Equal(requisition.Id, Assert.Single((await Of("requisitions", "q=" + requisition.Code)).Items).Id); Assert.Equal((d.Rfq, d.Supplier), Assert.Single((await Of("awards", "q=fictional")).Items) is var a ? (a.Id, a.SupplierId!.Value) : default);
        Assert.Equal(d.Supplier, Assert.Single((await Of("suppliers", $"id={d.Supplier}")).Items).Id); Assert.Equal(d.Store, Assert.Single((await Of("locations", $"vesselId={SeedVessel.Id}&id={d.Store}")).Items).Id); Assert.Equal(work.Id, Assert.Single((await Of("work-orders", $"vesselId={SeedVessel.Id}&id={work.Id}")).Items).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/v1/purchasing/choices/work-orders", Ct)).StatusCode); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/purchasing/choices/unknown", Ct)).StatusCode);
    }

    [Fact]
    [Trait("Requirement", "NP-12")]
    public async Task A_linked_spare_counts_work_order_use_by_quantity_and_its_proposal_names_the_part()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; string[] rights = ["spare.read", "spare.write", "requisition.propose", "stock.read", "stock.write", "purchase.read", "purchase.request"];
        async Task<(Guid Part, Guid Store, CriticalSpareDto Spare)> Linked(string counted) { await Buyer(services, c, Guid.NewGuid(), rights); var (part, store) = await StockRoom(c); var spare = await SpareCreate(c, "8", "20", "99"); await RiskOk<SpareStockLinkDto>(await Send(c, $"stock/spare-links/{spare.Id}{AtVessel}", new SpareStockLinkCommand(part))); await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", store, part, counted, 0)); return (part, store, spare); }
        async Task<Guid> Use(CriticalSpareDto spare, string quantity)
        {
            var (order, released) = await ReleasedWorkOrder(c, services, Guid.NewGuid(), ["SPARES_RECORD"]); ExecutionActor(services, Guid.NewGuid(), "Human", "workorder.execute"); var started = await ExecutionOk(await ExecutionTransition(c, released, "START"));
            var saved = await ExecutionOk(await Send(c, ExecutionPath(order.Id, "/evidence"), new WorkOrderExecutionEvidenceCommand(order.Id, started.Version, started.Revision, new([], [new(spare.Id, spare.Revision, quantity)], [], "FICTIONAL seal replaced", null)), update: true));
            await ExecutionOk(await ExecutionTransition(c, saved, "SUBMIT", saved.EvidenceHash)); await Buyer(services, c, Guid.NewGuid(), rights); return order.Id;
        }
        async Task<string?> Projected(Guid id) => (await c.GetFromJsonAsync<CriticalSpareDto>($"/api/v1/critical-spares/{id}{AtVessel}", Ct))!.Stock.Projected;
        // Used 4, issued 1: three pieces are still not issued.
        var one = await Linked("10"); var work = await Use(one.Spare, "4"); Assert.Equal("6", await Projected(one.Spare.Id)); await RiskOk<StockMovementDto>(await Move(c, "ISSUE", one.Store, one.Part, "1", 1, order: work)); Assert.Equal("6", await Projected(one.Spare.Id));
        // Used 2, then counted 3: the count has seen it.
        var two = await Linked("5"); await Use(two.Spare, "2"); Assert.Equal("3", await Projected(two.Spare.Id)); await RiskOk<StockMovementDto>(await Move(c, "STOCKTAKE", two.Store, two.Part, "3", 1, BuyWhy, at: DateTimeOffset.UtcNow)); Assert.Equal("3", await Projected(two.Spare.Id));
        var low = (await c.GetFromJsonAsync<CriticalSpareDto>($"/api/v1/critical-spares/{two.Spare.Id}{AtVessel}", Ct))!; var proposal = await RiskOk<TechnicalRequisitionDto>(await Send(c, "technical-requisitions" + AtVessel, new TechnicalRequisitionProposeCommand(Guid.NewGuid(), low.Id, low.Revision)));
        var choice = Assert.Single((await c.GetFromJsonAsync<SupplyChoicesDto>($"/api/v1/purchasing/choices/spare-proposals{AtVessel}&id={proposal.Id}", Ct))!.Items); Assert.Equal((two.Part, proposal.ProposedQuantity, "pcs"), (choice.ItemId!.Value, choice.Quantity, choice.Unit));
    }
}
