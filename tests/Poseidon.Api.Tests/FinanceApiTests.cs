using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Poseidon.Api;
using Poseidon.Domain;
using Poseidon.Persistence;
using Poseidon.Persistence.Seeding;
using Xunit;

namespace Poseidon.Api.Tests;

// NP-13 budgets, invoices, three-way match, payments and the supplier portal over the real host and an owned PostgreSQL; synthetic people and FICTIONAL content only.
public sealed partial class DirectoryWorkspaceTests
{
    private static readonly string[] FinanceRights = [.. FinancePolicy.Permissions];
    // A person with exactly these finance rights; finance rights of the previous person are dropped first.
    private async Task Accountant(IServiceProvider services, HttpClient c, Guid actor, params string[] permissions)
    {
        var settings = services.GetRequiredService<FederationSettings>(); var m = settings.Memberships[0];
        settings.Memberships[0] = m with { Permissions = [.. m.Permissions.Where(p => !FinanceRights.Contains(p))] };
        await Buyer(services, c, actor, permissions);
    }
    private static InvoiceContent Bill(Guid supplier, Guid? order, string number, string price, string quantity = "5", string currency = "EUR") =>
        new(supplier, order, null, number, UtcToday, UtcToday.AddDays(30), currency, "KURGUSAL-ENGINE", null, null, [new("FICTIONAL filter", quantity, price, null, order == null ? null : 1)]);
    private Task<HttpResponseMessage> SaveInvoice(HttpClient c, Guid id, uint version, InvoiceContent content, string kind = "PURCHASE") =>
        Send(c, $"finance/invoices/{id}{AtVessel}", new InvoiceSaveCommand(version, kind, content), update: true);
    private Task<HttpResponseMessage> InvoiceStep(HttpClient c, InvoiceDto i, string action, string? reason = null) =>
        Send(c, $"finance/invoices/{i.Id}/steps{AtVessel}", new FinanceStepCommand(i.Version, action, reason));
    // QA NP-13: accounts linked to one fresh person through approved HR links, as the HR screens make them (first Active, further ones Ended).
    private async Task OnePerson(params Guid[] accounts)
    {
        await using var db = Db(); var tenant = SeedVessel.TenantId; var now = DateTimeOffset.UtcNow; var person = Guid.NewGuid();
        db.Persons.Add(new() { TenantId = tenant, Id = person });
        foreach (var (account, index) in accounts.Select((a, i) => (a, i)))
        {
            var employment = Guid.NewGuid();
            db.Employments.Add(new() { TenantId = tenant, Id = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, EmployeeNo = "SYN-" + employment.ToString("N")[..8], EmploymentType = "Employee",
                StartAt = now.AddDays(-30), CreatedBy = "synthetic-test", CreatedAt = now });
            db.HrPersonAccounts.Add(new() { TenantId = tenant, Id = Guid.NewGuid(), EmploymentId = employment, PersonId = person, LegalEntityId = SeedVessel.CompanyId, AccountId = account, State = index == 0 ? "Active" : "Ended",
                Authors = ["synthetic-test"], CreatedBy = "synthetic-test", CreatedAt = now, ApprovedBy = "synthetic-approver", ApprovedAt = now,
                EndedBy = index == 0 ? null : "synthetic-approver", EndedAt = index == 0 ? null : now });
        }
        await db.SaveChangesAsync(Ct);
    }
    // Finance settings written by one person and approved by another (both linked to their own person).
    private async Task FinanceSettings(IServiceProvider services, HttpClient c, string? price, string? quantity, int? days, string? baseCurrency = null)
    {
        Guid author = Guid.NewGuid(), decider = Guid.NewGuid(); await OnePerson(author); await OnePerson(decider);
        var id = Guid.NewGuid(); await Accountant(services, c, author, RulePermissions);
        var set = await RiskOk<FinanceSettingSetDto>(await Send(c, $"finance/settings/{id}", new FinanceSettingSaveCommand(0, new("FICTIONAL finance settings", BuyWhy, baseCurrency, price, quantity, days)), update: true));
        await AssertCode(await Send(c, $"finance/settings/{id}/decision", new FinanceSettingDecisionCommand(set.Version, "APPROVE", BuyWhy)), HttpStatusCode.Forbidden, "separation_of_duties");
        await Accountant(services, c, decider, RulePermissions);
        Assert.Equal(CompanyRulePolicy.Approved, (await RiskOk<FinanceSettingSetDto>(await Send(c, $"finance/settings/{id}/decision", new FinanceSettingDecisionCommand(set.Version, "APPROVE", BuyWhy)))).State);
    }
    // An order of five pieces at ten EUR, issued and fully received.
    private async Task<(Deal Deal, OrderDto Order)> Received(IServiceProvider services, HttpClient c)
    {
        var d = await Awarded(services, c, "5", "10"); await Limits(services, c, "200"); await AsBuyer(services, c, d.Buyer); var order = await Issued(services, c, d, await Submitted(c, d, "5"));
        await AsKeeper(services, c, d.Keeper); order = await RiskOk<OrderDto>(await Receive(c, order, d.Store, "5", reason: null)); Assert.Equal("RECEIVED", order.State);
        return (d, order);
    }

