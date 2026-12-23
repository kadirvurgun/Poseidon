using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace Poseidon.Domain;

// NP-13 finance (user decision 15.12.2026, docs/analysis/nozzle-parity-plan-20261215.md): budgets, purchase and sales invoices, the three-way match,
// payment records and the supplier portal. This is no legal ledger: there are no accounts, journal entries, tax computation or bank transfers.
// Every method, rate and tolerance the sources leave open is a company setting that a second person approves; nothing has a product default.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FinanceSettingContent([property: JsonRequired] string Title, [property: JsonRequired] string Basis,
    // The currency invoices are also shown in. Null: each invoice stands in its own currency only.
    string? BaseCurrency,
    // How far an invoiced unit price may be above or below the ordered price, and an invoiced quantity above the accepted quantity. Null: not decided;
    // a difference is then UNKNOWN and nobody approves the invoice for payment, an exact match still matches.
    string? PriceTolerancePercent, string? QuantityTolerancePercent,
    // How many days a supplier portal link is valid at most. Null: no link is issued.
    int? PortalLinkDays)
{ public override string ToString() => nameof(FinanceSettingContent); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BudgetLineInput([property: JsonRequired] int Period, [property: JsonRequired] string Category, [property: JsonRequired] string Amount)
{ public override string ToString() => nameof(BudgetLineInput); }
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BudgetContent([property: JsonRequired] string Title, [property: JsonRequired] int Year, [property: JsonRequired] string CostCentre, [property: JsonRequired] string Currency, string? Notes,
    [property: JsonRequired] BudgetLineInput[] Lines)
{ public override string ToString() => nameof(BudgetContent); }

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvoiceLineInput([property: JsonRequired] string Description, [property: JsonRequired] string Quantity, [property: JsonRequired] string UnitPrice, string? TaxAmount, int? OrderLineNo)
{ public override string ToString() => nameof(InvoiceLineInput); }
// SupplierId and OrderId belong to a purchase invoice, Counterparty to a sales invoice. Tax is the amount the document states; the product computes none.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record InvoiceContent(Guid? SupplierId, Guid? OrderId, string? Counterparty, string? ExternalNumber, DateOnly? IssuedOn, DateOnly? DueOn, [property: JsonRequired] string Currency,
    string? CostCentre, string? Category, string? Notes, [property: JsonRequired] InvoiceLineInput[] Lines)
{ public override string ToString() => nameof(InvoiceContent); }

public static class FinancePolicy
{
    public const string ReadPermission = "finance.read", BudgetPermission = "finance.budget.write", BudgetApprovePermission = "finance.budget.approve",
        InvoicePermission = "finance.invoice.write", InvoiceApprovePermission = "finance.invoice.approve", PaymentPermission = "finance.payment.write", PortalPermission = "supplier.portal.manage";
    public static readonly string[] Permissions = [ReadPermission, BudgetPermission, BudgetApprovePermission, InvoicePermission, InvoiceApprovePermission, PaymentPermission, PortalPermission];
    public const int MaxLines = 200, MaxPortalDays = 90, MinYear = 2000, MaxYear = 2100;

    public const string Draft = "DRAFT", Submitted = "SUBMITTED", Approved = "APPROVED", Rejected = "REJECTED", Superseded = "SUPERSEDED", Withdrawn = "WITHDRAWN", Cancelled = "CANCELLED";
    public static readonly string[] BudgetStates = [Draft, Submitted, Approved, Rejected, Superseded, Withdrawn];
    public static readonly string[] BudgetActions = ["SUBMIT", "RETURN", "APPROVE", "REJECT", "WITHDRAW"];
    public static readonly string[] InvoiceStates = [Draft, Submitted, Approved, Rejected, Cancelled];
    public static readonly string[] InvoiceActions = ["SUBMIT", "RETURN", "APPROVE", "REJECT", "CANCEL"];
    public const string Purchase = "PURCHASE", Sales = "SALES";
    public static readonly string[] InvoiceKinds = [Purchase, Sales];
    public const string Internal = "INTERNAL", Portal = "PORTAL";
    public static readonly string[] Origins = [Internal, Portal];
    public static readonly string[] PaymentMethods = ["BANK_TRANSFER", "CASH", "CARD", "CHEQUE", "OFFSET", "OTHER"];
    public const string Unpaid = "UNPAID", PartlyPaid = "PARTLY_PAID", Paid = "PAID";

