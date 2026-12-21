using Poseidon.Domain;
using Xunit;

namespace Poseidon.Domain.Tests;

// NP-13: budgets, invoices, three-way match, payments and supplier portal links, without a database.
[Trait("Requirement", "NP-13")]
public sealed class FinancePolicyTests
{
    private const string Why = "FICTIONAL recorded reason";
    private static readonly Guid Recorder = Guid.NewGuid(), Approver = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 12, 20);
    private static readonly Dictionary<int, PurchasePolicy.LineMatch> Order = new() { [1] = new(1, 10, 8, new Money(100, "EUR")) };

    [Fact]
    public void Undecided_tolerance_makes_a_difference_unknown_and_an_exact_match_still_matches()
    {
        Assert.Equal(FinancePolicy.Matched, FinancePolicy.Match("EUR", "EUR", [new(1, 1, 100, 8)], Order, new Dictionary<int, decimal>(), null, null).State);
        var price = FinancePolicy.Match("EUR", "EUR", [new(1, 1, 101, 8)], Order, new Dictionary<int, decimal>(), null, null);
        Assert.Equal(FinancePolicy.MatchUnknown, price.State); Assert.Contains("price_differs_tolerance_unknown", price.Lines[0].Findings);
        var quantity = FinancePolicy.Match("EUR", "EUR", [new(1, 1, 100, 9)], Order, new Dictionary<int, decimal>(), null, null);
        Assert.Equal(FinancePolicy.MatchUnknown, quantity.State); Assert.Contains("quantity_above_receipt_tolerance_unknown", quantity.Lines[0].Findings);
    }

    [Fact]
    public void An_approved_tolerance_separates_within_tolerance_from_mismatch()
    {
        Assert.Equal(FinancePolicy.WithinTolerance, FinancePolicy.Match("EUR", "EUR", [new(1, 1, 102, 8)], Order, new Dictionary<int, decimal>(), 2, 0).State);
        Assert.Equal(FinancePolicy.Mismatch, FinancePolicy.Match("EUR", "EUR", [new(1, 1, 103, 8)], Order, new Dictionary<int, decimal>(), 2, 0).State);
        // Quantities already invoiced on another invoice of the same order line count against the accepted quantity.
        Assert.Equal(FinancePolicy.Mismatch, FinancePolicy.Match("EUR", "EUR", [new(1, 1, 100, 4)], Order, new Dictionary<int, decimal> { [1] = 5 }, 0, 10).State);
        Assert.Equal(FinancePolicy.WithinTolerance, FinancePolicy.Match("EUR", "EUR", [new(1, 1, 100, 4)], Order, new Dictionary<int, decimal> { [1] = 4.8m }, 0, 10).State);
    }

    [Fact]
    public void A_line_off_the_order_or_in_another_currency_is_a_mismatch_and_no_order_is_not_applicable()
    {
        Assert.Equal(FinancePolicy.Mismatch, FinancePolicy.Match("EUR", "EUR", [new(1, 7, 100, 1)], Order, new Dictionary<int, decimal>(), 5, 5).State);
        Assert.Contains("currency_differs", FinancePolicy.Match("USD", "EUR", [new(1, 1, 100, 8)], Order, new Dictionary<int, decimal>(), 5, 5).Lines[0].Findings);
        Assert.Equal(FinancePolicy.NotApplicable, FinancePolicy.Match("EUR", null, [new(1, null, 100, 1)], Order, new Dictionary<int, decimal>(), null, null).State);
    }

    [Fact]
    public void The_recorder_or_the_same_person_under_another_account_never_approves_for_payment()
    {
        FinancePolicy.Step Approve(Guid actor, bool shares, string match, string? reason = null) => FinancePolicy.Invoice(FinancePolicy.Submitted, "APPROVE", reason, actor, [Recorder], shares ? FinanceSecondPerson.Same : null, [], match, false);
        Assert.Equal("separation_of_duties", Approve(Recorder, false, FinancePolicy.Matched).Refusal);
        Assert.Equal("separation_of_duties", Approve(Approver, true, FinancePolicy.Matched).Refusal);
        Assert.Equal("match_tolerance_not_configured", Approve(Approver, false, FinancePolicy.MatchUnknown).Refusal);
        Assert.Equal("match_override_reason_required", Approve(Approver, false, FinancePolicy.Mismatch).Refusal);
        Assert.Equal(FinancePolicy.Approved, Approve(Approver, false, FinancePolicy.Mismatch, Why).To);
        Assert.Equal(FinancePolicy.Approved, Approve(Approver, false, FinancePolicy.NotApplicable).To);
    }

    private static FinancePolicy.Step Step(string state, string action, string? reason, string[] missing, bool paid) => FinancePolicy.Invoice(state, action, reason, Approver, [Recorder], null, missing, FinancePolicy.Matched, paid);

    [Fact]
    public void A_draft_may_be_incomplete_but_is_not_submitted_and_a_paid_invoice_is_not_cancelled()
    {
        var empty = new InvoiceContent(null, null, null, null, null, null, "EUR", null, null, null, []);
        Assert.Equal(["supplier", "external_number", "issued_on", "due_on", "lines"], FinancePolicy.Missing(FinancePolicy.Purchase, empty));
        Assert.Empty(FinancePolicy.Validate(FinancePolicy.Purchase, empty, out _));
        Assert.Equal("required_fields_missing", Step(FinancePolicy.Draft, "SUBMIT", null, ["supplier"], false).Refusal);
        Assert.Equal("invoice_has_payments", Step(FinancePolicy.Approved, "CANCEL", Why, [], true).Refusal);
        Assert.Equal("reason_required", Step(FinancePolicy.Submitted, "REJECT", null, [], false).Refusal);
        Assert.Equal(FinancePolicy.Cancelled, Step(FinancePolicy.Approved, "CANCEL", Why, [], false).To);
    }

    [Fact]
    public void Invoice_lines_are_priced_in_minor_units_and_a_sales_invoice_names_no_supplier()
    {
        var content = new InvoiceContent(Guid.NewGuid(), null, null, "FICT-1", Today, Today, "EUR", null, null, null, [new("FICTIONAL item", "3", "0.3333", "0.13", null)]);
        Assert.Empty(FinancePolicy.Validate(FinancePolicy.Purchase, content, out var lines));
        Assert.Equal(1.00m, lines[0].Amount); Assert.Equal(0.13m, lines[0].Tax);
        // A tax amount finer than a cent is refused, not rounded.
        Assert.True(FinancePolicy.HasPrecisionError(FinancePolicy.Validate(FinancePolicy.Purchase, content with { Lines = [new("FICTIONAL item", "3", "0.3333", "0.125", null)] }, out _)));
        Assert.Contains("supplierId", FinancePolicy.Validate(FinancePolicy.Sales, content, out _).Keys);
        Assert.Contains("dueOn", FinancePolicy.Validate(FinancePolicy.Purchase, content with { DueOn = Today.AddDays(-1) }, out _).Keys);
    }

    [Fact]
    public void A_budget_author_never_approves_it_and_a_return_needs_a_reason()
    {
        Assert.Equal("separation_of_duties", FinancePolicy.Budget(FinancePolicy.Submitted, "APPROVE", null, Recorder, [Recorder], true).Refusal);
        Assert.Equal(FinancePolicy.Approved, FinancePolicy.Budget(FinancePolicy.Submitted, "APPROVE", null, Approver, [Recorder], true).To);
        Assert.Equal("reason_required", FinancePolicy.Budget(FinancePolicy.Submitted, "RETURN", null, Approver, [Recorder], true).Refusal);
        Assert.Equal("required_fields_missing", FinancePolicy.Budget(FinancePolicy.Draft, "SUBMIT", null, Recorder, [Recorder], false).Refusal);
    }

    [Fact]
    public void Utilisation_is_unknown_when_a_part_has_no_recorded_rate_never_zero()
    {
        var known = FinancePolicy.Use(1000, [new Money(200, "EUR")], [(new Money(300, "EUR"), Today)], "EUR", [], Today);
        Assert.Equal(500, known.Remaining); Assert.Equal(50, known.Percent);
        var unknown = FinancePolicy.Use(1000, [new Money(200, "USD")], [(new Money(300, "EUR"), Today)], "EUR", [], Today);
        Assert.Null(unknown.Committed); Assert.Null(unknown.Remaining); Assert.Null(unknown.Percent); Assert.Equal(1, unknown.Unconverted);
        var rate = new PurchasePolicy.RecordedRate(Guid.NewGuid(), "USD", "EUR", 0.5m, Today.AddDays(-1), DateTimeOffset.UnixEpoch);
        Assert.Equal(100, FinancePolicy.Use(1000, [new Money(200, "USD")], [], "EUR", [rate], Today).Committed);
    }

    [Fact]
    public void A_payment_needs_an_approved_invoice_its_currency_and_no_more_than_is_outstanding()
    {
        Assert.Equal("invoice_not_approved", FinancePolicy.PaymentRefusal(FinancePolicy.Submitted, "EUR", 100, "EUR", 10, Today, Today, "CASH", null));
        Assert.Equal("currency_mismatch", FinancePolicy.PaymentRefusal(FinancePolicy.Approved, "EUR", 100, "USD", 10, Today, Today, "CASH", null));
        Assert.Equal("payment_exceeds_outstanding", FinancePolicy.PaymentRefusal(FinancePolicy.Approved, "EUR", 100, "EUR", 100.01m, Today, Today, "CASH", null));
        Assert.Equal("payment_date_in_future", FinancePolicy.PaymentRefusal(FinancePolicy.Approved, "EUR", 100, "EUR", 10, Today.AddDays(1), Today, "CASH", null));
        Assert.Equal("invalid_request", FinancePolicy.PaymentRefusal(FinancePolicy.Approved, "EUR", 100, "EUR", 10, Today, Today, "WIRE_MAGIC", null));
        Assert.Null(FinancePolicy.PaymentRefusal(FinancePolicy.Approved, "EUR", 100, "EUR", 100, Today, Today, "BANK_TRANSFER", "FICT-REF"));
        Assert.Equal(FinancePolicy.PartlyPaid, FinancePolicy.PaymentState(100, 40)); Assert.Equal(FinancePolicy.Paid, FinancePolicy.PaymentState(100, 100)); Assert.Equal(FinancePolicy.Unpaid, FinancePolicy.PaymentState(100, 0));
    }

    [Fact]
    public void Settings_never_default_a_tolerance_and_bound_the_portal_lifetime()
    {
        Assert.Empty(FinancePolicy.Validate(new FinanceSettingContent("FICTIONAL settings", "FICTIONAL basis", null, null, null, null)));
        Assert.Contains("portalLinkDays", FinancePolicy.Validate(new FinanceSettingContent("FICTIONAL settings", "FICTIONAL basis", null, null, null, 91)).Keys);
        Assert.Contains("priceTolerancePercent", FinancePolicy.Validate(new FinanceSettingContent("FICTIONAL settings", "FICTIONAL basis", null, "-1", null, null)).Keys);
        Assert.Null(FinancePolicy.Percent(null));
    }

    [Fact]
    public void A_portal_token_keeps_only_a_hash_names_its_tenant_and_rejects_anything_malformed()
    {
        var tenant = Guid.NewGuid(); var (token, hash) = FinancePolicy.NewToken(tenant);
        Assert.True(FinancePolicy.TryParse(token, out var parsedTenant, out var secret)); Assert.Equal(tenant, parsedTenant);
        Assert.Equal(hash, FinancePolicy.Hash(secret)); Assert.DoesNotContain(secret, hash, StringComparison.Ordinal); Assert.Equal(64, hash.Length);
        Assert.NotEqual(token, FinancePolicy.NewToken(tenant).Token);
        foreach (var bad in new[] { null, "", token + "x", token.Replace("psp.", "abc."), $"psp.{Guid.Empty:N}.{secret}", token.Replace('.', ',') })
            Assert.False(FinancePolicy.TryParse(bad, out _, out _));
        var now = DateTimeOffset.UnixEpoch.AddDays(10);
        Assert.True(FinancePolicy.Usable(now.AddSeconds(1), null, now)); Assert.False(FinancePolicy.Usable(now, null, now)); Assert.False(FinancePolicy.Usable(now.AddDays(1), now, now));
    }

    [Fact]
    public void A_portal_submission_is_decided_once_and_a_decline_gives_a_reason()
    {
        Assert.Null(FinancePolicy.DecisionRefusal(FinancePolicy.Received, "ACCEPT", null));
        Assert.Equal("reason_required", FinancePolicy.DecisionRefusal(FinancePolicy.Received, "DECLINE", null));
        Assert.Equal("invalid_state", FinancePolicy.DecisionRefusal(FinancePolicy.Accepted, "DECLINE", Why));
        Assert.Equal("invalid_request", FinancePolicy.DecisionRefusal(FinancePolicy.Received, "MAYBE", null));
    }

    [Fact]
    public void The_second_person_is_a_person_and_unlinked_accounts_fail_closed()
    {
        Guid personA = Guid.NewGuid(), personB = Guid.NewGuid();
        // Two accounts of one person.
        Assert.Equal(FinanceSecondPerson.Same, FinanceSecondPerson.Check(Approver, true, [personA], new Dictionary<Guid, Guid[]> { [Recorder] = [personA] }));
        // The decider writes too.
        Assert.Equal(FinanceSecondPerson.Same, FinanceSecondPerson.Check(Recorder, true, [personA], new Dictionary<Guid, Guid[]> { [Recorder] = [personA] }));
        // Unlinked decider, unlinked writer.
        Assert.Equal(FinanceSecondPerson.DeciderUnlinked, FinanceSecondPerson.Check(Approver, false, [], new Dictionary<Guid, Guid[]> { [Recorder] = [personA] }));
        Assert.Equal(FinanceSecondPerson.DeciderUnlinked, FinanceSecondPerson.Check(Approver, false, [personB], new Dictionary<Guid, Guid[]> { [Recorder] = [personA] }));
        Assert.Equal(FinanceSecondPerson.WriterUnlinked, FinanceSecondPerson.Check(Approver, true, [personB], new Dictionary<Guid, Guid[]> { [Recorder] = [] }));
        // Different linked persons.
        Assert.Null(FinanceSecondPerson.Check(Approver, true, [personB], new Dictionary<Guid, Guid[]> { [Recorder] = [personA] }));
        // The person refusal reaches the approval of invoices and budgets.
        Assert.Equal(FinanceSecondPerson.WriterUnlinked, FinancePolicy.Invoice(FinancePolicy.Submitted, "APPROVE", null, Approver, [Recorder], FinanceSecondPerson.WriterUnlinked, [], FinancePolicy.Matched, false).Refusal);
        Assert.Equal(FinanceSecondPerson.DeciderUnlinked, FinancePolicy.Budget(FinancePolicy.Submitted, "APPROVE", null, Approver, [Recorder], true, FinanceSecondPerson.DeciderUnlinked).Refusal);
    }

    [Fact]
    public void The_fictional_demo_budget_is_never_submitted_or_approved_unchanged()
    {
        Assert.Equal("budget_synthetic", FinancePolicy.Budget(FinancePolicy.Draft, "SUBMIT", null, Recorder, [], true, null, synthetic: true).Refusal);
        Assert.Equal("budget_synthetic", FinancePolicy.Budget(FinancePolicy.Submitted, "APPROVE", null, Approver, [Recorder], true, null, synthetic: true).Refusal);
    }

    [Theory]
    [InlineData("10.00", "EUR", true)] [InlineData("0.001", "EUR", false)] [InlineData("1.5", "JPY", false)] [InlineData("1", "JPY", true)] [InlineData("1.001", "KWD", true)] [InlineData("1.0001", "KWD", false)] [InlineData("1", "XXQ", false)]
    public void An_amount_carries_at_most_the_minor_unit_of_its_currency(string amount, string currency, bool fits) =>
        Assert.Equal(fits, FinancePolicy.FitsCurrency(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), currency));

    [Fact]
    public void Too_precise_amounts_are_refused_with_their_own_code()
    {
        Assert.Equal(FinancePolicy.PrecisionCode, FinancePolicy.PaymentRefusal(FinancePolicy.Approved, "EUR", 100, "EUR", 0.001m, Today, Today, "CASH", null));
        Assert.True(FinancePolicy.HasPrecisionError(FinancePolicy.Validate(new BudgetContent("FICTIONAL", 2027, "CC", "EUR", null, [new(1, "FICT", "0.001")]))));
        var invoice = new InvoiceContent(null, null, null, null, null, null, "EUR", null, null, null, [new("FICTIONAL", "1", "1", "0.001", null)]);
        Assert.True(FinancePolicy.HasPrecisionError(FinancePolicy.Validate(FinancePolicy.Purchase, invoice, out _)));
    }
}