    [Fact]
    [Trait("Requirement", "NP-13")]
    public async Task An_invoice_is_matched_to_order_and_receipt_and_its_recorder_never_approves_it_for_payment()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var (d, order) = await Received(services, c);
        Guid recorder = Guid.NewGuid(), approver = Guid.NewGuid(), cashier = Guid.NewGuid(), recordersOther = Guid.NewGuid(); await OnePerson(recorder, recordersOther); await OnePerson(approver);
        await Accountant(services, c, recorder, "finance.read", "finance.invoice.write", "finance.invoice.approve");
        // An incomplete draft is kept; it is not recorded until complete.
        var id = Guid.NewGuid(); var draft = await RiskOk<InvoiceDto>(await SaveInvoice(c, id, 0, Bill(d.Supplier, order.Id, "FICT-INV-1", "10.10") with { DueOn = null }));
        Assert.Equal(["due_on"], draft.Missing); await AssertCode(await InvoiceStep(c, draft, "SUBMIT"), HttpStatusCode.UnprocessableEntity, "required_fields_missing");
        draft = await RiskOk<InvoiceDto>(await SaveInvoice(c, id, draft.Version, Bill(d.Supplier, order.Id, "FICT-INV-1", "10.10")));
        var sent = await RiskOk<InvoiceDto>(await InvoiceStep(c, draft, "SUBMIT")); Assert.Equal(FinancePolicy.Submitted, sent.State);
        // The same supplier number twice is refused.
        await AssertCode(await SaveInvoice(c, Guid.NewGuid(), 0, Bill(d.Supplier, order.Id, "FICT-INV-1", "10")), HttpStatusCode.Conflict, "duplicate_invoice");
        // The recorder holds the approve right and still is refused.
        Assert.Equal("separation_of_duties", sent.Steps.Single(s => s.Action == "APPROVE").Refusal);
        await AssertCode(await InvoiceStep(c, sent, "APPROVE"), HttpStatusCode.Forbidden, "separation_of_duties");
        // The second person is a person: another account of the recorder is refused, and an approver without an approved HR link is refused.
        await Accountant(services, c, recordersOther, "finance.read", "finance.invoice.approve");
        Assert.Equal("separation_of_duties", (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!.Steps.Single(s => s.Action == "APPROVE").Refusal);
        await AssertCode(await InvoiceStep(c, sent, "APPROVE", BuyWhy), HttpStatusCode.Forbidden, "separation_of_duties");
        await Accountant(services, c, Guid.NewGuid(), "finance.read", "finance.invoice.approve");
        Assert.Equal("person_link_required_to_decide", (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!.Steps.Single(s => s.Action == "APPROVE").Refusal);
        await AssertCode(await InvoiceStep(c, sent, "APPROVE", BuyWhy), HttpStatusCode.Conflict, "person_link_required_to_decide");
        // No approved tolerance: the price difference is UNKNOWN, never OK, and nobody approves it for payment.
        await Accountant(services, c, approver, "finance.read", "finance.invoice.approve");
        sent = (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!; Assert.Equal(FinancePolicy.MatchUnknown, sent.Match.State); Assert.Null(sent.Match.PriceTolerancePercent);
        // Without purchase.price.read the ordered price is withheld, never zero.
        Assert.True(sent.Match.PricesHidden); Assert.Null(sent.Match.Lines[0].OrderedPrice);
        await Accountant(services, c, approver, "finance.read", "finance.invoice.approve", "purchase.price.read");
        sent = (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!; Assert.False(sent.Match.PricesHidden); Assert.Equal("10", sent.Match.Lines[0].OrderedPrice);
        await AssertCode(await InvoiceStep(c, sent, "APPROVE"), HttpStatusCode.UnprocessableEntity, "match_tolerance_not_configured");
        // With an approved tolerance of 0.5 % the 1 % difference is a mismatch that needs a written reason.
        await FinanceSettings(services, c, "0.5", "0", null); await Accountant(services, c, approver, "finance.read", "finance.invoice.approve");
        sent = (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!; Assert.Equal(FinancePolicy.Mismatch, sent.Match.State);
        await AssertCode(await InvoiceStep(c, sent, "APPROVE"), HttpStatusCode.UnprocessableEntity, "match_override_reason_required");
        var approved = await RiskOk<InvoiceDto>(await InvoiceStep(c, sent, "APPROVE", BuyWhy)); Assert.Equal((FinancePolicy.Approved, FinancePolicy.Mismatch, BuyWhy), (approved.State, approved.ApprovedMatch, approved.OverrideReason));
        Assert.Equal("50.50", approved.Total); Assert.Equal(FinancePolicy.Unpaid, approved.PaymentState);

        // Payments: never more than is outstanding, in the invoice currency, not in the future; a reversal is a new row.
        Task<HttpResponseMessage> Pay(InvoiceDto i, string amount, string currency = "EUR", DateOnly? on = null, Guid? reverses = null, string? reason = null) =>
            Send(c, $"finance/invoices/{i.Id}/payments{AtVessel}", new PaymentCommand(i.Version, amount, currency, on ?? UtcToday, "BANK_TRANSFER", "FICT-REF", reverses, reason));
        await AssertCode(await Pay(approved, "10"), HttpStatusCode.Forbidden, "permission_denied");
        await Accountant(services, c, cashier, "finance.read", "finance.payment.write");
        await AssertCode(await Pay(approved, "50.51"), HttpStatusCode.UnprocessableEntity, "payment_exceeds_outstanding");
        await AssertCode(await Pay(approved, "0.001"), HttpStatusCode.UnprocessableEntity, FinancePolicy.PrecisionCode);
        await AssertCode(await Pay(approved, "10", "USD"), HttpStatusCode.UnprocessableEntity, "currency_mismatch");
        var partly = await RiskOk<InvoiceDto>(await Pay(approved, "20.50")); Assert.Equal((FinancePolicy.PartlyPaid, "30.00"), (partly.PaymentState, partly.Outstanding));
        var reversed = await RiskOk<InvoiceDto>(await Pay(partly, "-20.50", reverses: partly.Payments[0].Id, reason: BuyWhy)); Assert.Equal(FinancePolicy.Unpaid, reversed.PaymentState); Assert.Equal(2, reversed.Payments.Length);
        await AssertCode(await Pay(reversed, "-20.50", reverses: partly.Payments[0].Id, reason: BuyWhy), HttpStatusCode.Conflict, "payment_already_reversed");
        // A reversed payment is still a payment row: the screen says what the server says, cancel is refused.
        await Accountant(services, c, approver, "finance.read", "finance.invoice.approve");
        var hint = (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!; Assert.Equal("invoice_has_payments", hint.Steps.Single(s => s.Action == "CANCEL").Refusal);
        await AssertCode(await InvoiceStep(c, hint, "CANCEL", BuyWhy), HttpStatusCode.Conflict, "invoice_has_payments");
        await Accountant(services, c, cashier, "finance.read", "finance.payment.write"); reversed = (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{id}{AtVessel}", Ct))!;
        var paid = await RiskOk<InvoiceDto>(await Pay(reversed, "50.50")); Assert.Equal(FinancePolicy.Paid, paid.PaymentState);
        // A paid invoice is not cancelled; payments cannot be rewritten, neither through the product nor in the database.
        await Accountant(services, c, approver, "finance.read", "finance.invoice.approve"); await AssertCode(await InvoiceStep(c, paid, "CANCEL", BuyWhy), HttpStatusCode.Conflict, "invoice_has_payments");
        var payment = paid.Payments[0].Id; await using var db = Db(); var row = await db.Payments.SingleAsync(p => p.Id == payment, Ct); row.Amount = 1; await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
        await Assert.ThrowsAnyAsync<Exception>(() => Sql($"UPDATE finance.\"Payments\" SET \"Amount\"=1 WHERE \"Id\"='{payment:D}'")); await Assert.ThrowsAnyAsync<Exception>(() => Sql($"DELETE FROM finance.\"Invoices\" WHERE \"Id\"='{id:D}'"));
        Assert.Contains(paid.History, e => e.Action == "PAYMENT");
    }

    [Fact]
    [Trait("Requirement", "NP-13")]
    public async Task A_budget_is_approved_by_another_person_and_shows_unknown_rather_than_zero_for_foreign_spend()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; Guid author = Guid.NewGuid(), approver = Guid.NewGuid(); await OnePerson(author); await OnePerson(approver);
        await Accountant(services, c, author, "finance.read", "finance.budget.write", "finance.budget.approve"); var id = Guid.NewGuid(); var year = UtcToday.Year;
        var content = new BudgetContent("FICTIONAL engine budget", year, "FICT-CC-" + id.ToString("N")[..6].ToUpperInvariant(), "EUR", null, [new(1, "FICT-SPARES", "1000"), new(2, "FICT-SERVICE", "500")]);
        var draft = await RiskOk<BudgetDto>(await Send(c, $"finance/budgets/{id}{AtVessel}", new BudgetSaveCommand(0, content), update: true)); Assert.Equal("1500.00", draft.Total);
        Assert.Contains("lines[0].amount", await Refused(await Send(c, $"finance/budgets/{id}{AtVessel}", new BudgetSaveCommand(draft.Version, content with { Lines = [new(1, "FICT", "-1")] }), update: true)));
        // An amount finer than the minor unit of the currency is refused before it reaches the database.
        await AssertCode(await Send(c, $"finance/budgets/{id}{AtVessel}", new BudgetSaveCommand(draft.Version, content with { Lines = [new(1, "FICT", "0.001")] }), update: true), HttpStatusCode.UnprocessableEntity, FinancePolicy.PrecisionCode);
        // A second open version of the same year, cost centre and vessel is refused.
        await AssertCode(await Send(c, $"finance/budgets/{Guid.NewGuid()}{AtVessel}", new BudgetSaveCommand(0, content), update: true), HttpStatusCode.Conflict, "budget_version_open");
        var sent = await RiskOk<BudgetDto>(await Send(c, $"finance/budgets/{id}/steps{AtVessel}", new FinanceStepCommand(draft.Version, "SUBMIT", null)));
        await AssertCode(await Send(c, $"finance/budgets/{id}/steps{AtVessel}", new FinanceStepCommand(sent.Version, "APPROVE", null)), HttpStatusCode.Forbidden, "separation_of_duties");
        await Accountant(services, c, approver, "finance.read", "finance.budget.approve");
        var approved = await RiskOk<BudgetDto>(await Send(c, $"finance/budgets/{id}/steps{AtVessel}", new FinanceStepCommand(sent.Version, "APPROVE", null))); Assert.Equal(FinancePolicy.Approved, approved.State);
        // Committed spend comes from order prices: withheld (not zero) without purchase.price.read.
        Assert.True(approved.Use.CommittedHidden); Assert.Null(approved.Use.Committed); Assert.Null(approved.Use.Remaining); Assert.Equal("0", approved.Use.Actual);
        await Accountant(services, c, approver, "finance.read", "finance.budget.approve", "purchase.price.read");
        var priced = (await c.GetFromJsonAsync<BudgetDto>($"/api/v1/finance/budgets/{id}{AtVessel}", Ct))!.Use; Assert.False(priced.CommittedHidden); Assert.Equal(("0", "0"), (priced.Committed, priced.Actual));
        // An approved USD invoice on the same cost centre without a recorded USD/EUR rate makes the actual spend unknown, never zero.
        var supplier = Guid.NewGuid(); await Buyer(services, c, Guid.NewGuid(), "supplier.write");
        await RiskOk<SupplierDto>(await Send(c, $"purchasing/suppliers/{supplier}", new SupplierSaveCommand(0, new("FICT-" + supplier.ToString("N")[..8].ToUpperInvariant(), "FICTIONAL supplier", null, [], [], null)), update: true));
        Guid clerk = Guid.NewGuid(), payer = Guid.NewGuid(); await Accountant(services, c, clerk, "finance.read", "finance.invoice.write"); var invoice = Guid.NewGuid();
        var bill = await RiskOk<InvoiceDto>(await SaveInvoice(c, invoice, 0, Bill(supplier, null, "FICT-USD-1", "10", "1", "USD") with { CostCentre = content.CostCentre }));
        bill = await RiskOk<InvoiceDto>(await InvoiceStep(c, bill, "SUBMIT"));
        // The recorder has no approved HR link yet: nobody can tell who wrote it, so it is not approved. Linked different persons may.
        await OnePerson(payer); await Accountant(services, c, payer, "finance.read", "finance.invoice.approve");
        await AssertCode(await InvoiceStep(c, bill, "APPROVE"), HttpStatusCode.Conflict, "writer_person_link_required");
        await OnePerson(clerk); Assert.Equal(FinancePolicy.NotApplicable, (await RiskOk<InvoiceDto>(await InvoiceStep(c, bill, "APPROVE"))).ApprovedMatch);
        await Accountant(services, c, approver, "finance.read", "finance.budget.approve");
        var use = (await c.GetFromJsonAsync<BudgetDto>($"/api/v1/finance/budgets/{id}{AtVessel}", Ct))!.Use; Assert.Null(use.Actual); Assert.Null(use.Remaining); Assert.Equal(1, use.Unconverted);
        // Finance data stays behind finance rights.
        await Accountant(services, c, Guid.NewGuid(), "purchase.read"); Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync("/api/v1/finance/budgets" + AtVessel, Ct)).StatusCode);
    }

    // A request for quotation sent to the supplier of the deal and still open.
    private async Task<Guid> SentRfq(IServiceProvider services, HttpClient c, Deal d)
    {
        var requisition = Guid.NewGuid(); var path = $"purchasing/requisitions/{requisition}"; await Buyer(services, c, Guid.NewGuid(), "purchase.read", "purchase.request");
        var asked = await RiskOk<RequisitionDto>(await Send(c, path + AtVessel, new RequisitionSaveCommand(0, new("FICTIONAL stores", null, [new(d.Part, null, "2", null, UtcToday, "ROUTINE", null, null)]), null), update: true));
        asked = await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(asked.Version, "SUBMIT", null)));
        await Buyer(services, c, Guid.NewGuid(), "purchase.read", "purchase.request.approve"); await RiskOk<RequisitionDto>(await Send(c, path + "/steps" + AtVessel, new PurchaseStepCommand(asked.Version, "APPROVE", null)));
        var id = Guid.NewGuid(); await AsBuyer(services, c, Guid.NewGuid());
        var rfq = await RiskOk<RfqDto>(await Send(c, $"purchasing/rfqs/{id}{AtVessel}", new RfqSaveCommand(0, requisition, [1], [d.Supplier], null, null, null), update: true));
        await RiskOk<RfqDto>(await Send(c, $"purchasing/rfqs/{id}/steps{AtVessel}", new PurchaseStepCommand(rfq.Version, "SEND", null))); return id;
    }

    private async Task<HttpResponseMessage> Portal(WebApplicationFactory<Program> host, string path, object body, bool csrf = true)
    {
        var client = host.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
        var session = await client.GetFromJsonAsync<SessionDto>("/api/v1/auth/session", Ct);
        using var message = new HttpRequestMessage(HttpMethod.Post, "/api/v1/supplier-portal/" + path) { Content = JsonContent.Create(body) };
        if (csrf) message.Headers.Add("X-CSRF-TOKEN", session!.CsrfToken);
        return await client.SendAsync(message, Ct);
    }

    [Fact]
    [Trait("Requirement", "NP-13")]
    public async Task A_supplier_sees_only_its_own_work_through_a_revocable_link_and_nothing_counts_until_a_person_accepts_it()
    {
        await using var host = Host(); using var c = Client(host); var services = host.Services; var (d, order) = await Received(services, c);
        Guid manager = Guid.NewGuid();
        // Without an approved link lifetime no link is issued.
        await Accountant(services, c, manager, "supplier.portal.manage", "purchase.read", "supplier.write");
        Task<HttpResponseMessage> Issue(int days, Guid? supplier = null) => Send(c, "finance/portal-links", new PortalLinkIssueCommand(Guid.NewGuid(), supplier ?? d.Supplier, days, true, true, null));
        await AssertCode(await Issue(7), HttpStatusCode.UnprocessableEntity, "portal_lifetime_not_configured");
        await FinanceSettings(services, c, "1", "0", 14); await Accountant(services, c, manager, "supplier.portal.manage", "purchase.read", "supplier.write");
        Assert.Contains("days", await Refused(await Issue(15)));
        var link = await RiskOk<PortalLinkDto>(await Issue(7)); Assert.NotNull(link.Token); Assert.Equal("ACTIVE", link.State);
        // Only the hash is stored.
        await using (var db = Db()) { var row = await db.SupplierPortalLinks.SingleAsync(l => l.Id == link.Id, Ct); Assert.NotEqual(link.Token, row.TokenHash); Assert.DoesNotContain(link.Token!.Split('.')[2], row.TokenHash, StringComparison.Ordinal); }
        Assert.Null((await c.GetFromJsonAsync<PortalLinksDto>("/api/v1/finance/portal-links", Ct))!.Items.Single(l => l.Id == link.Id).Token);

        // The supplier sees its own issued order with its own prices; a malformed, unknown or tokenless request gets one neutral answer.
        var view = await Portal(host, "view", new PortalViewCommand(link.Token!)); Assert.Equal(HttpStatusCode.OK, view.StatusCode);
        var seen = (await view.Content.ReadFromJsonAsync<PortalViewDto>(Ct))!; Assert.Equal([order.Id], seen.Orders.Select(o => o.Id)); Assert.Equal("10", seen.Orders[0].Lines[0].UnitPrice);
        await AssertCode(await Portal(host, "view", new PortalViewCommand("psp." + Guid.NewGuid().ToString("N") + "." + new string('A', 43))), HttpStatusCode.Conflict, FinancePolicy.PortalUnavailable);
        await AssertCode(await Portal(host, "view", new PortalViewCommand("not-a-token")), HttpStatusCode.Conflict, FinancePolicy.PortalUnavailable);
        Assert.Equal(HttpStatusCode.Forbidden, (await Portal(host, "view", new PortalViewCommand(link.Token!), csrf: false)).StatusCode);

        // An invoice draft from the portal changes nothing until a person accepts it; the same submission twice is one receipt.
        var submission = Guid.NewGuid(); var content = new PortalInvoiceContent(order.Id, "FICT-PORTAL-1", UtcToday, UtcToday.AddDays(30), "EUR", null, [new("FICTIONAL filter", "5", "10", null, 1)]);
        var sent = await Portal(host, "invoices", new PortalInvoiceCommand(link.Token!, submission, content)); Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Portal(host, "invoices", new PortalInvoiceCommand(link.Token!, submission, content))).StatusCode);
        await AssertCode(await Portal(host, "invoices", new PortalInvoiceCommand(link.Token!, submission, content with { ExternalNumber = "FICT-OTHER" })), HttpStatusCode.Conflict, "idempotency_key_reused");
        await using (var db = Db()) Assert.False(await db.Invoices.AnyAsync(i => i.SubmissionId == submission, Ct));
        // Another supplier's order is not reachable through this link.
        var other = await Awarded(services, c, "1", "1"); await Limits(services, c, "200"); await AsBuyer(services, c, other.Buyer); var foreign = await Issued(services, c, other, await Submitted(c, other, "1"));
        await AssertCode(await Portal(host, "invoices", new PortalInvoiceCommand(link.Token!, Guid.NewGuid(), content with { OrderId = foreign.Id })), HttpStatusCode.Conflict, FinancePolicy.PortalUnavailable);
        // Amounts finer than the currency allows are refused with their own code.
        await AssertCode(await Portal(host, "invoices", new PortalInvoiceCommand(link.Token!, Guid.NewGuid(), content with { Lines = [new("FICTIONAL filter", "5", "10", "0.001", 1)] })), HttpStatusCode.UnprocessableEntity, FinancePolicy.PrecisionCode);
        // A quotation for an open request of this supplier: its prices are purchase prices and stay withheld from readers without purchase.price.read.
        var rfq = await SentRfq(services, c, d); var quote = Guid.NewGuid();
        Assert.Contains(rfq, (await (await Portal(host, "view", new PortalViewCommand(link.Token!))).Content.ReadFromJsonAsync<PortalViewDto>(Ct))!.Rfqs.Select(r => r.Id));
        Assert.Equal(HttpStatusCode.OK, (await Portal(host, "quotes", new PortalQuoteCommand(link.Token!, quote, new PortalQuoteContent(rfq, "FICT-PQ-1", "EUR", UtcToday.AddDays(10), null, [new(1, "9.5", null, null)])))).StatusCode);
        await Accountant(services, c, manager, "supplier.portal.manage", "purchase.read", "supplier.write");
        var hidden = (await c.GetFromJsonAsync<PortalSubmissionsDto>("/api/v1/finance/portal-submissions" + AtVessel, Ct))!.Items.Single(x => x.Id == quote);
        Assert.True(hidden.PricesHidden); Assert.False(hidden.Content.GetProperty("lines")[0].TryGetProperty("unitPrice", out _));
        await Accountant(services, c, manager, "supplier.portal.manage", "purchase.read", "supplier.write", "purchase.price.read");
        var shown = (await c.GetFromJsonAsync<PortalSubmissionsDto>("/api/v1/finance/portal-submissions" + AtVessel, Ct))!.Items.Single(x => x.Id == quote);
        Assert.False(shown.PricesHidden); Assert.Equal("9.5", shown.Content.GetProperty("lines")[0].GetProperty("unitPrice").GetString());

