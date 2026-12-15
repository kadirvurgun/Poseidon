using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-12: the rules a purchase follows, without a database.
public sealed class PurchasePolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly Guid Writer = Guid.NewGuid(), Other = Guid.NewGuid(), A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 15);

    [Theory]
    [InlineData("0", true)] [InlineData("12.5", true)] [InlineData("1.2345", false)] [InlineData("-1", false)] [InlineData("1,5", false)] [InlineData("1e3", false)] [InlineData(" 1", false)] [InlineData("1\n", false)] [InlineData(null, false)]
    public void A_quantity_is_plain_decimal_text(string? text, bool valid) => Assert.Equal(valid, SupplyAmounts.Quantity(text, out _));

    [Fact]
    public void Amounts_of_different_currencies_are_never_added()
    {
        Assert.Throws<InvalidOperationException>(() => new Money(1, "EUR") + new Money(1, "USD"));
        Assert.Equal([new Money(3, "EUR"), new Money(5, "USD")], Money.Totals([new(1, "EUR"), new(5, "USD"), new(2, "EUR")]));
        Assert.True(IsoCurrency.IsCode("TRY")); Assert.False(IsoCurrency.IsCode("XXX")); Assert.False(IsoCurrency.IsCode("eur"));
    }

    [Fact]
    public void Stock_never_becomes_negative_and_an_unknown_balance_gives_nothing_away()
    {
        Assert.Equal("negative_stock", StockPolicy.Post(StockPolicy.Issue, "1", null, null).Refusal);
        Assert.Equal("negative_stock", StockPolicy.Post(StockPolicy.Transfer, "3", 2, null).Refusal);
        Assert.Equal(-2, StockPolicy.Post(StockPolicy.Issue, "2", 2, null).Delta);
        Assert.Equal("reason_required", StockPolicy.Post(StockPolicy.Adjustment, "1", 2, null).Refusal);
        Assert.Equal("negative_stock", StockPolicy.Post(StockPolicy.Adjustment, "-3", 2, Why).Refusal);
        Assert.Equal("invalid_movement", StockPolicy.Post(StockPolicy.Receipt, "1", 0, null).Refusal);
        // The first count opens the ledger; a later difference is explained.
        Assert.Equal(new StockPolicy.Posting(4, null), StockPolicy.Post(StockPolicy.Stocktake, "4", null, null));
        Assert.Equal("reason_required", StockPolicy.Post(StockPolicy.Stocktake, "3", 4, null).Refusal);
        Assert.Equal(new StockPolicy.Posting(-1, null), StockPolicy.Post(StockPolicy.Stocktake, "3", 4, Why));
        Assert.Equal(new StockPolicy.Posting(0, null), StockPolicy.Post(StockPolicy.Stocktake, "4", 4, null));
    }

    [Fact]
    public void An_unknown_balance_is_not_shown_as_enough_or_as_zero()
    {
        Assert.Equal(StockPolicy.NoMovement, StockPolicy.State(null, 1, 5)); Assert.Equal(StockPolicy.NotConfigured, StockPolicy.State(3, null, null));
        Assert.Equal(StockPolicy.BelowMinimum, StockPolicy.State(0, 1, 5)); Assert.Equal(StockPolicy.AboveMaximum, StockPolicy.State(6, 1, 5)); Assert.Equal(StockPolicy.Within, StockPolicy.State(1, 1, 5));
    }

    [Fact]
    public void A_location_stays_on_its_vessel_and_never_lies_in_itself()
    {
        Guid ship = Guid.NewGuid(), top = Guid.NewGuid(), child = Guid.NewGuid(), shore = Guid.NewGuid();
        var all = new Dictionary<Guid, StockPolicy.LocationNode> { [top] = new(top, null, ship, true), [child] = new(child, top, ship, true), [shore] = new(shore, null, null, true) };
        Assert.Null(StockPolicy.LocationRefusal(Guid.NewGuid(), ship, child, all));
        Assert.Equal("location_parent_unavailable", StockPolicy.LocationRefusal(Guid.NewGuid(), ship, shore, all));
        Assert.Equal("location_cycle", StockPolicy.LocationRefusal(top, ship, child, all));
        all[child] = all[child] with { Active = false }; Assert.Equal("location_inactive", StockPolicy.LocationRefusal(Guid.NewGuid(), ship, child, all));
        var chain = new Dictionary<Guid, StockPolicy.LocationNode>(); Guid? last = null;
        for (var i = 0; i < StockPolicy.MaxDepth; i++) { var id = Guid.NewGuid(); Assert.Null(StockPolicy.LocationRefusal(id, ship, last, chain)); chain[id] = new(id, last, ship, true); last = id; }
        Assert.Equal("location_too_deep", StockPolicy.LocationRefusal(Guid.NewGuid(), ship, last, chain));
    }

    [Fact]
    public void Only_fitting_codes_of_the_company_list_enter_the_supplier_master()
    {
        var (add, known, refused) = SupplierPolicy.FromList([new("sup-a", "FICTIONAL A", null, null, null), new("SUP-B", "FICTIONAL B", null, null, null), new("bad code", "FICTIONAL", null, null, null)], new HashSet<string> { "SUP-B" });
        Assert.Equal("SUP-A", Assert.Single(add).Code); Assert.Equal("SUP-B", Assert.Single(known)); Assert.Equal("bad code", Assert.Single(refused));
    }

    [Fact]
    public void A_requisition_is_complete_before_it_is_sent_and_is_approved_by_somebody_else()
    {
        var line = new RequisitionLineInput(null, "FICTIONAL rope", null, "m", Today, "ROUTINE", null, null);
        Assert.Empty(PurchasePolicy.DraftErrors(new("FICTIONAL", null, [line]))); Assert.Equal(["lines[0].quantity"], PurchasePolicy.Missing([line])); Assert.Equal(["lines"], PurchasePolicy.Missing([]));
        Assert.Equal("required_fields_missing", PurchasePolicy.Requisition(PurchasePolicy.Draft, "SUBMIT", null, Writer, [Writer], ["x"], false).Refusal);
        Assert.Equal(PurchasePolicy.Submitted, PurchasePolicy.Requisition(PurchasePolicy.Draft, "SUBMIT", null, Writer, [Writer], [], false).To);
        Assert.Equal("separation_of_duties", PurchasePolicy.Requisition(PurchasePolicy.Submitted, "APPROVE", null, Writer, [Writer], [], false).Refusal);
        Assert.Equal(PurchasePolicy.Approved, PurchasePolicy.Requisition(PurchasePolicy.Submitted, "APPROVE", null, Other, [Writer], [], false).To);
        Assert.Equal("reason_required", PurchasePolicy.Requisition(PurchasePolicy.Submitted, "REJECT", null, Other, [Writer], [], false).Refusal);
        Assert.Equal("requisition_in_use", PurchasePolicy.Requisition(PurchasePolicy.Approved, "CANCEL", Why, Writer, [Writer], [], true).Refusal);
    }

    [Fact]
    public void Offers_in_different_currencies_are_compared_only_with_a_recorded_rate()
    {
        PurchasePolicy.Offer eur = new(A, 10, "EUR", Today), usd = new(B, 11, "USD", Today), old = new(C, 1, "GBP", Today.AddDays(-1));
        var none = PurchasePolicy.Compare("EUR", [eur, usd, old], [], Today);
        Assert.False(none.Complete); Assert.Equal([A], none.Lowest); Assert.Null(none.Offers[1].Amount); Assert.Equal(PurchasePolicy.Expired, none.Offers[2].State);
        Assert.Equal((null, "award_reason_required"), PurchasePolicy.Award(none, A, null)); Assert.Equal((PurchasePolicy.NotComparable, null), PurchasePolicy.Award(none, A, Why));
        Assert.Equal((null, "quotation_expired"), PurchasePolicy.Award(none, C, Why));
        // A rate is used in its own direction only, and never one of a later day.
        var rate = new PurchasePolicy.RecordedRate(Guid.NewGuid(), "EUR", "USD", 1.1m, Today, DateTimeOffset.UnixEpoch);
        Assert.False(PurchasePolicy.Compare("EUR", [eur, usd], [rate], Today).Complete);
        Assert.False(PurchasePolicy.Compare("EUR", [eur, usd], [rate with { From = "USD", To = "EUR", RateOn = Today.AddDays(1) }], Today).Complete);
        var both = PurchasePolicy.Compare("EUR", [eur, usd], [rate with { From = "USD", To = "EUR", Rate = 0.9m }], Today);
        Assert.True(both.Complete); Assert.Equal([B], both.Lowest); Assert.Equal(9.9m, both.Offers[1].Amount);
        Assert.Equal((PurchasePolicy.LowestComparable, null), PurchasePolicy.Award(both, B, null)); Assert.Equal((null, "award_reason_required"), PurchasePolicy.Award(both, A, null));
        Assert.Equal((PurchasePolicy.NotLowest, null), PurchasePolicy.Award(both, A, Why)); Assert.Equal((null, "quotation_unavailable"), PurchasePolicy.Award(both, Guid.NewGuid(), Why));
        // One currency needs no rate and no comparison currency; without any currency to compare in nothing is the lowest.
        Assert.True(PurchasePolicy.Compare(null, [eur, eur with { QuotationId = B, UnitPrice = 9 }], [], Today).Complete);
        Assert.Empty(PurchasePolicy.Compare(null, [eur, usd], [], Today).Lowest);
    }

    [Fact]
    public void An_order_is_approved_only_within_an_approved_limit_of_the_role_vessel_and_currency()
    {
        Guid ship = Guid.NewGuid(); var limits = new PurchaseLimitContent("FICTIONAL", Why, [new("master", null, "EUR", "100"), new("master", ship, "EUR", "50")]); Assert.Empty(PurchaseLimitPolicy.Validate(limits));
        Assert.Equal("approval_limits_not_configured", PurchaseLimitPolicy.Refusal(null, ["master"], ship, new(1, "EUR")));
        Assert.Null(PurchaseLimitPolicy.Refusal(limits, ["master"], ship, new(50, "EUR"))); Assert.Equal("approval_limit_exceeded", PurchaseLimitPolicy.Refusal(limits, ["master"], ship, new(50.0001m, "EUR")));
        Assert.Null(PurchaseLimitPolicy.Refusal(limits, ["master"], Guid.NewGuid(), new(100, "EUR")));
        Assert.Equal("approval_limit_not_granted", PurchaseLimitPolicy.Refusal(limits, ["master"], ship, new(1, "USD"))); Assert.Equal("approval_limit_not_granted", PurchaseLimitPolicy.Refusal(limits, ["crew-oow"], ship, new(1, "EUR")));
        Assert.Contains("limits", PurchaseLimitPolicy.Validate(limits with { Limits = [limits.Limits[0], limits.Limits[0]] }));
        Assert.Contains("limits[0].role", PurchaseLimitPolicy.Validate(limits with { Limits = [new("nobody", null, "EUR", "1")] }));
        Assert.Equal("separation_of_duties", PurchaseLimitPolicy.DecisionRefusal("DRAFT", "APPROVE", Why, Writer, [Writer])); Assert.Null(PurchaseLimitPolicy.DecisionRefusal("DRAFT", "APPROVE", Why, Other, [Writer]));
        Assert.Equal("limits_synthetic", PurchaseLimitPolicy.DecisionRefusal("DRAFT", "APPROVE", Why, Other, [], true));
    }

    [Fact]
    public void An_order_keeps_author_and_approver_apart_and_a_revision_needs_a_new_approval()
    {
        Assert.Equal("separation_of_duties", PurchasePolicy.Order(PurchasePolicy.Submitted, "APPROVE", null, Writer, [Writer], null).Refusal);
        Assert.Equal("approval_limit_exceeded", PurchasePolicy.Order(PurchasePolicy.Submitted, "APPROVE", null, Other, [Writer], "approval_limit_exceeded").Refusal);
        Assert.Equal(PurchasePolicy.Approved, PurchasePolicy.Order(PurchasePolicy.Submitted, "APPROVE", null, Other, [Writer], null).To);
        Assert.Equal("invalid_state", PurchasePolicy.Order(PurchasePolicy.Submitted, "ISSUE", null, Other, [], null).Refusal);
        Assert.Equal(PurchasePolicy.Draft, PurchasePolicy.Order(PurchasePolicy.Issued, "REVISE", Why, Writer, [], null).To);
        Assert.Equal("order_has_receipts", PurchasePolicy.Order(PurchasePolicy.PartlyReceived, "REVISE", Why, Writer, [], null).Refusal);
        Assert.Equal(PurchasePolicy.Closed, PurchasePolicy.Order(PurchasePolicy.PartlyReceived, "CLOSE", Why, Writer, [], null).To);
    }

    [Fact]
    public void A_receipt_explains_partial_over_and_damaged_goods()
    {
        Assert.Equal((10m, 0m, 10m, 0), Read(PurchasePolicy.ReceiptLine(10, 0, "10", null, null, null)));
        Assert.Equal("discrepancy_reason_required", PurchasePolicy.ReceiptLine(10, 0, "4", null, null, null).Refusal); Assert.Equal([PurchasePolicy.Partial], PurchasePolicy.ReceiptLine(10, 0, "4", null, "PARTIAL_DELIVERY", null).Discrepancies);
        Assert.Equal([PurchasePolicy.Over], PurchasePolicy.ReceiptLine(10, 8, "3", null, "OVER_DELIVERY", null).Discrepancies);
        var broken = PurchasePolicy.ReceiptLine(10, 0, "10", "2", "DAMAGED_IN_TRANSIT", null); Assert.Equal(8, broken.Accepted); Assert.Equal([PurchasePolicy.Damaged, PurchasePolicy.Partial], broken.Discrepancies);
        Assert.Equal("invalid_quantity", PurchasePolicy.ReceiptLine(10, 0, "1", "2", "OTHER", Why).Refusal); Assert.Equal("reason_required", PurchasePolicy.ReceiptLine(10, 0, "1", null, "OTHER", null).Refusal);
        PurchasePolicy.LineMatch open = new(1, 10, 8, new(2, "EUR")), full = new(2, 1, 1, new(2, "EUR"));
        Assert.Equal(new Money(16, "EUR"), open.AcceptedValue); Assert.Equal(PurchasePolicy.PartlyReceived, PurchasePolicy.ReceivedState([open, full])); Assert.Equal(PurchasePolicy.Received, PurchasePolicy.ReceivedState([full]));
        static (decimal, decimal, decimal, int) Read(PurchasePolicy.ReceiptCheck c) => (c.Received, c.Damaged, c.Accepted, c.Discrepancies.Length);
    }

    [Fact]
    public void A_linked_spare_takes_the_ledger_balance_and_counts_unposted_work_order_use_once()
    {
        var linked = DateTimeOffset.UnixEpoch.AddDays(10); Guid posted = Guid.NewGuid(), open = Guid.NewGuid();
        var spare = new CriticalSpareContent(new("FICT-1", "FICTIONAL seal", "pcs", "CRITICAL_DECLARED", null, "2", null), new("99", DateTimeOffset.UnixEpoch));
        SpareConsumption[] use = [new(posted, "1", linked.AddDays(1)), new(open, "2", linked.AddDays(1)), new(Guid.NewGuid(), "5", linked.AddDays(-1))];
        var (content, consumption) = CriticalSparePolicy.WithLedger(spare, use, 5, linked, new HashSet<Guid> { posted }); Assert.Equal("3", CriticalSparePolicy.Project(content, consumption).Projected);
        Assert.Equal("STOCK_UNKNOWN", CriticalSparePolicy.Project(CriticalSparePolicy.WithLedger(spare, use, null, linked, new HashSet<Guid>()).Content, use).State);
    }

    [Fact]
    public void Buying_rights_belong_to_the_technical_module_and_both_approvals_are_decisions()
    {
        foreach (var p in new[] { PurchasePolicy.RequestApprovePermission, PurchasePolicy.OrderApprovePermission }) { Assert.True(MembershipRoleBundles.IsDecisionAuthority(p)); Assert.Equal(("technical", AccessLevel.Approve), TenantRolePolicy.Classify(p)); }
        Assert.Equal(("technical", AccessLevel.View), TenantRolePolicy.Classify(StockPolicy.ReadPermission)); Assert.Equal(("technical", AccessLevel.Create), TenantRolePolicy.Classify(PurchasePolicy.BuyPermission));
        Assert.DoesNotContain(MembershipRoleBundles.All, b => b.Permissions.Any(p => p.StartsWith("purchase.", StringComparison.Ordinal) || p.StartsWith("stock.", StringComparison.Ordinal) || p.StartsWith("supplier.", StringComparison.Ordinal)));
    }
}