    // A decision that only an approver takes; the others are the writer's.
    public static bool BudgetDecision(string action, string state) => action is "RETURN" or "APPROVE" or "REJECT" || action == "WITHDRAW" && state == Approved;
    public static bool InvoiceDecision(string action, string state) => action is "RETURN" or "APPROVE" or "REJECT" || action == "CANCEL" && state == Approved;

    private static bool Code(string? value) => value is { Length: >= 1 and <= 60 } && value.Trim() == value && !value.Any(char.IsControl);

    // ---- Settings -------------------------------------------------------------------------------------------
    public static Dictionary<string, string[]> Validate(FinanceSettingContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!RiskPolicy.TextShort(c.Title)) errors["title"] = ["required"];
        if (!RiskPolicy.TextLong(c.Basis)) errors["basis"] = ["required"];
        if (c.BaseCurrency != null && !IsoCurrency.IsCode(c.BaseCurrency)) errors["baseCurrency"] = ["invalid_currency"];
        if (c.PriceTolerancePercent != null && !SupplyAmounts.Percent(c.PriceTolerancePercent, out _)) errors["priceTolerancePercent"] = ["invalid_percentage"];
        if (c.QuantityTolerancePercent != null && !SupplyAmounts.Percent(c.QuantityTolerancePercent, out _)) errors["quantityTolerancePercent"] = ["invalid_percentage"];
        if (c.PortalLinkDays is < 1 or > MaxPortalDays) errors["portalLinkDays"] = ["out_of_range"];
        return errors;
    }
    public static decimal? Percent(string? text) => text != null && SupplyAmounts.Percent(text, out var value) ? value : null;
    public static string? SettingDecisionRefusal(string state, string decision, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, bool synthetic) =>
        PurchaseLimitPolicy.DecisionRefusal(state, decision, reason, actor, authors, synthetic) is "limits_synthetic" ? "settings_synthetic" : PurchaseLimitPolicy.DecisionRefusal(state, decision, reason, actor, authors, synthetic);

    // ---- Budgets --------------------------------------------------------------------------------------------
    public static Dictionary<string, string[]> Validate(BudgetContent c)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (!RiskPolicy.TextShort(c.Title)) errors["title"] = ["required"];
        if (c.Year is < MinYear or > MaxYear) errors["year"] = ["out_of_range"];
        if (!Code(c.CostCentre)) errors["costCentre"] = ["required"];
        if (!IsoCurrency.IsCode(c.Currency)) errors["currency"] = ["invalid_currency"];
        if (c.Notes != null && (c.Notes.Length > 2000 || !RiskPolicy.TextLong(c.Notes))) errors["notes"] = ["invalid"];
        if (c.Lines is not { Length: <= MaxLines }) { errors["lines"] = ["invalid"]; return errors; }
        for (var i = 0; i < c.Lines.Length; i++)
        {
            if (c.Lines[i] is not { } l) { errors[$"lines[{i}]"] = ["invalid"]; continue; }
            if (l.Period is < 1 or > 12) errors[$"lines[{i}].period"] = ["out_of_range"];
            if (!Code(l.Category)) errors[$"lines[{i}].category"] = ["required"];
            if (!Amount(l.Amount, out var planned)) errors[$"lines[{i}].amount"] = ["invalid_amount"];
            else if (IsoCurrency.IsCode(c.Currency) && !FitsCurrency(planned, c.Currency)) errors[$"lines[{i}].amount"] = [PrecisionCode];
        }
        if (errors.Count == 0 && c.Lines.Select(l => (l.Period, l.Category)).Distinct().Count() != c.Lines.Length) errors["lines"] = ["duplicate"];
        return errors;
    }
    // A planned or paid amount: at most fifteen whole digits and the minor unit of the currency at most four places, never negative.
    public static bool Amount(string? text, out decimal value) { if (SupplyAmounts.Limit(text, out value)) return true; value = 0; return text != null && System.Text.RegularExpressions.Regex.IsMatch(text, @"^0(\.0{1,4})?\z"); }
    // QA NP-13: a money amount carries at most the minor unit of its currency (ISO 4217 exponent): 0.001 EUR is refused, never rounded away.
    public const string PrecisionCode = "amount_precision_exceeds_currency";
    public static bool FitsCurrency(decimal value, string currency) => IsoCurrency.IsCode(currency) && decimal.Round(value, IsoCurrency.MinorUnits(currency)) == value;
    public static bool HasPrecisionError(Dictionary<string, string[]> errors) => errors.Values.Any(v => v.Contains(PrecisionCode));
    public sealed record Step(string? To, string? Refusal) { public static Step No(string code) => new(null, code); }
    // personRefusal: the second-person check of FinanceSecondPerson for APPROVE (null: passed). synthetic: the FICTIONAL demo budget is never submitted or approved unchanged.
    public static Step Budget(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> authors, bool hasLines, string? personRefusal = null, bool synthetic = false) =>
        !BudgetActions.Contains(action) ? Step.No("invalid_request") : reason != null && !RiskPolicy.Reason(reason) ? Step.No("invalid_reason") : action switch
        {
            "SUBMIT" => state != Draft ? Step.No("invalid_state") : synthetic ? Step.No("budget_synthetic") : !hasLines ? Step.No("required_fields_missing") : new(Submitted, null),
            "RETURN" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Draft, null),
            "APPROVE" => state != Submitted ? Step.No("invalid_state") : actor == Guid.Empty || authors.Contains(actor) ? Step.No("separation_of_duties") : synthetic ? Step.No("budget_synthetic") : personRefusal != null ? Step.No(personRefusal) : new(Approved, null),
            "REJECT" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Rejected, null),
            _ => state is not (Draft or Submitted or Approved) ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Withdrawn, null)
        };

    // What was planned, what is ordered and not yet invoiced, and what was invoiced, all in the budget currency. A part that cannot be converted
    // with a recorded rate makes its figure null (unknown), never zero.
    public sealed record Utilisation(decimal Planned, decimal? Committed, decimal? Actual, decimal? Remaining, decimal? Percent, int Unconverted);
    public static Utilisation Use(decimal planned, IReadOnlyCollection<Money> committed, IReadOnlyCollection<(Money Amount, DateOnly On)> actual, string currency, IReadOnlyCollection<PurchasePolicy.RecordedRate> rates, DateOnly today)
    {
        var missing = 0;
        decimal? Sum(IEnumerable<(Money Amount, DateOnly On)> parts)
        {
            decimal total = 0; var known = true;
            foreach (var (m, on) in parts)
            {
                if (m.Currency == currency) { total += m.Amount; continue; }
                if (PurchasePolicy.RateFor(m.Currency, currency, rates, on) is { } rate) total += new Money(m.Amount * rate.Rate, currency).Rounded().Amount; else { known = false; missing++; }
            }
            return known ? total : null;
        }
        var c = Sum(committed.Select(m => (m, today))); var a = Sum(actual);
        var remaining = c is { } cv && a is { } av ? planned - cv - av : (decimal?)null;
        var percent = remaining != null && planned > 0 ? decimal.Round((c!.Value + a!.Value) * 100 / planned, 2, MidpointRounding.AwayFromZero) : (decimal?)null;
        return new(planned, c, a, remaining, percent, missing);
    }

    // ---- Invoices -------------------------------------------------------------------------------------------
    public sealed record PricedLine(decimal Quantity, decimal UnitPrice, decimal Tax, decimal Amount);
    public static Dictionary<string, string[]> Validate(string kind, InvoiceContent c, out PricedLine[] lines)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal); lines = [];
        if (!InvoiceKinds.Contains(kind)) { errors["kind"] = ["invalid"]; return errors; }
        if (!IsoCurrency.IsCode(c.Currency)) errors["currency"] = ["invalid_currency"];
        if (kind == Purchase && c.Counterparty != null) errors["counterparty"] = ["invalid"];
        if (kind == Sales && (c.SupplierId != null || c.OrderId != null)) errors["supplierId"] = ["invalid"];
        if (c.OrderId != null && c.SupplierId == null) errors["supplierId"] = ["required"];
        if (c.Counterparty != null && !RiskPolicy.TextShort(c.Counterparty)) errors["counterparty"] = ["invalid"];
        if (c.ExternalNumber != null && !(Code(c.ExternalNumber) && c.ExternalNumber.Length <= 60)) errors["externalNumber"] = ["invalid"];
        if (c.CostCentre != null && !Code(c.CostCentre)) errors["costCentre"] = ["invalid"];
        if (c.Category != null && !Code(c.Category)) errors["category"] = ["invalid"];
        if (c.Notes != null && (c.Notes.Length > 2000 || !RiskPolicy.TextLong(c.Notes))) errors["notes"] = ["invalid"];
        if (c.IssuedOn is { } issued && c.DueOn is { } due && due < issued) errors["dueOn"] = ["before_issue_date"];
        if (c.Lines is not { Length: <= MaxLines }) { errors["lines"] = ["invalid"]; return errors; }
        var priced = new List<PricedLine>();
        for (var i = 0; i < c.Lines.Length; i++)
        {
            if (c.Lines[i] is not { } l) { errors[$"lines[{i}]"] = ["invalid"]; continue; }
            if (!RiskPolicy.TextShort(l.Description)) errors[$"lines[{i}].description"] = ["required"];
            if (!SupplyAmounts.Positive(l.Quantity, out var q)) errors[$"lines[{i}].quantity"] = ["invalid_quantity"];
            if (!SupplyAmounts.Price(l.UnitPrice, out var p)) errors[$"lines[{i}].unitPrice"] = ["invalid_amount"];
            decimal tax = 0; if (l.TaxAmount != null && !SupplyAmounts.Price(l.TaxAmount, out tax)) errors[$"lines[{i}].taxAmount"] = ["invalid_amount"];
            else if (l.TaxAmount != null && IsoCurrency.IsCode(c.Currency) && !FitsCurrency(tax, c.Currency)) errors[$"lines[{i}].taxAmount"] = [PrecisionCode];
            if (l.OrderLineNo != null && c.OrderId == null) errors[$"lines[{i}].orderLineNo"] = ["invalid"];
            if (IsoCurrency.IsCode(c.Currency)) priced.Add(new(q, p, new Money(tax, c.Currency).Rounded().Amount, new Money(q * p, c.Currency).Rounded().Amount));
        }
        if (errors.Count == 0 && c.Lines.Where(l => l.OrderLineNo != null).Select(l => l.OrderLineNo).Distinct().Count() != c.Lines.Count(l => l.OrderLineNo != null)) errors["lines"] = ["duplicate"];
        lines = [.. priced];
        return errors;
    }
    // What still has to be written before an invoice is recorded. A draft may stay incomplete (POL-DEFAULT-01).
    public static string[] Missing(string kind, InvoiceContent c)
    {
        var missing = new List<string>();
        if (kind == Purchase && c.SupplierId == null) missing.Add("supplier");
        if (kind == Sales && c.Counterparty == null) missing.Add("counterparty");
        if (kind == Purchase && c.ExternalNumber == null) missing.Add("external_number");
        if (c.IssuedOn == null) missing.Add("issued_on");
        if (c.DueOn == null) missing.Add("due_on");
        if (c.Lines.Length == 0) missing.Add("lines");
        return [.. missing];
    }
    // match: the three-way match at the moment of the decision; overrideReason is asked for when it found a difference.
    public static Step Invoice(string state, string action, string? reason, Guid actor, IReadOnlyCollection<Guid> recorders, string? personRefusal, string[] missing, string match, bool paid) =>
        !InvoiceActions.Contains(action) ? Step.No("invalid_request") : reason != null && !RiskPolicy.Reason(reason) ? Step.No("invalid_reason") : action switch
        {
            "SUBMIT" => state != Draft ? Step.No("invalid_state") : missing.Length > 0 ? Step.No("required_fields_missing") : new(Submitted, null),
            "RETURN" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Draft, null),
            "APPROVE" => state != Submitted ? Step.No("invalid_state") : actor == Guid.Empty || recorders.Contains(actor) ? Step.No("separation_of_duties") : personRefusal != null ? Step.No(personRefusal) :
                match == MatchUnknown ? Step.No("match_tolerance_not_configured") : match == Mismatch && reason == null ? Step.No("match_override_reason_required") : new(Approved, null),
            "REJECT" => state != Submitted ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : new(Rejected, null),
            _ => state is not (Draft or Submitted or Approved) ? Step.No("invalid_state") : reason == null ? Step.No("reason_required") : paid ? Step.No("invoice_has_payments") : new(Cancelled, null)
        };

    // ---- Three-way match --------------------------------------------------------------------------------------
    public const string NotApplicable = "NOT_APPLICABLE", Matched = "MATCHED", WithinTolerance = "WITHIN_TOLERANCE", Mismatch = "MISMATCH", MatchUnknown = "UNKNOWN";
    public static readonly string[] MatchStates = [NotApplicable, Matched, WithinTolerance, Mismatch, MatchUnknown];
    // One invoice line against its order line. Invoiced: this line and every other invoice line of the same order line that was not cancelled or rejected.
    public sealed record MatchInput(int LineNo, int? OrderLineNo, decimal InvoicedPrice, decimal InvoicedQuantity);
    public sealed record LineMatchResult(int LineNo, int? OrderLineNo, string State, string[] Findings, decimal? OrderedPrice, decimal? Accepted, decimal? Invoiced);
    public sealed record MatchResult(string State, LineMatchResult[] Lines);
    private static int Rank(string state) => Array.IndexOf([NotApplicable, Matched, WithinTolerance, MatchUnknown, Mismatch], state);
    public static MatchResult Match(string invoiceCurrency, string? orderCurrency, IReadOnlyCollection<MatchInput> lines, IReadOnlyDictionary<int, PurchasePolicy.LineMatch> order,
        IReadOnlyDictionary<int, decimal> invoicedElsewhere, decimal? priceTolerance, decimal? quantityTolerance)
    {
        if (orderCurrency == null) return new(NotApplicable, [.. lines.Select(l => new LineMatchResult(l.LineNo, l.OrderLineNo, NotApplicable, [], null, null, null))]);
        var results = new List<LineMatchResult>();
        foreach (var l in lines)
        {
            var findings = new List<string>(); var state = Matched;
            void Worse(string to, string finding) { findings.Add(finding); if (Rank(to) > Rank(state)) state = to; }
            if (l.OrderLineNo is not { } no || !order.TryGetValue(no, out var ordered)) { Worse(Mismatch, "not_on_order"); results.Add(new(l.LineNo, l.OrderLineNo, state, [.. findings], null, null, null)); continue; }
            if (invoiceCurrency != orderCurrency) Worse(Mismatch, "currency_differs");
            else if (l.InvoicedPrice != ordered.UnitPrice.Amount)
            {
                var allowed = priceTolerance is { } pt ? ordered.UnitPrice.Amount * pt / 100 : (decimal?)null;
                if (allowed == null) Worse(MatchUnknown, "price_differs_tolerance_unknown");
                else Worse(Math.Abs(l.InvoicedPrice - ordered.UnitPrice.Amount) <= allowed ? WithinTolerance : Mismatch, "price_differs");
            }
            var invoiced = l.InvoicedQuantity + invoicedElsewhere.GetValueOrDefault(no);
            if (invoiced > ordered.Accepted)
            {
                var most = quantityTolerance is { } qt ? ordered.Accepted * (1 + qt / 100) : (decimal?)null;
                if (most == null) Worse(MatchUnknown, "quantity_above_receipt_tolerance_unknown");
                else Worse(invoiced <= most ? WithinTolerance : Mismatch, "quantity_above_receipt");
            }
            results.Add(new(l.LineNo, no, state, [.. findings], ordered.UnitPrice.Amount, ordered.Accepted, invoiced));
        }
        var overall = results.Count == 0 ? Mismatch : results.Select(r => r.State).MaxBy(Rank)!;
        return new(overall, [.. results]);
    }

    // ---- Payments ---------------------------------------------------------------------------------------------
    public static string PaymentState(decimal total, decimal paid) => paid <= 0 ? Unpaid : paid >= total ? Paid : PartlyPaid;
    public static string? PaymentRefusal(string invoiceState, string invoiceCurrency, decimal outstanding, string currency, decimal amount, DateOnly paidOn, DateOnly today, string method, string? reference) =>
        invoiceState != Approved ? "invoice_not_approved" : !PaymentMethods.Contains(method) || reference is { Length: > 100 } || reference != null && !RiskPolicy.TextShort(reference) ? "invalid_request" :
        currency != invoiceCurrency ? "currency_mismatch" : amount <= 0 ? "invalid_amount" : !FitsCurrency(amount, currency) ? PrecisionCode : paidOn > today ? "payment_date_in_future" : amount > outstanding ? "payment_exceeds_outstanding" : null;

    // ---- Supplier portal ----------------------------------------------------------------------------------------
    // "psp.<tenant>.<secret>": the tenant only points to the one tenant whose links are searched; it grants nothing. Only the hash of the secret is kept.
    public const string TokenPrefix = "psp", PortalUnavailable = "portal_link_unavailable";
    public const string Quote = "QUOTE", InvoiceDraft = "INVOICE";
    public static readonly string[] SubmissionKinds = [Quote, InvoiceDraft];
    public const string Received = "RECEIVED", Accepted = "ACCEPTED", Declined = "DECLINED";
    public static readonly string[] SubmissionStates = [Received, Accepted, Declined];
    public static (string Token, string Hash) NewToken(Guid tenant)
    {
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return ($"{TokenPrefix}.{tenant:N}.{secret}", Hash(secret));
    }
    public static string Hash(string secret) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();
    public static bool TryParse(string? token, out Guid tenant, out string secret)
    {
        tenant = Guid.Empty; secret = "";
        if (token is not { Length: > 40 and <= 200 }) return false;
        var parts = token.Split('.');
        if (parts.Length != 3 || parts[0] != TokenPrefix || !Guid.TryParseExact(parts[1], "N", out tenant) || tenant == Guid.Empty || parts[2].Length != 43 || !parts[2].All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')) { tenant = Guid.Empty; return false; }
        secret = parts[2]; return true;
    }
    // Unknown, expired and revoked links are one answer, so a caller learns nothing about other links.
    public static bool Usable(DateTimeOffset expiresAt, DateTimeOffset? revokedAt, DateTimeOffset now) => revokedAt == null && now < expiresAt;
    public static string? DecisionRefusal(string state, string decision, string? reason) =>
        decision is not ("ACCEPT" or "DECLINE") || reason != null && !RiskPolicy.Reason(reason) ? "invalid_request" : state != Received ? "invalid_state" : decision == "DECLINE" && reason == null ? "reason_required" : null;
}

// QA NP-13: the second person is a PERSON, not an account (same rule as the readiness and emissions packages). Two accounts of one human are told
// apart only through approved account-person links (hr."PersonAccounts"; ended links count for writers). The decider needs an active approved link;
// every writer, recorder or submitter needs an approved link; nobody decides about work that any account of the same person wrote.
public static class FinanceSecondPerson
{
    public const string DeciderUnlinked = "person_link_required_to_decide", WriterUnlinked = "writer_person_link_required", Same = "separation_of_duties";
    /// <param name="writers">Every writer account with the persons of its approved links (empty: no link).</param>
    public static string? Check(Guid decider, bool deciderLinked, IReadOnlyCollection<Guid> deciderPersons, IReadOnlyDictionary<Guid, Guid[]> writers)
    {
        if (writers.ContainsKey(decider)) return Same;
        if (!deciderLinked || deciderPersons.Count == 0) return DeciderUnlinked;
        if (writers.Values.Any(p => p.Length == 0)) return WriterUnlinked;
        return writers.Values.Any(p => p.Intersect(deciderPersons).Any()) ? Same : null;
    }
}