        // Accepting needs the invoice right; the accepted draft is the company's own record, written by the person who accepted it.
        await Accountant(services, c, manager, "supplier.portal.manage", "purchase.read", "supplier.write");
        var inbox = (await c.GetFromJsonAsync<PortalSubmissionsDto>("/api/v1/finance/portal-submissions" + AtVessel, Ct))!.Items.Single(x => x.Id == submission);
        Assert.Equal("permission_denied", inbox.AcceptRefusal);
        Task<HttpResponseMessage> Decide(PortalSubmissionDto x, string decision, string? reason = null) => Send(c, $"finance/portal-submissions/{x.Id}/decision{AtVessel}", new PortalSubmissionDecisionCommand(x.Version, decision, reason));
        await AssertCode(await Decide(inbox, "ACCEPT"), HttpStatusCode.Forbidden, "permission_denied");
        var clerk = Guid.NewGuid(); await Accountant(services, c, clerk, "supplier.portal.manage", "purchase.read", "finance.read", "finance.invoice.write");
        await AssertCode(await Decide(inbox, "DECLINE"), HttpStatusCode.UnprocessableEntity, "reason_required");
        var accepted = await RiskOk<PortalSubmissionDto>(await Decide(inbox, "ACCEPT")); Assert.Equal(FinancePolicy.Accepted, accepted.State); Assert.NotNull(accepted.ResultId);
        var invoice = (await c.GetFromJsonAsync<InvoiceDto>($"/api/v1/finance/invoices/{accepted.ResultId}{AtVessel}", Ct))!;
        Assert.Equal((FinancePolicy.Draft, FinancePolicy.Portal, clerk, submission), (invoice.State, invoice.Origin, invoice.CreatedBy, invoice.SubmissionId));
        await AssertCode(await Decide(accepted, "DECLINE", BuyWhy), HttpStatusCode.Conflict, "invalid_state");

        // Revoked: the same token gets the neutral answer, and every portal request left an audit row.
        await Accountant(services, c, manager, "supplier.portal.manage", "purchase.read", "supplier.write");
        var current = (await c.GetFromJsonAsync<PortalLinksDto>("/api/v1/finance/portal-links", Ct))!.Items.Single(l => l.Id == link.Id);
        Assert.Contains("invalid_reason", await Refused(await Send(c, $"finance/portal-links/{link.Id}/revoke", new PortalLinkRevokeCommand(current.Version, ""))));
        Assert.Equal("REVOKED", (await RiskOk<PortalLinkDto>(await Send(c, $"finance/portal-links/{link.Id}/revoke", new PortalLinkRevokeCommand(current.Version, BuyWhy)))).State);
        await AssertCode(await Portal(host, "view", new PortalViewCommand(link.Token!)), HttpStatusCode.Conflict, FinancePolicy.PortalUnavailable);
        var events = await SecurityEventsOf("SupplierPortal"); Assert.Contains(events, e => e == FinancePolicy.PortalUnavailable); Assert.Contains(events, e => e == "Success");
    }

    [Fact]
    [Trait("Requirement", "NP-13")]
    public async Task Repeated_rate_limited_portal_requests_leave_one_audit_row_per_window()
    {
        await using var host = Host(); var bogus = new PortalViewCommand("psp." + Guid.NewGuid().ToString("N") + "." + new string('B', 43));
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < SupplierPortalLimiter.NetworkAttemptsPerWindow + 5; i++) statuses.Add((await Portal(host, "view", bogus)).StatusCode);
        Assert.Equal(5, statuses.Count(s => s == HttpStatusCode.TooManyRequests));
        Assert.Single(await SecurityEventsOf("SupplierPortal"), r => r == "request_limit");
    }

    private async Task<string[]> SecurityEventsOf(string action)
    {
        await using var audit = new SecurityEventWriter(new DbContextOptionsBuilder<SecurityEventWriter>().UseNpgsql(postgres.GetConnectionString()).Options);
        return await audit.Set<SecurityEvent>().AsNoTracking().Where(e => e.Action == action).Select(e => e.Result).ToArrayAsync(Ct);
    }

    [Fact]
    [Trait("Requirement", "NP-13")]
    public async Task Finance_fixtures_are_added_once_and_approve_nothing()
    {
        await using var db = new PoseidonDbContext(SeedImporter.Options(postgres.GetConnectionString()), Guid.Empty, new("fixture-test", "System", "fixture"), true);
        await using var tx = await db.Database.BeginTransactionAsync(Ct);
        await FinanceFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, Ct); var count = (await db.FinanceSettingSets.CountAsync(Ct), await db.Budgets.CountAsync(Ct));
        await FinanceFixtures.AddMissingAsync(db, seed.Tenants, seed.Vessels, Ct); Assert.Equal(count, (await db.FinanceSettingSets.CountAsync(Ct), await db.Budgets.CountAsync(Ct)));
        Assert.DoesNotContain(await db.FinanceSettingSets.Select(s => s.State).ToArrayAsync(Ct), s => s == CompanyRulePolicy.Approved);
        Assert.DoesNotContain(await db.Budgets.Select(s => s.State).ToArrayAsync(Ct), s => s == FinancePolicy.Approved);
        Assert.False(await db.Invoices.AnyAsync(Ct)); Assert.False(await db.SupplierPortalLinks.AnyAsync(Ct));
        await tx.RollbackAsync(Ct);
    }
}
